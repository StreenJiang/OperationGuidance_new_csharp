using OperationGuidance_new.Utils;
using Xunit;

namespace OperationGuidance_new.Tests.Utils {
    public class CrashReporterTests {
        [Fact]
        public void LogException_WritesStackTraceToCrashLog() {
            string marker = "crash-test-" + Guid.NewGuid().ToString("N");
            CrashReporter.LogException(new InvalidOperationException(marker), "unit-test");

            string path = Path.Combine(MainUtils.GetLogsDirectory(), "crash.log");
            Assert.True(File.Exists(path));
            string text = File.ReadAllText(path);
            Assert.Contains(marker, text);
            Assert.Contains("unit-test", text);
            Assert.Contains("InvalidOperationException", text);
        }
    }
}
