// The SIMPLE layout (for new users): the tabs are round icons on a rail at the left (like Discord's server list),
// each tab has one short tool row with only the main tools, Save / Play / Build sit at the bottom right.
// The ADVANCED layout is the full one (every option). The switch is on the rail and in the ⚙ menu; it is remembered.
using System.Drawing.Drawing2D;
using Bmb.Core;

namespace Bmb.App;

/// one round icon on the rail: a circle, a rounded square when chosen or under the mouse, a small white bar on its left
/// (test v2: a drawn icon, centred, the open one in orange, a soft hover animation, a big name card that slides in)
public sealed class RailButton : Control
{
    readonly Func<bool> _on;
    bool _hover;
    public Color? Accent;                 // the colour of the open tab (default: blue; test v2: orange)
    public Action<Graphics, RectangleF, Color>? IconDraw;    // test v2: the icon is drawn, not a font symbol
    public string? TipName, TipKey;       // test v2: the name card
    float _h;                             // hover amount 0..1
    DateTime _pulse = DateTime.MinValue;
    readonly System.Windows.Forms.Timer _tm = new() { Interval = 15 };
    public RailButton(string icon, Func<bool> on, Action click)
    {
        Text = icon; _on = on;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(64, 50); Margin = new Padding(0, 2, 0, 2); Cursor = Cursors.Hand; BackColor = Theme.Bg;
        Font = new Font("Segoe UI Symbol", 15f);
        MouseEnter += (_, _) => { _hover = true; _tm.Start(); Invalidate(); if (TipName != null) RailTip.ShowFor(this, TipName, TipKey); };
        MouseLeave += (_, _) => { _hover = false; _tm.Start(); Invalidate(); if (TipName != null) RailTip.HideNow(); };
        Click += (_, _) => { if (TipName != null) RailTip.HideNow(); click(); };
        _tm.Tick += (_, _) =>
        {
            float t = _hover ? 1f : 0f; _h += (t - _h) * 0.35f;
            if (Math.Abs(t - _h) < 0.02f) _h = t;
            Invalidate();
            if (_h == t && DateTime.Now > _pulse) _tm.Stop();
        };
        Disposed += (_, _) => _tm.Dispose();
    }

    int _glow;
    /// test v2 Windows button: how many windows are closed - the more, the stronger the orange glow
    public int Glow { get => _glow; set { if (_glow != value) { _glow = value; Invalidate(); } } }

    /// the button flashes orange for a moment (the "bring back a window" hint)
    public void Pulse() { _pulse = DateTime.Now.AddSeconds(2.4); _tm.Start(); }

    static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        bool on = _on();
        const int s = 44;
        bool v2 = IconDraw != null;
        var r = new RectangleF((Width - s) / 2f + (v2 ? 0 : 3), (Height - s) / 2f, s, s);
        var acc = Accent ?? Theme.Blue;
        if (v2)
        {
            float rad = on ? 14 : 22 - 8 * _h;
            Color fill = on ? Mix(acc, Color.White, 0.08f * _h) : Mix(Theme.Panel2, Theme.GlassHi, _h);
            if (_glow > 0)
            {
                // a soft light around the button (feathered, no hard rings): wider and brighter with every closed window
                int n = Math.Min(_glow, 3);
                float reach = 3f + 1.3f * n;                          // at most ~7 px: it stays inside the button's box
                const int steps = 10;
                for (int k = steps; k >= 1; k--)
                {
                    float d = reach * k / steps;
                    using var soft = new SolidBrush(Color.FromArgb(7 + 5 * n, Theme.Orange));
                    using var sp = Look.RoundPath(RectangleF.Inflate(r, d, d), rad + d); g.FillPath(soft, sp);
                }
                fill = Mix(fill, Color.FromArgb(120, 66, 30), 0.2f + 0.2f * n);
            }
            if (_pulse > DateTime.Now)
            {
                double ph = (Math.Sin(DateTime.Now.Ticks / 1.5e6) + 1) / 2;
                using var ring = new Pen(Color.FromArgb((int)(90 + 150 * ph), Theme.Orange), 2.5f);
                using var rp = Look.RoundPath(RectangleF.Inflate(r, 3, 3), 18); g.DrawPath(ring, rp);
            }
            using (var bg = new SolidBrush(fill)) { using var p = Look.RoundPath(r, rad); g.FillPath(bg, p); }
        }
        else using (var bg = new SolidBrush(on ? acc : _hover ? Theme.GlassHi : Theme.Panel2))
        {
            if (on || _hover) { using var p = Look.RoundPath(r, 14); g.FillPath(bg, p); }
            else g.FillEllipse(bg, r);
        }
        if (on || _hover)
        {
            float h = on ? 32 : v2 ? 14 + 6 * _h : 14;
            using var pill = Look.RoundPath(new RectangleF(-4, (Height - h) / 2f, 8, h), 3);
            using var w = new SolidBrush(Color.White); g.FillPath(w, pill);
        }
        if (v2)
        {
            var col = on ? Color.White : Mix(Color.FromArgb(170, 192, 218), Color.White, _h);
            if (_glow > 0 && !on) col = Mix(col, Color.FromArgb(255, 184, 110), 0.4f + 0.2f * Math.Min(_glow, 3));
            IconDraw!(g, new RectangleF(r.X + (s - 24) / 2f, r.Y + (s - 24) / 2f, 24, 24), col);
        }
        else TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), on ? Color.White : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

