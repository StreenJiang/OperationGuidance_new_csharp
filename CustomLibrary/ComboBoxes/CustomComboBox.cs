using System.ComponentModel;
using System.Drawing.Drawing2D;
using CustomLibrary.Buttons;
using CustomLibrary.Configs;
using CustomLibrary.Events;
using CustomLibrary.Panels;
using CustomLibrary.Panels.BaseClasses;
using CustomLibrary.Utils;
using Timer = System.Windows.Forms.Timer;

namespace CustomLibrary.ComboBoxes {
    [DesignerCategory("Code")] // This makes it directly open the code window except design mode window
    public class CustomComboBox<T>: UserControl {
        #region Fields
        private readonly int _timerInterval = 10; // How many milliseconds will the collapse cost
        private readonly int _collapseSpend = 50; // How many milliseconds will the collapse cost
        private int _maxItemsShown = 8; // Maximum of shown items, will has scroll bar if greater than this number
        private int _collapseStep; // How many pixels increase/decrease each interval
        private readonly int _borderThickness = 1;
        private ComboBoxSelectButton<T> _selectButton;
        private OuterForm? _itemsOuterForm;
        private ItemsScrollPanel? _itemsScrollPanel;
        private ItemsInnerPanel? _itemsInnerPanel;
        private int _itemsPanelHeight;
        private int _itemsScrollPanelHeight;
        private List<ComboBoxItem<T>> _itemButtons;
        private int _itemHeight;
        private Timer _collapseTimer;
        private int _conerRadius;
        private Rectangle _borderRect;
        private Color _backColorSaved;
        private Color _independentBackColor;
        private Color? _disabledBackColor;
        private Color? _borderColor;
        private Color? _borderColorError;
        private bool _isError;
        private Timer _errorBorderTimer;
        private int _errorBorderTimerInterval = 100;
        private int _timerCount;
        private FontStyle? _boxFontStyle;
        private readonly string _defaultLabel = "-请选择-";
        private bool _needDefaultLabel;
        private bool _noItem;
        private Action _itemSelected;
        private bool _selectedTop = true;
        #endregion

        #region Properties
        public int MaxItemsShown { get => _maxItemsShown; set => _maxItemsShown = value; }
        public new bool Enabled {
            get => base.Enabled;
            set {
                base.Enabled = value;
                _selectButton.Enabled = value;
            }
        }
        public bool NeedDefaultLabel {
            get => _needDefaultLabel;
            set {
                _needDefaultLabel = value;
                if (value) {
                    AddDefault();
                } else {
                    RemoveDefault();
                }
            }
        }
        public new Color BackColor {
            get => _independentBackColor;
            set {
                _independentBackColor = value;
                // Don't use OnBackColorChanged for bellow because if Disable will Change BackColor automatically 
                _selectButton.BackColor = value;
                foreach (ComboBoxItem<T> itemButton in _itemButtons) {
                    itemButton.BackColor = value;
                }
                _backColorSaved = value;
                _disabledBackColor = WidgetUtils.DarkenColor(value, .05);
                _selectButton.DisabledBackColor = _disabledBackColor;
            }
        }
        public new Color ForeColor {
            get => base.ForeColor;
            set {
                base.ForeColor = value;
                _selectButton.ForeColor = value;
            }
        }
        public Color? DisabledBackColor { get => _disabledBackColor; set => _disabledBackColor = value; }
        public Color? BorderColor {
            get => _borderColor;
            set {
                _borderColor = value;
                if (value != null) {
                    Padding newP = Padding;
                    newP.Left += _borderThickness;
                    newP.Right += _borderThickness;
                    newP.Top += _borderThickness;
                    newP.Bottom += _borderThickness;
                    Padding = newP;
                } else {
                    Padding newP = Padding;
                    newP.Left -= _borderThickness;
                    newP.Right -= _borderThickness;
                    newP.Top -= _borderThickness;
                    newP.Bottom -= _borderThickness;
                    Padding = newP;

                }
            }
        }
        public Color? BorderColorError { get => _borderColorError; set => _borderColorError = value; }
        public bool IsError {
            get => _isError;
            set {
                _isError = value;
                Invalidate();
            }
        }
        public bool ShowRealValue { get => _selectButton.ShowRealValue; set => _selectButton.ShowRealValue = value; }
        public List<T?> Items {
            get {
                List<T?> items = new();
                foreach (ComboBoxItem<T> item in _itemButtons) {
                    if (item.Label == _defaultLabel) {
                        continue;
                    }
                    items.Add(item.Object);
                }
                return items;
            }
        }
        public List<string> Names {
            get {
                List<string> names = new();
                foreach (ComboBoxItem<T> item in _itemButtons) {
                    if (item.Label == null || item.Label == _defaultLabel) {
                        continue;
                    }
                    names.Add(item.Label);
                }
                return names;
            }
        }
        public Dictionary<string, T?> NamesAndItems {
            get {
                Dictionary<string, T?> namesAndItems = new();
                foreach (ComboBoxItem<T> item in _itemButtons) {
                    if (item.Label == null || item.Label == _defaultLabel) {
                        continue;
                    }
                    namesAndItems.Add(item.Label, item.Object);
                }
                return namesAndItems;
            }
        }
        public string Key => GetShowingValue();
        public T? Value => GetChosenValue();

