using OperationGuidance_new.Constants;
using OperationGuidance_new.Tasks;
using OperationGuidance_new.Tasks.AbstractClasses;
using Xunit;

namespace OperationGuidance_new.Tests.Tasks {
    public class CommunicationTaskConnectStatusTests {
        [Fact]
        public void Connect_WhenPingHostThrows_ResetsStatusToDisconnected() {
            // 非法 IP 会让 MainUtils.PingHost 里的 IPAddress.Parse 抛 FormatException，
            // 该异常会逃出 ConnectToServer()。Connect() 必须把 Status 复位，
            // 否则 TaskCheckingLoop 会因 Status == CONNECTING 而永远不再触发重连。
            CommunicationTask task = new(1, "test-device", "not-an-ip", 1234,
                DeviceType_Communication.SiemensPlc);

            task.Connect();

            Assert.Equal(ATaskBase.DISCONNECTED, task.Status);
        }
    }
}
