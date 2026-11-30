using log4net;
using OperationGuidance_new.Constants;
using OperationGuidance_new.Tasks.AbstractClasses;
using OperationGuidance_new.Utils;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace OperationGuidance_new.Tasks {
    public class ToolTask: ATaskBase {
        private enum PendingLockCommand { None, Lock, Unlock }

        private ILog logger = MainUtils.GetLogger(typeof(ToolTask));

        #region Fields
        private readonly object SyncObject = new();
        private readonly object LockSyncObject = new();
        private readonly object _sendLock = new();
        private readonly int SendMessageRecevingTimes = 5;
        private readonly int ReceiveTimeout = 200;
        private readonly int HeartBeatDelay = 5000;
        private readonly int PSetWaitTime = 200;
        private readonly int PSetWaitTimesMax = 5;
        private int SendMessageRecevingCount = 0;
        private Task? _runTaskTask;
        private volatile int _connectInProgress;
        private volatile bool _locked = false;
        private volatile bool _lockStatusSending = false;
        private readonly object _pSetLock = new object();
        private volatile int _sendingPSet = -1;
        private volatile int _currentPSet = -1;
        private volatile bool _psetSentOk = false;
        // ACK 计入窗口：只有在真正下发之后才接受 PSet ACK，避免静默等待期间的迟到/重复 ACK 被误计入本次
        private volatile bool _psetAckArmed = false;
        private Socket? socketClient = null;
        private string _ip;
        private int _port;
        private DeviceTypeTool _toolType;
        private readonly SudongFrameCodec _sudongCodec = new();
        private volatile int HeartBeatCounter;
        private volatile PendingLockCommand _pendingLockCommand = PendingLockCommand.None;
        private Action<TighteningData, int>? _actionAfterAnalysis;
        private Func<CurveDataTemp, int, Task>? _actionAfterCurveDataReceived;
        // X7 接收回调：构造时创建一次，避免每帧分配委托
        private readonly Action<bool?, bool?, bool?, bool?, bool?> _sudongToolAction;
        private const long NeverMs = long.MinValue / 2;
        private long _lastRundownAtMs = NeverMs;
        private long _lastDeviceCommandAtMs = NeverMs;
        // X7 无锁/解锁反馈：按期望状态周期补发，避免单次丢失后永久失步
        private long _lastLockAssertAtMs = NeverMs;
        private long _lastUnlockAssertAtMs = NeverMs;
        private long _lastLockDeferLogAtMs = NeverMs;
        // 命令闸门：保证 X7 的锁/解锁序列与 PSet 发送不交叠
        private readonly SemaphoreSlim _commandGate = new(1, 1);
        // 诊断用：连接世代号与本地端口（每次 TCP 建连递增）
        private int _connectionEpoch;
        private int _localPort;
        private string Tag() => $"[TOOL:{_device_name}-{_ip}:{_port}][epoch={_connectionEpoch},lport={_localPort}]";
        #endregion

        #region Properties
        // Override properties
        public override bool Connected => socketClient != null && socketClient.Connected && !CloseConnectionManually;
        // Other properties
        public bool Locked => _locked;
        /// <summary>握手单次接收的总超时（毫秒）。测试可注入较小值以缩短用例时长。</summary>
        public int HandshakeTimeoutMs { get; set; } = 5000;
        /// <summary>PSet 前要求的静默窗口（毫秒）。距最近一次拧紧结果与最近一次指令发送均需超过该值。0 = 关闭。</summary>
        public int PSetQuietWindowMs { get; set; } = 1200;
        /// <summary>X7 锁状态补发的最小间隔（毫秒）。测试可注入较小值以缩短用例时长。</summary>
        public int LockStateReassertIntervalMs { get; set; } = 2000;
        /// <summary>是否启用静默窗口与命令闸门（X7 专属；0 = 关闭，回到改动前行为）。</summary>
        private bool UsesCommandPacing => _toolType is ToolSudongX7 && PSetQuietWindowMs > 0;
        protected virtual long NowMs => Environment.TickCount64;
        protected void NoteDeviceCommandSent() => Interlocked.Exchange(ref _lastDeviceCommandAtMs, NowMs);
        private void NoteRundown() => Interlocked.Exchange(ref _lastRundownAtMs, NowMs);
        private long ReadLastRundown() => Interlocked.Read(ref _lastRundownAtMs);
        private long ReadLastCommand() => Interlocked.Read(ref _lastDeviceCommandAtMs);
        private long SinceMs(long then) => then == NeverMs ? -1 : NowMs - then;
        public string Ip { get => _ip; set => _ip = value; }
        public int Port { get => _port; set => _port = value; }
        public DeviceTypeTool ToolType { get => _toolType; set => _toolType = value; }
        public Action<TighteningData, int>? ActionAfterAnalysis { get => _actionAfterAnalysis; set => _actionAfterAnalysis = value; }
        public Func<CurveDataTemp, int, Task>? ActionAfterCurveDataReceived { get => _actionAfterCurveDataReceived; set => _actionAfterCurveDataReceived = value; }
        #endregion

        #region Constructors
        public ToolTask(int deviceId, string? name, string ip, int port, DeviceTypeTool tool, int? workstationId = null) : base(deviceId, workstationId) {
            _device_name = name;
            _ip = ip;
            _port = port;
            _toolType = tool;
            _sudongToolAction = OnSudongToolAction;
            Status = DISCONNECTED;
        }
        #endregion

        #region Override methods
        protected override void RunTask() {
            _runTaskTask = Task.Run(async () => {
                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Task thread started");
                try {
                    while (Connected) {
                        // Only check hart beat interval if heart beat command is not null
                        if (_toolType is ToolPFSeries toolPF && toolPF.COMMAND_HEART_ASCII != null) {
                            // Check if it's time to send heart beating command
                            if (HeartBeatCounter >= HeartBeatDelay) {
                                // Send heart beat command to controller
                                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Sending heartbeat command");
                                SendCommand(toolPF.COMMAND_HEART_ASCII.GetMessage());
                            }
                        } else if (_toolType is ToolFITFTC6 toolFitFTC6) {
                            if (HeartBeatCounter >= toolFitFTC6.HEART_BEAT_PERIOD) {
                                // Send heart beat command to controller
                                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Sending heartbeat command");
                                SendCommand(toolFitFTC6.GetHeartBeatCommand());
                            }
                        }

                        // Check any message is waiting for receving
                        try {
                            byte[] msgBytes = new byte[1024 * 1024];
                            int msgLen = 0;
                            lock (SyncObject) {
                                msgLen = socketClient.Receive(new ArraySegment<byte>(msgBytes), SocketFlags.None);
                            }
                            if (msgLen > 0) {
                                logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] Data received, length={msgLen} bytes");
                                AnalyzeData(msgBytes.Take(msgLen).ToArray());
                            }
                        } catch (SocketException se) {
                            if (se.ErrorCode == (int) SocketError.TimedOut) {
                                HeartBeatCounter += ReceiveTimeout;
                            } else {
                                logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Socket exception during receive", se);
                                throw;
                            }
                        }

                        // Looping interval
                        await Task.Delay(LoopingInterval);
                        HeartBeatCounter += LoopingInterval;
                    }
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Main loop exited, Connected={Connected}");
                } catch (Exception e) {
                    logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Fatal error in task loop", e);
                } finally {
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Task thread terminating");
                    if (socketClient != null) {
                        socketClient.Close();
                        socketClient = null;
                    }
                    if (CloseConnectionManually) {
                        logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connection closed manually");
                    }
                }
            });

            void AnalyzeData(byte[] msgBytes) {
                try {
                    // Analyse result
                    if (_toolType is ToolPFSeries toolPF2) {
                        toolPF2.AnalyzeData(msgBytes, (Action<bool?, bool?, bool?, bool?, bool?>) (async (heartIsBeating, pSetSendingOk, locked, dataReceived, curveReceived) => {
                            if (heartIsBeating != null) {
                                if (!heartIsBeating.Value) {
                                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Heartbeat validation failed");
                                    throw new Exception("Heart is not beating...");
                                }
                            }
                            if (pSetSendingOk != null && _sendingPSet != -1) {
                                if (pSetSendingOk.HasValue) {
                                    _psetSentOk = pSetSendingOk.Value;
                                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] PSet sending to {_sendingPSet} result: {(_psetSentOk ? "Accepted" : "Rejected")}");
                                }
                            }
                            if (locked != null && locked.HasValue) {
                                UpdateInternalLockState(locked.Value);
                            }
                            if (dataReceived != null && dataReceived.Value) {
                                logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] Data received");
                            }
                            if (curveReceived != null && curveReceived.Value) {
                                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Curve data received");
                                socketClient.Send(Encoding.ASCII.GetBytes(toolPF2.COMMAND_CURVE_ACK_ASCII.GetMessage()));
                            }
                        }), _actionAfterAnalysis, _actionAfterCurveDataReceived, DeviceId);
                    } else if (_toolType is ToolSudongX7 toolX7) {
                        long droppedBefore = _sudongCodec.DroppedBytes;
                        IReadOnlyList<byte[]> frames = _sudongCodec.Feed(msgBytes);
                        if (_sudongCodec.DroppedBytes != droppedBefore) {
                            logger.Warn($"{Tag()} frame buffer overflow, dropped {_sudongCodec.DroppedBytes - droppedBefore}B");
                        }
                        // 每个接收块一条原始字节（与改动前的 dataMessage 粒度一致）；拆出的单帧在 AnalyzeSingleFrame 里按 Debug 记录
                        logger.Info($"{Tag()} dataMessage = {MainUtils.ToHexString(msgBytes)}");
                        foreach (byte[] frame in frames) {
                            toolX7.AnalyzeSingleFrame(frame, _sudongToolAction, _actionAfterAnalysis, _actionAfterCurveDataReceived, DeviceId);
                        }
                    } else if (_toolType is ToolFITFTC6 toolFitFTC6) {
                        toolFitFTC6.AnalyzeData(msgBytes, (Action<bool?, bool?, bool?, bool?, bool?>) (async (heartIsBeating, pSetSendingOk, locked, dataReceived, curveReceived) => {
                            if (heartIsBeating != null) {
                                if (!heartIsBeating.Value) {
                                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Heartbeat validation failed");
                                    throw new Exception("Heart is not beating...");
                                }
                            }
                            if (pSetSendingOk != null && _sendingPSet != -1) {
                                if (pSetSendingOk.HasValue) {
                                    _psetSentOk = pSetSendingOk.Value;
                                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] PSet sending to {_sendingPSet} result: {(_psetSentOk ? "Accepted" : "Rejected")}");
                                }
                            }
                            if (locked != null && locked.HasValue) {
                                if (locked.Value) {
                                    UpdateInternalLockState(_lockStatusSending);
                                }
                            }
                            if (dataReceived != null && dataReceived.Value) {
                                logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] Data received");
                            }
                        }), _actionAfterAnalysis, _actionAfterCurveDataReceived, DeviceId);
                    } else {
                        logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Unknown tool type: {_toolType.GetType().Name}");
                    }
                } catch (Exception e) {
                    logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Error during data analysis", e);
                }
            }
        }

        /// <summary>X7 接收回调（构造时缓存为委托，避免每帧分配）。</summary>
        private void OnSudongToolAction(bool? heartIsBeating, bool? pSetSendingOk, bool? locked, bool? dataReceived, bool? curveReceived) {
            if (pSetSendingOk != null) {
                if (_sendingPSet == -1) {
                    logger.Warn($"{Tag()} PSet ACK received with no PSet in flight (late/stale ACK), ignored");
                } else if (!_psetAckArmed) {
                    logger.Warn($"{Tag()} PSet ACK before send, ignored");
                } else if (pSetSendingOk.HasValue) {
                    _psetSentOk = pSetSendingOk.Value;
                    logger.Info($"{Tag()} PSet sending to {_sendingPSet} result: {(_psetSentOk ? "Accepted" : "Rejected")}");
                }
            }
            if (dataReceived != null && dataReceived.Value) {
                NoteRundown();
                logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] Data received");
            }
            if (curveReceived != null && curveReceived.Value) {
                logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] Curve data received");
            }
        }

        public override void Connect() {
            if (Interlocked.Exchange(ref _connectInProgress, 1) == 1) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Connect already in progress, skipping");
                return;
            }
            _currentPSet = -1;  // 重连后缓存失效，强制下次 SendPSetAsync 真实下发
            Task.Run(async () => {
                try {
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Initiating connection");
                    HeartBeatCounter = 0;
                    CloseConnectionManually = false;

                    int retryCount = 0;
                    while (!Connected) {
                        retryCount++;
                        Status = CONNECTING;

                        if (await ConnectToServer()) {
                            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connection established");
                            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] PSetQuietWindowMs={PSetQuietWindowMs}ms");
                            _toolType.ClearResidual();  // 清除旧连接残留
                            _sudongCodec.Reset();
                            RunTask();
                            Status = CONNECTED;
                            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Status: CONNECTED");

                            ForceSendUnlock();
                            break;
                        }
                        logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Connection failed, retrying ({retryCount})");
                        await Task.Delay(AutoReconnectingTrialDelay);
                    }
                    if (Connected) {
                        logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connection completed after {retryCount} attempt(s)");
                    } else {
                        logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Connection failed after {retryCount} attempt(s)");
                    }
                } finally {
                    _connectInProgress = 0;
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connect task exiting, _connectInProgress released, Connected={Connected}");
                }
            });
        }
        public override Task ConnectAsync() => Task.Run(() => Connect());
        public override void CloseConnection() {
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Closing connection (manual)");

            if (Connected) {
                socketClient.Close();
                socketClient = null;
                _toolType.ClearResidual();  // 清除残留
            }

            CloseConnectionManually = true;
        }
        public void CloseToTriggerReconnection() {
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Closing connection to trigger reconnection...");
            socketClient?.Close();
            socketClient = null;
        }
        public async Task CloseToTriggerReconnectionAsync(CancellationToken token = default) {
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] CloseToTriggerReconnectionAsync start, _currentPSet={_currentPSet}, hasRunTask={_runTaskTask != null}");
            socketClient?.Close();
            socketClient = null;

            if (_runTaskTask != null) {
                var runTask = _runTaskTask;
                _runTaskTask = null;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try {
                    await runTask.WaitAsync(TimeSpan.FromSeconds(3), token);
                    sw.Stop();
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Old RunTask exited cleanly after {sw.ElapsedMilliseconds}ms");
                } catch (TimeoutException) {
                    sw.Stop();
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Old RunTask did not exit within 3s timeout (elapsed={sw.ElapsedMilliseconds}ms)");
                } catch (OperationCanceledException) {
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] CloseToTriggerReconnectionAsync cancelled after {sw.ElapsedMilliseconds}ms");
                }
            } else {
                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] No RunTask to wait for, proceeding directly");
            }
        }
        // public override bool WorkplaceCheckConnection() => Connected && MainUtils.PingHost(_ip);
        public override bool WorkplaceCheckConnection() => Connected;
        #endregion

        #region Methods
        private async Task<bool> ConnectToServer() {
            try {
                if (Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Already connected");
                    return false;
                }

                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connecting to {_ip}:{_port}");
                bool pingSuccess = false;
                bool connectSuccess = false;
                bool sendConnectMsgSuceess = false;
                bool dataEnableMsgSuccess = false;

                // 1. check ping
                pingSuccess = MainUtils.PingHost(_ip);
                if (pingSuccess) {
                    // 2. check socket
                    try {
                        socketClient = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                        socketClient.ReceiveTimeout = ReceiveTimeout;
                        socketClient.SendTimeout = 500;
                        socketClient.Connect(IPAddress.Parse(_ip), _port);
                        connectSuccess = true;
                        _connectionEpoch++;
                        _localPort = ((IPEndPoint) socketClient.LocalEndPoint!).Port;
                        logger.Info($"{Tag()} Socket connected");

                        // 3. send connecting message
                        if (connectSuccess && _toolType is ToolPFSeries toolPF) {
                            Command? connectCmd = toolPF.COMMAND_CONNECT_ASCII;
                            if (connectCmd != null) {
                                // 三连握手公共步骤：发送命令并等待响应；predicate 为空表示不校验 MID（curve enable 宽松）
                                async Task<bool> PrepareAsync(Command cmd, string step, Func<string, bool>? predicate) {
                                    SendMessageRecevingCount = 0;
                                    string? result = await SendAndReceiveOnlyForPreparingAsync(cmd.GetMessage(), predicate);
                                    if (result != null) {
                                        if (predicate != null) {
                                            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] {step} handshake OK, MID={toolPF.GetMid(result)}");
                                        }
                                        return true;
                                    }
                                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] {step} handshake failed: no response from device");
                                    return false;
                                }

                                sendConnectMsgSuceess = await PrepareAsync(connectCmd, "Connect", toolPF.IsHandshakeAck);
                                if (sendConnectMsgSuceess) {
                                    dataEnableMsgSuccess = await PrepareAsync(toolPF.COMMAND_DATA_ASCII, "Data enable", toolPF.IsHandshakeAck);
                                }
                                if (dataEnableMsgSuccess) {
                                    dataEnableMsgSuccess = await PrepareAsync(toolPF.COMMAND_CURVE_ASCII, "Curve enable", null);
                                }
                            } else {
                                sendConnectMsgSuceess = true;
                                dataEnableMsgSuccess = true;
                            }
                        } else if (connectSuccess && _toolType is ToolFITFTC6 toolFitFTC6) {
                            sendConnectMsgSuceess = true;

                            SendMessageRecevingCount = 0;
                            string? result = await SendAndReceiveOnlyForPreparingAsync(toolFitFTC6.COMMAND_DATA_SUBSCRIBE.GetMessage());
                            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Data subscribe msg sent, result: {result}");
                            dataEnableMsgSuccess = true;
                        } else {
                            sendConnectMsgSuceess = true;
                            dataEnableMsgSuccess = true;
                        }
                    } catch (Exception e) {
                        logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Socket connection error", e);
                        socketClient?.Close();
                        socketClient = null;
                        connectSuccess = false;
                    }
                } else {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Ping failed");
                }
                bool isConnected = pingSuccess && connectSuccess && sendConnectMsgSuceess && dataEnableMsgSuccess;

                if (isConnected) {
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connection successful");
                } else {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Connection failed");
                    socketClient?.Close();
                    socketClient = null;
                }
                return isConnected;
            } catch (Exception e) {
                logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Connection error", e);
            }

            return false;
        }
        protected virtual bool SendCommand(string command) {
            if (!Connected) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Command not sent - not connected");
                return false;
            }

            try {
                byte[] data;
                if (_toolType is ToolPFSeries) {
                    data = Encoding.ASCII.GetBytes(command);
                } else if (_toolType is ToolSudongX7 || _toolType is ToolFITFTC6) {
                    data = MainUtils.ToBytes(command);
                } else {
                    data = new byte[0];
                }

                logger.Debug($"{Tag()} TX {command} ({data.Length}B)");
                int? num;
                lock (_sendLock) {
                    num = socketClient?.Send(data);
                }
                if (num.HasValue && num.Value > 0) {
                    if (num.Value < data.Length) {
                        logger.Warn($"{Tag()} Partial send {num.Value}/{data.Length}B");
                    }
                    NoteDeviceCommandSent();
                    HeartBeatCounter = 0;
                    return true;
                }

                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Command sending failed");
            } catch (Exception ex) {
                logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Command sending error", ex);
            }

            return false;
        }
        private async Task<string?> SendAndReceiveOnlyForPreparingAsync(string command, Func<string, bool>? responsePredicate = null) {
            SendMessageRecevingCount++;

            if (Connected && SendMessageRecevingCount < SendMessageRecevingTimes) {
                try {
                    // Reset heart beat counter to prevent multiple response
                    HeartBeatCounter = 0;

                    byte[] data;
                    if (_toolType is ToolPFSeries) {
                        data = Encoding.ASCII.GetBytes(command);
                    } else if (_toolType is ToolSudongX7 || _toolType is ToolFITFTC6) {
                        data = MainUtils.ToBytes(command);
                    } else {
                        data = new byte[0];
                    }

                    // Send under lock for socket safety, ReceiveAsync outside lock (no timeout)
                    byte[] msgBytes = new byte[1024 * 1024];
                    lock (_sendLock) {
                        socketClient.Send(data);
                    }

                    // 带总超时的接收；响应不匹配预期 MID 时丢弃并继续等待。
                    // 注意：取消挂起的 ReceiveAsync 后该 socket 不可复用，
                    // 因此取消/超时一律返回 null，由 ConnectToServer 失败清理关闭 socket 并重建。
                    using var cts = new CancellationTokenSource(HandshakeTimeoutMs);
                    while (true) {
                        int msgLen;
                        try {
                            msgLen = await socketClient.ReceiveAsync(msgBytes.AsMemory(), SocketFlags.None, cts.Token);
                        } catch (OperationCanceledException) {
                            logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Handshake receive timeout after {HandshakeTimeoutMs}ms");
                            return null;
                        }
                        if (msgLen <= 0) {
                            logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Handshake receive aborted - connection closed by remote");
                            return null;
                        }

                        // 保留原实现的解码分支（FIT 用 GBK）
                        string result;
                        if (_toolType is ToolFITFTC6) {
                            result = Encoding.GetEncoding("GBK").GetString(msgBytes, 0, msgLen);
                        } else {
                            result = Encoding.ASCII.GetString(msgBytes, 0, msgLen);
                        }
                        if (responsePredicate == null || responsePredicate(result)) {
                            logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] Handshake response received, len={msgLen}");
                            return result;
                        }
                        logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Handshake received unexpected response, discarding and waiting (len={msgLen})");
                    }
                } catch (Exception e) {
                    logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] Handshake send/receive error", e);
                    return null;
                }
            } else {
                if (!Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] SendAndReceive aborted - not connected");
                } else {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] SendAndReceive aborted - max retries reached");
                }
            }
            return null;
        }
        /// <summary>X7 专属：两个静默条件是否同时满足。</summary>
        private bool IsQuietWindowSatisfied() {
            if (!UsesCommandPacing) {
                return true;
            }
            long now = NowMs;
            long lastRundown = ReadLastRundown();
            long lastCommand = ReadLastCommand();
            // 「从未发生」视为已静默无限久（注意不能用 SinceMs 的 -1 语义）
            long sinceRundown = lastRundown == NeverMs ? long.MaxValue : now - lastRundown;
            long sinceCommand = lastCommand == NeverMs ? long.MaxValue : now - lastCommand;
            return Math.Min(sinceRundown, sinceCommand) >= PSetQuietWindowMs;
        }

        /// <summary>X7 专属：等待设备进入可接收指令的静默窗口（不持有命令闸门）。返回 false = 超时，调用方按失败处理。</summary>
        private async Task<bool> WaitForQuietWindowAsync() {
            long start = NowMs;
            long deadline = start + Math.Max(PSetQuietWindowMs * 3, 3000);
            while (!IsQuietWindowSatisfied()) {
                if (!Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet aborted - disconnected while waiting for quiet window");
                    return false;
                }
                if (NowMs > deadline) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet quiet window exceeded {deadline - start}ms, giving up");
                    return false;
                }
                // 50ms 轮询：等待期间若有新指令发出，_lastDeviceCommandAtMs 会被刷新
                await Task.Delay(50);
            }
            return true;
        }

        /// <summary>X7 专属：期望锁状态是否需要周期补发（无锁反馈，单次发送不可信）。</summary>
        private bool ShouldReassertLockState(ref long lastAssertAtMs) {
            if (!UsesCommandPacing || _sendingPSet != -1) {
                return false;
            }
            long last = Interlocked.Read(ref lastAssertAtMs);
            if (last != NeverMs && SinceMs(last) < LockStateReassertIntervalMs) {
                return false;
            }
            return IsQuietWindowSatisfied();
        }

        /// <summary>静默窗口未满足时延迟本次锁/解锁发送并回滚 pending；返回 true 表示调用方应直接返回。</summary>
        private bool TryDeferWhileBusy(string command, PendingLockCommand expected) {
            if (IsQuietWindowSatisfied()) {
                return false;
            }
            LogLockCommandDeferred(command);
            ClearPending(expected);
            return true;
        }

        private void LogLockCommandDeferred(string command) {
            long last = Interlocked.Read(ref _lastLockDeferLogAtMs);
            if (last != NeverMs && SinceMs(last) < 1000) {
                return;
            }
            Interlocked.Exchange(ref _lastLockDeferLogAtMs, NowMs);
            logger.Debug($"{Tag()} {command} deferred — controller busy window (sinceRundownMs={SinceMs(ReadLastRundown())}, sinceCmdMs={SinceMs(ReadLastCommand())})");
        }

        public async Task<bool> SendPSetAsync(int pSetNumber) {
            if (pSetNumber == -1) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet failed - pset can not set to -1");
                return false;
            }
            if (Status != ATaskBase.CONNECTED || !Connected) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet failed - session not ready (Status={Status}, Connected={Connected})");
                return false;
            }
            if (_sendingPSet != -1) {
                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] PSet skipped - busy (sending={_sendingPSet})");
                return false;
            }
            if (_currentPSet == pSetNumber) {
                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] PSet skipped - already set to {pSetNumber}");
                return true;
            }

            try {
                _sendingPSet = pSetNumber;
                _psetSentOk = false;

                if (Connected) {
                    logger.Info($"{Tag()} PSet attempt pset={pSetNumber}, status={Status}, connected={Connected}, "
                        + $"sinceRundownMs={SinceMs(ReadLastRundown())}, sinceCmdMs={SinceMs(ReadLastCommand())}, "
                        + $"cachedPSet={_currentPSet}, quietMs={PSetQuietWindowMs}");
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Sending PSet {pSetNumber}");

                    string command = "";
                    if (_toolType is ToolPFSeries toolPF) {
                        command = toolPF.GetPSetCommand(pSetNumber);
                    } else if (_toolType is ToolSudongX7 toolX7) {
                        command = toolX7.GetPSetCommand(pSetNumber);
                    } else if (_toolType is ToolFITFTC6 toolFitFTC6) {
                        command = toolFitFTC6.GetPSetCommand(pSetNumber);
                    } else {
                        logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Unknown tool type");
                    }

                    if (string.IsNullOrEmpty(command)) {
                        logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] PSet failed - no command generated");
                        return false;
                    }

                    bool sendResult = false;
                    try {
                        // 0 = 回退到改动前的行为：静默窗口与命令闸门同时关闭（帧解析修复保留）
                        if (UsesCommandPacing) {
                            long startMs = NowMs;
                            int epochAtWaitStart = _connectionEpoch;
                            bool sent = false;
                            while (!sent) {
                                if (!await WaitForQuietWindowAsync()) {   // 闸门外等待，超时 fail-open
                                    return false;
                                }
                                if (!await _commandGate.WaitAsync(2000)) {
                                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet aborted — command gate timeout");
                                    return false;
                                }
                                try {
                                    // 拿到闸门后复核：等待期间可能有 ForceSendLock/ForceSendUnlock 或重连
                                    if (!IsQuietWindowSatisfied()) {
                                        continue;
                                    }
                                    if (!Connected || Status != ATaskBase.CONNECTED || _connectionEpoch != epochAtWaitStart) {
                                        logger.Warn($"{Tag()} PSet aborted - connection changed during quiet wait");
                                        return false;
                                    }
                                    _psetAckArmed = true;
                                    logger.Info($"{Tag()} PSet go pset={pSetNumber}, sinceRundownMs={SinceMs(ReadLastRundown())}, "
                                        + $"sinceCmdMs={SinceMs(ReadLastCommand())}, waitedMs={NowMs - startMs}");
                                    sendResult = SendCommand(command);
                                    sent = true;
                                } finally {
                                    _commandGate.Release();
                                }
                            }
                        } else {
                            if (_toolType is ToolSudongX7) {
                                _psetAckArmed = true;
                            }
                            sendResult = SendCommand(command);
                        }
                    } catch (Exception e) {
                        logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] PSet send error", e);
                    }

                    bool isSuccess;
                    if (sendResult) {
                        int waitTimes = 0;
                        while (!_psetSentOk && waitTimes < PSetWaitTimesMax) {
                            waitTimes++;
                            await Task.Delay(PSetWaitTime);
                        }

                        if (!_psetSentOk) {
                            isSuccess = false;
                            logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet sending timeout after {waitTimes * PSetWaitTime}ms (waited={waitTimes}, psetSentOk=false → tool rejected or no response within window)");
                        } else {
                            isSuccess = true;
                            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] PSet success: {_currentPSet} -> {pSetNumber}");

                            _currentPSet = _sendingPSet;
                        }
                    } else {
                        isSuccess = false;
                        logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet send failed");
                    }

                    return isSuccess;
                } else {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] PSet aborted - disconnected");
                }
            } catch (Exception e) {
                logger.Error($"[TOOL:{_device_name}-{_ip}:{_port}] PSet error", e);
            } finally {
                _psetAckArmed = false;
                _sendingPSet = -1;
                logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] SendPSetAsync finally, _sendingPSet reset to -1");
            }

            return false;
        }

        /// <summary>
        /// 断开当前连接 → 重连 → 单次发送 PSet，作为一次原子重试
        /// </summary>
        public async Task<bool> ReconnectAndResendPset(int pSetNumber, CancellationToken token) {
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] ReconnectAndResendPset pSetNumber={pSetNumber} start");

            // 1. 阻止 TaskCheckingLoop 并发重连
            Status = CONNECTING;

            // 2. 关闭旧连接并等待 RunTask 彻底退出（保证 finally 已执行）
            try {
                await CloseToTriggerReconnectionAsync(token);
            } catch (OperationCanceledException) {
                Status = DISCONNECTED;
                return false;
            }

            // 3. 启动重连
            Connect();
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Connect() returned, polling for connection...");

            // 5. 轮询等待重连完成（200ms × 50 = 10s）
            int pollCount = 0;
            int pollMax = 50;
            while (Status != ATaskBase.CONNECTED && pollCount < pollMax && !token.IsCancellationRequested) {
                pollCount++;
                try {
                    await Task.Delay(200, token);
                } catch (OperationCanceledException) {
                    Status = DISCONNECTED;
                    return false;
                }
            }

            // 轮询通过后仍补查 Connected：专防"Status 刚置 CONNECTED、socket 即被并发关闭"的窄窗口
            if (!Connected) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] ReconnectAndResendPset reconnect timeout after {pollMax * 200}ms");
                Status = DISCONNECTED;  // 恢复状态，让 TaskCheckingLoop 接管
                return false;
            }

            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] ReconnectAndResendPset reconnected after {pollCount * 200}ms");

            // 6. 在新连接上单次发送 PSet（_currentPSet 已在 Connect 中重置）
            bool psetResult = await SendPSetAsync(pSetNumber);
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] ReconnectAndResendPset SendPSetAsync result={psetResult}, pSetNumber={pSetNumber}");
            if (!psetResult) {
                Status = DISCONNECTED;  // PSet 失败视为本次重试整体失败，恢复状态让 TaskCheckingLoop 接管
            }
            return psetResult;
        }

        public void SendLock() {
            lock (LockSyncObject) {
                if (!Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Lock failed - not connected");
                    return;
                }
                if (_pendingLockCommand == PendingLockCommand.Lock) {
                    logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] SendLock skipped — pending Lock already in flight");
                    return;
                }
                if (_locked && _pendingLockCommand != PendingLockCommand.Unlock) {
                    if (!ShouldReassertLockState(ref _lastLockAssertAtMs)) {
                        logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] SendLock skipped — already locked (locked={_locked}, pending={_pendingLockCommand})");
                        return;
                    }
                    logger.Info($"{Tag()} X7 lock re-assert — no lock feedback, previous LOCK may have been dropped");
                } else {
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Locking");
                }
                _pendingLockCommand = PendingLockCommand.Lock;
            }
            PerformLock();
        }

        public void ForceSendLock() {
            lock (LockSyncObject) {
                if (!Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Force lock failed - not connected");
                    return;
                }

                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Force locking");
                _pendingLockCommand = PendingLockCommand.None;
                // X7 开启静默窗口时不在发送前乐观置位：发送可能被静默窗口延迟，状态由 PerformLock 在真正发出后设置
                if (!UsesCommandPacing) {
                    UpdateInternalLockState(true);
                }
            }
            PerformLock();
        }

        private void PerformLock() {
            // 命令闸门只对 X7 且静默窗口 > 0 时启用；PF/FIT 与 0（A/B 基线）都不受影响
            bool gated = UsesCommandPacing;
            if (gated && !_commandGate.Wait(2000)) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Lock skipped — command gate timeout");
                // 回滚 pending，否则后续 SendLock 会被「pending Lock already in flight」永久拦截
                ClearPendingOnSendFailure(false, PendingLockCommand.Lock);
                return;
            }
            try {
                if (TryDeferWhileBusy("Lock", PendingLockCommand.Lock)) {
                    return;
                }

                bool sent = false;
                if (_toolType is ToolPFSeries toolPF) {
                    sent = SendCommand(toolPF.COMMAND_LOCK_ASCII.GetMessage());
                } else if (_toolType is ToolSudongX7 toolX7) {
                    string cmd = toolX7.GetLockCommand();
                    SendCommand(cmd);
                    Thread.Sleep(200);
                    sent = SendCommand(cmd);

                    if (sent) {
                        // 速动没有 解/锁枪 反馈，因此发完就自己设置
                        UpdateInternalLockState(true);
                        Interlocked.Exchange(ref _lastLockAssertAtMs, NowMs);
                    }
                } else if (_toolType is ToolFITFTC6 toolFitFTC6) {
                    _lockStatusSending = true;
                    sent = SendCommand(toolFitFTC6.COMMAND_LOCK_ASCII.GetMessage());
                } else {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Unknown tool type");
                }

                ClearPendingOnSendFailure(sent, PendingLockCommand.Lock);
            } finally {
                if (gated) {
                    _commandGate.Release();
                }
            }
        }

        public void SendUnlock() {
            lock (LockSyncObject) {
                if (!Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Unlock failed - not connected");
                    return;
                }
                if (_pendingLockCommand == PendingLockCommand.Unlock) {
                    logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] SendUnlock skipped — pending Unlock already in flight");
                    return;
                }
                if (!_locked && _pendingLockCommand != PendingLockCommand.Lock) {
                    if (!ShouldReassertLockState(ref _lastUnlockAssertAtMs)) {
                        logger.Debug($"[TOOL:{_device_name}-{_ip}:{_port}] SendUnlock skipped — already unlocked (locked={_locked}, pending={_pendingLockCommand})");
                        return;
                    }
                    logger.Info($"{Tag()} X7 unlock re-assert — no lock feedback, previous UNLOCK may have been dropped");
                } else {
                    logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Unlocking");
                }
                _pendingLockCommand = PendingLockCommand.Unlock;
            }
            PerformUnlock();
        }

        public void ForceSendUnlock() {
            lock (LockSyncObject) {
                if (!Connected) {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Force unlock failed - not connected");
                    return;
                }

                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Force unlocking");
                _pendingLockCommand = PendingLockCommand.None;
                // X7 开启静默窗口时不在发送前乐观置位：发送可能被静默窗口延迟，状态由 PerformUnlock 在真正发出后设置
                if (!UsesCommandPacing) {
                    UpdateInternalLockState(false);
                }
            }
            PerformUnlock();
        }

        private void PerformUnlock() {
            // 命令闸门只对 X7 且静默窗口 > 0 时启用；PF/FIT 与 0（A/B 基线）都不受影响
            bool gated = UsesCommandPacing;
            if (gated && !_commandGate.Wait(2000)) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Unlock skipped — command gate timeout");
                // 回滚 pending，否则后续 SendUnlock 会被「pending Unlock already in flight」永久拦截
                ClearPendingOnSendFailure(false, PendingLockCommand.Unlock);
                return;
            }
            try {
                if (TryDeferWhileBusy("Unlock", PendingLockCommand.Unlock)) {
                    return;
                }

                bool sent = false;
                if (_toolType is ToolPFSeries toolPF) {
                    sent = SendCommand(toolPF.COMMAND_UNLOCK_ASCII.GetMessage());
                } else if (_toolType is ToolSudongX7 toolX7) {
                    string cmd = toolX7.GetUnlockCommand();
                    SendCommand(cmd);
                    Thread.Sleep(200);
                    sent = SendCommand(cmd);

                    if (sent) {
                        // 速动没有 解/锁枪 反馈，因此发完就自己设置
                        UpdateInternalLockState(false);
                        Interlocked.Exchange(ref _lastUnlockAssertAtMs, NowMs);
                    }
                } else if (_toolType is ToolFITFTC6 toolFitFTC6) {
                    _lockStatusSending = false;
                    sent = SendCommand(toolFitFTC6.COMMAND_UNLOCK_ASCII.GetMessage());
                } else {
                    logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Unknown tool type");
                }

                ClearPendingOnSendFailure(sent, PendingLockCommand.Unlock);
            } finally {
                if (gated) {
                    _commandGate.Release();
                }
            }
        }

        /// <summary>静默窗口延迟时回滚 pending：不是发送失败，不记 WARN。</summary>
        private void ClearPending(PendingLockCommand expected) {
            lock (LockSyncObject) {
                if (_pendingLockCommand == expected) {
                    _pendingLockCommand = PendingLockCommand.None;
                }
            }
        }

        /// <summary>Rollback _pendingLockCommand on send failure, only if it still matches expected (guards against race with concurrent lock/unlock).</summary>
        private void ClearPendingOnSendFailure(bool sent, PendingLockCommand expected) {
            if (!sent) {
                lock (LockSyncObject) {
                    if (_pendingLockCommand == expected) {
                        _pendingLockCommand = PendingLockCommand.None;
                        logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] {expected} command send failed, pending cleared");
                    }
                }
            }
        }

        public void SendBarcode(string barcode) {
            if (!Connected) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Barcode not sent - not connected");
                return;
            }
            if (_toolType is not ToolPFSeries toolPF) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Barcode not sent - tool type {_toolType?.Name} does not support barcode");
                return;
            }
            if (string.IsNullOrEmpty(barcode)) {
                logger.Warn($"[TOOL:{_device_name}-{_ip}:{_port}] Barcode not sent - barcode is empty");
                return;
            }
            logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Sending barcode [{barcode}]");
            string command = toolPF.GetBarcodeCommand(barcode);
            SendCommand(command);
        }

        private void UpdateInternalLockState(bool newLockedState) {
            bool oldLocked = _locked;
            _locked = newLockedState;
            _pendingLockCommand = PendingLockCommand.None;

            if (oldLocked != _locked) {
                logger.Info($"[TOOL:{_device_name}-{_ip}:{_port}] Lock state: {oldLocked} -> {_locked}");
            }
        }
        #endregion
    }
}
