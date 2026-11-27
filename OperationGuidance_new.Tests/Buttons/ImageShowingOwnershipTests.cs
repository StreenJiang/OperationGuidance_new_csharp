using CustomLibrary.Buttons.AbstractClasses;
using OperationGuidance_new.Tests.Support;
using Xunit;

namespace OperationGuidance_new.Tests.Buttons {
    public class ImageShowingOwnershipTests {
        private sealed class TestButton : AbstractCustomImageTextButton {
            public Image? Showing {
                get => ImageShowing;
                set => ImageShowing = value;
            }
            protected override void ResizeIconImage() { }
            protected override void ResizeTextLabel() { }
        }

        [Fact]
        public void ReplacingShowing_DisposesOldImage() {
            StaTestRunner.Run(() => {
                using TestButton button = new();
                Bitmap first = new(2, 2);
                button.Showing = first;

                Bitmap second = new(3, 3);
                button.Showing = second;

                Assert.Throws<ArgumentException>(() => _ = first.Width);
                Assert.Same(second, button.Showing);
            });
        }

        [Fact]
        public void SameShowingReference_IsNotDisposed() {
            StaTestRunner.Run(() => {
                using TestButton button = new();
                Bitmap image = new(2, 2);
                button.Showing = image;
                button.Showing = image;
                Assert.Equal(2, image.Width);
            });
        }

        [Fact]
        public void Dispose_DisposesShowing() {
            StaTestRunner.Run(() => {
                TestButton button = new();
                Bitmap image = new(2, 2);
                button.Showing = image;

                button.Dispose();

                Assert.Throws<ArgumentException>(() => _ = image.Width);
            });
        }
    }
}
