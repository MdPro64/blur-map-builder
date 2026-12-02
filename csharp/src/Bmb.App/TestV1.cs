// The "TEST V1" layout: a third window layout (next to Simple and Advanced) used to try a new look, one tab at a time.
// So far only the 2D map tab is redone; every other tab looks like Advanced. Nothing here runs unless the layout is chosen
// (⚙ > Test v1 layout). What changes on the 2D tab:
//   - tool bar: one row of groups, tools as chips with a key cap ("A") instead of "(A)" in the text, the chosen tool is lit
//   - canvas: a hint strip along the bottom (what the tool does + the mouse keys)
//   - right panel: each part (Point, Map, Auto scenery, Minimap) is a card that folds; the rarely used ones start folded
//   - checks: one line with the result (all OK / n to fix); click it to open the list
using System.Drawing.Drawing2D;
using Bmb.Core;

namespace Bmb.App;

/// a tool as a chip: icon, name, small key cap. Lit blue when chosen.
public sealed class V1Chip : CheckBox
{
    string _icon; readonly string _key;
    public string Icon { get => _icon; set { _icon = value; Invalidate(); } }
    bool _hot;
    static readonly Font IconF = new("Segoe UI Symbol", 10.5f), TextF = new("Segoe UI", 9.5f), KeyF = new("Segoe UI", 8f, FontStyle.Bold);
    bool Vec => _icon.StartsWith('@');
    public V1Chip(string icon, string text, string key)
    {
        _icon = icon; _key = key; Text = text;
        Appearance = Appearance.Button; AutoSize = true; TabStop = false; Margin = new Padding(2); Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        ForeColor = Color.White; Font = TextF;
    }
    const TextFormatFlags Tf = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
    public override Size GetPreferredSize(Size proposed)
    {
        if (Vec && Text == "" && _key == "") return new Size(34, 30);
        int w = 8 + TextRenderer.MeasureText(_icon, IconF, new Size(999, 99), Tf).Width + 5 + TextRenderer.MeasureText(Text, TextF, new Size(999, 99), Tf).Width + 8;
        if (_key != "") w += 19;
        return new Size(w, 30);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel2);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = Checked ? Theme.Blue : _hot ? Theme.GlassHi : Theme.Glass;
        using (var p = Look.RoundPath(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8)) using (var b = new SolidBrush(fill)) g.FillPath(b, p);
        if (Vec && Text == "" && _key == "") { RailIcons.Draw(_icon[1..], g, new RectangleF((Width - 17) / 2f, (Height - 17) / 2f, 17, 17), Checked ? Color.White : Theme.Head); return; }
        int x = 8;
        int iw = TextRenderer.MeasureText(_icon, IconF, new Size(999, 99), Tf).Width;
        TextRenderer.DrawText(g, _icon, IconF, new Rectangle(x, 0, iw + 2, Height), Checked ? Color.White : Theme.Head, TextFormatFlags.VerticalCenter | Tf);
        x += iw + 5;
        int tw = TextRenderer.MeasureText(Text, TextF, new Size(999, 99), Tf).Width;
        TextRenderer.DrawText(g, Text, TextF, new Rectangle(x, 0, tw + 2, Height), Color.White, TextFormatFlags.VerticalCenter | Tf);
        if (_key == "") return;
        var cap = new RectangleF(x + tw + 5, (Height - 16) / 2f, 15, 16);
        using (var p = Look.RoundPath(cap, 4)) using (var b = new SolidBrush(Color.FromArgb(Checked ? 60 : 110, 5, 11, 20))) g.FillPath(b, p);
        TextRenderer.DrawText(g, _key, KeyF, Rectangle.Round(cap), Checked ? Color.White : Color.FromArgb(150, 176, 204), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | Tf);
    }
    protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
}

/// one part of the right panel: a rounded box with a title that folds it
public sealed class V1Card : FlowLayoutPanel
{
    public V1Card()
    {
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; FlowDirection = FlowDirection.TopDown; WrapContents = false;
        BackColor = Theme.Panel2; Padding = new Padding(6, 3, 4, 6); Margin = new Padding(0, 2, 0, 6);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Look.RoundPath(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 9);
        using var b = new SolidBrush(Theme.Panel2); g.FillPath(b, path);
        using var pen = new Pen(Theme.Glass); g.DrawPath(pen, path);
    }
}

