using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace osshot;

/// <summary>Short-lived UI process: does one thing (overlay, panel or settings) and exits, giving all memory back.</summary>
public partial class App : Application
{
    OverlayWindow? _overlay;
    int _busy; // work in flight that must finish before the process may exit

    public Settings Settings { get; private set; } = new();
    public History History { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--selftest", var dir, ..]) { Lang.Turkish = e.Args.ElementAtOrDefault(2) != "en"; Shutdown(SelfTest.Run(this, dir)); return; }

        DispatcherUnhandledException += (_, x) =>
        {
            Log(x.Exception);
            x.Handled = true;
            _overlay?.Close(); // never leave a full-screen window stuck on top
            ToastWindow.Show(T("Bir şeyler ters gitti", "Something went wrong"), x.Exception.Message);
        };
        Settings = Settings.Load();
        History = new History();
        switch (e.Args.FirstOrDefault())
        {
            case "--frame": OpenFrame(); break;
            case "--recent": new RecentWindow(this).ShowNearTray(); break;
            case "--settings": ShowSettings(); break;
            case "--folder": OpenShotsFolder(); break;
            case "--setup": Settings.Save(); Integration.Apply(Settings); break;
        }
        ExitWhenDone();
    }

    /// <summary>Call whenever a window closes or background work ends.</summary>
    public void ExitWhenDone() => Dispatcher.BeginInvoke(() => { if (_busy == 0 && Windows.Count == 0) Shutdown(); }, DispatcherPriority.Background);

    public static void Log(Exception e)
    {
        try { Directory.CreateDirectory(Paths.Data); File.AppendAllText(Path.Combine(Paths.Data, "error.log"), $"{DateTime.Now:s} {e}\n\n"); }
        catch (IOException) { }
    }

    // ---------- overlay ----------

    void OpenFrame()
    {
        Agent.Frame frame;
        try { frame = new Agent.Frame(); }
        catch (FileNotFoundException) { return; } // cancelled before we started
        if (frame.Cancelled) { frame.Dispose(); return; }
        var o = new OverlayWindow(frame.Image(), frame.Screen, Native.Monitors(), Settings, instant: true);
        o.Loaded += (_, _) => { if (frame.Early is { } e) o.PreviewDrag(e.A, e.B); };
        o.ContentRendered += (_, _) =>
        {
            bool cancelled = frame.Cancelled;
            var drag = frame.TakeOver();
            frame.Dispose();
            if (cancelled) { o.Close(); return; }
            o.Activate();
            if (drag is { } d) o.ResumeDrag(d.Start, d.End);
        };
        Open(o);
    }

    /// <summary>Reopens an earlier shot, centred on the current monitor over the live screen.</summary>
    public async void Edit(string path)
    {
        _busy++;
        try
        {
            await Task.Delay(80); // the panel has just closed; let it leave the screen
            var image = Imaging.Load(path);
            var monitors = Native.Monitors();
            var screen = monitors.Select(m => m.Bounds).Aggregate(Rect.Union);
            var m = Native.MonitorAt(Native.Cursor(), monitors).Bounds;
            double w = image.PixelWidth, h = image.PixelHeight;
            double Centre(double from, double room, double size, double min, double max) =>
                Math.Max(min, Math.Min(Math.Floor(from + (room - size) / 2), max - size));
            var area = new Rect(Centre(m.X, m.Width, w, screen.Left, screen.Right) - screen.X, Centre(m.Y, m.Height, h, screen.Top, screen.Bottom) - screen.Y, w, h);
            var live = Imaging.CaptureScreen(screen);
            var stage = Imaging.Draw((int)Math.Max(screen.Width, area.Right), (int)Math.Max(screen.Height, area.Bottom), dc =>
            {
                dc.DrawImage(live, new Rect(0, 0, screen.Width, screen.Height));
                dc.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x80, 7, 9, 13)), null, new Rect(0, 0, screen.Width, screen.Height));
                dc.DrawImage(image, area);
            });
            Open(new OverlayWindow(stage, screen, monitors, Settings, area));
        }
        finally { _busy--; ExitWhenDone(); }
    }

    void Open(OverlayWindow o)
    {
        _overlay = o;
        _busy++;
        o.Closed += (_, _) =>
        {
            _overlay = null;
            try { Settings.Save(); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { Log(x); }
            _busy--;
            ExitWhenDone();
        };
        o.Finished += Deliver;
        o.Show();
        Native.SetForegroundWindow(new WindowInteropHelper(o).Handle);
    }

    async void Deliver(BitmapSource image, bool save)
    {
        _busy++;
        var now = DateTime.Now;
        try
        {
            if (!save) ReportCopy(image, T("Pano başka bir program tarafından kullanılıyor. Görüntü son 10 içinde duruyor.", "Another program is using the clipboard. The shot is in your last 10."));
            string? saved = null;
            await Task.Run(() =>
            {
                var png = Imaging.ToPng(image);
                try { if (save) saved = History.SaveShot(png, now); }
                finally { History.Add(png, now, saved); }
            });
            if (saved != null) ToastWindow.Show(T("Kaydedildi", "Saved"), Path.GetFileName(saved), image, () => Reveal(saved));
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log(x);
            if (save) ToastWindow.Show(T("Kaydedilemedi", "Could not save"), x.Message, image);
        }
        finally { _busy--; ExitWhenDone(); }
    }

    static void ReportCopy(BitmapSource image, string problem)
    {
        if (Imaging.Copy(image)) ToastWindow.Show(T("Panoya kopyalandı", "Copied to the clipboard"), $"{image.PixelWidth} × {image.PixelHeight}", image);
        else ToastWindow.Show(T("Kopyalanamadı", "Could not copy"), problem, image);
    }

    // ---------- panel and settings ----------

    public void CopyFromHistory(string path) => ReportCopy(Imaging.Load(path), T("Pano başka bir program tarafından kullanılıyor.", "Another program is using the clipboard."));

    public void SaveFromHistory(HistoryItem item)
    {
        var path = History.PathOf(item);
        var saved = History.SaveShot(File.ReadAllBytes(path), item.Taken);
        History.MarkSaved(item, saved);
        ToastWindow.Show(T("Kaydedildi", "Saved"), Path.GetFileName(saved), Imaging.Load(path, 200), () => Reveal(saved));
    }

    public void ShowSettings() => ShowSettings(null);

    public void ShowSettings(Point? at)
    {
        var w = new SettingsWindow(this);
        if (at is { } p) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = p.X; w.Top = p.Y; }
        w.Closed += (_, _) => { Agent.ReloadKeys(); ExitWhenDone(); };
        w.Show();
        w.Activate();
    }

    public void OpenShotsFolder()
    {
        Directory.CreateDirectory(Paths.Shots);
        Process.Start(new ProcessStartInfo(Paths.Shots) { UseShellExecute = true });
    }

    public static void Reveal(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"");

    internal void UseForTest(Settings s, History h) { Settings = s; History = h; }
}
