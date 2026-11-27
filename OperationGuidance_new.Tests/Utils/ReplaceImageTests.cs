using CustomLibrary.Utils;
using Xunit;

namespace OperationGuidance_new.Tests.Utils {
    public class ReplaceImageTests {
        [Fact]
        public void DisposesOldAndReturnsNew() {
            using Bitmap oldImage = new(2, 2);
            using Bitmap newImage = new(3, 3);

            Image? result = WidgetUtils.ReplaceImage(oldImage, newImage);

            Assert.Same(newImage, result);
            Assert.Throws<ArgumentException>(() => _ = oldImage.Width);
        }

        [Fact]
        public void SameReference_DoesNotDispose() {
            using Bitmap image = new(2, 2);

            Image? result = WidgetUtils.ReplaceImage(image, image);

            Assert.Same(image, result);
            Assert.Equal(2, image.Width);
        }

        [Fact]
        public void WithNull_DisposesOld() {
            Bitmap oldImage = new(2, 2);

            Image? result = WidgetUtils.ReplaceImage(oldImage, null);

            Assert.Null(result);
            Assert.Throws<ArgumentException>(() => _ = oldImage.Width);
        }

        [Fact]
        public void BothNull_IsNoOp() {
            Assert.Null(WidgetUtils.ReplaceImage(null, null));
        }
    }
}
