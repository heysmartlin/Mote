using System.Drawing;

// All measurements are logical pixels. Convert edges only once at the window DPI.
readonly record struct ResultLayout(int Width, int Height, bool Preview)
{
    public bool Compact => Width < 500;
    public bool Split => Preview && Width >= 650;
    public int Margin => Compact ? 10 : 16;
    public int LeftWidth => Split ? Math.Clamp(Width / 3, 208, 380) : 0;
    public int Top => Compact || Height < 300 ? 48 : 54;
    public int Bottom => Height - 84;
    public Rectangle Image => new(Margin, Top, Split ? LeftWidth : Width - Margin * 2, Bottom - Top);
    public Rectangle Body => Rectangle.FromLTRB(Margin + (Split ? LeftWidth + 12 : 0), Top, Width - Margin, Bottom);
    public Rectangle Source => new(Margin, 10, 62, 30);
    public Rectangle Translation => new(Margin + 64, 10, 52, 30);
    public Rectangle Original => new(Margin + 118, 10, 54, 30);
    public Rectangle Pin => new(Width - Margin - 36, 10, 36, 30);
    public Rectangle More => new(Pin.Left - 78, 10, 74, 30);
    public Rectangle Formula => new(More.Left - 88, 10, 86, 30);
    public Rectangle Engine => new(Margin, Bottom + 10, Compact ? 92 : 152, 34);
    public Rectangle Language => new(Engine.Right + 4, Bottom + 10, Compact ? 88 : 114, 34);
    public Rectangle Translate => new(Language.Right + 6, Bottom + 10, Compact ? 52 : 72, 34);
    public Rectangle Copy => new(Width - Margin - (Compact ? 86 : 110), Bottom + 10, Compact ? 86 : 110, 34);
    public Rectangle Status => new(Margin, Height - 34, Width - 2 * Margin, 28);
}
