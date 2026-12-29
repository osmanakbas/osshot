using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace osshot;

/// <summary>osshot.UI.exe --selftest DIR [en]: exercises the real windows off-screen on a synthetic desktop and writes PNGs plus result.txt.</summary>
static class SelfTest
{
    static readonly List<string> Log = [];
    static void Check(string name, bool ok) => Log.Add($"{(ok ? "OK  " : "FAIL")} {name}");

    public static int Run(App app, string dir)
    {
        dir = Path.GetFullPath(dir);
        Directory.CreateDirectory(dir);
        Paths.Data = Path.Combine(dir, "data"); Paths.Shots = Path.Combine(dir, "shots");
        foreach (var d in new[] { Paths.Data, Paths.Shots }) if (Directory.Exists(d)) Directory.Delete(d, true);
        try { Body(app, dir); }
        catch (Exception e) { Log.Add("FAIL " + e); }
        File.WriteAllLines(Path.Combine(dir, "result.txt"), Log);
        return Log.Any(l => l.StartsWith("FAIL")) ? 1 : 0;
    }

    static void Pump(int ms)
    {
        var f = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (_, _) => { t.Stop(); f.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(f);
    }

    static void Shoot(Window w, string file, int width, int height)
    {
        var r = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        r.Render((Visual)w.Content);
        File.WriteAllBytes(file, Imaging.ToPng(r));
    }

    static BitmapSource Desktop(int w, int h) => Imaging.Draw(w, h, dc =>
    {
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(40, 70, 110), Color.FromRgb(180, 120, 90), 35), null, new Rect(0, 0, w, h));
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(300, 160, 1200, 700), 10, 10);
        for (int i = 0; i < 16; i++)
            dc.DrawText(new FormattedText($"{T("Satır", "Line")} {i + 1}: {T("örnek belge metni", "sample document text")}, IBAN TR00 0000 0000 {i * 1111:0000}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 22, Brushes.Black, 1), new Point(340, 190 + i * 40));
        if (w <= 1920) return;
        dc.DrawRoundedRectangle(Brushes.White, null, new Rect(2060, 160, 1000, 700), 10, 10); // a document on the second monitor
        for (int i = 0; i < 16; i++)
            dc.DrawText(new FormattedText($"{T("Madde", "Item")} {i + 1}: {T("karşılaştırılacak metin, tutar", "text to compare, amount")} {(i + 3) * 1250:0} TL", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 22, Brushes.Black, 1), new Point(2120, 190 + i * 40));
    });

    /// <summary>Every text and tooltip a window can show, hidden parts included.</summary>
    static IEnumerable<string> Texts(DependencyObject d)
    {
        if (d is Window w) yield return w.Title;
        if (d is FrameworkElement { ToolTip: string tip }) yield return tip;
        if (d is System.Windows.Controls.TextBlock b) yield return new System.Windows.Documents.TextRange(b.ContentStart, b.ContentEnd).Text;
        if (d is System.Windows.Controls.ContentControl { Content: string c }) yield return c;
        foreach (var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) foreach (var t in Texts(child)) yield return t;
    }

    static readonly SortedSet<string> Seen = [];
    static void Collect(Window w) { foreach (var t in Texts(w)) if (t.Trim().Length > 0 && t != Paths.Shots) Seen.Add(t.Trim()); }

    static void Drag(OverlayWindow o, Point a, Point b, bool free = false)
    {
        o.PointerDown(a, free);
        for (int i = 1; i <= 12; i++) o.PointerMove(a + (b - a) * (i / 12.0) + new Vector(0, i < 12 ? Math.Sin(i) * 4 : 0), false);
        o.PointerUp(b, false);
    }