public sealed partial class MainForm
{
    public bool TestV1;
    /// the tabs whose right panel is the map panel + checks
    bool V1Side => TestV1 && (Mode is "2d" or "surface" or "ai" or "land" or "collision");
    FlowLayoutPanel? _v1Bar, _v1Empty;
    Dictionary<string, Control>? _v1Bars;
    ComboBox? _v1Type; V1Chip? _v1Snap; bool _v1Sync;
    readonly Dictionary<string, bool> _v1Open = new();
    bool _v1ChecksOpen, _v1HeadOn, _v1SashHid;
    Label? _chkHead;
    // the top tabs in test v1: groups that fold. Only the group of the open tab is open (its tabs show); the others are one small title
    // (click it = open that group and go to its last tab). Switching tab by any way (Ctrl+number...) opens the right group.
    static readonly (string Title, string[] Tabs)[] V1Groups =
    {
        ("MAP", new[] { "2d", "3d", "land", "surface", "collision", "ai", "light" }), ("CARS", new[] { "car", "skins" }),
        ("GAME", new[] { "tweaks" }), ("SHARE", new[] { "share" }),
    };
    readonly string[] _v1LastTab = V1Groups.Select(g => g.Tabs[0]).ToArray();
    bool _v1GroupsHooked, _v1TopDirty;

    void V1TopRefresh()
    {
        V1Hint2D();
        if (!TestV1 && !_v1TopDirty) return;                 // the other layouts: nothing here ever runs
        var gs = _topTabs.Controls.OfType<TabGroup>().ToList();
        if (gs.Count != V1Groups.Length) return;
        _v1TopDirty = TestV1;
        bool live = _topTabs.IsHandleCreated;
        if (live) SendMessage(_topTabs.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);      // no half-done pictures while the groups fold / open
        _topTabs.SuspendLayout();
        for (int i = 0; i < gs.Count; i++)
        {
            var lbl = (Label)gs[i].Controls[0];
            if (!_v1GroupsHooked) { int k = i; lbl.Click += (_, _) => { if (TestV1 && !V1Groups[k].Tabs.Contains(Mode)) SetMode(_v1LastTab[k]); }; }
            if (V1Groups[i].Tabs.Contains(Mode)) _v1LastTab[i] = Mode;
            bool open = !TestV1 || V1Groups[i].Tabs.Contains(Mode);
            foreach (Control c in gs[i].Controls) if (c != lbl) c.Visible = open;
            if (TestV1)
            {
                lbl.Text = (open ? "▾ " : "▸ ") + V1Groups[i].Title; lbl.Font = Theme.Bold; lbl.ForeColor = open ? Theme.Head : Theme.Text;
                lbl.Margin = new Padding(6, 8, 6, 0); lbl.Cursor = open ? Cursors.Default : Cursors.Hand;
            }
            else { lbl.Text = V1Groups[i].Title; lbl.Font = Theme.Small; lbl.ForeColor = ColorTranslator.FromHtml("#7f9bbb"); lbl.Margin = new Padding(4, 10, 4, 0); lbl.Cursor = Cursors.Default; }
        }
        _v1GroupsHooked = true;
        _topTabs.ResumeLayout(true);
        if (live) { SendMessage(_topTabs.Handle, 0x000B, (IntPtr)1, IntPtr.Zero); }
        if (IsHandleCreated) FitTop();
        _topPanel.Invalidate(true); _topPanel.Update();
    }

    static readonly Dictionary<string, string> V1Hints = new()
    {
        ["select"] = "click a point or power-up to edit it on the right", ["move"] = "drag points and power-ups", ["add"] = "click to add a point at the end of the road",
        ["insert"] = "click near the road to put a point into it", ["row"] = "click on the road to place a row of power-ups", ["single"] = "click to place one power-up (keys 1-8 = its type)",
        ["erase"] = "click a point or power-up to delete it", ["branch"] = "click on the road, then beside it, then on the road again",
        ["split"] = "click on the road where the split starts, then where it ends", ["measure"] = "click A, then B: the distance between them",
        ["wall"] = "click points for a wall, Enter = done",
    };

