// Pieces of the test v2 rail: the drawn icons, the big name card that slides in on hover, the "bring your windows back" note.
using System.Drawing.Drawing2D;

namespace Bmb.App;

/// icons drawn with lines (the same weight and size, centred), so none of them looks bigger or smaller than another
public static class RailIcons
{
    public static void Draw(string key, Graphics g, RectangleF r, Color c)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float k = r.Width / 24f;
        PointF P(float x, float y) => new(r.X + x * k, r.Y + y * k);
        using var pen = new Pen(c, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(c);
        void Line(float x0, float y0, float x1, float y1) => g.DrawLine(pen, P(x0, y0), P(x1, y1));
        void Poly(bool closed, params (float, float)[] pts) { var a = pts.Select(q => P(q.Item1, q.Item2)).ToArray(); if (closed) g.DrawPolygon(pen, a); else g.DrawLines(pen, a); }
        void Circle(float cx, float cy, float rad, bool filled = false) { var q = new RectangleF(r.X + (cx - rad) * k, r.Y + (cy - rad) * k, 2 * rad * k, 2 * rad * k); if (filled) g.FillEllipse(fill, q); else g.DrawEllipse(pen, q); }
        void Dot(float cx, float cy, float rad) => Circle(cx, cy, rad, true);
        switch (key)
        {
            case "2d":        // a race track seen from above
                g.DrawClosedCurve(pen, new[] { P(3.5f, 15), P(7, 6.5f), P(13, 8), P(17, 4.5f), P(21, 9), P(19.5f, 18), P(11, 20) }, 0.55f, FillMode.Winding);
                Dot(7.5f, 14.5f, 1.6f); break;
            case "3d":        // a cube
                Poly(true, (12, 2.5f), (20.5f, 7), (20.5f, 17), (12, 21.5f), (3.5f, 17), (3.5f, 7));
                Poly(false, (3.5f, 7), (12, 12), (20.5f, 7)); Line(12, 12, 12, 21.5f); break;
            case "land":      // mountains
                Poly(false, (2.5f, 20), (9, 7.5f), (14, 15.5f), (16.5f, 11.5f), (21.5f, 20), (2.5f, 20)); break;
            case "surface":   // a texture: tiles
                for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) { var q = new RectangleF(r.X + (3 + i * 6.2f) * k, r.Y + (3 + j * 6.2f) * k, 5.2f * k, 5.2f * k); if ((i + j) % 2 == 0) g.FillRectangle(fill, q); else g.DrawRectangle(pen, q.X, q.Y, q.Width, q.Height); }
                break;
            case "collision": // a warning sign
                Poly(true, (12, 3), (22, 20.5f), (2, 20.5f)); Line(12, 9.5f, 12, 14.5f); Dot(12, 17.6f, 1.2f); break;
            case "ai":        // a path with an arrow
                g.DrawCurve(pen, new[] { P(3, 18), P(8, 8), P(14, 16), P(18, 7) }, 0.5f);
                {   // the arrow head follows the way the line ends (up and to the right)
                    float dx = 18 - 14, dy = 7 - 16, len = MathF.Sqrt(dx * dx + dy * dy); dx /= len; dy /= len;
                    float px = -dy, py = dx;
                    Poly(false, (18 - dx * 5 + px * 3.2f, 7 - dy * 5 + py * 3.2f), (18.8f, 4.6f), (18 - dx * 5 - px * 3.2f, 7 - dy * 5 - py * 3.2f));
                }
                break;
            case "raise":     Poly(false, (4, 19), (12, 6), (20, 19)); Line(12, 6, 12, 19); Line(5, 22, 19, 22); break;
            case "lower":     Poly(false, (4, 6), (12, 19), (20, 6)); Line(12, 19, 12, 6); Line(5, 3, 19, 3); break;
            case "smooth":    g.DrawCurve(pen, new[] { P(2.5f, 9), P(7, 5), P(12, 9), P(17, 13), P(21.5f, 9) }, 0.5f); g.DrawCurve(pen, new[] { P(2.5f, 17), P(7, 13), P(12, 17), P(17, 21), P(21.5f, 17) }, 0.5f); break;
            case "flatten":   Line(3, 17, 21, 17); Poly(false, (6, 17), (6, 9), (18, 9), (18, 17)); break;
            case "noise":     Poly(false, (2.5f, 19), (6, 9), (9, 15), (12, 5), (15, 14), (18, 8), (21.5f, 19)); break;
            case "paint":     Line(5, 19, 15, 9); Poly(true, (15, 9), (19, 5), (20, 8), (17, 11)); Dot(5.5f, 19, 2f); break;
            case "brush":     Circle(12, 12, 8.5f); Circle(12, 12, 2.2f); break;
            case "clear":     Line(5, 5, 19, 19); Line(19, 5, 5, 19); break;
            case "fit":       Poly(false, (3, 9), (3, 3), (9, 3)); Poly(false, (15, 3), (21, 3), (21, 9)); Poly(false, (21, 15), (21, 21), (15, 21)); Poly(false, (9, 21), (3, 21), (3, 15)); break;
            case "play":      Poly(true, (7, 4), (19, 12), (7, 20)); break;
            case "stop":      g.DrawRectangle(pen, r.X + 6 * k, r.Y + 6 * k, 12 * k, 12 * k); break;
            case "topview":   g.DrawRectangle(pen, r.X + 3.5f * k, r.Y + 3.5f * k, 17 * k, 17 * k); Poly(false, (8, 13), (12, 8), (16, 13)); Line(12, 8, 12, 17); break;
            case "size":      Circle(12, 12, 8); Line(12, 12, 20, 12); break;
            case "strength":  Poly(true, (13, 2.5f), (5, 13), (11, 13), (10, 21.5f), (19, 10.5f), (13, 10.5f)); break;
            case "ground":    Poly(false, (2.5f, 20), (9, 8), (14, 16), (16.5f, 12), (21.5f, 20)); Line(2.5f, 20, 21.5f, 20); break;
            case "settings":  // a gear
                Circle(12, 12, 6.2f); Circle(12, 12, 2.4f);
                for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; Line(12 + (float)Math.Cos(a) * 7.4f, 12 + (float)Math.Sin(a) * 7.4f, 12 + (float)Math.Cos(a) * 10, 12 + (float)Math.Sin(a) * 10); }
                break;
            case "light":     // the sun
                Circle(12, 12, 4.2f);
                for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; Line(12 + (float)Math.Cos(a) * 7.4f, 12 + (float)Math.Sin(a) * 7.4f, 12 + (float)Math.Cos(a) * 10, 12 + (float)Math.Sin(a) * 10); }
                break;
            case "car":       // a car from the side
                Poly(false, (2.5f, 16), (2.5f, 11.5f), (6.5f, 10.5f), (9.5f, 6.5f), (16, 6.5f), (19, 10.5f), (21.5f, 11.5f), (21.5f, 16));
                Line(2.5f, 16, 5, 16); Line(9, 16, 15, 16); Line(19, 16, 21.5f, 16);
                Circle(7, 16.5f, 2.4f); Circle(17, 16.5f, 2.4f); break;
            case "skins":     // a paint palette
                g.DrawEllipse(pen, r.X + 2.5f * k, r.Y + 3f * k, 19 * k, 17 * k);
                Dot(8, 10, 1.5f); Dot(12.5f, 7.8f, 1.5f); Dot(17, 10.5f, 1.5f); Dot(8.5f, 15, 1.5f); break;
            case "tweaks":    // sliders
                Line(3, 6, 21, 6); Line(3, 12, 21, 12); Line(3, 18, 21, 18);
                using (var bg = new SolidBrush(Theme.Bg)) { foreach (var (x, y) in new[] { (8f, 6f), (16f, 12f), (10f, 18f) }) { var q = new RectangleF(r.X + (x - 2.8f) * k, r.Y + (y - 2.8f) * k, 5.6f * k, 5.6f * k); g.FillEllipse(bg, q); g.DrawEllipse(pen, q); } }
                break;
            case "music":     // two joined notes
                Line(9, 18, 9, 5); Line(19, 16, 19, 3); Line(9, 5, 19, 3); Line(9, 8, 19, 6);
                using (var fb = new SolidBrush(pen.Color)) { g.FillEllipse(fb, r.X + 3.6f * k, r.Y + 15.4f * k, 5.8f * k, 4.6f * k); g.FillEllipse(fb, r.X + 13.6f * k, r.Y + 13.4f * k, 5.8f * k, 4.6f * k); }
                break;
            case "share":     // up and down arrows
                Line(8, 20, 8, 4.5f); Poly(false, (4, 8.5f), (8, 4.5f), (12, 8.5f));
                Line(16, 4, 16, 19.5f); Poly(false, (12, 15.5f), (16, 19.5f), (20, 15.5f)); break;
            case "windows":   // window panes
                g.DrawRectangle(pen, r.X + 3 * k, r.Y + 3.5f * k, 18 * k, 17 * k);
                Line(9.5f, 3.5f, 9.5f, 20.5f); Line(9.5f, 11, 21, 11); break;
            case "help":
                Circle(12, 12, 9.5f);
                TextRenderer.DrawText(g, "?", new Font("Segoe UI", 15f * k, FontStyle.Bold, GraphicsUnit.Pixel), Rectangle.Round(r), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                break;
        }
    }
}