        public bool SelectedTop { get => _selectedTop; set => _selectedTop = value; }
        #endregion
        #region Events
        public event Action ItemSelected {
            add => _itemSelected += value;
            remove {
                if (_itemSelected.GetInvocationList().Contains(value)) {
                    _itemSelected -= value;
                }
            }
        }
        #endregion

        #region Constructors
        public CustomComboBox() {
            DoubleBuffered = true;
            Margin = new(0);
            _needDefaultLabel = true;
            _selectButton = new(this) {
                Parent = this,
                Label = _defaultLabel,
            };
            _noItem = true;
            _itemButtons = new() {
                new("-无-", default(T?), null)
            };
            _itemSelected += OnItemSelected;

            _collapseTimer = new();
            _collapseTimer.Interval = _timerInterval;
            _collapseTimer.Tick += TimerTick;
            _selectButton.Click += (sender, eventArgs) => {
                if (!_selectButton.IsCollapsed) {
                    if (_itemsScrollPanel == null || _itemsScrollPanel.IsDisposed) {
                        _itemsOuterForm = new() {
                            StartPosition = FormStartPosition.Manual,
                            FormBorderStyle = FormBorderStyle.None,
                            ShowInTaskbar = false,
                            Size = new(Width, 1),
                            TopMost = true,
                            ConerRadius = _conerRadius,
                        };
                        _itemsOuterForm.SizeChanged += (sender, eventArgs) => {
                            if (_itemsScrollPanel != null) {
                                _itemsScrollPanel.Size = _itemsOuterForm.Size;
                            }
                        };
                        _itemsOuterForm.HandleDestroyed += (s, e) => ItemsPanelClosed();
                        _itemsInnerPanel = new() {
                            Margin = new(0),
                            FlowDirection = FlowDirection.TopDown,
                            BackColor = BackColor,
                        };
                        _itemsInnerPanel.NewHeight = _itemHeight * _itemButtons.Count;
                        _itemsInnerPanel.SizeChanged += (sender, eventArgs) => {
                            if (_itemsScrollPanel != null) {
                                foreach (ComboBoxItem<T> item in _itemButtons) {
                                    item.Size = new(_itemsInnerPanel.Width - _itemsScrollPanel.Padding.Size.Width, _itemHeight);
                                }
                            }
                        };
                        _itemsScrollPanel = new(_itemsInnerPanel) {
                            Parent = _itemsOuterForm,
                            Margin = new(0),
                            Size = new(Width, 0),
                            NeedsPadding = false,
                        };
                        if (_conerRadius == 0) {
                            _itemsScrollPanel.BorderColor = BorderColor;
                        } else {
                            _itemsInnerPanel.BackColor = WidgetUtils.DarkenColor(_itemsInnerPanel.BackColor, .15);
                            foreach (ComboBoxItem<T> item in _itemButtons) {
                                item.BackColor = _itemsInnerPanel.BackColor;
                            }
                        }

                        Point point = PointToScreen(Point.Empty);
                        Point location = new(point.X, point.Y + Height);

                        if (location.Y + _itemsScrollPanelHeight > Screen.GetWorkingArea(this).Bottom) {
                            location.Y = point.Y - _itemsScrollPanelHeight;
                        }

                        _itemsOuterForm.Location = location;
                        _itemsOuterForm.Show();
                    }
                    if (_itemsInnerPanel != null && !_itemsInnerPanel.IsDisposed && _itemsInnerPanel.Controls.Count == 0) {
                        foreach (ComboBoxItem<T> item in _itemButtons) {
                            _itemsInnerPanel.Controls.Add(item);
                            if (_selectedTop && item.Toggled) {
                                item.BringToFront();
                            }
                        }
                    }
                    // 启动自动关闭检查
                    Task.Run(() => {
                        BeginInvoke(async () => {
                            while (!_selectButton.IsCollapsed) {
                                if (_itemsOuterForm != null && !_itemsOuterForm.IsDisposed && !EventFuncs.IsOnTopNow(_itemsOuterForm.Handle)
                                        && !new Rectangle(_selectButton.PointToScreen(Point.Empty), _selectButton.Size).Contains(EventFuncs.RealTimePoint)) {
                                    ItemsPanelClosed();
                                }
                                await Task.Delay(250);
                            }
                        });
                    });

                    // Check proper width
                    ResetWidthOfItemScrollPanelByItemProperWidth();
                } else {
                    if (_selectButton.SelectedItem != null) {
                        IsError = false;
                        _itemSelected();
                    }
                }
                // This is to prevent VScrollBar from showing while timer is running
                if (_itemsScrollPanel != null) {
                    _itemsScrollPanel.Visible = false;
                }
                if (_itemsInnerPanel != null) {
                    _itemsInnerPanel.Visible = false;
                }

                _collapseTimer.Start();
            };
            EventFuncs.AddMouseDownAction(ItemsPanelAutoClose);
            _errorBorderTimer = new() {
                Interval = _errorBorderTimerInterval,
            };
            _errorBorderTimer.Tick += (sender, eventArgs) => {
                _timerCount += _errorBorderTimerInterval;
                if (_timerCount >= 2000) {
                    _isError = false;
                    Invalidate();
                    _timerCount = 0;
                    _errorBorderTimer.Stop();
                }
            };
        }
        #endregion

