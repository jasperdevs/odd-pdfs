namespace OddPdfs.Engine;

public readonly record struct PointD(double X, double Y);

/// <summary>An area. On a page as it is shown, Top is above Bottom and smaller. In a PDF, up is larger.</summary>
public readonly record struct RectD(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public bool IsEmpty => !(Right > Left && Bottom > Top);
    public PointD Middle => new((Left + Right) / 2, (Top + Bottom) / 2);
    public bool Contains(PointD point) => point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;
    public bool Touches(RectD other) => Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;
    public RectD Union(RectD other) => new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    public RectD Intersect(RectD other) => new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
    public RectD Grow(double by) => new(Left - by, Top - by, Right + by, Bottom + by);
    public static RectD Around(PointD a, PointD b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
}

/// <summary>
/// The size of a page as it is shown, in points of 1/72 inch, and how that relates to the coordinates in the file: those
/// count from the lower left corner of a page that may be turned and cut off.
/// </summary>
public sealed record PageShape(double Width, double Height, int Rotation, double BoxLeft, double BoxBottom)
{
    /// <summary>From the file to the page as it is shown, counted from its upper left corner.</summary>
    public PointD ToView(PointD p)
    {
        double x = p.X - BoxLeft, y = p.Y - BoxBottom;
        return Rotation switch
        {
            90 => new(y, x),
            180 => new(Width - x, y),
            270 => new(Width - y, Height - x),
            _ => new(x, Height - y)
        };
    }

    public PointD ToFile(PointD p)
    {
        var (x, y) = Rotation switch
        {
            90 => (p.Y, p.X),
            180 => (Width - p.X, p.Y),
            270 => (Height - p.Y, Width - p.X),
            _ => (p.X, Height - p.Y)
        };
        return new(x + BoxLeft, y + BoxBottom);
    }

    public RectD ToView(RectD r) => RectD.Around(ToView(new PointD(r.Left, r.Top)), ToView(new PointD(r.Right, r.Bottom)));

    /// <summary>In the file, Top is the lower edge and Bottom the upper one: the smaller number comes first.</summary>
    public RectD ToFile(RectD r) => RectD.Around(ToFile(new PointD(r.Left, r.Top)), ToFile(new PointD(r.Right, r.Bottom)));
}
