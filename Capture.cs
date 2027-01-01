using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using static Style;

sealed class RegionPicker : Form
{
    readonly Bitmap desktop;
    Point? origin;
    Rectangle box;
    public Bitmap? Result { get; private set; }
    public RegionPicker(Bitmap image, Rectangle bounds)
    {
        desktop = image;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        Bounds = bounds;
        Shown += (_, _) => { Bounds = bounds; Activate(); };
        Deactivate += (_, _) => Close();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.DrawImageUnscaled(desktop, 0, 0);
        using var shade = new SolidBrush(Color.FromArgb(95, 0, 0, 0));
        g.FillRectangle(shade, ClientRectangle);
        if (box.Width > 0 && box.Height > 0)
        {
            g.DrawImage(desktop, box, box, GraphicsUnit.Pixel);
            using var line = new Pen(Color.FromArgb(62, 210, 174), this.Unit(2));
            g.DrawRectangle(line, box);
            Hint(g, new Point(box.Left, box.Bottom), $"{box.Width} × {box.Height} px", 162);
        }
        else
        {
            var pt = PointToClient(Cursor.Position);
            Hint(g, pt, "拖动框选区域    ·    Esc 取消", 228);
        }
    }
    void Hint(Graphics g, Point pt, string label, int width)
    {
        var size = new Size(this.Unit(width), this.Unit(36));
        var bounds = Screen.FromPoint(PointToScreen(pt)).WorkingArea;
        var area = RectangleToClient(bounds);
        int x = Math.Clamp(pt.X + this.Unit(10), area.Left, Math.Max(area.Left, area.Right - size.Width));
        int y = pt.Y + this.Unit(12);
        if (y + size.Height > area.Bottom) y = pt.Y - size.Height - this.Unit(10);
        var rect = new Rectangle(new Point(x, y), size);
        g.Round(rect, this.Unit(9), Paper, Line);
        g.Write(label, Normal, Ink, rect, TextFormatFlags.HorizontalCenter);
    }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { Close(); return; }
        origin = e.Location; Capture = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (origin is not Point a) { Invalidate(); return; }
        box = Rectangle.Intersect(ClientRectangle, Rectangle.FromLTRB(Math.Min(e.X, a.X), Math.Min(e.Y, a.Y), Math.Max(e.X, a.X), Math.Max(e.Y, a.Y)));
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (origin == null) return;
        OnMouseMove(e);
        if (box.Width >= 4 && box.Height >= 4) Result = desktop.Clone(box, PixelFormat.Format32bppArgb);
        Close();
    }
}

