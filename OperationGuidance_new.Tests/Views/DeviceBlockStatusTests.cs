using OperationGuidance_new.Constants;
using OperationGuidance_new.Tests.Support;
using OperationGuidance_new.Views.SubViews;
using Xunit;

namespace OperationGuidance_new.Tests.Views {
    public class DeviceBlockStatusTests {
        [Fact]
        public void SameStatus_ReusesIconReference() {
            StaTestRunner.Run(() => {
                using DeviceBlock block = new(DeviceCategories.TOOL);

                block.ResetIconByStatus(DeviceStatus.NORMAL);
                Image? first = block.Icon;

                block.ResetIconByStatus(DeviceStatus.NORMAL);

                Assert.Same(first, block.Icon);
            });
        }

        [Fact]
        public void StatusChange_SwitchesIconReference() {
            StaTestRunner.Run(() => {
                using DeviceBlock block = new(DeviceCategories.TOOL);

                block.ResetIconByStatus(DeviceStatus.NORMAL);
                Image? normal = block.Icon;

                block.ResetIconByStatus(DeviceStatus.ERROR);

                Assert.NotSame(normal, block.Icon);
                Assert.NotNull(block.Icon);
            });
        }
    }
}