        private void ResetCollapseStep() {
            if (_itemsPanelHeight != 0) {
                _collapseStep = _itemsPanelHeight / (_collapseSpend / _timerInterval);
            }
        }

        // Add item
        public int AddItem(string itemName, T? obj) {
            // If there is no any item
            if (_noItem) {
                _noItem = false;
                // Clear <none> item first
                _itemButtons.Clear();
                if (_needDefaultLabel) {
                    // Add a default item at the top to provide a null option
                    AddDefault();
                }
            }
            // Add new option button according to item
            _itemButtons.Add(new(itemName, obj, _selectButton) {
                ForeColor = ForeColor,
                BackColor = BackColor,
                ToggledColor = WidgetUtils.DarkenColor(BackColor, .075),
            });
            // Reset timer interval
            ReSizeItemsPanelHeight();
            ResetCollapseStep();
            // Return item index (from 0 to end, ignore first default button)
            return _itemButtons.Count - (_needDefaultLabel ? 2 : 1);
        }
        // Add default
        public void AddDefault() {
            if (_itemButtons.Count == 0 || _itemButtons[0].Label != _defaultLabel) {
                _itemButtons.Insert(0, new(_defaultLabel, default(T?), _selectButton) {
                    ForeColor = ForeColor,
                    BackColor = BackColor,
                    ToggledColor = WidgetUtils.DarkenColor(BackColor, .075),
                });
                // Reset timer interval
                ResetCollapseStep();
            }
        }
        // Remove default
        public void RemoveDefault() {
            if (_itemButtons.Count != 0 && _itemButtons[0].Label == _defaultLabel) {
                _itemButtons.RemoveAt(0);
                // Reset timer interval
                ResetCollapseStep();
            }
        }

