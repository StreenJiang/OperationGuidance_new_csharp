using OperationGuidance_new.Tasks;
using OperationGuidance_new.Tasks.AbstractClasses;
using Xunit;

namespace OperationGuidance_new.Tests.Tasks {
    public class IoBoxTaskConnectStatusTests {
        [Fact]
        public void Connect_WhenPingHostThrows_ResetsStatusToDisconnected() {
            // 与 CommunicationTask / SerialPortTask 相同：非法 IP 让 PingHost 抛异常，
            // Connect() 必须复位 Status，否则 TaskCheckingLoop 永远不会再触发重连。
            IoBoxTask task = new("not-an-ip", 1234);

            task.Connect();

            Assert.Equal(ATaskBase.DISCONNECTED, task.Status);
        }
    }
}
