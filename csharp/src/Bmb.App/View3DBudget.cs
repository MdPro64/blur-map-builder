// The 3D tab's triangle budget window: how much of the map's ground-model room is used (road, painted surfaces, hills / ramps / bumps),
// how many triangles that is, how many big-object places are left - drawn as a ring and two bars.
using Bmb.Core;

namespace Bmb.App;

/// numbers for the budget window (filled when the 3D scene is built)
public sealed class BudgetData
{
    public int Cap = Terrain.ModelCap, RoadModels, SurfModels, LandModels, Ramps, Bumps, Hills;
    public long RoadTris, SurfTris, LandTris;
    public int PlacesCap = 144, PlacesFree = 144;
    public int Seen;                                    // triangles the 3D view draws right now (not a game limit)
    public int Used => RoadModels + SurfModels + LandModels;
    public long TriUsed => RoadTris + SurfTris + LandTris;
    public long TriCap => (long)Cap * (Terrain.MaxStrip - 2);
}

public sealed class BudgetChart : Control
{
    BudgetData _d = new();
    bool _folded;
    const int Full = 236, Folded = 30;
    public const int DockedHeight = 212;
    bool _inDock;
    /// in a dock window: no title of its own and no folding (the window has both)
    public bool Docked
    {
        get => _inDock;
        set { _inDock = value; _folded = false; Dock = value ? DockStyle.Fill : DockStyle.Bottom; if (!value) Height = Full; Invalidate(); }
    }

    public BudgetChart()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Bottom; Height = Full; BackColor = Theme.Panel; Cursor = Cursors.Default;
        MouseDown += (_, e) => { if (!_inDock && e.Y < Folded) { _folded = !_folded; Height = _folded ? Folded : Full; Invalidate(); } };
        Look.Tip(this, "Triangle budget of this map. Click the title to fold it. The game keeps 64 ground models per map (road, painted surfaces, ramps, bumps and hills share them); one model holds up to about 3,600 triangles");
    }

    public void Set(BudgetData d) { _d = d; Invalidate(); }

    static string N(long v) => v.ToString("N0");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Panel);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (!_inDock)
        {
            using (var sep = new Pen(Theme.Glass)) g.DrawLine(sep, 0, 0, Width, 0);
            using (var hb = new SolidBrush(Theme.Head)) g.DrawString((_folded ? "▸ " : "▾ ") + Lang.T("TRIANGLE BUDGET"), Theme.Bold, hb, 8, 6);
            if (_folded) return;
        }
        else g.TranslateTransform(0, -24);
        var d = _d;
        using var txt = new SolidBrush(Theme.Text); using var dim = new SolidBrush(Color.FromArgb(150, 168, 184));
        using var small = new Font("Segoe UI", 8f); using var big = new Font("Segoe UI", 11f, FontStyle.Bold); using var mid = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        // the ring: ground models used by road / surfaces / landscape, the rest free
        var ring = new Rectangle(14, 34, 92, 92);
        var parts = new[] { (d.RoadModels, Theme.Blue, "Road"), (d.SurfModels, Theme.Warn, "Painted surfaces"), (d.LandModels, Theme.Good, "Ramps, bumps, hills") };
        int free = Math.Max(0, d.Cap - d.Used);
        using (var back = new Pen(Theme.Glass, 15)) g.DrawEllipse(back, Rectangle.Inflate(ring, -8, -8));
        float a0 = -90; int total = Math.Max(d.Cap, d.Used);
        foreach (var (n, col, _) in parts)
        {
            if (n <= 0) continue;
            float sw = 360f * n / total;
            using var p = new Pen(col, 15) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
            g.DrawArc(p, Rectangle.Inflate(ring, -8, -8), a0, Math.Max(1f, sw - 1.5f)); a0 += sw;
        }
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString($"{d.Used}", big, txt, new RectangleF(ring.X, ring.Y + 22, ring.Width, 24), sf);
        g.DrawString(Lang.T("of") + $" {d.Cap}", small, dim, new RectangleF(ring.X, ring.Y + 44, ring.Width, 18), sf);
        // legend
        int x = 120, y = 40;
        void Row(Color c, string name, string val)
        {
            using (var b = new SolidBrush(c)) g.FillRoundedRect(b, new Rectangle(x, y + 3, 10, 10), 3);
            g.DrawString(Lang.T(name), small, txt, x + 15, y);
            var vs = g.MeasureString(val, small); g.DrawString(val, mid, txt, Width - 10 - vs.Width, y - 1);
            y += 21;
        }
        foreach (var (n, col, name) in parts) Row(col, name, $"{n}");
        Row(Theme.Glass, "Free models", $"{free}");
        // triangles
        int by = 140;
        void Bar(string title, string val, double frac, Color col)
        {
            g.DrawString(Lang.T(title), small, dim, 10, by);
            var vs = g.MeasureString(val, small); g.DrawString(val, mid, txt, Width - 10 - vs.Width, by - 1);
            var r = new Rectangle(10, by + 20, Width - 20, 9);
            using (var b = new SolidBrush(Theme.Glass)) g.FillRoundedRect(b, r, 4);
            int w = (int)Math.Round(r.Width * Math.Clamp(frac, 0, 1));
            if (w > 0) using (var b = new SolidBrush(frac > 0.9 ? Theme.Bad : frac > 0.7 ? Theme.Warn : col)) g.FillRoundedRect(b, new Rectangle(r.X, r.Y, Math.Max(w, 6), r.Height), 4);
            by += 40;
        }
        Bar("Ground triangles used", $"{N(d.TriUsed)} / {N(d.TriCap)}", d.TriCap > 0 ? (double)d.TriUsed / d.TriCap : 0, Theme.Blue);
        Bar("Big-object places used", $"{d.PlacesCap - d.PlacesFree} / {d.PlacesCap}", d.PlacesCap > 0 ? (double)(d.PlacesCap - d.PlacesFree) / d.PlacesCap : 0, Theme.Good);
        g.DrawString(Lang.T("Left") + $": {N(Math.Max(0, d.TriCap - d.TriUsed))} " + Lang.T("triangles") + $"  ·  {d.PlacesFree} " + Lang.T("places"), small, dim, 10, by - 6);
    }
}