        public void RemoveItem(int index) {
            int trueIndex = _needDefaultLabel ? index + 1 : index;
            if (_selectButton.SelectedItem == _itemButtons[trueIndex]) {
                _selectButton.SelectedItem = _itemButtons[0];
                _selectButton.SelectedItem.SetToggle(true);
            }
            _itemButtons.RemoveAt(trueIndex);
            _selectButton.Invalidate();
        }

        public void ClearItem() {
            _itemButtons.Clear();
            if (_needDefaultLabel) {
                AddDefault();
            }
            _selectButton.Invalidate();
        }

        public void Reset() {
            if (!_noItem) {
                if (_selectButton.SelectedItem != null) {
                    _selectButton.SelectedItem.SetToggle(false);
                }
                _itemButtons[0].SetToggle(true);
                _selectButton.SelectedItem = _itemButtons[0];
                IsError = false;
                _itemSelected();
                Invalidate();
            }
        }
        public static string ResetName() => nameof(Reset);

        public void SetCurrent(int index) {
            if (!_noItem) {
                int trueIndex;
                if (index == -1) {
                    trueIndex = 0;
                } else {
                    trueIndex = _needDefaultLabel ? index + 1 : index;
                }
                if (_selectButton.SelectedItem != null) {
                    _selectButton.SelectedItem.SetToggle(false);
                }
                _selectButton.SelectedItem = _itemButtons[trueIndex];
                _selectButton.SelectedItem.SetToggle(true);
                IsError = false;
                _itemSelected();
                Invalidate();
            }
        }
        public int IndexOf(T t) {
            int index = -1;
            if (!_noItem) {
                ComboBoxItem<T>? item = _itemButtons.SingleOrDefault(item => item.Name != _defaultLabel && t.Equals(item.Object));
                if (item != null) {
                    index = _itemButtons.IndexOf(item);
                    index = _needDefaultLabel ? index - 1 : index;
                }
            }
            return index;
        }
        public int GetCurrentIndex() {
            int index = -1;
            if (!_noItem) {
                if (_selectButton.SelectedItem != null) {
                    index = _itemButtons.IndexOf(_selectButton.SelectedItem);
                    index = _needDefaultLabel ? index - 1 : index;
                }
            }
            return index;
        }

        public string GetShowingValue() {
            string showingValue = "";
            if (_selectButton.Label != null) {
                showingValue = _selectButton.Label;
            }
            return showingValue;
        }
        public T? GetChosenValue() {
            T? t = default(T?);
            if (_selectButton.SelectedItem != null) {
                t = _selectButton.SelectedItem.Object;
            }
            return t;
        }
        public bool IsDefaultValue() {
            if (_noItem) {
                return true;
            } else if (!_noItem && _needDefaultLabel) {
                return _selectButton.Label == _defaultLabel || _selectButton.SelectedItem == null;
            }
            return false;
        }

        public ComboBoxItem<T>? GetChosenItem() {
            return _selectButton.SelectedItem;
        }

        public void CheckError(bool flag) {
            // Use property to update appearance
            if (flag) {
                IsError = true;
                _timerCount = 0;
                _errorBorderTimer.Start();
            }
        }

