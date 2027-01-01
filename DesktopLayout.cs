using System.Drawing;

readonly record struct SettingsLayout(int W, int H)
{
    public const int Rows = 5;
    public int Step => Math.Clamp((H - 196) / Rows, 38, 52);
    public Rectangle Tab(int i) => new(14 + i * 104, 12, 100, 34);
    public Rectangle Sheet => new(14, 58, W - 28, H - 122);
    public Rectangle Label(int i) => new(30, 66 + i * Step, 108, 36);
    public Rectangle Field(int i) => new(140, 66 + i * Step, W - 170, 36);
    public Rectangle Note => new(30, 66 + Step * Rows, W - 60, H - 134 - Step * Rows);
    public Rectangle Cancel => new(W - 196, H - 50, 80, 36);
    public Rectangle Save => new(W - 108, H - 50, 94, 36);
}
readonly record struct BrowserLayout(int AvailableWidth, int AvailableHeight)
{
    public int W => Math.Clamp(AvailableWidth - 24, 360, 908);
    public int Rows => Math.Clamp((AvailableHeight - 192) / 66, 1, 7);
    public int H => Rows * 66 + 172;
    public bool Narrow => W < 676;
    public int Column => Narrow ? W - 28 : Math.Clamp((int)(W * .43), 302, 392);
    public Rectangle Search => new(W < 500 ? 12 : 210, 14, W - (W < 500 ? 74 : 272), 38);
    public Rectangle Close => new(W - 50, 15, 36, 36);
    public Rectangle List => new(14, 108, Column, Rows * 66);
    public Rectangle Preview => Rectangle.FromLTRB(Narrow ? 14 : Column + 40, Narrow ? 108 : 64, W - 14, H - 64);
    public Rectangle Tab(int i)
    {
        int step = (Column - (Narrow ? 54 : 0)) / 6;
        return new(14 + i * step, 64, step - 2, 32);
    }
    public Rectangle Toggle => new(W - 66, 64, 52, 32);
    public Rectangle Paste => new(W - (W < 500 ? 100 : 132), H - 50, W < 500 ? 86 : 118, 36);
    public Rectangle Plain => new(Paste.Left - (W < 500 ? 62 : 86), H - 50, W < 500 ? 60 : 82, 36);
    public Rectangle Copy => new(Plain.Left - (W < 500 ? 48 : 64), H - 50, W < 500 ? 46 : 60, 36);
}
readonly record struct NoticeLayout(int AreaWidth, int AreaHeight, bool Multi, bool Expanded)
{
    public int W => Math.Clamp(AreaWidth - 24, 340, 484);
    public int Rows => Math.Clamp((AreaHeight - 164) / 56, 1, 4);
    public int H => Expanded ? 136 + Rows * 56 : Multi ? 124 : 82;
    public Rectangle Inbox => new(12, 124, W - 24, Rows * 56);
    public Rectangle Jump => W < 430 ? new(W - 138, 12, 52, 32) : new(W - 176, 12, 88, 32);
    public Rectangle Refresh => new(166, 80, W - 268, 32);
}
