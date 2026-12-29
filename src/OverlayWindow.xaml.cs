using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace osshot;

/// <summary>
/// Frozen-screen overlay: pick an area, mark it up, then copy or save.
/// Root is scaled so that one unit is always one physical pixel of the frozen image.
/// </summary>
public partial class OverlayWindow : Window
{
    enum Drag { None, New, Move, Resize, Draw, Place }
    [Flags] enum Edge { None = 0, L = 1, T = 2, R = 4, B = 8 }

    static readonly (Tool Tool, string Icon, string Tip)[] Tools =
    [
        (Tool.Move, "IMove", T("Alanı taşı", "Move area")), (Tool.Box, "IBox", T("Kutu", "Box")), (Tool.Ellipse, "IEllipse", T("Daire", "Ellipse")),
        (Tool.Arrow, "IArrow", T("Ok", "Arrow")), (Tool.Pen, "IPen", T("Kalem", "Pen")), (Tool.Marker, "IMarker", T("Fosforlu kalem", "Highlighter")),
        (Tool.Text, "IText", T("Yazı", "Text")), (Tool.Number, "INumber", T("Numara", "Number")), (Tool.Blur, "IBlur", T("Bulanıklaştır", "Blur")),
    ];
    static readonly (string Hex, string Name)[] Palette =
        [("#FFFF4D4F", T("Kırmızı", "Red")), ("#FFFFC53D", T("Sarı", "Yellow")), ("#FF34C77B", T("Yeşil", "Green")), ("#FF3D8BFF", T("Mavi", "Blue")), ("#FFFFFFFF", T("Beyaz", "White")), ("#FF14161A", T("Siyah", "Black"))];
    static readonly (int Size, string Name)[] Sizes = [(2, T("İnce", "Thin")), (4, T("Orta", "Medium")), (7, T("Kalın", "Thick"))];

    readonly BitmapSource _source;
    readonly Rect _screen;                 // window position in physical pixels
    readonly Rect _limits;                 // where a selection may live, in local pixels
    readonly List<MonitorArea> _monitors;  // in local pixels
    readonly Settings _settings;
    readonly Stack<Annotation> _redo = new();

    Rect _sel = Rect.Empty, _before = Rect.Empty;
    // Optional second area. _sel is always the one being edited; _other waits. While _placing, _sel is a box of the first area's size that follows the cursor.
    Rect _other = Rect.Empty;
    bool _selIsSecond, _placing, _preview, _previewQueued;
    MonitorArea? _hintOn;
    Drag _drag;
    Edge _edge;
    Point _start;
    Tool _tool = Tool.Move;
    Color _color;
    TextBox? _editor;
    Point _editorAt;

    /// <summary>Raised once with the finished image; true means save, false means copy.</summary>
    public event Action<BitmapSource, bool>? Finished;