        private void TimerTick(object? sender, EventArgs eventArgs) {
            if (_itemsOuterForm == null || _itemsScrollPanel == null) {
                _collapseTimer.Stop();
                return;
            }
            if (_selectButton.IsCollapsed) {
                if (_itemsOuterForm.Height - _collapseStep <= 0) {
                    _itemsOuterForm.Height = 0;
                    if (_itemsInnerPanel != null) {
                        _itemsInnerPanel.Controls.Clear();
                    }
                    _itemsOuterForm.Dispose();
                    _itemsOuterForm = null;
                    _collapseTimer.Stop();
                } else {
                    _itemsOuterForm.Height -= _collapseStep;
                }
            } else {
                if (_itemsOuterForm.Height + _collapseStep >= _itemsScrollPanelHeight) {
                    _itemsOuterForm.Height = _itemsScrollPanelHeight;
                    if (_itemsScrollPanel != null) {
                        _itemsScrollPanel.Visible = true;
                    }
                    if (_itemsInnerPanel != null) {
                        _itemsInnerPanel.Visible = true;
                    }

                    // Check proper width
                    ResetWidthOfItemScrollPanelByItemProperWidth();
                    _collapseTimer.Stop();
                } else {
                    _itemsOuterForm.Height += _collapseStep;
                }
            }
        }

        private void ResetWidthOfItemScrollPanelByItemProperWidth() {
            if (_itemsOuterForm != null && _itemsScrollPanel != null) {
                _itemsScrollPanel.ResizeChildren();
                int properWidth = 0;
                foreach (ComboBoxItem<T> item in _itemButtons) {
                    if (item.ProperWidth > properWidth) {
                        properWidth = item.ProperWidth;
                    }
                }
                if (properWidth > 0 && properWidth > Width) {
                    if (_itemsScrollPanel.VScrollBar.Visible) {
                        _itemsOuterForm.Width = properWidth + _itemsScrollPanel.VScrollBar.Width;
                    } else {
                        _itemsOuterForm.Width = properWidth;
                    }
                }
            }
        }

        private void ItemsPanelAutoClose() {
            if (_itemsOuterForm != null && !_itemsOuterForm.IsDisposed && _itemsScrollPanel != null && !_itemsScrollPanel.IsDisposed) {
                Point realTimePoint = EventFuncs.RealTimePoint;
                if (!new Rectangle(_itemsOuterForm.PointToScreen(Point.Empty), _itemsOuterForm.Size).Contains(realTimePoint)
                        && !new Rectangle(_selectButton.PointToScreen(Point.Empty), _selectButton.Size).Contains(realTimePoint)) {
                    ItemsPanelClosed();
                }
            }
        }
        private void ItemsPanelClosed() {
            if (!_selectButton.IsCollapsed) {
                _selectButton.IsCollapsed = true;
            }
            if (_itemsInnerPanel != null) {
                _itemsInnerPanel.Controls.Clear();
            }
            if (_itemsOuterForm != null && !_itemsOuterForm.IsDisposed) {
                _itemsOuterForm.Dispose();
                _itemsOuterForm = null;
            }
            if (_itemsScrollPanel != null && !_itemsScrollPanel.IsDisposed) {
                _itemsScrollPanel.Dispose();
                _itemsScrollPanel = null;
            }
        }

        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            SizeChanged += ResizeChildren;
        }

        protected override void OnHandleDestroyed(EventArgs e) {
            base.OnHandleDestroyed(e);
            if (_itemsOuterForm != null && !_itemsOuterForm.IsDisposed) {
                _itemsOuterForm.Dispose();
            }
            if (_itemsScrollPanel != null && !_itemsScrollPanel.IsDisposed) {
                _itemsScrollPanel.Dispose();
            }
        }

