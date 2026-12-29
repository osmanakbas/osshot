using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GDI = System.Drawing;

namespace osshot;

public static class Imaging
{
    /// <summary>Copies a region of the real screen (physical pixels).</summary>
    public static BitmapSource CaptureScreen(Rect r)
    {
        int w = (int)r.Width, h = (int)r.Height;
        using var bmp = new GDI.Bitmap(w, h, GDI.Imaging.PixelFormat.Format32bppRgb);
        using (var g = GDI.Graphics.FromImage(bmp))
            g.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, new GDI.Size(w, h));
        var data = bmp.LockBits(new GDI.Rectangle(0, 0, w, h), GDI.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
        try
        {
            var src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * h, data.Stride);
            src.Freeze();
            return src;
        }
        finally { bmp.UnlockBits(data); }
    }

    public static BitmapSource Draw(int w, int h, Action<DrawingContext> draw, BitmapScalingMode scaling = BitmapScalingMode.NearestNeighbor)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, scaling);
        using (var dc = v.RenderOpen()) draw(dc);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(v);
        rtb.Freeze();
        return rtb;
    }

    /// <summary>Crops the frozen screen and burns the annotations in, pixel for pixel.</summary>
    public static BitmapSource Compose(BitmapSource source, Rect area, IEnumerable<Annotation> items)
    {
        var flat = Draw((int)area.Width, (int)area.Height, dc =>
        {
            dc.PushTransform(new TranslateTransform(-area.X, -area.Y));
            dc.DrawImage(source, new Rect(0, 0, source.PixelWidth, source.PixelHeight));
            foreach (var a in items) a.Draw(dc, source);
            dc.Pop();
        });
        var opaque = new FormatConvertedBitmap(flat, PixelFormats.Bgr24, null, 0);
        opaque.Freeze();
        return opaque;
    }

    /// <summary>Beyond this, enlarging makes text mushy and a thin strip would blow up the whole image; the rest stays white.</summary>
    const double MaxEnlarge = 2.5;

    /// <summary>Enlarges in proportion so the height (or width) reaches the target. The larger shot is returned as it is.</summary>
    static BitmapSource Match(BitmapSource b, int target, bool width)
    {
        double f = Math.Min(MaxEnlarge, (double)target / (width ? b.PixelWidth : b.PixelHeight));
        if (f <= 1) return b;
        int w = (int)Math.Round(b.PixelWidth * f), h = (int)Math.Round(b.PixelHeight * f);
        return Draw(w, h, dc => dc.DrawImage(b, new Rect(0, 0, w, h)), BitmapScalingMode.HighQuality);
    }

    /// <summary>Joins two shots with a thin divider between them, enlarging the smaller one to the same height (side by side) or width (stacked).</summary>
    public static BitmapSource Join(BitmapSource first, BitmapSource second, bool stacked)
    {
        const int gap = 22, line = 2;
        int target = stacked ? Math.Max(first.PixelWidth, second.PixelWidth) : Math.Max(first.PixelHeight, second.PixelHeight);
        first = Match(first, target, stacked); second = Match(second, target, stacked);
        int w1 = first.PixelWidth, h1 = first.PixelHeight, w2 = second.PixelWidth, h2 = second.PixelHeight;
        int w = stacked ? Math.Max(w1, w2) : w1 + gap + w2, h = stacked ? h1 + gap + h2 : Math.Max(h1, h2);
        var flat = Draw(w, h, dc =>
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
            const int inset = (gap - line) / 2;
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xC4, 0xC8, 0xCF)), null, stacked ? new Rect(0, h1 + inset, w, line) : new Rect(w1 + inset, 0, line, h));
            dc.DrawImage(first, new Rect(0, 0, w1, h1));
            dc.DrawImage(second, stacked ? new Rect(0, h1 + gap, w2, h2) : new Rect(w1 + gap, 0, w2, h2));
        });
        var opaque = new FormatConvertedBitmap(flat, PixelFormats.Bgr24, null, 0);
        opaque.Freeze();
        return opaque;
    }

    /// <summary>Averages blocks of the original pixels, so the hidden content is not recoverable by sharpening.</summary>
    public static BitmapSource? Mosaic(BitmapSource src, Rect area, int block)
    {
        area.Intersect(new Rect(0, 0, src.PixelWidth, src.PixelHeight));
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return null;
        int w = (int)area.Width, h = (int)area.Height, stride = w * 4;
        var px = new byte[stride * h];
        src.CopyPixels(new Int32Rect((int)area.X, (int)area.Y, w, h), px, stride, 0);
        for (int by = 0; by < h; by += block)
        for (int bx = 0; bx < w; bx += block)
        {
            int ex = Math.Min(bx + block, w), ey = Math.Min(by + block, h), n = (ex - bx) * (ey - by), b = 0, g = 0, r = 0;
            for (int y = by; y < ey; y++) for (int x = bx; x < ex; x++) { int i = y * stride + x * 4; b += px[i]; g += px[i + 1]; r += px[i + 2]; }
            for (int y = by; y < ey; y++) for (int x = bx; x < ex; x++)
            { int i = y * stride + x * 4; px[i] = (byte)(b / n); px[i + 1] = (byte)(g / n); px[i + 2] = (byte)(r / n); px[i + 3] = 255; }
        }
        var res = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, stride);
        res.Freeze();
        return res;
    }

    public static byte[] ToPng(BitmapSource b)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    public static BitmapSource Load(string path, int decodeWidth = 0)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        if (decodeWidth > 0) b.DecodePixelWidth = decodeWidth;
        b.UriSource = new Uri(path);
        b.EndInit();
        b.Freeze();
        return b;
    }

    /// <summary>Puts the image on the clipboard as a bitmap and as PNG. False if another program holds the clipboard.</summary>
    public static bool Copy(BitmapSource b)
    {
        var data = new DataObject();
        data.SetImage(b);
        data.SetData("PNG", new MemoryStream(ToPng(b)), false);
        for (int i = 0; i < 4; i++)
        {
            try { Clipboard.SetDataObject(data, true); return true; }
            catch (COMException) { Thread.Sleep(60); }
        }
        return false;
    }
}
