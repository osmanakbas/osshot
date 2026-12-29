using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace osshot;

public enum Tool { Move, Box, Ellipse, Arrow, Pen, Marker, Text, Number, Blur }

/// <summary>One mark on the shot. Coordinates are pixels of the frozen screen image.</summary>
public abstract class Annotation(Color color, double size)
{
    protected Color Color { get; } = color;
    protected double Size { get; } = size;
    protected Pen Stroke(double width, byte alpha = 255) => new(Brush(alpha), width)
    { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
    protected SolidColorBrush Brush(byte alpha = 255) => new(Color.FromArgb(alpha, Color.R, Color.G, Color.B));
    public abstract void Draw(DrawingContext dc, BitmapSource source);
    public virtual bool IsEmpty => false;
}

/// <summary>Marks defined by dragging from one point to another.</summary>
public abstract class DragAnnotation(Color c, double s, Point start) : Annotation(c, s)
{
    public Point Start { get; } = start;
    public Point End { get; private set; } = start;
    protected Rect Area => new(Start, End);
    public override bool IsEmpty => (End - Start).Length < 3;
    public virtual void DragTo(Point p, bool constrain)
    {
        if (constrain)
        {
            var d = p - Start; double m = Math.Max(Math.Abs(d.X), Math.Abs(d.Y));
            p = Start + new Vector(d.X < 0 ? -m : m, d.Y < 0 ? -m : m);
        }
        End = p;
    }
}

public sealed class BoxMark(Color c, double s, Point p) : DragAnnotation(c, s, p)
{
    public override void Draw(DrawingContext dc, BitmapSource _) => dc.DrawRoundedRectangle(null, Stroke(Size), Area, 3, 3);
}

public sealed class EllipseMark(Color c, double s, Point p) : DragAnnotation(c, s, p)
{
    public override void Draw(DrawingContext dc, BitmapSource _)
    { var a = Area; dc.DrawEllipse(null, Stroke(Size), new Point(a.X + a.Width / 2, a.Y + a.Height / 2), a.Width / 2, a.Height / 2); }
}

public sealed class ArrowMark(Color c, double s, Point p) : DragAnnotation(c, s, p)
{
    public override void DragTo(Point p, bool constrain)
    {
        if (constrain)
        {
            var d = p - Start; double step = Math.PI / 4, a = Math.Round(Math.Atan2(d.Y, d.X) / step) * step;
            p = Start + new Vector(Math.Cos(a), Math.Sin(a)) * d.Length;
        }
        base.DragTo(p, false);
    }

    public override void Draw(DrawingContext dc, BitmapSource _)
    {
        var v = End - Start; double len = v.Length;
        if (len < 1) return;
        v /= len;
        var n = new Vector(-v.Y, v.X);
        double head = Math.Min(len, 8 + Size * 3.2), half = head * 0.52, neck = Size * 0.62, tail = Size * 0.25;
        var b = End - v * head; var inner = b + v * head * 0.16; // slightly swept-back head
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(Start + n * tail, true, true);
            x.PolyLineTo([inner + n * neck, b + n * half, End, b - n * half, inner - n * neck, Start - n * tail], true, true);
        }
        dc.DrawGeometry(Brush(), Stroke(1.5), g);
    }
}

public sealed class BlurMark(Point p) : DragAnnotation(Colors.Black, 0, p)
{
    Rect _key; BitmapSource? _cache;
    public override void Draw(DrawingContext dc, BitmapSource source)
    {
        var a = Area;
        var r = new Rect(new Point(Math.Floor(a.Left), Math.Floor(a.Top)), new Point(Math.Ceiling(a.Right), Math.Ceiling(a.Bottom)));
        r.Intersect(new Rect(0, 0, source.PixelWidth, source.PixelHeight));
        if (r.IsEmpty) return;
        if (r != _key) { _cache = Imaging.Mosaic(source, r, 14); _key = r; }
        if (_cache != null) dc.DrawImage(_cache, r);
    }
}

public sealed class StrokeMark(Color c, double s, Point p, bool marker) : Annotation(c, s)
{
    readonly List<Point> _pts = [p];
    public override bool IsEmpty => _pts.Count < 2;
    public void Add(Point p) { if ((p - _pts[^1]).Length >= 1.5) _pts.Add(p); }
    public void StraightTo(Point p) { _pts.RemoveRange(1, _pts.Count - 1); _pts.Add(p); }

    public override void Draw(DrawingContext dc, BitmapSource _)
    {
        if (_pts.Count < 2) return;
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(_pts[0], false, false);
            for (int i = 1; i < _pts.Count - 1; i++) // smooth through midpoints
                x.QuadraticBezierTo(_pts[i], _pts[i] + (_pts[i + 1] - _pts[i]) / 2, true, true);
            x.LineTo(_pts[^1], true, true);
        }
        dc.DrawGeometry(null, marker ? Stroke(10 + Size * 2.5, 0x66) : Stroke(Size), g);
    }
}

public sealed class NumberMark(Color c, double s, Point p, int value) : Annotation(c, s)
{
    public override void Draw(DrawingContext dc, BitmapSource _)
    {
        double r = 10 + Size * 1.4;
        dc.DrawEllipse(Brush(), new Pen(Brushes.White, 2), p, r, r);
        var t = TextMark.Format(value.ToString(), r * 1.15, TextMark.Contrast(Color));
        dc.DrawText(t, new Point(p.X - t.Width / 2, p.Y - t.Height / 2));
    }
}

public sealed class TextMark(Color c, double s, Point p, string text) : Annotation(c, s)
{
    public static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    public static double FontSize(double size) => 12 + size * 2.5;
    public static Brush Contrast(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 170 ? Brushes.Black : Brushes.White;
    public static FormattedText Format(string t, double size, Brush b) =>
        new(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, b, 1);
    public override void Draw(DrawingContext dc, BitmapSource _) => dc.DrawText(Format(text, FontSize(Size), Brush()), p);
}

/// <summary>Draws the marks over the frozen screen, clipped to the selection.</summary>
public sealed class AnnotationLayer : FrameworkElement
{
    public List<Annotation> Items { get; } = [];
    public Annotation? Current { get; set; }
    public BitmapSource? Source { get; set; }
    public Geometry? Area { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        if (Source == null || Area == null) return;
        dc.PushClip(Area);
        foreach (var a in Items) a.Draw(dc, Source);
        Current?.Draw(dc, Source);
        dc.Pop();
    }
}