    // ---- the tool bar ---------------------------------------------------------------------------------------
    void MakeV1()
    {
        var f = new FlowLayoutPanel { Dock = DockStyle.Top, WrapContents = true, BackColor = Theme.Panel2, Padding = new Padding(6, 6, 0, 6), Visible = false };
        V1Chip Tool(string key)
        {
            var (l, hk) = MapView.ToolInfo[key];
            string icon = key switch { "select" => "⬉", "move" => "✥", "add" => "✚", "insert" => "⤓", "row" => "•••", "single" => "●", "erase" => "✖", "branch" => "↱", "split" => "‖", "wall" => "▮", _ => "⇔" };
            var c = new V1Chip(icon, key switch { "row" => "Row", "single" => "Single", "split" => "Split", _ => l }, hk);
            c.CheckedChanged += (_, _) => { if (c.Checked && !_settingTool) SetTool(key); };
            if (!_tools.TryGetValue(key, out var lst)) _tools[key] = lst = new();
            lst.Add(c);
            Look.Tip(c, $"{l} ({hk}): {V1Hints[key]}");
            return c;
        }
        TabGroup Group(string title, params Control[] cs)
        {
            var g = new TabGroup(title) { Margin = new Padding(0, 0, 6, 0) };
            foreach (var c in cs) g.Controls.Add(c);
            f.Controls.Add(g);
            return g;
        }
        Group("Road", Tool("select"), Tool("move"), Tool("add"), Tool("insert"), Tool("erase"));
        Group("Branches", Tool("branch"), Tool("split"));
        _v1Type = Theme.Combo(92); _v1Type.Margin = new Padding(4, 3, 2, 0);
        foreach (var k in MapView.Types) _v1Type.Items.Add(k);
        _v1Type.SelectedItem = TypeBox.SelectedItem;
        _v1Type.SelectionChangeCommitted += (_, _) => { Map2.SetType((string)_v1Type.SelectedItem!); TypeBox.SelectedItem = Map2.PType; V1Hint2D(); RefreshProps(); };
        TypeBox.SelectedIndexChanged += (_, _) => _v1Type.SelectedItem = TypeBox.SelectedItem;
        Look.Tip(_v1Type, "Which power-up the Single power-up tool places (keys 1-8)");
        Group("Power-ups", Tool("row"), Tool("single"), _v1Type);
        _v1Snap = new V1Chip("⌗", "Snap", "G");
        _v1Snap.CheckedChanged += (_, _) => { if (!_v1Sync) _snapBox.Checked = _v1Snap.Checked; };
        _snapBox.CheckedChanged += (_, _) => { _v1Sync = true; _v1Snap.Checked = _snapBox.Checked; _v1Sync = false; };
        Look.Tip(_v1Snap, "Snap points to a 10 m grid");
        var last = Group("", Tool("measure"), Look.Tip(Tool("wall"), "Draw a solid wall you don't see in game (e.g. around your own map). Erase tool: click a wall to delete it"), _v1Snap, Look.Tip(Theme.Btn("⛶ Fit", FitNow), "Show the whole map (F)"), Theme.Icon("❔", Help, "Short help for this tab (F1)"));
        last.Controls[0].Visible = false;
        _lightPanel.SizeChanged += (_, _) => { if (TestV1 && Mode == "light" && IsHandleCreated && (Math.Abs(_lightPanel.ClientSize.Width - _lightLastW) > 40 || Math.Abs(_lightPanel.ClientSize.Height - _lightLastH) > 60)) BeginInvoke(LightBuild); };       // the page is laid out for the width it really has
        _v1Bar = f;
        _v1Empty = new FlowLayoutPanel { Dock = DockStyle.Top, BackColor = Theme.Panel2, Visible = false };      // the Lighting tab has its own title: its tool bar is only a title + ?
        _v1Bars = new Dictionary<string, Control>(_advBars) { ["2d"] = f, ["light"] = _v1Empty, ["land"] = MakeV1Land() };
        _toolRow.Controls.Add(_v1Empty);
        _toolRow.Controls.Add(f);
        // the checks title becomes a one-line summary you can click
        _chkHead = _lowP.Controls.OfType<Label>().FirstOrDefault();
        if (_chkHead != null) _chkHead.Click += (_, _) => { if (V1Side) { _v1ChecksOpen = !_v1ChecksOpen; FitPanels(); V1ChecksHead(); } };
    }

