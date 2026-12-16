namespace VmsTerm.Core.Terminal;

/// <summary>Zeichenattribute einer Zelle (SGR plus DECSCA-Schutz).</summary>
[Flags]
public enum CellFlags : byte
{
    None = 0,
    Bold = 1,
    Underline = 2,
    Blink = 4,
    Reverse = 8,
    Invisible = 16,
    Protected = 32,
}

/// <summary>Zeilenattribut (DECDWL / DECDHL).</summary>
public enum LineSize : byte
{
    Normal,
    DoubleWidth,
    DoubleHeightTop,
    DoubleHeightBottom,
}

/// <summary>Attribute inklusive Farbe. Farbe 255 = Standardfarbe.</summary>
public readonly record struct CellAttr(CellFlags Flags, byte Fg, byte Bg)
{
    public const byte DefaultColor = 255;
    public static readonly CellAttr Default = new(CellFlags.None, DefaultColor, DefaultColor);

    public bool Has(CellFlags f) => (Flags & f) != 0;
    public CellAttr With(CellFlags f, bool on) => this with { Flags = on ? Flags | f : Flags & ~f };
}

public struct Cell
{
    public char Ch;
    public CellAttr Attr;

    public Cell(char ch, CellAttr attr) { Ch = ch; Attr = attr; }

    public static Cell Blank(CellAttr attr) =>
        // Löschen übernimmt nur die Hintergrundfarbe, keine Schrift-Attribute.
        new(' ', new CellAttr(CellFlags.None, CellAttr.DefaultColor, attr.Bg));

    public static readonly Cell Empty = new(' ', CellAttr.Default);
}

public sealed class Line
{
    public Cell[] Cells;
    public LineSize Size;
    /// <summary>True, wenn die Zeile durch automatischen Umbruch in die nächste übergeht.</summary>
    public bool Wrapped;

    public Line(int cols)
    {
        Cells = new Cell[cols];
        Clear(CellAttr.Default);
    }

    public void Clear(CellAttr attr)
    {
        var b = Cell.Blank(attr);
        Array.Fill(Cells, b);
        Size = LineSize.Normal;
        Wrapped = false;
    }

    public void Resize(int cols)
    {
        if (cols == Cells.Length) return;
        var n = new Cell[cols];
        Array.Fill(n, Cell.Empty);
        Array.Copy(Cells, n, Math.Min(cols, Cells.Length));
        Cells = n;
    }

    public Line Clone()
    {
        var l = new Line(0) { Cells = (Cell[])Cells.Clone(), Size = Size, Wrapped = Wrapped };
        return l;
    }

    public string GetText(int from = 0, int to = -1)
    {
        if (to < 0 || to > Cells.Length) to = Cells.Length;
        if (from >= to) return string.Empty;
        var chars = new char[to - from];
        for (int i = from; i < to; i++) chars[i - from] = Cells[i].Ch;
        return new string(chars);
    }
}