    static byte[] Pixel(BitmapSource s, int x, int y)
    { var p = new byte[4]; new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0); return p; }

    static bool Near(byte[] a, byte[] b) => Enumerable.Range(0, 3).All(i => Math.Abs(a[i] - b[i]) <= 4);

    static bool Same(BitmapSource a, Point pa, BitmapSource b, Point pb, int w, int h)
    {
        byte[] Read(BitmapSource s, Point p)
        { var px = new byte[w * h * 4]; new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0).CopyPixels(new Int32Rect((int)p.X, (int)p.Y, w, h), px, w * 4, 0); for (int i = 3; i < px.Length; i += 4) px[i] = 0; return px; }
        return Read(a, pa).AsSpan().SequenceEqual(Read(b, pb));
    }

    /// <summary>Two areas on two monitors with different scaling, joined into one image.</summary>
    static void PairChecks(string dir, Settings settings)
    {
        const int W = 3200, H = 1080;
        var screen = new Rect(-12000, -12000, W, H);
        MonitorArea[] mons = [new(new Rect(-12000, -12000, 1920, H), new Rect(-12000, -12000, 1920, H - 48), 1), new(new Rect(-10080, -12000, 1280, H), new Rect(-10080, -12000, 1280, H - 60), 1.25)];
        var desk = Desktop(W, H);
        var o = new OverlayWindow(desk, screen, mons, settings);
        o.Show(); Pump(200);
        Drag(o, new(320, 180), new(919, 579));
        o.SelectTool(Tool.Box); Drag(o, new(340, 200), new(700, 300));
        var single = o.Compose();
        o.TogglePair(); Pump(100);
        Check("second area starts as a box of the same size", o.Placing && o.Selection.Size == new Size(600, 400));
        o.PointerMove(new(2600, 500), false);
        Check("the box follows the cursor to the other monitor", o.Selection == new Rect(2300, 300, 600, 400));
        o.PointerMove(new(1930, 1070), false);
        Check("the box stays whole on one monitor", o.Selection == new Rect(1920, 680, 600, 400));
        o.PointerMove(new(2600, 500), false); Pump(50);
        Shoot(o, Path.Combine(dir, "8-second-hint.png"), W, H); Collect(o);
        o.TogglePair();
        Check("cancelling the second area keeps the first", o.Selection == new Rect(320, 180, 600, 400) && !o.Paired);
        o.TogglePair(); o.PointerMove(new(2600, 500), false); o.PointerDown(new(2600, 500)); o.PointerUp(new(2600, 500), false);
        Pump(100);
        Check("preview appears as soon as the box is dropped", !o.PreviewArea.IsEmpty);
        Check("a click drops the box", o.Paired && !o.Placing && o.Selection == new Rect(2300, 300, 600, 400));
        o.PointerMove(new(2000, 900), false);
        Check("a dropped box stays put", o.Selection == new Rect(2300, 300, 600, 400));
        Drag(o, new(2600, 500), new(2650, 540));
        Check("a dropped box can be moved", o.Selection == new Rect(2350, 340, 600, 400));
        o.TogglePair();
        o.TogglePair(); Drag(o, new(2300, 300), new(2700, 600));
        Check("pressing and dragging carries the box", o.Paired && !o.Placing && o.Selection == new Rect(2400, 400, 600, 400));
        o.TogglePair();
        o.TogglePair(); Drag(o, new(2100, 250), new(2799, 499), true); Pump(300);
        o.SelectTool(Tool.Box);
        Check("shift draws a second area of any size, although marks exist", o.Paired && o.Selection == new Rect(2100, 250, 700, 250));
        Pump(50);
        Check("toolbars do not overlap with a pair", !o.Panels.Side.IntersectsWith(o.Panels.Bar));
        Shoot(o, Path.Combine(dir, "9-pair.png"), W, H);
        o.SelectTool(Tool.Arrow); Drag(o, new(2150, 450), new(2400, 300));

        settings.Stacked = false;
        void PreviewCheck(string what, bool stacked)
        {
            Pump(250);
            var p = o.PreviewArea; var img = (BitmapSource)o.PreviewSource; var full = o.Compose();
            Check($"preview {what}", !p.IsEmpty && new Rect(0, 0, W, H).Contains(p) && !p.IntersectsWith(o.Panels.Side) && !p.IntersectsWith(o.Panels.Bar)
                && settings.Stacked == stacked && Math.Abs((double)img.PixelWidth / img.PixelHeight - (double)full.PixelWidth / full.PixelHeight) < 0.05);
        }
        PreviewCheck("appears by itself", false); Shoot(o, Path.Combine(dir, "14-preview-side.png"), W, H); Collect(o);
        o.PickJoin(true); PreviewCheck("stacked", true); Shoot(o, Path.Combine(dir, "15-preview-stacked.png"), W, H);
        var before = o.PreviewSource;
        o.SelectTool(Tool.Box); Drag(o, new(2450, 300), new(2700, 450)); PreviewCheck("after a new mark", true);
        Check("preview follows new marks", !ReferenceEquals(before, o.PreviewSource));
        o.Undo();
        o.PickJoin(true);
        Check("choosing the same layout again hides the preview", o.PreviewArea.IsEmpty);
        o.PickJoin(true);
        Check("and once more brings it back", !o.PreviewArea.IsEmpty);
        settings.Stacked = false; var side = o.Compose();
        Check("side by side size", side.PixelWidth == 600 + 22 + 1120 && side.PixelHeight == 400);
        Check("first area is untouched on the left", Same(side, new(0, 0), single, new(0, 0), 600, 400));
        Check("shorter area is enlarged to the bottom right corner", Near(Pixel(side, 1741, 399), Pixel(desk, 2799, 499)));
        settings.Stacked = true; var stacked = o.Compose();
        Check("stacked size", stacked.PixelWidth == 700 && stacked.PixelHeight == 467 + 22 + 250);
        Check("second area is pixel exact below", Same(stacked, new(0, 489), desk, new(2100, 250), 700, 40));
        File.WriteAllBytes(Path.Combine(dir, "10-side.png"), Imaging.ToPng(side));
        File.WriteAllBytes(Path.Combine(dir, "11-stacked.png"), Imaging.ToPng(stacked));

        var text = Imaging.Compose(desk, new Rect(320, 180, 300, 400), []);
        var small = Imaging.Compose(desk, new Rect(320, 380, 200, 300), []);
        var narrow = Imaging.Join(text, small, true);
        Check("300x400 over 200x300 leaves no gap", narrow.PixelWidth == 300 && narrow.PixelHeight == 400 + 22 + 450);
        File.WriteAllBytes(Path.Combine(dir, "12-enlarged.png"), Imaging.ToPng(narrow));
        File.WriteAllBytes(Path.Combine(dir, "13-enlarged-side.png"), Imaging.ToPng(Imaging.Join(text, small, false)));
        var same = Imaging.Join(small, small, false);
        Check("equal areas are not resampled", Same(same, new(0, 0), small, new(0, 0), 200, 300) && Same(same, new(222, 0), small, new(0, 0), 200, 300));
        var strip = Imaging.Join(text, Imaging.Compose(desk, new Rect(320, 180, 500, 20), []), false);
        Check("a thin strip is not blown up without limit", strip.PixelWidth == 300 + 22 + 1250 && strip.PixelHeight == 400);

        o.SelectTool(Tool.Move); o.PointerDown(new(600, 500)); o.PointerUp(new(600, 500), false);
        Check("clicking the other area edits it", o.Paired && o.Selection == new Rect(320, 180, 600, 400));
        Check("order stays as picked", Imaging.ToPng(o.Compose()).SequenceEqual(Imaging.ToPng(stacked)));
        o.TogglePair();
        Check("removing the second area restores the single shot", !o.Paired && Imaging.ToPng(o.Compose()).SequenceEqual(Imaging.ToPng(single)));
        settings.Stacked = false;
        o.Close();

        var big = new OverlayWindow(desk, screen, mons, settings);
        big.Show(); Pump(100);
        big.PointerDown(new(50, 50)); big.PointerUp(new(50, 50), false);
        big.TogglePair(); big.PointerMove(new(2500, 500), false); big.PointerDown(new(2500, 500)); big.PointerUp(new(2500, 500), false);
        Check("a full screen box shrinks to a smaller monitor", big.Selection == new Rect(1920, 0, 1280, H));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        big.PickJoin(true);
        Log.Add($"     full screen preview took {watch.ElapsedMilliseconds} ms");
        Pump(250);
        Check("preview fits with two full screens", !big.PreviewArea.IsEmpty && !big.PreviewArea.IntersectsWith(big.Panels.Bar) && !big.PreviewArea.IntersectsWith(big.Panels.Side));
        Shoot(big, Path.Combine(dir, "16-preview-full.png"), W, H);
        settings.Stacked = false;
        big.Close();
    }

    static void Body(App app, string dir)
    {
        var settings = new Settings();
        app.UseForTest(settings, new History());
        const int W = 1920, H = 1080;
        var screen = new Rect(-12000, -12000, W, H);
        MonitorArea[] mons = [new(screen, new Rect(screen.X, screen.Y, W, H - 48), 1)];
        var desk = Desktop(W, H);

        var o = new OverlayWindow(desk, screen, mons, settings);
        o.Show(); Pump(400);
        Shoot(o, Path.Combine(dir, "1-hint.png"), W, H);
        Collect(o);

        Drag(o, new(320, 180), new(1219, 699));
        Check("selection includes both end pixels", o.Selection == new Rect(320, 180, 900, 520));
        var plain = o.Compose();
        Check("crop size", plain.PixelWidth == 900 && plain.PixelHeight == 520);
        Check("crop is pixel exact", Enumerable.Range(0, 200).All(i => Pixel(plain, i * 4, i * 2).AsSpan(0, 3).SequenceEqual(Pixel(desk, 320 + i * 4, 180 + i * 2).AsSpan(0, 3))));

        o.SelectTool(Tool.Box); Drag(o, new(335, 225), new(760, 265));
        o.SelectTool(Tool.Ellipse); Drag(o, new(800, 220), new(1000, 300));
        o.SelectTool(Tool.Arrow); Drag(o, new(1150, 420), new(900, 330));
        o.SelectTool(Tool.Pen); Drag(o, new(860, 480), new(1180, 500));
        o.SelectTool(Tool.Marker); Drag(o, new(340, 366), new(700, 366));
        o.SelectTool(Tool.Blur); Drag(o, new(560, 430), new(840, 505));
        o.SelectTool(Tool.Number); foreach (var x in new[] { 400, 460, 520 }) { o.PointerDown(new(x, 600)); o.PointerUp(new(x, 600), false); }
        o.SelectTool(Tool.Text); o.PointerDown(new(700, 600)); Pump(80); o.TypeText(T("Buraya dikkat ğüşıöç", "Look here"));
        Pump(300);
        Shoot(o, Path.Combine(dir, "2-editor.png"), W, H);
        var full = o.Compose();
        File.WriteAllBytes(Path.Combine(dir, "3-output.png"), Imaging.ToPng(full));
        Check("blur changed the source text", !Pixel(full, 300, 290).SequenceEqual(Pixel(plain, 300, 290)) || !Pixel(full, 260, 275).SequenceEqual(Pixel(plain, 260, 275)));
        for (int i = 0; i < 10; i++) o.Undo();
        Check("undo everything restores the plain shot", Imaging.ToPng(o.Compose()).SequenceEqual(Imaging.ToPng(plain)));
        for (int i = 0; i < 10; i++) o.Redo();
        Check("redo everything restores all marks", Imaging.ToPng(o.Compose()).SequenceEqual(Imaging.ToPng(full)));
        o.Close();

        var o2 = new OverlayWindow(desk, screen, mons, settings);
        o2.Show(); Pump(200);
        o2.PointerDown(new(50, 50)); o2.PointerUp(new(50, 50), false);
        Check("click selects the whole monitor", o2.Selection == new Rect(0, 0, W, H));
        Pump(300);
        Shoot(o2, Path.Combine(dir, "4-fullscreen-bar.png"), W, H);
        o2.Close();

        PairChecks(dir, settings);

        var places = new OverlayWindow(desk, screen, mons, settings);
        places.Show(); Pump(100);
        int n = 0;
        foreach (var r in new Rect[] { new(5, 5, 40, 40), new(5, 500, 60, 60), new(5, 980, 60, 60), new(900, 500, 40, 40), new(1870, 5, 40, 40), new(1870, 1030, 40, 40), new(0, 300, 1919, 200), new(700, 0, 300, 1079), new(1500, 700, 400, 300) })
        {
            places.PreviewDrag(r.TopLeft, r.BottomRight); places.PointerUp(r.BottomRight, false);
            var (side, bar) = places.Panels; var all = new Rect(0, 0, W, H);
            Check($"toolbars fit and do not overlap #{++n}", !side.IntersectsWith(bar) && all.Contains(side) && all.Contains(bar));
        }
        places.Close();

        var edit = new OverlayWindow(desk, screen, mons, settings, new Rect(500, 300, 600, 400));
        edit.Show(); Pump(200);
        Check("edit opens with the image selected", edit.Selection == new Rect(500, 300, 600, 400));
        edit.TogglePair();
        Check("no second area when editing an old shot", edit.HasSelection && !edit.Paired);
        edit.Close();

        var early = new OverlayWindow(desk, screen, mons, settings, instant: true);
        early.Show(); Pump(200); early.ResumeDrag(new(100, 100), new(299, 249));
        Check("a drag finished before the UI loaded is kept", early.Selection == new Rect(100, 100, 200, 150));
        early.Close();

        var png = Imaging.ToPng(full);
        var t0 = DateTime.Now.AddDays(-1);
        for (int i = 0; i < 13; i++) app.History.Add(png, t0.AddMinutes(i), i % 2 == 0 ? History.SaveShot(png, t0.AddMinutes(i)) : null);
        app.History.Add(Imaging.ToPng(plain), DateTime.Now, null);
        app.History.Add(png, DateTime.Now, null);
        var items = app.History.Items();
        Check("history keeps ten, newest first", items.Count == 10 && items[0].Taken > items[1].Taken);
        Check("history folder is pruned", Directory.GetFiles(Path.Combine(Paths.Data, "history"), "*.png").Length == 10);
        Check("saved files are never pruned", Directory.GetFiles(Paths.Shots).Length == 7);
        Check("same-second names do not collide", items.Select(i => i.FileName).Distinct().Count() == 10);
        var gone = items.First(i => i.SavedPath != null);
        File.Delete(gone.SavedPath!);
        var left = app.History.Items();
        Check("a shot deleted from the folder leaves the panel, the rest stay", left.Count == 9 && left.All(i => i.FileName != gone.FileName) && left.Any(i => i.SavedPath == null));
        app.History.Add(png, DateTime.Now, null);
        Check("its private copy is deleted with the next shot", !File.Exists(app.History.PathOf(gone)) && app.History.Items().Count == 10);
        settings.Size = 7; settings.Save();
        Check("settings round-trip", Settings.Load().Size == 7);
        Check("hotkey text", new Hotkey(System.Windows.Input.ModifierKeys.Alt, System.Windows.Input.Key.D1).ToString() == "Alt + 1");

        foreach (var (w, file) in new (Window, string)[] { (new RecentWindow(app), "5-recent.png"), (new SettingsWindow(app), "6-settings.png"), (new ToastWindow(T("Kaydedildi", "Saved"), "osshot 2026-12-28 12.00.00.png", full, () => { }), "7-toast.png") })
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -12000; w.Top = -12000; w.ShowActivated = false;
            w.Show(); Pump(300); Collect(w);
            Shoot(w, Path.Combine(dir, file), (int)w.ActualWidth, (int)w.ActualHeight);
            w.Close();
        }

        Check("Windows display language decides", Lang.IsTurkish(0x041F) && !Lang.IsTurkish(0x0409) && !Lang.IsTurkish(0x0407));
        File.WriteAllLines(Path.Combine(dir, "texts.txt"), Seen);
        // Internal titles the agent looks windows up by, and the language button itself, are the same in both languages.
        string[] same = ["osshot seçim", "osshot: son görüntüler", "osshot bildirim", "Türkçe"];
        var foreign = Seen.Where(s => !same.Contains(s) && s.Any(c => "çğıöşüÇĞİÖŞÜ".Contains(c))).ToList();
        Check(Lang.Turkish ? "Turkish texts are shown" : "no Turkish text is left in English" + string.Concat(foreign.Select(s => " | " + s)), Lang.Turkish ? foreign.Count > 20 : foreign.Count == 0);
    }
}
