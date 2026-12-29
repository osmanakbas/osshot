using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace osshot;

public partial class ToastWindow : Window
{
    static ToastWindow? _open;

    public ToastWindow(string heading, string detail, BitmapSource? image = null, Action? showInFolder = null)
    {
        InitializeComponent();
        Heading.Text = heading; Detail.Text = detail;
        if (image != null) Thumb.ImageSource = image; else ThumbHost.Visibility = Visibility.Collapsed;
        if (showInFolder != null)
        {
            Action.Visibility = Visibility.Visible;
            Action.Click += (_, _) => { showInFolder(); Close(); };
        }
        SourceInitialized += (_, _) => Native.ToolWindow(this, true);
    }

    public static void Show(string heading, string detail, BitmapSource? image = null, Action? showInFolder = null)
    {
        _open?.Close();
        var t = _open = new ToastWindow(heading, detail, image, showInFolder);
        t.Closed += (_, _) => { if (_open == t) _open = null; (Application.Current as App)?.ExitWhenDone(); };
        t.Opacity = 0;
        t.Show();
        var m = Native.MonitorAt(Native.Cursor());
        t.Dispatcher.BeginInvoke(() =>
        {
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(t);
            Native.Place(t, new Rect(m.WorkArea.Right - t.ActualWidth * dpi.DpiScaleX, m.WorkArea.Bottom - t.ActualHeight * dpi.DpiScaleY, 0, 0), false);
            t.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }, DispatcherPriority.Loaded);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            if (t.IsMouseOver) return;
            timer.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
            fade.Completed += (_, _) => t.Close();
            t.BeginAnimation(OpacityProperty, fade);
        };
        t.Closed += (_, _) => timer.Stop();
        timer.Start();
    }
}