static class RoundFill
{
    public static void FillRoundedRect(this Graphics g, Brush b, Rectangle r, int rad)
    {
        using var p = new System.Drawing.Drawing2D.GraphicsPath();
        int d = rad * 2; d = Math.Min(d, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
        g.FillPath(b, p);
    }
}

public sealed partial class View3D
{
    BudgetChart? _budget;
    public BudgetData Bud = new();

    static long StripTris(IEnumerable<Chunk> cs) => cs.Sum(c => (long)Math.Max(0, c.Strip.Count - 2));

    /// what the road, the painted surfaces and the landscape use of the map's ground models (the same numbers the build works with)
    void MakeBudget(JObj m, Road road, Network net, Terrain.Result ter)
    {
        try
        {
            var rc = RoadMesh.NetworkChunks(m, road).SelectMany(nc => nc.Cs).ToList();
            var oc = Surface.IsDefault(m) ? new List<Chunk>() : Surface.OverlayChunks(m, net);
            Bud = new BudgetData
            {
                RoadModels = rc.Count, SurfModels = oc.Count, LandModels = ter.Chunks.Count, Ramps = ter.Ramps, Bumps = ter.Bumps, Hills = ter.Hills,
                RoadTris = StripTris(rc), SurfTris = StripTris(oc), LandTris = StripTris(ter.Chunks),
                PlacesFree = TileFree, Seen = Tris,
            };
        }
        catch (Exception e) when (e is not OutOfMemoryException) { }
        _budget?.Set(Bud);
    }
}
