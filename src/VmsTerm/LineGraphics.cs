namespace VmsTerm;

/// <summary>
/// Zeichnet die DEC-Liniengrafik selbst, damit Rahmen lückenlos über die ganze Zelle laufen
/// (Schriftarten zeichnen diese Zeichen oft zu kurz).
/// </summary>
internal static class LineGraphics
{
    public static bool IsGraphic(char c) => c is
        '─' or '│' or '┌' or '┐' or '└' or '┘' or '├' or '┤' or '┬' or '┴' or '┼' or
        '⎺' or '⎻' or '⎼' or '⎽' or '▒' or '◆';

    public static void Draw(Graphics g, char c, Rectangle r, Color color)
    {
        int lw = Math.Max(1, r.Height / 14);
        int cx = r.X + (r.Width - lw) / 2;
        int cy = r.Y + (r.Height - lw) / 2;
        using var b = new SolidBrush(color);

        void H(int x1, int x2) => g.FillRectangle(b, x1, cy, x2 - x1, lw);
        void V(int y1, int y2) => g.FillRectangle(b, cx, y1, lw, y2 - y1);
        int left = r.Left, right = r.Right, top = r.Top, bottom = r.Bottom;

        switch (c)
        {
            case '─': H(left, right); break;
            case '│': V(top, bottom); break;
            case '┌': H(cx, right); V(cy, bottom); break;
            case '┐': H(left, cx + lw); V(cy, bottom); break;
            case '└': H(cx, right); V(top, cy + lw); break;
            case '┘': H(left, cx + lw); V(top, cy + lw); break;
            case '├': V(top, bottom); H(cx, right); break;
            case '┤': V(top, bottom); H(left, cx + lw); break;
            case '┬': H(left, right); V(cy, bottom); break;
            case '┴': H(left, right); V(top, cy + lw); break;
            case '┼': H(left, right); V(top, bottom); break;
            // Waagerechte Linien in verschiedenen Höhen (Scan 1, 3, 7, 9)
            case '⎺': g.FillRectangle(b, left, top, r.Width, lw); break;
            case '⎻': g.FillRectangle(b, left, top + r.Height / 4, r.Width, lw); break;
            case '⎼': g.FillRectangle(b, left, top + r.Height * 3 / 4, r.Width, lw); break;
            case '⎽': g.FillRectangle(b, left, bottom - lw, r.Width, lw); break;
            case '▒':
                for (int y = top; y < bottom; y++)
                    for (int x = left + ((y - top) & 1); x < right; x += 2)
                        g.FillRectangle(b, x, y, 1, 1);
                break;
            case '◆':
                int w = r.Width * 2 / 3, h = Math.Min(r.Height * 2 / 3, w * 3 / 2);
                int mx = r.X + r.Width / 2, my = r.Y + r.Height / 2;
                g.FillPolygon(b, new[]
                {
                    new Point(mx, my - h / 2), new Point(mx + w / 2, my),
                    new Point(mx, my + h / 2), new Point(mx - w / 2, my),
                });
                break;
        }
    }
}