    /// ⚙ > Test v1 layout (on = this layout, off = back to Advanced)
    public void SetTestV1(bool on, bool show = true)
    {
        if (!on) { SetSimple(false, show); return; }
        if (TestV2) V2Detach();
        SetSimple(false, false);
        TestV1 = true; _bars = _v1Bars!;
        if (show && !_test) try { File.WriteAllText(LayoutModeFile, "testv1"); } catch (IOException) { }
        V1Refresh();
        if (show) { ShowTab(Mode); Say("Test v1 layout: new look, only the 2D map tab is done so far. ⚙ > Advanced layout to go back", Theme.Good); }
    }

    /// after the layout changed: the canvas strip, the lit tool, the checks line
    void V1Refresh()
    {
        Map2.V1 = TestV1;
        V3.IconBar(TestV1);
        V1SkinBars(TestV1);
        V1TopRefresh();
        if (TestV1)
        {
            _settingTool = true;
            foreach (var (key, l) in _tools) foreach (var t in l) t.Checked = key == Map2.Tool;
            _settingTool = false;
            _v1Sync = true; _v1Snap!.Checked = _snapBox.Checked; _v1Sync = false;
            V1Hint2D();
        }
        if (!IsHandleCreated) return;
        Checks(); _propsKey = ""; RefreshProps(); FitPanels(); G.Invalidate();
    }

    void V1Hint2D()
    {
        if (!TestV1) return;
        switch (Mode)
        {
            case "surface":
                string br = Map2.BrushKey == "bumps" ? "Bumps" : Surface.Surfaces[Map2.BrushKey].Label;
                Map2.V1Hint = Lang.T($"Painting {Lang.T(br)}:  left drag = paint, right drag = remove");
                Map2.V1Tail = Lang.T("Middle drag = move the map   Wheel = zoom"); break;
            case "ai":
                Map2.V1Hint = Lang.T("AI path: the yellow line is where the AI cars drive.  Pen = draw it yourself");
                Map2.V1Tail = Lang.T("Middle drag = move the map   Wheel = zoom"); break;
            default:
                var (l, _) = MapView.ToolInfo[Map2.Tool];
                Map2.V1Hint = Lang.T(l) + ":  " + Lang.T(V1Hints[Map2.Tool]);
                Map2.V1Tail = Lang.T("Wheel = zoom   Middle drag = move   F1 = all keys"); break;
        }
        G.Invalidate();
    }

    // ---- the checks: closed = one line with the result
    void V1ChecksHead()
    {
        var l = _chkHead; if (l == null) return;
        if (!(V1Side))
        {
            if (_v1HeadOn) { _v1HeadOn = false; l.Text = "CHECKS"; l.ForeColor = Theme.Head; l.Cursor = Cursors.Default; }
            return;
        }
        int ok = 0, fix = 0, warn = 0;
        foreach (var s in _checks.Lines)
        {
            if (s.StartsWith("OK ")) ok++;
            else if (s.StartsWith("FIX ") || s.StartsWith("ИСПР ")) fix++;
            else if (s.StartsWith("WARN ") || s.StartsWith("ВНИМ ")) warn++;
        }
        string sum; Color col;
        if (fix > 0) { sum = Lang.T($"{fix} to fix"); col = Theme.Bad; }
        else if (warn > 0) { sum = Lang.T($"{warn} to check"); col = Theme.Warn; }
        else { sum = Lang.T($"all {ok} checks OK"); col = Theme.Good; }
        if (TestV2) V2CheckTitle(sum, col, fix, warn);
        _v1HeadOn = true;
        l.Cursor = Cursors.Hand; l.ForeColor = col;
        l.Text = (_v1ChecksOpen ? "▾  " : "▸  ") + Lang.T("CHECKS") + "    " + (fix > 0 ? "✖ " : warn > 0 ? "⚠ " : "✔ ") + sum;
    }

    /// closed checks = only the title line is left of the panel
    void V1AfterFit()
    {
        if (TestV2) { V1ChecksHead(); V2Layout(); return; }          // test v2: the Checks window is a dock window, nothing to fold here
        var p = _panels.FirstOrDefault(q => q.Name == "checks");
        if (p.C == null) return;
        bool shut = V1Side && !_v1ChecksOpen;
        if (shut) { p.C.Height = 24; p.S.Visible = false; _checks.Visible = false; _v1SashHid = true; }
        else if (_v1SashHid) { p.S.Visible = true; _checks.Visible = true; _v1SashHid = false; }
        V1ChecksHead();
    }