partial class Desk
{
    bool capturing;
    async void CaptureRegion()
    {
        if (capturing) return;
        capturing = true;
        try
        {
            toolbar?.Close(); panel.Hide();
            await Task.Delay(200);
            var bounds = SystemInformation.VirtualScreen;
            Bitmap? image;
            using (var desktop = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(desktop)) g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                using var picker = new RegionPicker(desktop, bounds);
                picker.ShowDialog();
                image = picker.Result;
            }
            if (image == null) return;
            var seq = Win.GetClipboardSequenceNumber();
            string text = "", status = "";
            var lineSizes = new List<float>();
            try { text = await LocalText(image, lineSizes); }
            catch (Exception) { status = "本地识别失败，请检查 Windows OCR 语言包。仍可使用讯飞公式。"; }
            if (status == "") status = text.Length == 0 ? "未识别到文字，可试用讯飞公式" : "已识别，剪贴板已变化，未自动复制";
            if (text != "" && seq == Win.GetClipboardSequenceNumber())
            {
                try { CopyLayout(text, lineSizes); status = "已复制识别文字"; }
                catch { status = "剪贴板忙，请手动复制"; }
            }
            Results(image, text, status, lineSizes);
        }
        catch (Exception e) { Warn(e.Message); }
        finally { capturing = false; }
    }
    static void CopyLayout(string text, List<float> sizes)
    {
        using var box = Editor();
        box.WordWrap = false;
        box.ForeColor = Color.Black;
        box.Text = text;
        for (int i = 0; i < sizes.Count; i++)
        {
            int offset = box.GetFirstCharIndexFromLine(i);
            if (offset < 0) break;
            int end = box.GetFirstCharIndexFromLine(i + 1);
            box.Select(offset, (end < 0 ? box.TextLength : end) - offset);
            using var font = new Font("Microsoft YaHei UI", sizes[i], sizes[i] > 14 ? FontStyle.Bold : FontStyle.Regular);
            box.SelectionFont = font;
        }
        var data = new DataObject();
        data.SetText(text);
        data.SetData(DataFormats.Rtf, false, box.Rtf);
        Clipboard.SetDataObject(data, true, 4, 50);
    }
    static async Task<string> LocalText(Bitmap image, List<float> sizes)
    {
        var langs = OcrEngine.AvailableRecognizerLanguages;
        var lang = langs.FirstOrDefault(x => x.LanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
        var engine = (lang == null ? null : OcrEngine.TryCreateFromLanguage(lang)) ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? (langs.Count == 0 ? null : OcrEngine.TryCreateFromLanguage(langs[0])) ?? throw new InvalidOperationException();
        double scale = Math.Min(1, (double)OcrEngine.MaxImageDimension / Math.Max(image.Width, image.Height));
        using var input = new Bitmap(image, Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        using var stream = new InMemoryRandomAccessStream();
        using (var buffer = new MemoryStream())
        {
            input.Save(buffer, ImageFormat.Png);
            using var writer = new DataWriter(stream);
            writer.WriteBytes(buffer.ToArray());
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore);
        var result = await engine.RecognizeAsync(bitmap);
        var words = result.Lines.SelectMany(l => l.Words).ToList();
        if (words.Count == 0) return "";
        var height = Math.Max(1, words.Select(w => w.BoundingRect.Height).Order().ElementAt(words.Count / 2));
        var left = words.Min(w => w.BoundingRect.Left);
        var rows = new List<List<OcrWord>>();
        foreach (var w in words.OrderBy(w => w.BoundingRect.Y + w.BoundingRect.Height / 2))
        {
            var b = w.BoundingRect;
            if (rows.Count == 0 || b.Y + b.Height / 2 - rows[^1][0].BoundingRect.Y - rows[^1][0].BoundingRect.Height / 2 > height * .5) rows.Add([]);
            rows[^1].Add(w);
        }
        var lines = new List<string>();
        double bottom = double.MaxValue;
        foreach (var row in rows)
        {
            var line = "";
            double right = left;
            if (row.Min(w => w.BoundingRect.Top) - bottom > height * .88) { lines.Add(""); sizes.Add(11); }
            sizes.Add((float)Math.Clamp(11 * row.Average(w => w.BoundingRect.Height) / height, 9, 22));
            foreach (var word in row.OrderBy(w => w.BoundingRect.Left))
            {
                var gap = (word.BoundingRect.Left - right) / height;
                if (gap > .8) line += new string(' ', Math.Min(120, (int)Math.Round(2.2 * gap)));
                else if (line.Length > 0 && gap > .09 && line[^1] < 128 && word.Text.Length > 0 && word.Text[0] < 128 && !",.;:!?)]}".Contains(word.Text[0])) line += " ";
                line += word.Text;
                right = word.BoundingRect.Right;
            }
            bottom = row.Max(w => w.BoundingRect.Bottom);
            lines.Add(line);
        }
        return string.Join("\r\n", lines);
    }

    static byte[] EncodeFormula(Bitmap image)
    {
        if (Math.Min(image.Width, image.Height) < 15 || Math.Max(image.Width, image.Height) > 4096)
            throw new InvalidDataException("讯飞要求截图每边在 15 至 4096 像素之间。");
        using var ms = new MemoryStream();
        image.Save(ms, ImageFormat.Png);
        if (ms.Length > 3000000) { ms.SetLength(0); image.Save(ms, ImageFormat.Jpeg); }
        return ms.ToArray();
    }
    void Results(Bitmap image, string initial, string message, List<float> sizes)
    {
        var text = Editor(); text.Text = initial;
        var translated = Editor(); translated.ReadOnly = true;
        var f = new ResultWindow(image, text, translated, tools) { Message = message };
        string draft = initial, latexDraft = "";
        string? latex = null;
        bool math = false;
        CancellationTokenSource? translation = null, formula = null;
        void InvalidateTranslation()
        {
            translation?.Cancel(); translation = null;
            translated.Clear(); f.SelectText(false);

        }
        InvalidateTranslation();
        f.SettingsChanged = InvalidateTranslation;
        text.TextChanged += (_, _) => { InvalidateTranslation(); f.Message = "已修改，尚未复制"; };
        var toggle = f.Formula;
        void Switch()
        {
            if (math) latexDraft = text.Text; else draft = text.Text;
            math = !math;
            text.Text = math ? latexDraft : draft;
            f.SourceLabel = math ? "LaTeX" : "原文";
            f.SelectText(false);
            toggle.Text = math ? "返回文字" : "讯飞公式";
            f.Message = math ? "LaTeX" : "本地识别文字";
        }
        f.RunFormula = async () =>
        {
            if (formula != null) { formula.Cancel(); formula = null; toggle.Text = "讯飞公式"; f.Message = "已取消"; return; }
            if (latex != null) { Switch(); return; }
            using var job = formula = new CancellationTokenSource();
            var seq = Win.GetClipboardSequenceNumber();
            try
            {
                toggle.Text = "取消识别"; f.Message = "讯飞识别中…";
                var answer = await Services.Send(Services.Formula(EncodeFormula(image), tools, DateTimeOffset.UtcNow), "讯飞", job.Token);
                if (job.IsCancellationRequested) return;
                latex = latexDraft = answer;
                Switch();
                if (seq == Win.GetClipboardSequenceNumber()) { Clipboard.SetText(answer); f.Message = "已复制 LaTeX"; }
                else f.Message = "剪贴板已变化，请手动复制 LaTeX";
            }
            catch (Exception e) { if (!job.IsCancellationRequested) f.Message = e.Message; }
            finally { if (formula == job) { formula = null; toggle.Text = math ? "返回文字" : "讯飞公式"; } }
        };
        void Copy(string value)
        {
            if (value == "") { f.Message = "没有可复制的内容"; return; }
            Clipboard.SetText(value); f.Message = "已复制";
        }
        f.Item("合并换行", () => text.Text = Services.Merge(text.Text));
        f.Item("去除空格", () => text.Text = Regex.Replace(text.Text, @"[^\S\r\n]", ""));
        f.Item("合并复制", () => Copy(Services.Merge(text.Text)));
        f.Item("还原", () => text.Text = math ? latex! : initial);
        void CopyImage() { Clipboard.SetImage(image); f.Message = "已复制原图"; }
        f.Copy.Click += (_, _) => Guard(() =>
        {
            if (f.ImageOnly) { CopyImage(); return; }
            if (f.IsTranslation) { Copy(translated.Text); return; }
            if (!math && initial != "" && text.Text == initial.Replace("\r\n", "\n"))
            {
                CopyLayout(initial, sizes); f.Message = "已按排版复制";
            }
            else Copy(text.Text);
        });
        f.Item("复制图片", CopyImage);
        f.Translate.Click += async (_, _) =>
        {
            InvalidateTranslation();
            using var job = translation = new CancellationTokenSource();
            var opt = tools with { Engine = f.EngineName, Language = f.Target };
            try
            {
                f.Message = "翻译中…";
                var value = await Services.Send(Services.Translation(text.Text, opt), opt.Engine, job.Token);
                if (job.IsCancellationRequested) return;
                translated.Text = value; f.SelectText(true); f.Message = "已翻译";
            }
            catch (Exception e)
            {
                if (job.IsCancellationRequested) return;
                f.Message = e.Message;
            }
            finally { if (translation == job) translation = null; }
        };
        f.FormClosed += (_, _) => { translation?.Cancel(); formula?.Cancel(); image.Dispose(); };
        f.OpenAtCursor();
    }
}
