using CustomLibrary.Buttons.BaseClasses;
using CustomLibrary.Forms;
using CustomLibrary.Utils;
using OperationGuidance_new.Constants;
using OperationGuidance_service.Utils;

namespace OperationGuidance_new.Views.SubViews {
    public class DeviceBlock: CustomImageTextButtonBase {
        private DeviceCategory _category;

        private readonly float _imageRatio = 0.75F;
        private Rectangle _borderRect;
        private Color? _borderColor;
        private string _categoryName;
        private CustomFloatingForm? _floatingForm;
        private CustomPopUpForm? _popUpForm;

        // 三张状态图标只解码一次；本控件独占，Dispose 时释放
        private Image? _iconNormal;
        private Image? _iconError;
        private Image? _iconEmpty;
        private DeviceStatus? _currentStatus;

        public DeviceCategory Category { get => _category; set => _category = value; }
        public Color? BorderColor { get => _borderColor; set => _borderColor = value; }
        public string CategoryName { get => _categoryName; set => _categoryName = value; }
        public CustomFloatingForm? FloatingForm { get => _floatingForm; set => _floatingForm = value; }
        public CustomPopUpForm? PopUpForm { get => _popUpForm; set => _popUpForm = value; }

        public DeviceBlock(DeviceCategory category) : base() {
            _category = category;
            _categoryName = category.Name;
            _iconNormal = CommonUtils.ImageBase64ToImage(category.IconStr);
            _iconError = CommonUtils.ImageBase64ToImage(category.IconErrorStr);
            _iconEmpty = CommonUtils.ImageBase64ToImage(category.IconEmptyStr);
            SetIcon(DeviceStatus.EMPTY);
        }

        protected override void OnSizeChanged(EventArgs e) {
            base.OnSizeChanged(e);
            _borderRect = new(0, 0, Width, Height);
        }

        public void ResetIconByStatus(DeviceStatus status) {
            // 状态未变化时不再重建图像：避免每 2 秒产生新的 GDI+ 对象
            if (_currentStatus == status) return;
            SetIcon(status);
        }

        private void SetIcon(DeviceStatus status) {
            _currentStatus = status;
            Icon = status switch {
                DeviceStatus.NORMAL => _iconNormal,
                DeviceStatus.ERROR => _iconError,
                _ => _iconEmpty,
            };
            ResizeIconImage();
            Invalidate();
        }

        protected override void PaintAfter(PaintEventArgs e) {
            base.PaintAfter(e);
            if (_borderColor != null) {
                e.Graphics.DrawRectangle(new Pen(_borderColor.Value, 1), _borderRect);
            }
        }

        protected override void ResizeIconImage() {
            if (Icon != null) {
                Size newSize = (Size * _imageRatio).ToSize();
                ImageShowing = WidgetUtils.ResizeImage(Icon, newSize);
                // Recalculate image position
                ImageX = (Width - newSize.Width) / 2;
                ImageY = (Height - newSize.Height) / 2;
            }
        }

        protected override void ResizeTextLabel() {
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                _iconNormal?.Dispose();
                _iconError?.Dispose();
                _iconEmpty?.Dispose();
                _iconNormal = null;
                _iconError = null;
                _iconEmpty = null;
            }
            base.Dispose(disposing);
        }
    }
}