    // ---- the right panel: every part is a card that folds
    void V1Cards()
    {
        var all = _props.Controls.Cast<Control>().ToList();
        _props.Controls.Clear();
        int w = Math.Max(200, _props.ClientSize.Width - 28);
        V1Card? card = null; bool open = true;
        foreach (var c in all)
        {
            if (c.Tag as string == "h" && c is Label h)
            {
                string key = new string(h.Name.TakeWhile(ch => char.IsLetter(ch) || ch == '-').ToArray());
                string ck = Mode == "2d" ? key : key + "@" + Mode;      // the Map card starts folded on the other tabs: it is not what they are about
                open = _v1Open.TryGetValue(ck, out var o) ? o : !(key is "AUTO" or "MINIMAP" || (key == "MAP" && Mode != "2d"));
                card = new V1Card { MinimumSize = new Size(w, 0) };
                h.AutoSize = false; h.AutoEllipsis = true; h.Size = new Size(w - 14, 26); h.Margin = new Padding(0); h.Padding = new Padding(2, 5, 0, 0); h.Cursor = Cursors.Hand;
                h.Text = (open ? "▾  " : "▸  ") + h.Name;
                bool now = open; string k = ck;
                h.Click += (_, _) => { _v1Open[k] = !now; _propsKey = ""; RefreshProps(); };
                card.Controls.Add(h);
                _props.Controls.Add(card);
                continue;
            }
            if (card == null) { _props.Controls.Add(c); continue; }
            card.Controls.Add(c);
            if (!open) c.Visible = false;
        }
    }

    // ---- the other tabs' tool bars: each titled group becomes a darker rounded box, its title in plain letters (not CAPITALS)
    readonly Dictionary<FlowLayoutPanel, (string Cap, Font F, Color C, Padding Pad, Padding Mar, Color Back, Color RowBack)> _v1Skinned = new();
    bool _v1Skin;

    static string Sentence(string t) { t = t.Trim(); return t.Length < 2 ? t : char.ToUpperInvariant(t[0]) + t[1..].ToLowerInvariant(); }

    void V1SkinBars(bool on)
    {
        if (on == _v1Skin) return;
        _v1Skin = on;
        void Walk(Control c)
        {
            foreach (Control q in c.Controls)
            {
                if (q is FlowLayoutPanel g && g.FlowDirection == FlowDirection.TopDown && g.Controls.Count == 2 && g.Controls[0] is Label cap && g.Controls[1] is FlowLayoutPanel row)
                {
                    if (on)
                    {
                        _v1Skinned[g] = (cap.Text, cap.Font, cap.ForeColor, g.Padding, g.Margin, g.BackColor, row.BackColor);
                        string orig = cap.Text;
                        g.BackColor = Theme.Panel; row.BackColor = Theme.Panel; g.Padding = new Padding(5, 1, 5, 3); g.Margin = new Padding(3, 1, 3, 1);
                        if (orig.Trim().Length > 0) { cap.Text = Sentence(Lang.T(orig)); cap.Font = new Font("Segoe UI", 8.5f); cap.ForeColor = ColorTranslator.FromHtml("#8fb3da"); }
                        g.Tag = "v1pill";
                        void Round() { if (g.Tag as string == "v1pill" && g.Width > 0 && g.Height > 0) { using var path = Look.RoundPath(new RectangleF(0, 0, g.Width, g.Height), 9); g.Region = new Region(path); } }
                        g.SizeChanged += (_, _) => Round(); Round();
                    }
                    else if (_v1Skinned.TryGetValue(g, out var o))
                    {
                        g.Tag = null; g.Region = null; g.BackColor = o.Back; row.BackColor = o.RowBack; g.Padding = o.Pad; g.Margin = o.Mar;
                        cap.Text = o.Cap; cap.Font = o.F; cap.ForeColor = o.C;
                    }
                }
                Walk(q);
            }
        }
        foreach (var k in new[] { "surface", "land", "ai", "car", "skins" }) if (_advBars.TryGetValue(k, out var b)) Walk(b);
        if (!on) _v1Skinned.Clear();
    }
}
