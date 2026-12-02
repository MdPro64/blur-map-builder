// Test v1 / v2: the Landscape tab's tool bar made simple: icons only (the name + what it does shows when the mouse rests on one).
using Bmb.Core;

namespace Bmb.App;

/// a small drawn icon that only labels the control next to it
public sealed class V1Glyph : Control
{
    readonly string _k;
    public V1Glyph(string key) { _k = key; Size = new Size(26, 28); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
    protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Parent?.BackColor ?? Theme.Panel2); RailIcons.Draw(_k, e.Graphics, new RectangleF((Width - 17) / 2f, (Height - 17) / 2f, 17, 17), Theme.Head); }
}

public sealed partial class MainForm
{
    FlowLayoutPanel? _v1LandBar;
    readonly List<(string Key, V1Chip Chip)> _v1LandTools = new();
    ComboBox? _v1LandPaint, _v1LandGround;
    CheckBox? _v1LandAutoTex;
    Label? _v1LandInfo;
    Spin? _v1LandSize, _v1LandStr;
    bool _v1LandSyncing;

    Control MakeV1Land()
    {
        var f = new FlowLayoutPanel { Dock = DockStyle.Top, WrapContents = true, BackColor = Theme.Panel2, Padding = new Padding(6, 6, 0, 6), Visible = false };
        TabGroup Grp(params Control[] cs)
        {
            var g = new TabGroup("") { Margin = new Padding(0, 0, 6, 0) };
            g.Controls[0].Visible = false;
            foreach (var c in cs) g.Controls.Add(c);
            f.Controls.Add(g);
            return g;
        }
        Control Ico(string t, string tip) { var l = new V1Glyph(t) { Margin = new Padding(6, 4, 0, 0) }; Look.Tip(l, tip); return l; }
        Button IcoBtn(string t, Action a, Color bg, string tip) { var b = (RoundButton)Theme.Btn("", a, bg); b.VIcon = t; b.MinimumSize = new Size(34, 30); b.Padding = new Padding(1, 0, 1, 0); return Look.Tip(b, tip); }

        var tools = new List<Control>();
        foreach (var (k, icon, name, tip) in new[]
        {
            ("raise", "@raise", "Raise", "Lifts the ground under the brush (hold and drag to build a hill)"),
            ("lower", "@lower", "Lower", "Lowers it again (never below the flat ground)"),
            ("smooth", "@smooth", "Smooth", "Rounds off sharp bumps and edges"),
            ("flatten", "@flatten", "Flatten", "Makes a flat top at the height where you started the drag"),
            ("noise", "@noise", "Rough", "Adds random lumps (rocky hills)"),
            ("paint", "@paint", "Paint", "Paints a texture on the hills (right drag = back to automatic)"),
        })
        {
            string kk = k, nn = name, tt = tip;
            var c = new V1Chip(icon, "", "") { AutoCheck = false };
            c.Click += (_, _) => { V3.LandTool = kk; V3.G.Invalidate(); Say($"Landscape tool: {nn} - {tt}"); V1LandSync(); };
            Look.Tip(c, $"{name}: {tip}");
            _v1LandTools.Add((k, c)); tools.Add(c);
        }
        _v1LandSize = new Spin("", V3.LandSize, 10, 10, 800, "0"); _v1LandSize.Set += v => { if (!_v1LandSyncing) { V3.LandSize = v; V3.G.Invalidate(); } };
        _v1LandStr = new Spin("", V3.LandStrength, 0.5, 0.1, 20, "0.0"); _v1LandStr.Set += v => { if (!_v1LandSyncing) V3.LandStrength = v; };
        Look.Tip(_v1LandSize, "Brush size (m)");
        Look.Tip(_v1LandStr, "Strength. Raise / Lower / Rough: metres per brush stroke step. Smooth / Flatten: how fast");
        tools.Add(Ico("size", "Brush size (m)")); tools.Add(_v1LandSize); tools.Add(Ico("strength", "Strength")); tools.Add(_v1LandStr);
        Grp(tools.ToArray());

        _v1LandPaint = Theme.Combo(112);
        foreach (var k in Terrain.PaintKeys) _v1LandPaint.Items.Add(Surface.Surfaces[k].Label);
        _v1LandPaint.Margin = new Padding(2, 3, 2, 0);
        _v1LandPaint.SelectionChangeCommitted += (_, _) =>
        {
            V3.LandPaintKey = Terrain.PaintKeys[_v1LandPaint.SelectedIndex]; V3.LandTool = "paint"; V3.G.Invalidate(); V1LandSync();
            Say($"Paint: {Surface.Surfaces[V3.LandPaintKey].Label} on the hills (left drag). Right drag = back to automatic");
        };
        Look.Tip(_v1LandPaint, "The texture the Paint tool puts on the hills");
        _v1LandGround = Theme.Combo(112);
        foreach (var k in Terrain.Grounds) _v1LandGround.Items.Add(Surface.Surfaces[k].Label);
        _v1LandGround.Margin = new Padding(2, 3, 2, 0);
        _v1LandGround.SelectionChangeCommitted += (_, _) =>
        {
            string k = Terrain.Grounds[_v1LandGround.SelectedIndex];
            Edit(() => Terrain.Land(D.Map)["ground"] = k);
            V3.Dirty();
            Say($"Hills are now {Surface.Surfaces[k].Label} (look + grip)", Theme.Good);
        };
        Look.Tip(_v1LandGround, "What the hills are made of (look + grip)");
        _v1LandAutoTex = Theme.Check("Auto texture", true, v =>
        {
            if (_v1LandSyncing || v == Terrain.AutoTex(D.Map)) return;
            Edit(() => Terrain.Land(D.Map)["auto_tex"] = v);
            V3.Dirty(); LandRefresh();
            Say(v ? "Auto texture: flat = the ground, slopes = dirt, steep = rock. Painted places keep their paint" : "Auto texture off: the hills are all the GROUND texture, except where you paint", Theme.Good);
        });
        _v1LandAutoTex.Margin = new Padding(6, 6, 4, 0);
        Look.Tip(_v1LandAutoTex, "On: flat = the GROUND type, slopes = dirt, steep = rock (from the game's own pictures). Off: one texture, paint your own with the Paint tool");
        Grp(Ico("paint", "Paint texture"), _v1LandPaint, Ico("ground", "Ground"), _v1LandGround, _v1LandAutoTex);

        Grp(IcoBtn("land", LandAuto, ColorTranslator.FromHtml("#2f7a3a"), "Auto hills: builds hills all around the road (the road stays clear)"),
            IcoBtn("clear", LandClear, ColorTranslator.FromHtml("#7a2a3a"), "Clear hills: removes all hills of this map"));
        Grp(IcoBtn("fit", FitNow, Theme.Glass, "Show the whole map (F)"), Theme.Icon("❔", Help, "Short help for this tab (F1)"));
        _v1LandInfo = new Label { AutoSize = true, ForeColor = ColorTranslator.FromHtml("#9aa8b8"), Font = Theme.Ui, Margin = new Padding(6, 9, 4, 0), UseMnemonic = false };
        f.Controls.Add(_v1LandInfo);
        _v1LandBar = f;
        _toolRow.Controls.Add(f);
        return f;
    }

    /// the chosen tool, the numbers and the lists of the simple bar follow the real state
    void V1LandSync()
    {
        if (_v1LandBar == null) return;
        _v1LandSyncing = true;
        try
        {
            foreach (var (k, c) in _v1LandTools) c.Checked = k == V3.LandTool;
            _v1LandSize!.Value = V3.LandSize; _v1LandStr!.Value = V3.LandStrength;
            _v1LandPaint!.SelectedIndex = Math.Max(0, Array.IndexOf(Terrain.PaintKeys, V3.LandPaintKey));
            _v1LandGround!.SelectedIndex = Math.Max(0, Array.IndexOf(Terrain.Grounds, Terrain.Ground(D.Map)));
            _v1LandAutoTex!.Checked = Terrain.AutoTex(D.Map);
            _v1LandInfo!.Text = _landInfo.Text;
        }
        finally { _v1LandSyncing = false; }
    }
}
