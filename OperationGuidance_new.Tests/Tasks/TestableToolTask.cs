using System.Reflection;
using OperationGuidance_new.Constants;
using OperationGuidance_new.Tasks;
using OperationGuidance_new.Tasks.AbstractClasses;
using Xunit;

namespace OperationGuidance_new.Tests.Tasks;

/// <summary>
/// Testable ToolTask that overrides SendCommand and Connected for controlled test scenarios.
/// Uses ToolPF6000OP since that's the primary customer-facing tool type.
/// </summary>
public class TestableToolTask : ToolTask
{
    private bool _connected = true;
    private Func<string, bool>? _sendHandler;

    public TestableToolTask(int deviceId = 1, string? name = "TEST", string ip = "127.0.0.1", int port = 4545)
        : this(DeviceType_Tool.PF6000_OP, deviceId, name, ip, port) { }

    public TestableToolTask(DeviceTypeTool tool, int deviceId = 1, string? name = "TEST",
        string ip = "127.0.0.1", int port = 4545)
        : base(deviceId, name, ip, port, tool, workstationId: 1)
    {
        // Align with the default Connected=true role: a connected tool with a ready session
        Status = ATaskBase.CONNECTED;
    }

    /// <summary>Control the Connected state from tests.</summary>
    public void SetConnected(bool connected) => _connected = connected;
    public override bool Connected => _connected;

    /// <summary>Set a custom handler for SendCommand. Return null to use default (true).</summary>
    public void SetSendHandler(Func<string, bool>? handler) => _sendHandler = handler;

    /// <summary>Number of SendCommand invocations (test-only; independent of the handler result).</summary>
    public int SentCount { get; private set; }

    /// <summary>Simulate SendCommand returns: a list of bool results consumed in order.</summary>
    public void SetSendResults(params bool[] results)
    {
        var queue = new Queue<bool>(results);
        _sendHandler = _ => queue.Count > 0 ? queue.Dequeue() : true;
    }

    protected override bool SendCommand(string command)
    {
        SentCount++;
        bool ok = _sendHandler?.Invoke(command) ?? true;
        if (ok) NoteDeviceCommandSent();
        return ok;
    }

    public long NowForTest => NowMs;
    public void SetLastRundownForTest(long ms) => SetField("_lastRundownAtMs", ms);
    public void SetSendingPSetForTest(int value) => SetField("_sendingPSet", value);

    // --- Reflection-based state accessors for assertions ---

    private T GetField<T>(string name) => (T)typeof(ToolTask)
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!
        .GetValue(this)!;

    private void SetField(string name, object value) => typeof(ToolTask)
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!
        .SetValue(this, value);

    public bool LockedField => GetField<bool>("_locked");
    public int PendingLockCommandInt
    {
        get
        {
            var f = typeof(ToolTask).GetField("_pendingLockCommand", BindingFlags.NonPublic | BindingFlags.Instance);
            return (int)f!.GetValue(this)!;
        }
    }
    public int SendingPSet => GetField<int>("_sendingPSet");
    public int CurrentPSet => GetField<int>("_currentPSet");
    public bool PSetSentOk => GetField<bool>("_psetSentOk");

    /// <summary>Simulate the tool responding with lock state (as AnalyzeData callback would).</summary>
    public void SimulateLockResponse(bool locked)
    {
        // Call UpdateInternalLockState via reflection
        var method = typeof(ToolTask).GetMethod("UpdateInternalLockState",
            BindingFlags.NonPublic | BindingFlags.Instance);
        method!.Invoke(this, new object[] { locked });
    }

    /// <summary>Simulate PSet response from tool (psetSentOk = true).</summary>
    public void SimulatePSetResponse(bool ok)
    {
        SetField("_psetSentOk", ok);
    }

    /// <summary>Get the pending lock command enum name for readable assertions.</summary>
    public string PendingLockCommandName => PendingLockCommandInt switch
    {
        0 => "None",
        1 => "Lock",
        2 => "Unlock",
        _ => $"Unknown({PendingLockCommandInt})"
    };
}