/// the name card of a rail icon: big letters, slides in from the icon in a blink
public sealed class RailTip : Form
{
    static RailTip? _t;
    string _name = "", _key = "";
    readonly System.Windows.Forms.Timer _tm = new() { Interval = 12 };
    float _a; Point _to;
    static readonly Font NameF = new("Segoe UI Semibold", 12f), KeyF = new("Segoe UI", 9.5f);

    RailTip()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
        BackColor = Theme.Panel2; Opacity = 0;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _tm.Tick += (_, _) =>
        {
            _a = Math.Min(1f, _a + 0.28f);
            float e = 1 - (1 - _a) * (1 - _a);
            Opacity = e; Location = new Point(_to.X - (int)(12 * (1 - e)), _to.Y);
            if (_a >= 1f) _tm.Stop();
        };
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020; return c; } }

    public static void ShowFor(Control at, string name, string? key)
    {
        _t ??= new RailTip();
        var t = _t;
        t._name = Lang.T(name); t._key = key ?? "";
        int w = TextRenderer.MeasureText(t._name, NameF, new Size(999, 60), TextFormatFlags.NoPadding).Width + 30;
        if (t._key != "") w += TextRenderer.MeasureText(t._key, KeyF, new Size(999, 60), TextFormatFlags.NoPadding).Width + 26;
        t.Size = new Size(w, 38);
        using (var p = Look.RoundPath(new RectangleF(0, 0, t.Width, t.Height), 10)) t.Region = new Region(p);
        var sp = at.PointToScreen(new Point(at.Width + 4, at.Height / 2 - 19));
        t._to = sp; t._a = 0; t.Opacity = 0; t.Location = new Point(sp.X - 12, sp.Y);
        if (!t.Visible) t.Show();
        t.Invalidate(); t._tm.Start();
    }

    public static void HideNow() { if (_t != null) { _t._tm.Stop(); _t.Opacity = 0; _t.Hide(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Panel2);
        using (var pen = new Pen(Theme.GlassHi, 2f)) using (var p = Look.RoundPath(new RectangleF(1, 1, Width - 2, Height - 2), 10)) g.DrawPath(pen, p);
        int x = 15;
        int nw = TextRenderer.MeasureText(_name, NameF, new Size(999, 60), TextFormatFlags.NoPadding).Width;
        TextRenderer.DrawText(g, _name, NameF, new Rectangle(x, 0, nw + 4, Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        if (_key != "")
        {
            int kw = TextRenderer.MeasureText(_key, KeyF, new Size(999, 60), TextFormatFlags.NoPadding).Width + 14;
            var cap = new RectangleF(x + nw + 10, (Height - 22) / 2f, kw, 22);
            using (var b = new SolidBrush(Color.FromArgb(120, 5, 11, 20))) using (var p = Look.RoundPath(cap, 6)) g.FillPath(b, p);
            TextRenderer.DrawText(g, _key, KeyF, Rectangle.Round(cap), Theme.Orange, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

/// a note next to the Windows button: "your closed windows come back from here"
public sealed class V2Toast : Form
{
    static V2Toast? _t;
    readonly System.Windows.Forms.Timer _life = new() { Interval = 7500 }, _fade = new() { Interval = 15 };
    float _a;
    string _l1 = "", _l2 = "";
    static readonly Font F1 = new("Segoe UI Semibold", 11f), F2 = new("Segoe UI", 9.5f);

    V2Toast()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
        BackColor = Theme.Panel2; Opacity = 0; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _life.Tick += (_, _) => { _life.Stop(); HideNow(); };
        _fade.Tick += (_, _) => { _a = Math.Min(1, _a + 0.12f); Opacity = _a; if (_a >= 1) _fade.Stop(); };
        Click += (_, _) => HideNow();
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x00000080; return c; } }

    public static void ShowNear(Control at, string line1, string line2)
    {
        _t ??= new V2Toast();
        var t = _t; t._l1 = Lang.T(line1); t._l2 = Lang.T(line2);
        int w = Math.Max(TextRenderer.MeasureText(t._l1, F1, new Size(999, 60), TextFormatFlags.NoPadding).Width, TextRenderer.MeasureText(t._l2, F2, new Size(999, 60), TextFormatFlags.NoPadding).Width) + 52;
        t.Size = new Size(w, 62);
        using (var p = Look.RoundPath(new RectangleF(0, 0, t.Width, t.Height), 12)) t.Region = new Region(p);
        t.Location = at.PointToScreen(new Point(at.Width + 10, at.Height / 2 - 31));
        t._a = 0; t.Opacity = 0; if (!t.Visible) t.Show();
        t.Invalidate(); t._fade.Start(); t._life.Stop(); t._life.Start();
    }

    public static void HideNow() { if (_t != null) { _t._fade.Stop(); _t._life.Stop(); _t.Opacity = 0; _t.Hide(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Panel2);
        using (var pen = new Pen(Theme.Orange, 2f)) using (var p = Look.RoundPath(new RectangleF(1, 1, Width - 2, Height - 2), 12)) g.DrawPath(pen, p);
        using (var b = new SolidBrush(Theme.Orange)) g.FillPolygon(b, new[] { new PointF(14, 31), new PointF(24, 24), new PointF(24, 38) });
        TextRenderer.DrawText(g, _l1, F1, new Rectangle(34, 8, Width - 40, 24), Color.White, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, _l2, F2, new Rectangle(34, 33, Width - 40, 22), Color.FromArgb(170, 192, 218), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}
