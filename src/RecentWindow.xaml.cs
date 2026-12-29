using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace osshot;

public partial class RecentWindow : Window
{
    readonly App _app;
    bool _dragging, _closing;

    public RecentWindow(App app)
    {
        InitializeComponent();
        _app = app;
        var items = app.History.Items();
        foreach (var i in items) Cards.Children.Add(Card(i));
        if (items.Count == 0)
        {
            Empty.Visibility = Visibility.Visible;
            Foot.Visibility = Scroll.Visibility = Visibility.Collapsed;
            EmptyHint.Text = T($"{Agent.ReadKey("CaptureKey", Key.S)} ile ilkini al", $"Take the first one with {Agent.ReadKey("CaptureKey", Key.S)}");
        }
        SourceInitialized += (_, _) =>
        {
            Native.ToolWindow(this, false);
            Native.DarkRounded(this, true);
            Native.CloakUntilRendered(this);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closing += (_, _) => _closing = true;
        Closed += (_, _) => { Agent.RecentClosed(); app.ExitWhenDone(); };
        Deactivated += (_, _) => { if (!_dragging && !_closing) Close(); };
    }

    public void ShowNearTray()
    {
        var m = Native.MonitorAt(Native.Cursor());
        MaxHeight = Math.Min(MaxHeight, m.WorkArea.Height / m.Scale - 24);
        Show();
        // Twice: moving to a monitor with another scale changes the pixel size.
        for (int i = 0; i < 2; i++)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            double w = ActualWidth * dpi.DpiScaleX, h = ActualHeight * dpi.DpiScaleY, gap = 12 * m.Scale;
            Native.Place(this, new Rect(m.WorkArea.Right - w - gap, Math.Max(m.WorkArea.Top, m.WorkArea.Bottom - h - gap), 0, 0), false);
        }
        Activate();
        Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    void Settings_Click(object s, RoutedEventArgs e) => Leave(_app.ShowSettings);
    void Folder_Click(object s, RoutedEventArgs e) => Leave(_app.OpenShotsFolder);
    void Capture_Click(object s, RoutedEventArgs e) => Leave(Agent.RequestCapture);

    void Leave(Action next) { if (!_closing) Close(); next(); }

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalMinutes < 1) return T("Az önce", "Just now");
        if (d.TotalMinutes < 60) return T($"{(int)d.TotalMinutes} dk önce", $"{(int)d.TotalMinutes} min ago");
        if (t.Date == DateTime.Today) return $"{T("Bugün", "Today")} {t:HH:mm}";
        if (t.Date == DateTime.Today.AddDays(-1)) return $"{T("Dün", "Yesterday")} {t:HH:mm}";
        return t.ToString("d MMM HH:mm", new System.Globalization.CultureInfo(T("tr-TR", "en-GB")));
    }

    FrameworkElement Card(HistoryItem item)
    {
        var path = _app.History.PathOf(item);
        ImageSource? thumb = null;
        try { thumb = Imaging.Load(path, 420); } catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException) { }

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6), Opacity = 0 };
        actions.Children.Add(Mini("IPen", T("Düzenle", "Edit"), () => Leave(() => _app.Edit(path))));
        actions.Children.Add(item.SavedPath != null && File.Exists(item.SavedPath)
            ? Mini("IFolder", T("Klasörde göster", "Show in folder"), () => Leave(() => App.Reveal(item.SavedPath)))
            : Mini("ISave", T("Kaydet", "Save"), () => Leave(() => _app.SaveFromHistory(item))));

        var picture = new Border
        {
            Height = 104, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), BorderBrush = (Brush)FindResource("Hairline"),
            Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)), Cursor = Cursors.Hand,
            Child = new Grid { Children = { new Image { Source = thumb, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(5) }, actions } },
        };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);

        var label = new DockPanel { Margin = new Thickness(3, 5, 3, 0) };
        var state = new TextBlock { Text = item.SavedPath != null ? T("Kaydedildi", "Saved") : T("Kopyalandı", "Copied"), FontSize = 12, Foreground = (Brush)FindResource("Muted") };
        DockPanel.SetDock(state, Dock.Right);
        label.Children.Add(state);
        label.Children.Add(new TextBlock { Text = Ago(item.Taken), FontSize = 12 });

        var card = new StackPanel { Margin = new Thickness(4, 4, 4, 8), Background = Brushes.Transparent, Children = { picture, label } };
        card.MouseEnter += (_, _) => { actions.Opacity = 1; picture.BorderBrush = (Brush)FindResource("Accent"); };
        card.MouseLeave += (_, _) => { actions.Opacity = 0; picture.BorderBrush = (Brush)FindResource("Hairline"); };

        Point? down = null;
        picture.MouseLeftButtonDown += (_, e) => down = e.GetPosition(this);
        picture.MouseMove += (_, e) =>
        {
            if (down is not { } d || e.LeftButton != MouseButtonState.Pressed) return;
            var v = e.GetPosition(this) - d;
            if (Math.Abs(v.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(v.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            down = null;
            _dragging = true;
            try { DragDrop.DoDragDrop(picture, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy); }
            finally { _dragging = false; }
            if (!IsActive && !_closing) Close();
        };
        picture.MouseLeftButtonUp += (_, _) => { if (down == null) return; down = null; Leave(() => _app.CopyFromHistory(path)); };
        return card;
    }

    Button Mini(string icon, string tip, Action click)
    {
        var b = new Button
        {
            Style = (Style)FindResource("Btn"), ToolTip = tip, MinWidth = 30, Height = 30, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(4, 0, 0, 0),
            Content = new Path { Style = (Style)FindResource("Icon"), Data = (Geometry)FindResource(icon) },
        };
        b.Click += (_, _) => click();
        return b;
    }
}