    public OverlayWindow(BitmapSource source, Rect screen, IEnumerable<MonitorArea> monitors, Settings settings, Rect? editArea = null, bool instant = false)
    {
        InitializeComponent();
        _source = source; _screen = screen; _settings = settings;
        var off = new Vector(-screen.X, -screen.Y);
        _monitors = monitors.Select(m => m with { Bounds = Rect.Offset(m.Bounds, off), WorkArea = Rect.Offset(m.WorkArea, off) }).ToList();
        _limits = editArea ?? new Rect(0, 0, screen.Width, screen.Height);
        try { _color = (Color)ColorConverter.ConvertFromString(settings.Color); } catch (FormatException) { _color = Colors.Red; }

        Shot.Source = Layer.Source = source;
        foreach (FrameworkElement e in new FrameworkElement[] { Root, Layer }) { e.Width = screen.Width; e.Height = screen.Height; }
        Shot.Width = source.PixelWidth; Shot.Height = source.PixelHeight;
        BuildBar();
        if (editArea != null) PairPanel.Visibility = Visibility.Collapsed; // an old shot has no other screen to pick from
        SideBtn.IsChecked = !settings.Stacked; StackBtn.IsChecked = settings.Stacked;
        for (int i = 0; i < 8; i++) Handles.Children.Add(new Ellipse { Fill = Brushes.White, Stroke = (Brush)FindResource("Accent") });

        Root.MouseLeftButtonDown += (_, e) => { Root.CaptureMouse(); PointerDown(e.GetPosition(Root), Shift); };
        Root.MouseMove += (_, e) => PointerMove(e.GetPosition(Root), Shift);
        // Finish the drag before releasing: losing capture mid-drag cancels it.
        Root.MouseLeftButtonUp += (_, e) => { PointerUp(e.GetPosition(Root), Shift); Root.ReleaseMouseCapture(); };
        Root.LostMouseCapture += (_, _) => { if (_drag != Drag.None && Mouse.LeftButton == MouseButtonState.Released) CancelDrag(); };
        Root.MouseRightButtonUp += (_, _) =>
        {
            if (_drag != Drag.None) return;
            if (_placing) { RemoveSecond(); return; }
            if (_sel.IsEmpty || Layer.Items.Count > 0) return;
            _sel = _other; // of a pair, the waiting area stays; a single area is just cleared
            _other = Rect.Empty; _selIsSecond = _preview = false;
            Refresh();
        };
        foreach (var panel in new[] { Bar, Side })
        {
            panel.MouseLeftButtonDown += (_, e) => e.Handled = true;
            panel.MouseMove += (_, e) => { if (_drag == Drag.None) e.Handled = true; };
        }
        PreviewKeyDown += OnKey;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(FitToScreen);
        SourceInitialized += (_, _) =>
        {
            Native.ToolWindow(this, false);
            Native.CloakUntilRendered(this);
            FitToScreen();
        };
        Loaded += (_, _) =>
        {
            Activate(); Focus();
            FitToScreen();
            if (editArea is { } a) { _sel = a; }
            Refresh();
            ShowHint();
            if (!instant) Dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
        };
    }

    static bool Shift => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
    public bool HasSelection => !_sel.IsEmpty;
    public Rect Selection => _sel;
    public bool Placing => _placing;
    public bool Paired => !_sel.IsEmpty && !_other.IsEmpty;