public sealed partial class MainForm
{
    // The window has two layouts, both with the same windows (DockUi.cs: ✕ close, minimise, maximise, drag to dock / float):
    //   Classic = the tabs on top (TestV1.cs), Modern = an icon rail at the left (TestV2.cs). Both are built on the base tool bars
    //   below (the old "Advanced" layout, no longer a choice of its own).
    Dictionary<string, Control> _advBars = null!;
    Panel _bottom = null!; Control _langBar = null!;
    static string LayoutModeFile => Path.Combine(Paths.Data, "layout_mode.txt");

    void MakeLayouts()
    {
        _advBars = _bars;
        MakeV1();
        // the saved choice: "testv2" = Modern, anything else (or nothing) = Classic. The robot test picks Modern with BMB_TESTV2=1
        bool modern = false;
        if (_test) modern = Environment.GetEnvironmentVariable("BMB_TESTV2") == "1";
        else try { if (File.Exists(LayoutModeFile)) modern = File.ReadAllText(LayoutModeFile).Trim() == "testv2"; } catch (IOException) { }
        LayoutBase(false);
        SetLayout(modern, false);
    }

    /// the base under both layouts: the base tool bars, the top bar with the tabs, nothing of a layout attached
    void LayoutBase(bool show)
    {
        if (TestV2) V2Detach();
        TestV1 = false;
        SuspendLayout();
        foreach (var c in _advBars.Values) c.Visible = false;
        if (_v1Bar != null) { _v1Bar.Visible = false; _v1Empty!.Visible = false; _v1LandBar!.Visible = false; }
        _bars = _advBars;
        _topPanel.Visible = true;
        _langBar.Visible = true;
        _topRight.Parent = _topPanel;
        _topRight.Dock = DockStyle.Right;
        _topRight.Padding = new Padding(0, 4, 6, 0);
        _bottom.Height = 30;
        foreach (var (k, b) in _brushBtns) b.Checked = k == Map2.BrushKey;
        foreach (var (k, b) in _landBtns) b.Checked = k == V3.LandTool;
        ResumeLayout(true);
        V1Refresh();
        if (show) ShowTab(Mode);
    }

    /// the two choices of ⚙ / Layout (one list for every menu that offers them)
    void LayoutItems(ToolStripItemCollection items)
    {
        DarkMenu.Item(items, "Classic layout  (tabs on top)", () => SetLayout(false)).Checked = TestV2 && !Modern;
        DarkMenu.Item(items, "Modern layout  (icon rail at the left)", () => SetLayout(true)).Checked = TestV2 && Modern;
    }

    void RailRefresh() { foreach (var b in _v2RailBtns) b.Invalidate(); V1TopRefresh(); }
}