        public void ResizeChildren() => ResizeChildren(this, EventArgs.Empty);
        public void ResizeChildren(object? sender, EventArgs eventArgs) {
            _itemHeight = (int) (Height * .95);
            ReSizeItemsPanelHeight();
            ResetCollapseStep();

            _selectButton.Size = new(Width - Padding.Size.Width - 2, Height - Padding.Size.Height - 2);
            _selectButton.Location = new(Padding.Left + 1, Padding.Top + 1);

            // Recal coner radius
            _conerRadius = WidgetUtils.ControlRadius();
            int maxRadius = (int) (Height * .485);
            if (_conerRadius > maxRadius) {
                _conerRadius = maxRadius;
            }

            // Create border rectangle if border color is not null
            if (_borderColor != null) {
                if (_conerRadius > 0) {
                    _borderRect = new(1, 1, Width - 2 - _borderThickness, Height - 2 - _borderThickness);
                } else {
                    _borderRect = new(0, 0, Width - _borderThickness, Height - _borderThickness);
                }
            }

            // Change region
            if (_conerRadius > 0) {
                using (GraphicsPath path = WidgetUtils.RoundedRect(new(0, 0, Width - 1, Height - 1), _conerRadius)) {
                    Region = new(path);
                }
            }
        }
        private void ReSizeItemsPanelHeight() {
            if (_itemButtons.Count >= _maxItemsShown) {
                _itemsPanelHeight = _itemHeight * _maxItemsShown;
            } else {
                _itemsPanelHeight = _itemHeight * _itemButtons.Count;
            }
            _itemsScrollPanelHeight = _itemsPanelHeight + Padding.Size.Height;
        }

        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            e.Graphics.SmoothingMode = SmoothingMode.HighQuality;