    void FitToScreen()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        Root.RenderTransform = new ScaleTransform(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY);
        Native.Place(this, _screen);
    }

    // ---------- toolbar ----------

    void BuildBar()
    {
        int key = 1;
        foreach (var t in Tools)
        {
            var b = new RadioButton
            {
                Style = (Style)FindResource("ToolBtn"), GroupName = "tool", ToolTip = $"{t.Tip}  {key++}", Tag = t.Tool, IsChecked = t.Tool == Tool.Move,
                Content = new Path { Style = (Style)FindResource("Icon"), Data = (Geometry)FindResource(t.Icon) },
            };
            b.Click += (_, _) => SelectTool(t.Tool);
            ToolsPanel.Children.Add(b);
        }
        foreach (var (hex, name) in Palette)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new RadioButton { Style = (Style)FindResource("Swatch"), GroupName = "color", Width = 22, Height = 25, ToolTip = name, Background = new SolidColorBrush(c), IsChecked = c == _color };
            b.Click += (_, _) => { _color = c; _settings.Color = hex; StyleEditor(); };
            ColorsPanel.Children.Add(b);
        }
        foreach (var (size, name) in Sizes)
        {
            var dot = new Ellipse { Width = 3 + size * 1.7, Height = 3 + size * 1.7 };
            dot.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1) });
            var b = new RadioButton { Style = (Style)FindResource("ToolBtn"), Height = 27, GroupName = "size", ToolTip = name, Content = dot, IsChecked = size == _settings.Size };
            b.Click += (_, _) => { _settings.Size = size; StyleEditor(); };
            SizesPanel.Children.Add(b);
        }
    }

    public void SelectTool(Tool t)
    {
        CommitText();
        _tool = t;
        foreach (RadioButton b in ToolsPanel.Children) b.IsChecked = (Tool)b.Tag == t;
    }

    // ---------- second area ----------

    void Pair_Click(object s, RoutedEventArgs e) => TogglePair();
    void Join_Click(object s, RoutedEventArgs e) => PickJoin(s == StackBtn);

    /// <summary>Chooses the layout and shows what it will look like; choosing the current one again hides the preview.</summary>
    public void PickJoin(bool stacked)
    {
        _preview = !_preview || stacked != _settings.Stacked;
        _settings.Stacked = stacked;
        SideBtn.IsChecked = !stacked; StackBtn.IsChecked = stacked;
        UpdatePreview();
    }

    /// <summary>Starts picking a second area, or removes it if there already is one.</summary>
    public void TogglePair()
    {
        if (_drag != Drag.None || PairPanel.Visibility != Visibility.Visible) return;
        CommitText();
        if (!_other.IsEmpty) { RemoveSecond(); return; }
        if (_sel.IsEmpty) return;
        _other = _sel; _selIsSecond = _placing = _preview = true; // the preview appears once the box is dropped
        FollowCursor(Native.Cursor() - new Vector(_screen.X, _screen.Y));
    }

    /// <summary>Centres the new box on the cursor, kept whole on the monitor the cursor is on.</summary>
    void FollowCursor(Point p)
    {
        var m = Native.MonitorAt(p, _monitors).Bounds;
        double w = Math.Min(_other.Width, m.Width), h = Math.Min(_other.Height, m.Height);
        _sel = new Rect(Math.Clamp(Math.Floor(p.X - w / 2), m.Left, m.Right - w), Math.Clamp(Math.Floor(p.Y - h / 2), m.Top, m.Bottom - h), w, h);
        Refresh();
        ShowHint();
        Root.Cursor = Cursors.SizeAll;
    }

    void RemoveSecond()
    {
        if (_selIsSecond) _sel = _other;
        _other = Rect.Empty; _selIsSecond = _placing = _preview = false;
        _drag = Drag.None;
        Root.ReleaseMouseCapture();
        Hint.Visibility = Visibility.Collapsed;
        Refresh();
    }

    void SwapAreas() { (_sel, _other) = (_other, _sel); _selIsSecond = !_selIsSecond; }

    void Undo_Click(object s, RoutedEventArgs e) => Undo();
    void Redo_Click(object s, RoutedEventArgs e) => Redo();
    void Copy_Click(object s, RoutedEventArgs e) => Finish(false);
    void Save_Click(object s, RoutedEventArgs e) => Finish(true);
    void Close_Click(object s, RoutedEventArgs e) => Close();

    public void Undo()
    {
        CommitText();
        if (Layer.Items.Count == 0) return;
        _redo.Push(Layer.Items[^1]);
        Layer.Items.RemoveAt(Layer.Items.Count - 1);
        MarksChanged();
    }

    public void Redo()
    {
        CommitText();
        if (_redo.Count == 0) return;
        Layer.Items.Add(_redo.Pop());
        MarksChanged();
    }

    void AddMark(Annotation a) { Layer.Items.Add(a); _redo.Clear(); MarksChanged(); }

    void MarksChanged()
    {
        UndoBtn.IsEnabled = Layer.Items.Count > 0;
        RedoBtn.IsEnabled = _redo.Count > 0;
        Layer.InvalidateVisual();
        if (!_preview || _previewQueued) return;
        _previewQueued = true;
        Dispatcher.BeginInvoke(() => { _previewQueued = false; UpdatePreview(); }, System.Windows.Threading.DispatcherPriority.Background);
    }

    public BitmapSource Compose()
    {
        CommitText();
        return Render();
    }

    BitmapSource Render()
    {
        var active = Imaging.Compose(_source, _sel, Layer.Items);
        if (!Paired) return active;
        var other = Imaging.Compose(_source, _other, Layer.Items);
        return _selIsSecond ? Imaging.Join(other, active, _settings.Stacked) : Imaging.Join(active, other, _settings.Stacked);
    }

    void Finish(bool save)
    {
        if (_sel.IsEmpty) return;
        var image = Compose();
        Close();
        Finished?.Invoke(image, save);
    }

    // ---------- keyboard ----------

    void OnKey(object s, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        bool typing = _editor != null;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: if (typing) CancelText(); else if (_placing) RemoveSecond(); else Close(); return;
            case Key.S when ctrl: Finish(true); return;
            case Key.C when ctrl && !(typing && _editor!.SelectionLength > 0): Finish(false); return;
            case Key.Enter when ctrl && typing: CommitText(); return;
            case Key.Z when ctrl && !typing: Undo(); return;
            case Key.Y when ctrl && !typing: Redo(); return;
            case Key.E when !typing && Keyboard.Modifiers == ModifierKeys.None: TogglePair(); return;
            case Key.Z when !typing && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift): Redo(); return;
        }
        int n = e.Key is >= Key.D1 and <= Key.D9 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad9 ? e.Key - Key.NumPad1 : -1;
        if (!typing && n >= 0 && Keyboard.Modifiers == ModifierKeys.None && HasSelection) { SelectTool(Tools[n].Tool); return; }
        e.Handled = false;
    }

    // ---------- pointer ----------

    Point Clamp(Point p) => new(Math.Clamp(Math.Floor(p.X), _limits.Left, _limits.Right - 1), Math.Clamp(Math.Floor(p.Y), _limits.Top, _limits.Bottom - 1));

    /// <param name="free">While placing the second area: draw it in any size instead of dropping the ready-made box.</param>
    public void PointerDown(Point raw, bool free = false)
    {
        if (CommitText()) return; // the click that ends typing should not start something new
        var p = Clamp(raw);
        if (_placing)
        {
            FollowCursor(raw);
            _drag = Drag.Place;
            if (!free) return;
            _start = p; _before = _sel; // a mere click still drops the box
            _placing = false;
            _drag = Drag.New;
            Hint.Visibility = Visibility.Collapsed;
            return;
        }
        // Touching the waiting area makes it the one being edited.
        if (Paired && HitEdge(raw) == Edge.None && !_sel.Contains(raw) && (_other.Contains(raw) || HitEdge(raw, _other) != Edge.None)) SwapAreas();
        _start = p; _before = _sel;
        _edge = HitEdge(raw);
        if (_edge != Edge.None) _drag = Drag.Resize;
        else if (_sel.IsEmpty || !_sel.Contains(raw))
        {
            if (Layer.Items.Count > 0) return; // keep existing marks from being stranded
            _drag = Drag.New;
        }
        else if (_tool == Tool.Move) _drag = Drag.Move;
        else if (_tool == Tool.Text) { BeginText(raw); return; }
        else if (_tool == Tool.Number)
        {
            AddMark(new NumberMark(_color, _settings.Size, raw, Layer.Items.OfType<NumberMark>().Count() + 1));
            return;
        }
        else
        {
            double s = _settings.Size;
            Layer.Current = _tool switch
            {
                Tool.Box => new BoxMark(_color, s, raw),
                Tool.Ellipse => new EllipseMark(_color, s, raw),
                Tool.Arrow => new ArrowMark(_color, s, raw),
                Tool.Blur => new BlurMark(raw),
                _ => new StrokeMark(_color, s, raw, _tool == Tool.Marker),
            };
            _drag = Drag.Draw;
        }
        if (_drag is Drag.New) Hint.Visibility = Visibility.Collapsed;
        Refresh();
    }

    public void PointerMove(Point raw, bool shift)
    {
        var p = Clamp(raw);
        switch (_drag)
        {
            case Drag.None: if (_placing) FollowCursor(raw); else UpdateCursor(raw); return;
            case Drag.Place: FollowCursor(raw); return;
            case Drag.New: _sel = Span(_start, p); break;
            case Drag.Move:
                var d = p - _start;
                _sel = new Rect(Math.Clamp(_before.X + d.X, _limits.Left, _limits.Right - _before.Width),
                                Math.Clamp(_before.Y + d.Y, _limits.Top, _limits.Bottom - _before.Height), _before.Width, _before.Height);
                break;
            case Drag.Resize:
                double l = _before.Left, t = _before.Top, r = _before.Right - 1, b = _before.Bottom - 1;
                if (_edge.HasFlag(Edge.L)) l = p.X; if (_edge.HasFlag(Edge.R)) r = p.X;
                if (_edge.HasFlag(Edge.T)) t = p.Y; if (_edge.HasFlag(Edge.B)) b = p.Y;
                _sel = Span(new Point(l, t), new Point(r, b));
                break;
            case Drag.Draw:
                if (Layer.Current is DragAnnotation da) da.DragTo(raw, shift);
                else if (Layer.Current is StrokeMark sm) { if (shift) sm.StraightTo(raw); else sm.Add(raw); }
                Layer.InvalidateVisual();
                return;
        }
        Refresh();
    }

    public void PointerUp(Point raw, bool shift)
    {
        if (_drag == Drag.None) return;
        PointerMove(raw, shift);
        var was = _drag;
        _drag = Drag.None;
        if (was == Drag.Draw)
        {
            var mark = Layer.Current!;
            Layer.Current = null;
            if (mark.IsEmpty) Layer.InvalidateVisual(); else AddMark(mark);
        }
        else if (was == Drag.Place)
        {
            _placing = false;
            Hint.Visibility = Visibility.Collapsed;
            SelectTool(Tool.Move); // so it can still be nudged by dragging
        }
        else if (was == Drag.New && _sel.Width < 5 && _sel.Height < 5) // a click, not a drag
            _sel = _before.IsEmpty ? Rect.Intersect(Native.MonitorAt(raw, _monitors).Bounds, _limits) : _before;
        Refresh();
        UpdateCursor(raw);
    }

    /// <summary>Shows a selection that is still being drawn elsewhere, so handing over does not flicker.</summary>
    public void PreviewDrag(Point a, Point b)
    {
        _sel = Span(Clamp(a), Clamp(b)); _drag = Drag.New;
        Hint.Visibility = Visibility.Collapsed;
        Refresh();
    }

    /// <summary>Continues a selection the user began on the agent's dimmed screen before this window existed.</summary>
    public void ResumeDrag(Point start, Point? end)
    {
        _drag = Drag.None; _sel = Rect.Empty;
        PointerDown(start);
        if (end is { } p) { PointerUp(p, false); return; }
        Root.CaptureMouse();
        PointerMove(Native.Cursor() - new Vector(_screen.X, _screen.Y), false);
    }

    void CancelDrag()
    {
        if (_drag is not (Drag.Draw or Drag.Place)) _sel = _before;
        Layer.Current = null;
        _drag = Drag.None;
        Refresh();
    }

    /// <summary>Rectangle covering both pixels, inclusive.</summary>
    static Rect Span(Point a, Point b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);

    Edge HitEdge(Point p) => HitEdge(p, _sel);

    Edge HitEdge(Point p, Rect r)
    {
        if (r.IsEmpty) return Edge.None;
        double tol = 7 * MonitorOf(r).Scale;
        if (!Rect.Inflate(r, tol, tol).Contains(p)) return Edge.None;
        // Inside, keep the grab zone thin so small selections remain drawable.
        double inX = Math.Min(tol, r.Width / 6), inY = Math.Min(tol, r.Height / 6);
        var e = Edge.None;
        if (p.X < r.Left + inX) e |= Edge.L; else if (p.X > r.Right - inX) e |= Edge.R;
        if (p.Y < r.Top + inY) e |= Edge.T; else if (p.Y > r.Bottom - inY) e |= Edge.B;
        return e;
    }

    void UpdateCursor(Point p)
    {
        Root.Cursor = HitEdge(p) switch
        {
            Edge.L or Edge.R => Cursors.SizeWE,
            Edge.T or Edge.B => Cursors.SizeNS,
            Edge.L | Edge.T or Edge.R | Edge.B => Cursors.SizeNWSE,
            Edge.R | Edge.T or Edge.L | Edge.B => Cursors.SizeNESW,
            _ when !_sel.IsEmpty && _sel.Contains(p) => _tool switch { Tool.Move => Cursors.SizeAll, Tool.Text => Cursors.IBeam, _ => Cursors.Cross },
            _ when Paired && _other.Contains(p) => Cursors.Hand,
            _ when Layer.Items.Count > 0 => Cursors.Arrow,
            _ => Cursors.Cross,
        };
    }

    // ---------- text ----------

    void BeginText(Point p)
    {
        _editorAt = new Point(Math.Round(p.X), Math.Round(p.Y - TextMark.FontSize(_settings.Size) * 0.7));
        _editor = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), AcceptsReturn = true,
            FontFamily = TextMark.Face.FontFamily, FontWeight = TextMark.Face.Weight, MinWidth = 24, FocusVisualStyle = null, ContextMenu = null,
        };
        StyleEditor();
        Canvas.SetLeft(_editor, _editorAt.X); Canvas.SetTop(_editor, _editorAt.Y);
        _editor.MouseLeftButtonDown += (_, e) => e.Handled = true;
        TextHost.Children.Add(_editor);
        var box = _editor;
        Dispatcher.BeginInvoke(() => { if (box == _editor) Keyboard.Focus(box); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    void StyleEditor()
    {
        if (_editor == null) return;
        _editor.Foreground = _editor.CaretBrush = new SolidColorBrush(_color);
        _editor.FontSize = TextMark.FontSize(_settings.Size);
    }

    public void TypeText(string s) { if (_editor != null) _editor.Text = s; }

    void CancelText() { TextHost.Children.Clear(); _editor = null; Focus(); }

    /// <summary>Turns the open text box into a mark. Returns true if one was open.</summary>
    bool CommitText()
    {
        if (_editor == null) return false;
        var text = _editor.Text.TrimEnd();
        CancelText();
        // TextBox insets its text by two units.
        if (text.Length > 0) AddMark(new TextMark(_color, _settings.Size, _editorAt + new Vector(2, 0), text));
        return true;
    }

    // ---------- layout ----------

    MonitorArea MonitorOf(Rect r) => Native.MonitorAt(new Point(r.X + r.Width / 2, r.Y + r.Height / 2), _monitors);

    void ShowHint()
    {
        if (HasSelection && !_placing) { Hint.Visibility = Visibility.Collapsed; return; }
        var m = Native.MonitorAt(Native.Cursor() - new Vector(_screen.X, _screen.Y), _monitors);
        if (Hint.Visibility == Visibility.Visible && m == _hintOn && _placing) return;
        _hintOn = m;
        if (_placing) { HintTitle.Text = T("Kutuyu götür, tıklayınca yerleşir", "Move the box, click to place it"); HintKeys.Text = T("    Shift + sürükle: farklı boyut    Esc: vazgeç", "    Shift + drag: different size    Esc: cancel"); }
        Hint.Visibility = Visibility.Visible;
        Hint.LayoutTransform = new ScaleTransform(m.Scale, m.Scale);
        Hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(Hint, Math.Round(m.Bounds.X + (m.Bounds.Width - Hint.DesiredSize.Width) / 2));
        Canvas.SetTop(Hint, m.Bounds.Y + 48 * m.Scale);
    }

    void Refresh()
    {
        var all = new RectangleGeometry(new Rect(0, 0, _screen.Width, _screen.Height));
        var areas = new GeometryGroup { FillRule = FillRule.Nonzero }; // overlapping areas stay lit
        foreach (var r in new[] { _sel, _other }) if (!r.IsEmpty) areas.Children.Add(new RectangleGeometry(r));
        bool any = areas.Children.Count > 0;
        Dim.Data = any ? new CombinedGeometry(GeometryCombineMode.Exclude, all, areas) : all;
        Layer.Area = any ? areas : null;
        MarksChanged();

        OtherFrame.Visibility = OtherTag.Visibility = _other.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (!_other.IsEmpty) Outline(_other, MonitorOf(_other), OtherFrame, OtherTag, OtherText, _selIsSecond ? "1  ·  " : "2  ·  ");
        JoinPanel.Visibility = Paired ? Visibility.Visible : Visibility.Collapsed;
        PairIcon.Data = (Geometry)FindResource(Paired ? "IClose" : "IAddArea");
        PairBtn.ToolTip = Paired ? T("İkinci alanı kaldır  E", "Remove the second area  E") : T("İkinci bir alan seç, tek görselde birleştir  E", "Add a second area and join both into one image  E");

        var shown = _sel.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        Frame.Visibility = SizeTag.Visibility = shown;
        Handles.Visibility = _placing || _drag is Drag.New or Drag.Draw ? Visibility.Collapsed : shown;
        if (_sel.IsEmpty) { Bar.Visibility = Side.Visibility = Visibility.Collapsed; return; }

        var m = MonitorOf(_sel);
        double s = m.Scale;
        Outline(_sel, m, Frame, SizeTag, SizeText, _other.IsEmpty ? "" : _selIsSecond ? "2  ·  " : "1  ·  ");

        double hs = 9 * s; int i = 0;
        foreach (var (fx, fy) in new (double, double)[] { (0, 0), (.5, 0), (1, 0), (1, .5), (1, 1), (.5, 1), (0, 1), (0, .5) })
        {
            var h = (Ellipse)Handles.Children[i++];
            h.Width = h.Height = hs; h.StrokeThickness = 1.5 * s;
            Canvas.SetLeft(h, _sel.X + _sel.Width * fx - hs / 2); Canvas.SetTop(h, _sel.Y + _sel.Height * fy - hs / 2);
        }

        if (_placing || _drag is Drag.New or Drag.Move or Drag.Resize) Bar.Visibility = Side.Visibility = Visibility.Collapsed;
        else PlaceBars(m);
    }

    /// <summary>Places the border and the size label of one area.</summary>
    static void Outline(Rect r, MonitorArea m, Rectangle frame, Border tag, TextBlock text, string order)
    {
        double s = m.Scale;
        frame.StrokeThickness = 1.5 * s;
        frame.Width = r.Width + 3 * s; frame.Height = r.Height + 3 * s;
        Canvas.SetLeft(frame, r.X - 1.5 * s); Canvas.SetTop(frame, r.Y - 1.5 * s);

        text.Text = $"{order}{r.Width:0} × {r.Height:0}";
        tag.LayoutTransform = new ScaleTransform(s, s);
        tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double ty = r.Y - tag.DesiredSize.Height - 9 * s;
        Canvas.SetLeft(tag, r.X + (ty < m.Bounds.Y ? 9 * s : 0));
        Canvas.SetTop(tag, ty < m.Bounds.Y ? r.Y + 9 * s : ty);
    }

    static Size Fit(FrameworkElement panel, double scale)
    {
        panel.LayoutTransform = new ScaleTransform(scale, scale);
        panel.UpdateLayout(); // buttons may just have appeared inside; Measure alone would return the old size
        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return panel.DesiredSize;
    }

    void PlaceBars(MonitorArea m)
    {
        double s = m.Scale, gap = 12 * s, left = m.Bounds.X + gap, right = m.Bounds.Right - gap, top = m.Bounds.Y + gap, bottom = m.WorkArea.Bottom - gap;
        bool appearing = Bar.Visibility != Visibility.Visible;
        Bar.Visibility = Side.Visibility = Visibility.Visible;

        // Tools: beside the selection, preferably not over the other area; inside it when there is no room.
        double ss = s;
        var size = Fit(Side, ss);
        if (size.Height > bottom - top) size = Fit(Side, ss *= (bottom - top) / size.Height); // short screen
        double y = Math.Clamp(_sel.Top, top, Math.Max(top, bottom - size.Height));
        Rect At(double x) => new(new Point(Math.Round(x), Math.Round(y)), size);
        var spots = new[] { At(_sel.Right + gap), At(_sel.Left - gap - size.Width) }.Where(r => r.Left >= m.Bounds.Left + 4 && r.Right <= m.Bounds.Right - 4).ToList();
        var side = spots.Where(r => !r.IntersectsWith(_other)).Concat(spots).Append(At(Math.Min(_sel.Right, m.Bounds.Right) - gap - size.Width)).First();

        // Actions: below the selection, else above, else inside.
        size = Fit(Bar, s);
        y = _sel.Bottom + gap;
        if (y + size.Height > m.WorkArea.Bottom - 4) y = _sel.Top - gap - size.Height;
        if (y < m.Bounds.Y + 4) y = Math.Min(_sel.Bottom, m.WorkArea.Bottom) - gap - size.Height;
        var bar = At(Math.Clamp(_sel.Right - size.Width, left, Math.Max(left, right - size.Width)));
        if (bar.IntersectsWith(side))
        {
            double x = side.Left - gap - size.Width;
            bar = At(x >= m.Bounds.Left + 4 ? x : side.Right + gap);
        }

        Show(Side, SideGlassHost, SideGlassBlur, side, ss, appearing);
        Show(Bar, GlassHost, GlassBlur, bar, s, appearing);
    }

    void Show(Grid panel, Grid glass, Rectangle blur, Rect at, double s, bool appearing)
    {
        Canvas.SetLeft(panel, at.X); Canvas.SetTop(panel, at.Y);

        // Frosted glass: a blurred copy of the frozen pixels behind the panel.
        double pad = 32 * s;
        glass.Clip = new RectangleGeometry(new Rect(0, 0, at.Width / s, at.Height / s), 13, 13);
        blur.Fill = new ImageBrush(_source) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = Rect.Inflate(at, pad, pad), Stretch = Stretch.Fill };

        if (!appearing) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var slide = new TranslateTransform();
        panel.RenderTransform = slide;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8 * s, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    // ---------- preview of the joined image ----------

    void UpdatePreview()
    {
        if (_preview && Paired && (_drag == Drag.Draw || _editor != null)) return; // refreshed when the mark is finished
        if (!_preview || !Paired || _placing || _drag != Drag.None || !IsVisible) { Preview.Visibility = Visibility.Collapsed; return; }

        var m = MonitorOf(_sel);
        double s = m.Scale, gap = 12 * s;
        var full = Render();
        double fit = Math.Min(1, Math.Min(300 * s / full.PixelWidth, 220 * s / full.PixelHeight));
        int w = Math.Max(1, (int)(full.PixelWidth * fit)), h = Math.Max(1, (int)(full.PixelHeight * fit));
        PreviewImage.Source = Imaging.Draw(w, h, dc => dc.DrawImage(full, new Rect(0, 0, w, h)), BitmapScalingMode.HighQuality);
        PreviewImage.Width = w / s; PreviewImage.Height = h / s;
        PreviewText.Text = $"{T("Önizleme", "Preview")}  {full.PixelWidth} × {full.PixelHeight}";
        bool appearing = Preview.Visibility != Visibility.Visible;
        Preview.Visibility = Visibility.Visible;
        var size = Fit(Preview, s);

        // Next to the buttons if possible, never over a toolbar, and off the selected areas when there is room.
        var (side, bar) = Panels;
        var room = new Rect(new Point(m.Bounds.Left, m.Bounds.Top), new Point(m.Bounds.Right, m.WorkArea.Bottom));
        double r = bar.Right - size.Width, l = room.Left + gap, far = room.Right - gap - size.Width, t = room.Top + gap, low = room.Bottom - gap - size.Height;
        var spots = new Point[]
        {
            new(r, bar.Bottom + gap), new(r, bar.Top - gap - size.Height), new(bar.Left - gap - size.Width, bar.Top), new(bar.Left - gap - size.Width, bar.Bottom - size.Height),
            new(side.Right + gap, side.Top), new(side.Left - gap - size.Width, side.Top), new(_sel.Left - gap - size.Width, _sel.Top), new(l, low), new(far, low), new(l, t), new(far, t),
        }.Select(p => new Rect(new Point(Math.Round(p.X), Math.Round(p.Y)), size)).Where(p => room.Contains(p) && !p.IntersectsWith(side) && !p.IntersectsWith(bar)).ToList();
        if (spots.Count == 0) { Preview.Visibility = Visibility.Collapsed; return; }
        var at = spots.Where(p => !p.IntersectsWith(_sel) && !p.IntersectsWith(_other)).Concat(spots).First();
        Canvas.SetLeft(Preview, at.X); Canvas.SetTop(Preview, at.Y);
        if (appearing) Preview.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
    }

    /// <summary>Where the preview is, for the self test; empty while hidden.</summary>
    internal Rect PreviewArea => Preview.Visibility == Visibility.Visible ? new(new Point(Canvas.GetLeft(Preview), Canvas.GetTop(Preview)), Preview.DesiredSize) : Rect.Empty;
    internal ImageSource PreviewSource => PreviewImage.Source;

    /// <summary>Where the two toolbars are, for the self test.</summary>
    internal (Rect Side, Rect Bar) Panels => (new(new Point(Canvas.GetLeft(Side), Canvas.GetTop(Side)), Side.DesiredSize), new(new Point(Canvas.GetLeft(Bar), Canvas.GetTop(Bar)), Bar.DesiredSize));
}
