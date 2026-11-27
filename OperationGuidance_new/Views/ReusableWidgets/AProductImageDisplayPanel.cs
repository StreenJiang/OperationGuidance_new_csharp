// using CustomLibrary.Constants;

using CustomLibrary.Utils;
using OperationGuidance_service.Models.DTOs;

namespace OperationGuidance_new.Views.ReusableWidgets {
    public abstract class AProductImageDisplayPanel: Panel {
        private ProductSideDTO? _originalSideDTO;
        private ProductSideDTO? _newSideDTO;

        private Image _productDefaultImage;
        private Image? _productDefaultImageShowing;
        private Image? _productImage;
        private Point? _imageLocation;
        // private List<Rectangle> _differentRects;
        private Size _maxRectSize;
        private int _maxRectWidth;
        private int _maxRectHeight;
        private Point _maxRectLocation;
        private Rectangle _maxRect;

        protected Image ProductDefaultImage { get => _productDefaultImage; set => _productDefaultImage = value; }
        protected Image? ProductDefaultImageShowing {
            get => _productDefaultImageShowing;
            set => _productDefaultImageShowing = WidgetUtils.ReplaceImage(_productDefaultImageShowing, value);
        }
        public Image? ProductImage { get => _productImage; set => _productImage = value; }
        public Point? ImageLocation { get => _imageLocation; set => _imageLocation = value; }
        // protected List<Rectangle> DifferentRects { get => _differentRects; set => _differentRects = value; }
        public Size MaxRectSize { get => _maxRectSize; protected set => _maxRectSize = value; }
        public int MaxRectWidth { get => _maxRectWidth; protected set => _maxRectWidth = value; }
        public int MaxRectHeight { get => _maxRectHeight; protected set => _maxRectHeight = value; }
        public Point MaxRectLocation { get => _maxRectLocation; protected set => _maxRectLocation = value; }
        public Rectangle MaxRect { get => _maxRect; protected set => _maxRect = value; }

        public AProductImageDisplayPanel() {
            // _differentRects = new();
            // for (int i = 0; i < WidthHeightRatio.Count; i++) {
            //     _differentRects.Add(new());
            // }
            _maxRect = new();
        }

        /// <summary>
        /// 按边长复用默认图展示对象，避免每次 Paint 都创建新的 GDI+ 对象。
        /// </summary>
        protected Image GetDefaultImageShowing(int side) {
            side = Math.Max(1, side);
            if (_productDefaultImageShowing == null
                    || _productDefaultImageShowing.Width != side
                    || _productDefaultImageShowing.Height != side) {
                ProductDefaultImageShowing = WidgetUtils.ResizeImage(ProductDefaultImage, side, side);
            }
            return _productDefaultImageShowing!;
        }

        public void SetImage(Image? productImage, Point? imageLocation) {
            _productImage?.Dispose();
            _productImage = productImage;
            _imageLocation = imageLocation;
            Invalidate();
        }

        public bool CanTriggerClick() {
            return _productImage == null || _imageLocation == null;
        }

        protected override void OnSizeChanged(EventArgs e) {
            base.OnSizeChanged(e);
            InvokeResizing();
        }

        protected abstract void InvokeResizing();

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            InvokePaint(e.Graphics);
        }

        protected abstract void InvokePaint(Graphics g);
    }
}