            if (_conerRadius > 0) {
                using (GraphicsPath path = WidgetUtils.RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), _conerRadius)) {
                    using Pen penSurface = new Pen(Parent.BackColor, 1);
                    // Draw surface border for HD result
                    e.Graphics.DrawPath(penSurface, path);
                }
            }

            // Draw border if border color is not null
            if (_borderColorError != null && _isError) {
                if (_conerRadius > 0) {
                    using (GraphicsPath path = WidgetUtils.RoundedRect(_borderRect, _conerRadius)) {
                        e.Graphics.DrawPath(new(_borderColorError.Value, _borderThickness), path);
                    }
                } else {
                    e.Graphics.DrawRectangle(new(_borderColorError.Value, _borderThickness), _borderRect);
                }
            } else if (_borderColor != null) {
                if (_conerRadius > 0) {
                    using (GraphicsPath path = WidgetUtils.RoundedRect(_borderRect, _conerRadius)) {
                        e.Graphics.DrawPath(new(_borderColor.Value, _borderThickness), path);
                    }
                } else {
                    e.Graphics.DrawRectangle(new(_borderColor.Value, _borderThickness), _borderRect);
                }
            }
        }

        protected override void OnForeColorChanged(EventArgs e) {
            base.OnForeColorChanged(e);
            _selectButton.ForeColor = ForeColor;
            foreach (ComboBoxItem<T> itemButton in _itemButtons) {
                itemButton.ForeColor = ForeColor;
            }
        }

        protected virtual void OnItemSelected() { }

        // Select button
        public class ComboBoxSelectButton<I>: CommonButton {
            private CustomComboBox<I> _parentControl;
            private bool _isCollapsed;
            private Image _iconExpand;
            private Image? _iconExpandShowing;
            private Image _iconCollapse;
            private Image? _iconCollapseShowing;
            private Image? _iconShowing;
            private Point _iconPosition;
            private ComboBoxItem<I>? _selectedItem;
            private bool _showRealValue;
            private Color? _disabledBackColor;

            public bool IsCollapsed {
                get => _isCollapsed;
                set {
                    _isCollapsed = value;
                    SetIcon();
                    Invalidate();
                }
            }
            public ComboBoxItem<I>? SelectedItem {
                get => _selectedItem;
                set {
                    _selectedItem = value;
                    RefreshLabel();
                }
            }
            public bool ShowRealValue {
                get => _showRealValue;
                set {
                    _showRealValue = value;
                    RefreshLabel();
                }
            }
            public Color? DisabledBackColor { get => _disabledBackColor; set => _disabledBackColor = value; }

            public ComboBoxSelectButton(CustomComboBox<I> parentControl) {
                _parentControl = parentControl;
                BlockHoverUp = true;
                BlockHoverDown = true;
                _isCollapsed = true;
                _iconExpand = ResxUtils.Load("combo_expand");
                _iconCollapse = ResxUtils.Load("combo_collapse");
                _iconPosition = new(0, 0);
                // Need to register this first to make sure this 'Clicking' is fired before others
                Click += Clicking;
            }

            private void RefreshLabel() {
                if (_selectedItem != null) {
                    if (_showRealValue) {
                        I? obj = _selectedItem.Object;
                        if (obj == null || obj.Equals(default(I?))) {
                            Label = _selectedItem?.Name;
                        } else {
                            Label = obj.ToString();
                        }
                    } else {
                        Label = _selectedItem.Name;
                    }
                    ResizeTextLabel();
                }
            }

            protected override void OnHandleCreated(EventArgs e) {
                // Register 'Resizing' after handle created to make sure every widget has been initialized
                SizeChanged += Resizing;
                Resizing(this, e);
                Invalidate();
            }

            private void Clicking(object? s, EventArgs e) {
                // Switch status
                _isCollapsed = !_isCollapsed;
                // Change icon depends on status of Collapsed
                SetIcon();
                // Repaint after icon chagned
                Invalidate();
            }

            private void SetIcon() {
                if (_isCollapsed) {
                    _iconShowing = _iconExpandShowing;
                } else {
                    _iconShowing = _iconCollapseShowing;
                }
            }

            private void Resizing(object? s, EventArgs e) {
                // Resize and relocate icon
                int iconSide = (int) (Height * .5);
                Image? oldCollapse = _iconCollapseShowing;
                Image? oldExpand = _iconExpandShowing;
                _iconCollapseShowing = WidgetUtils.ResizeImage(_iconCollapse, iconSide, iconSide);
                _iconExpandShowing = WidgetUtils.ResizeImage(_iconExpand, iconSide, iconSide);
                SetIcon();
                // _iconShowing 是上面两张图的别名，SetIcon() 之后旧图已无人引用，可安全释放
                oldCollapse?.Dispose();
                oldExpand?.Dispose();
                _iconPosition = new(Width - (int) (iconSide + (Height / 3.5)), (Height - iconSide) / 2);
            }

            protected override void ResizeTextLabel() {
                if (Label != null) {
                    Font = new Font(WidgetsConfigs.SystemFontFamily, Height * .4F, FontStyle.Regular, GraphicsUnit.Pixel);
                    LabelX = (int) (Height / 3.5);
                    LabelY = (Height - Font.Height) / 2 + Height / 20;
                }
            }

            protected override void PaintAfter(PaintEventArgs e) {
                Graphics g = e.Graphics;
                if (!Enabled && _disabledBackColor != null) {
                    g.Clear(_disabledBackColor.Value);
                }
                base.PaintAfter(e);
                if (_iconShowing != null) {
                    g.DrawImage(_iconShowing, _iconPosition);
                }
            }

            public void TriggerClick() {
                OnClick(EventArgs.Empty);
            }

            protected override void Dispose(bool disposing) {
                if (disposing) {
                    _iconExpand?.Dispose();
                    _iconCollapse?.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        // Outer form
        public class OuterForm: Form {
            private int _conerRadius;

            public int ConerRadius { get => _conerRadius; set => _conerRadius = value; }
            protected override CreateParams CreateParams {
                get {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x80;
                    return cp;
                }
            }

            protected override void OnSizeChanged(EventArgs e) {
                base.OnSizeChanged(e);
                if (_conerRadius > 0) {
                    using (GraphicsPath path = WidgetUtils.RoundedRect(new(0, 0, Width - 1, Height - 1), _conerRadius)) {
                        Region = new Region(path);
                    }
                }
            }
        }

        // Items panel
        public class ItemsInnerPanel: CustomContentPanel {
            public ItemsInnerPanel() => DoubleBuffered = true;

            public override bool CheckNeedsScrollBar(int parentNewHeight) {
                if (!Visible) {
                    return false;
                }
                return NewHeight > parentNewHeight;
            }
        }

        // Items scroll panel
        public class ItemsScrollPanel: CustomVScrollingContentPanel {
            private Color? _borderColor;
            private Rectangle _borderRect;

            public Color? BorderColor {
                get => _borderColor;
                set {
                    _borderColor = value;
                    if (value != null) {
                        Padding newP = Padding;
                        newP.Left += 1;
                        newP.Right += 1;
                        newP.Top += 1;
                        newP.Bottom += 1;
                        Padding = newP;
                    } else {
                        Padding newP = Padding;
                        newP.Left -= 1;
                        newP.Right -= 1;
                        newP.Top -= 1;
                        newP.Bottom -= 1;
                        Padding = newP;

                    }
                }
            }

            public ItemsScrollPanel(CustomContentPanel contentPanel) : base(null, contentPanel) => DoubleBuffered = true;

            protected override void ResizeChildren(object? sender, EventArgs eventArgs) {
                if (IsHandleCreated) {
                    base.ResizeChildren(sender, eventArgs);
                    OuterPanel.Size = new(OuterPanel.Width - Padding.Size.Width, OuterPanel.Height - Padding.Size.Height);
                    VScrollBar.Height -= Padding.Size.Height;
                    // Create border rectangle if border color is not null
                    if (_borderColor != null) {
                        _borderRect = new(0, 0, Width - 1, Height - 1);
                    }
                    // Resize item buttons if width of item label grater than Width
                    foreach (Control control in Controls) {
                        if (control is ComboBoxItem<T>) {
                            control.Width = Width;
                        }
                    }
                }
            }

            protected override void OnPaint(PaintEventArgs e) {
                base.OnPaint(e);
                Graphics g = e.Graphics;
                // Draw border if border color is not null
                if (_borderColor != null) {
                    e.Graphics.DrawRectangle(new(_borderColor.Value, 1), _borderRect);
                }
            }
        }

        // Item
        public class ComboBoxItem<I>: CommonButton {
            private I? _object;
            private ComboBoxSelectButton<I>? _selectButton;
            private int _properWidth;

            public new string Name { get => Label != null ? Label : ""; set => Label = value; }
            public I? Object { get => _object; set => _object = value; }
            public ComboBoxSelectButton<I>? SelectButton { get => _selectButton; }
            public int ProperWidth { get => _properWidth; }

            private void Initialize(string name) {
                ToggledButton = true;
                GroupMode = true;
                BlockHoverUp = true;
                BlockHoverDown = true;
                Name = name;
            }

            public ComboBoxItem(string name, I? obj, ComboBoxSelectButton<I>? selectButton) {
                Initialize(name);
                _object = obj;
                _selectButton = selectButton;
            }

            protected override void OnClick(EventArgs e) {
                base.OnClick(e);
                if (_selectButton != null) {
                    if (_selectButton.SelectedItem != null) {
                        _selectButton.SelectedItem.SetToggle(false);
                    }
                    SetToggle(true);
                    _selectButton.SelectedItem = this;
                    _selectButton.TriggerClick();
                }
            }

            protected override void ResizeTextLabel() {
                if (Label != null) {
                    Font = new Font(WidgetsConfigs.SystemFontFamily, Height * .4F, FontStyle.Regular, GraphicsUnit.Pixel);
                    int hPadding = (int) (Height / 3.5);
                    _properWidth = 0; // This one has to be set to 0 manually, don't know where and why it's been set to a non-zero value, it's really weird
                    using (Graphics g = CreateGraphics()) {
                        float labelWidth = g.MeasureString(Label, Font).Width;
                        if (labelWidth >= (Width * .975) - hPadding * 2) {
                            _properWidth = (int) (labelWidth * .975 + hPadding * 2);
                        }
                    }
                    LabelX = hPadding;
                    LabelY = (Height - Font.Height) / 2;
                }
            }
        }
    }
}
