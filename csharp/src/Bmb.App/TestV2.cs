// The "TEST V2" layout: the tabs are small icons on a rail at the left (name shows when you hover, the open one is orange), a slim top bar
// holds the map picker + Undo / Save / Play / Build, and the right-hand panels (Properties, Checks, Maps) become dockable windows
// (DockUi.cs): drag one out to float it, drag it back over another window to join it above / below / as a tab, ✕ closes it and the
// Windows button (bottom of the rail) brings it back. The 2D tab inside is the one from test v1.
// Nothing here runs unless the layout is chosen (⚙ > Test v2 layout).
using System.Drawing.Drawing2D;
using Bmb.Core;

namespace Bmb.App;

/// the map picker at the top left: location > map, click = list of maps + new / duplicate / rename / delete
public sealed class V2MapChip : Control
{
    bool _hot;
    public V2MapChip(Action click)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Font = Theme.Bold; Cursor = Cursors.Hand; Height = 32; Width = 260; Margin = new Padding(0);
        Click += (_, _) => click();
    }
    public void SetText(string t)
    {
        Text = t;
        Width = Math.Max(160, TextRenderer.MeasureText(t, Font, new Size(999, 40), TextFormatFlags.NoPadding).Width + 64);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Look.RoundPath(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 9))
        {
            using var b = new SolidBrush(_hot ? Theme.GlassHi : Theme.Panel2); g.FillPath(b, p);
            using var pen = new Pen(Theme.Glass); g.DrawPath(pen, p);
        }
        using (var sq = Look.RoundPath(new RectangleF(11, Height / 2f - 6, 12, 12), 3)) using (var b = new SolidBrush(Theme.Orange)) g.FillPath(b, sq);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(32, 0, Width - 56, Height), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        float cx = Width - 16, cy = Height / 2f;
        using var ab = new SolidBrush(Theme.Head);
        g.FillPolygon(ab, new[] { new PointF(cx - 4, cy - 5), new PointF(cx + 4, cy - 5), new PointF(cx, cy - 10) });
        g.FillPolygon(ab, new[] { new PointF(cx - 4, cy + 5), new PointF(cx + 4, cy + 5), new PointF(cx, cy + 10) });
    }
    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
}

public sealed partial class MainForm
{
    public bool TestV2;          // the windows are on (both layouts)
    public bool Modern;          // the icon rail layout (off = Classic, tabs on top)
    bool _v2Built;
    DockManager? _dock;
    DockHost? _hostL, _hostR;
    Splitter? _sashL, _sashR;
    Panel? _v2Rail, _v2MapsBox, _v2ActBox;
    FlowLayoutPanel? _v2Bar;
    Button? _v2LayoutBtn;
    TableLayoutPanel? _v2ActTable;
    FlowLayoutPanel? _v2ActStrip; bool _v2ActInStrip;      // tabs without dock columns (3D, Lighting, car...): Save / Play / Build sit in a strip along the bottom
    readonly List<RailButton> _v2RailBtns = new();
    DockPanel? _dpProps, _dpChecks, _dpMaps, _dpActions;
    Control? _v2Head, _v2TreeTools;
    ScrollHost? _shProps, _shChecks, _shTree;
    RailButton? _v2WinBtn;
    bool _v2Toasted, _v2Loading, _v2StateLoaded;
    JObj? _v2Hidden;
    readonly Dictionary<string, int> _v2Cols = new() { ["dockL"] = 0, ["dockR"] = 0 };
    readonly System.Windows.Forms.Timer _v2SaveTm = new() { Interval = 700 };

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    /// the self test's real mouse drag (the cursor moves, the button goes down and up)
    public async Task V2SimDrag(Point a, Point b, Func<Task> pump)
    {
        Cursor.Position = a; await pump();
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); await pump();
        for (int k = 1; k <= 14; k++) { Cursor.Position = new Point(a.X + (b.X - a.X) * k / 14, a.Y + (b.Y - a.Y) * k / 14); await pump(); }
        await pump();
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); await pump();
    }

    static readonly string[] V2Tabs = { "2d", "3d", "land", "surface", "collision", "ai", "light", "", "car", "skins", "", "tweaks", "music", "share" };
    /// Ctrl+1..9 as ProcessCmdKey really maps them (the other tabs have no Ctrl number)
    static readonly string[] V2CtrlKeys = { "2d", "3d", "land", "collision", "ai", "light", "surface", "car", "skins" };
    /// Tab / Shift+Tab walk through these
    static readonly string[] V2Order = { "2d", "3d", "land", "surface", "collision", "ai", "light", "car", "skins", "tweaks", "music", "share", "settings" };

    /// Tab = the next tab, dir -1 = the previous one
    void V2StepTab(int dir)
    {
        int i = Array.IndexOf(V2Order, Mode); if (i < 0) i = 0;
        int n = V2Order.Length;
        SetMode(V2Order[((i + dir) % n + n) % n]);
    }
    bool _tabHeld, _tabSpace;

    void V2Build()
    {
        _v2Built = true;
        // the two dock columns (their widths are kept like the other panels')
        _hostL = new DockHost { Dock = DockStyle.Left, Width = 300, Side = "L", Visible = false };
        _hostR = new DockHost { Dock = DockStyle.Right, Width = 300, Side = "R", Visible = false };
        _sashL = Sash(DockStyle.Left, "dockL", _hostL, 300); _sashR = Sash(DockStyle.Right, "dockR", _hostR, 300);
        _sashL.Visible = _sashR.Visible = false;
        _body.Controls.Add(_sashL); _body.Controls.Add(_hostL); _body.Controls.Add(_sashR); _body.Controls.Add(_hostR);
        V3DockBuild();
        Centre.BringToFront();

        // the rail: tab icons at the top, Windows + Help at the bottom
        _v2Rail = new Panel { Dock = DockStyle.Left, Width = 58, BackColor = Theme.Bg, Visible = false };
        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 8, 0, 0) };
        var bot = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, 8) };
        RailButton Btn(string icon, Func<bool> on, Action click, string name, string? key)
        {
            var b = new RailButton("", on, click) { Accent = Theme.Orange, Size = new Size(58, 50), TipName = name, TipKey = key };
            b.IconDraw = (g, r, c) => RailIcons.Draw(icon, g, r, c);
            return b;
        }
        foreach (var key in V2Tabs)
        {
            if (key == "") { top.Controls.Add(new Panel { Size = new Size(28, 2), BackColor = Theme.GlassHi, Margin = new Padding(15, 8, 0, 8) }); continue; }
            string k = key;
            int num = Array.IndexOf(V2CtrlKeys, k) + 1;
            string name = _tabs[k].Text; int sp = name.IndexOf(' '); if (sp > 0) name = name[(sp + 1)..];
            var b = Btn(k, () => Mode == k, () => SetMode(k), name, num > 0 ? $"Ctrl+{num}" : null);
            _v2RailBtns.Add(b); top.Controls.Add(b);
        }
        _v2WinBtn = Btn("windows", () => false, () => V2WindowsMenu(_v2WinBtn!), "Windows", null);
        _v2WinBtn.Height = 60;                                  // room for its glow
        bot.Controls.Add(_v2WinBtn);
        var setBtn = Btn("settings", () => Mode == "settings", () => SetMode("settings"), "Settings", null);
        _v2RailBtns.Add(setBtn); bot.Controls.Add(setBtn);
        bot.Controls.Add(Btn("help", () => false, Help, "Help", "F1"));
        _v2Rail.Controls.Add(top); _v2Rail.Controls.Add(bot);
        Look.DarkScroll(top);

        Controls.Add(_v2Rail);
        _body.BringToFront();

        // the bottom bar: Undo / Redo + the layout switch, next to the language box
        _v2Bar = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Theme.Panel, Padding = new Padding(0, 2, 4, 0), Visible = false };
        _v2Bar.Controls.Add(Theme.Icon("↶", Undo, "Undo (Ctrl+Z)")); _v2Bar.Controls.Add(Theme.Icon("↷", Redo, "Redo (Ctrl+Y)"));
        _v2Bar.Controls.Add(new Panel { Size = new Size(1, 22), BackColor = Theme.GlassHi, Margin = new Padding(8, 5, 8, 0) });
        _v2LayoutBtn = Look.Tip(Theme.Btn("▭  Layout  ▾", () => V2LayoutMenu(_v2LayoutBtn!)), "Switch the layout of the window and arrange the windows");
        _v2Bar.Controls.Add(_v2LayoutBtn);
        _v2Bar.Controls.Add(new Panel { Size = new Size(1, 22), BackColor = Theme.GlassHi, Margin = new Padding(8, 5, 4, 0) });
        _bottom.Controls.Add(_v2Bar); _bottom.Controls.SetChildIndex(_v2Bar, 1);

        // the Actions window: Save / Play / Build + install (and the update button when there is one)
        _v2ActBox = new Panel { BackColor = Theme.Panel, Padding = new Padding(8, 6, 8, 6) };
        _v2ActTable = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, BackColor = Theme.Panel };
        _v2ActTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); _v2ActTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _v2ActTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); _v2ActTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); _v2ActTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _v2ActBox.Controls.Add(_v2ActTable);
        _v2ActStrip = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Panel, Padding = new Padding(4, 3, 4, 0), Visible = false };
        _bottom.Controls.Add(_v2ActStrip); _bottom.Controls.SetChildIndex(_v2ActStrip, 1);          // the bottom bar: status text | Save Play Build | undo, layout | language

        // the windows
        _dock = new DockManager(this, _hostL, _hostR) { Changed = V2Changed, UserClosed = V2UserClosed };
        _shProps = new ScrollHost(); _shChecks = new ScrollHost(); _shTree = new ScrollHost();
        _dpProps = new DockPanel { Key = "props", Title = "Properties", Content = _shProps, DefaultHost = "L", DefaultWeight = 3 };
        _dpChecks = new DockPanel { Key = "checks", Title = "Checks", Content = _shChecks, DefaultHost = "L", DefaultWeight = 1.3 };
        _v2MapsBox = new Panel { BackColor = Theme.Panel };
        _shTree.Dock = DockStyle.Fill; _v2MapsBox.Controls.Add(_shTree);
        _dpMaps = new DockPanel { Key = "maps", Title = "Maps", Content = _v2MapsBox, DefaultHost = "L", DefaultWeight = 1.3 };
        _dpMaps.SubClick = ctl => V2MapMenu(ctl);
        _dpActions = new DockPanel { Key = "actions", Title = "Actions", Content = _v2ActBox, DefaultHost = "L", DefaultWeight = 0.5, FixedBody = 92, NoClose = true };
        _dock.Panels.AddRange(new[] { _dpMaps, _dpProps, _dpChecks, _dpActions });
        _settingsPage = V2BuildSettings(); Centre.Controls.Add(_settingsPage); _settingsPage.BringToFront();
        _props.SizeChanged += (_, _) => { if (TestV2 && IsHandleCreated) BeginInvoke(RefreshProps); };
        _v2SaveTm.Tick += (_, _) => { _v2SaveTm.Stop(); V2SaveNow(); };
        FormClosing += (_, _) => { if (TestV2) V2SaveNow(); };
        Lang.Watch(_v2Rail); Lang.Watch(_v2Bar); Lang.Watch(_v2ActBox); Lang.Watch(_settingsPage);
    }

    /// the Modern layout (kept under its old name for the robot test)
    public void SetTestV2(bool on = true, bool show = true) => SetLayout(true, show);

    /// ⚙ / Layout > Classic (tabs on top) or Modern (icon rail). Both get the same windows: TestV2 = "the windows are on"
    public void SetLayout(bool modern, bool show = true)
    {
        LayoutBase(false);
        TestV1 = true; _bars = _v1Bars!;
        if (!_v2Built) V2Build();
        TestV2 = true; Modern = modern;
        V2Attach();
        if (show && !_test) try { File.WriteAllText(LayoutModeFile, modern ? "testv2" : "testv1"); } catch (IOException) { }
        V1Refresh();
        if (show)
        {
            ShowTab(Mode);
            Say(modern ? "Modern layout: tabs are the icons at the left. ▤ (bottom left) brings back a closed window"
                       : "Classic layout: tabs on top. ⚙ > Windows brings back a closed window", Theme.Good);
        }
    }

    void V2Attach()
    {
        _langBar.Visible = true;
        _topPanel.Visible = !Modern;
        _v2Rail!.Visible = Modern; _v2Bar!.Visible = Modern; _bottom.Height = Modern ? 38 : 30;
        // Modern: Save / Play / Build + install (and the update button) leave the top bar for the bottom bar. Classic: they stay on top
        if (Modern)
        {
            foreach (var b in new Button[] { _save, _play, _build, _update }) { b.MinimumSize = b.MaximumSize = Size.Empty; _topRight.Controls.Remove(b); b.AutoSize = false; b.Dock = DockStyle.Fill; b.Margin = new Padding(3); }
            V2ActToTable();
        }
        // the three scrolling things get the themed bar; the map list's icon row goes into the Maps box
        _shProps!.Take(_props); _shChecks!.Take(_checks); _shTree!.Take(_tree);
        _v2Head = _leftP.Controls.OfType<Label>().FirstOrDefault();
        _v2TreeTools = _leftP.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
        if (_v2TreeTools != null) { _v2MapsBox!.Controls.Add(_v2TreeTools); _v2TreeTools.Dock = DockStyle.Top; _shTree.BringToFront(); }
        // windows: the first time the saved arrangement (or Classic); later the way they were left
        if (!_v2StateLoaded) { _v2StateLoaded = true; if (!V2LoadAuto()) V2Preset("Standard"); }
        else
        {
            foreach (var p in _dock!.Panels)
            {
                if (p.Group != null) { p.Group.Reattach(); }
                else if (p.Float != null) { p.Float.Controls.Add(p.Content); p.Float.Show(); }
            }
        }
        if (_dpActions!.Open) _dock!.Close(_dpActions, quiet: true, force: true);
        V3DockAttach();
        V2ChipRefresh();
        V2SettingsRefresh();
        V2Layout();
    }

    void V2ActToTable()
    {
        _v2ActInStrip = false; _v2ActStrip!.Controls.Clear(); _v2ActStrip.Visible = false;
        foreach (var b in new Button[] { _save, _play, _build, _update }) { b.MinimumSize = b.MaximumSize = Size.Empty; b.AutoSize = false; b.Dock = DockStyle.Fill; b.Margin = new Padding(3); }
        _v2ActTable!.Controls.Clear();
        _v2ActTable.Controls.Add(_save, 0, 0); _v2ActTable.Controls.Add(_play, 1, 0); _v2ActTable.Controls.Add(_build, 0, 1); _v2ActTable.SetColumnSpan(_build, 2);
        _v2ActTable.Controls.Add(_update, 0, 2); _v2ActTable.SetColumnSpan(_update, 2); _update.Height = 34;
    }

    /// tabs that have no dock columns get the same three buttons as a strip at the bottom (not the Export / Import tab nor Settings)
    void V2ActPlace(bool dockable)
    {
        bool strip = Mode is not ("share" or "settings");          // the Actions window is kept in the code but hidden: Save / Play / Build live in the bottom bar of every tab
        if (strip && !_v2ActInStrip)
        {
            _v2ActTable!.Controls.Clear();
            foreach (var (b, w) in new[] { (_save, 84), (_play, 84), (_build, 150), (_update, 140) }) { b.Dock = DockStyle.None; b.MinimumSize = new Size(w, 30); b.MaximumSize = new Size(0, 30); b.AutoSizeMode = AutoSizeMode.GrowAndShrink; b.AutoSize = true; b.Margin = new Padding(3, 0, 3, 0); _v2ActStrip!.Controls.Add(b); }
            _v2ActInStrip = true;
        }
        else if (!strip && _v2ActInStrip) V2ActToTable();
        _v2ActStrip!.Visible = strip;
    }

    /// leaving test v2: every control goes back where the other layouts expect it
    void V2Detach()
    {
        TestV2 = false; bool modern = Modern; Modern = false;
        foreach (var p in _dock!.Panels)
        {
            p.Group?.Detach();
            if (p.Float != null) { p.Float.Controls.Remove(p.Content); p.Float.Hide(); }
        }
        V2SaveNow();
        V3DockDetach();
        _shProps!.Release(); _shChecks!.Release(); _shTree!.Release();
        RailTip.HideNow(); V2Toast.HideNow();
        _v2Rail!.Visible = false; _v2Bar!.Visible = false; _bottom.Height = 30;
        if (_settingsPage != null) _settingsPage.Visible = false;
        if (Mode == "settings") Mode = "2d";
        // Save / Play / Build + install / update go back to the top bar, in their old order (Modern took them away)
        if (modern)
        {
            _v2ActTable!.Controls.Clear(); _v2ActStrip!.Controls.Clear(); _v2ActStrip.Visible = false; _v2ActInStrip = false;
            foreach (var b in new Button[] { _save, _play, _build, _update }) { b.MinimumSize = b.MaximumSize = Size.Empty; b.Dock = DockStyle.None; b.AutoSize = true; b.Margin = new Padding(2); _topRight.Controls.Add(b); }
        }
        _hostL!.Visible = _hostR!.Visible = false; _sashL!.Visible = _sashR!.Visible = false;
        _rightP.Controls.Add(_props); _props.Dock = DockStyle.Fill; _props.Visible = true; _props.BringToFront();
        _lowP.Controls.Add(_checks); _checks.Dock = DockStyle.Fill; _checks.Visible = true; _checks.BringToFront();
        // the map list: head, icon row, tree in their old order
        if (_v2Head != null) { _leftP.Controls.Remove(_v2Head); }
        _tree.Dock = DockStyle.Fill; _tree.Visible = true;
        if (_v2TreeTools != null) { _v2MapsBox!.Controls.Remove(_v2TreeTools); _v2TreeTools.Dock = DockStyle.Top; }
        _leftP.Controls.Add(_tree); if (_v2TreeTools != null) _leftP.Controls.Add(_v2TreeTools); if (_v2Head != null) _leftP.Controls.Add(_v2Head);
        _tree.BringToFront();
        foreach (Control c in _leftP.Controls) if (c is Button) c.BringToFront();
        FoldShow();
        _leftP.Visible = _leftSash.Visible = _rightP.Visible = _rightSash.Visible = true;
    }

    /// which parts of the layout show: only the canvas tabs have dock columns, an empty column is hidden
    void V2Layout()
    {
        if (!TestV2 || _dock == null) return;
        bool dockable = Mode is "2d" or "surface" or "ai" or "land" or "collision";
        _leftP.Visible = _leftSash.Visible = _rightP.Visible = _rightSash.Visible = false;
        foreach (var (h, s) in new[] { (_hostL!, _sashL!), (_hostR!, _sashR!) })
        {
            bool vis = dockable && (h.Groups.Count > 0 || h.Dragging);
            h.Visible = vis; s.Visible = vis && h.Groups.Count > 0;
            if (vis && h.Groups.Count == 0) h.Width = 150;
        }
        _build.Visible = Mode != "skins";
        V3DockLayout();
        if (Modern) V2ActPlace(dockable); else _v2ActStrip!.Visible = false;
        if (_dpActions != null) { int fb = _update.Visible ? 134 : 92; if (_dpActions.FixedBody != fb) { _dpActions.FixedBody = fb; foreach (var c in _hostL!.Columns.Concat(_hostR!.Columns)) c.DoLayout(); } }
    }

    // ---- the checks result is the Checks window's title
    void V2CheckTitle(string sum, Color col, int fix, int warn)
    {
        if (_dpChecks == null) return;
        _dpChecks.Title = Lang.T("Checks") + "  " + (fix > 0 ? "✖ " : warn > 0 ? "⚠ " : "✔ ") + sum;
        _dpChecks.TitleColor = col;
        _dock?.RefreshTitles();
    }

    // ---- the map picker
    public void V2ChipRefresh()
    {
        if (_dpMaps == null || !TestV2) return;
        try { _dpMaps.Sub = D.Map.Str("name") ?? ""; if (_dp3Maps != null) _dp3Maps.Sub = _dpMaps.Sub; _dock?.RefreshTitles(); _dock3?.RefreshTitles(); } catch (Exception) { }
    }

    void V2Pick(int l, int m)
    {
        Map2.NetClearSel();
        if ((l, m) == (D.Li, D.Mi)) return;
        D.Li = l; D.Mi = m;
        Map2.ResetSelection();
        D.Touched(); Tree(); Map2.Fit(); V3.Dirty(); Refresh2();
        if (Mode == "light") LightBuild();
        if (Mode == "surface") SurfRefresh();
        if (Mode == "ai") AiRefresh();
    }

    void V2MapMenu(Control at)
    {
        var m = DarkMenu.Make();
        m.ShowCheckMargin = true;
        int li = 0;
        foreach (var l in D.World.Objs("locations"))
        {
            m.Items.Add(new ToolStripMenuItem("▣  " + l.Str("name")) { Enabled = false });
            int mi = 0;
            foreach (var mp in l.Objs("maps"))
            {
                int a = li, b = mi;
                var it = new ToolStripMenuItem("      " + mp.Str("name")) { ForeColor = Theme.Text, Checked = (a, b) == (D.Li, D.Mi) };
                it.Click += (_, _) => V2Pick(a, b);
                m.Items.Add(it); mi++;
            }
            li++;
        }
        m.Items.Add(new ToolStripSeparator());
        DarkMenu.Item(m.Items, "✚  New map   (Ctrl+N)", NewMap);
        DarkMenu.Item(m.Items, "⌂  New location   (Ctrl+L)", NewLocation);
        DarkMenu.Item(m.Items, "⧉  Duplicate map   (Ctrl+D)", DupMap);
        DarkMenu.Item(m.Items, "✎  Rename   (F2)", Rename);
        m.Items.Add(new ToolStripSeparator());
        DarkMenu.Item(m.Items, "⇩  Import map (.blurmap)...", ImportMap);
        DarkMenu.Item(m.Items, "⇧  Export this map...", () => ExportMap());
        m.Items.Add(new ToolStripSeparator());
        DarkMenu.Item(m.Items, "✖  Delete map", DeleteMap, true);
        DarkMenu.Item(m.Items, "✖  Delete location", DeleteLocation, true);
        LastMenu = m;
        m.Show(at, new Point(0, at.Height + 2));
    }

    // ---- the windows
    string DockFile => Path.Combine(Paths.Tracks, "ui_dock_v2.json");
    JObj DockFileLoad() { try { if (File.Exists(DockFile) && Json.Load(DockFile) is JObj o) return o; } catch (Exception) { } return new JObj(); }

    /// the arrangement + the widths of the two columns
    JObj V2State()
    {
        var st = _dock!.SaveState();
        st["widthL"] = (long)Sz("dockL", 300); st["widthR"] = (long)Sz("dockR", 300);
        return st;
    }

    void V2ApplyState(JObj st)
    {
        _v2Loading = true;
        try
        {
            if (st.ContainsKey("widthL")) _sizes["dockL"] = st.Int("widthL");
            if (st.ContainsKey("widthR")) _sizes["dockR"] = st.Int("widthR");
            _dock!.Close(_dpActions!, quiet: true, force: true);
            _dock.LoadState(st);
            if (_dpActions!.Open) _dock.Close(_dpActions, quiet: true, force: true);   // an older arrangement had it: it is hidden now
        }
        finally { _v2Loading = false; }
        _v2Cols["dockL"] = _hostL!.Columns.Count; _v2Cols["dockR"] = _hostR!.Columns.Count;
        ApplySizes(false);
    }

    bool V2LoadAuto()
    {
        if (_test) return false;
        var f = DockFileLoad();
        if (f.Obj("auto") is not { } st) return false;
        V2ApplyState(st);
        return _dock!.Panels.Any(p => p.Open);
    }

    void V2SaveNow()
    {
        _v2SaveTm.Stop();
        if (_test || _dock == null || !TestV2) return;
        try { var f = DockFileLoad(); f["auto"] = V2State(); if (V3DockState() is { } s3) f["auto3"] = s3; Json.Save(f, DockFile); } catch (Exception) { }
    }

    /// something in the windows changed: show / hide the columns, fit their width to the number of columns, save soon
    void V2Changed()
    {
        if (!TestV2) return;
        if (!_v2Loading)
            foreach (var (name, h) in new[] { ("dockL", _hostL!), ("dockR", _hostR!) })
            {
                int n = h.Columns.Count;
                if (_v2Cols[name] == n) continue;
                _v2Cols[name] = n;
                if (n > 0) _sizes[name] = 300 + 290 * (n - 1);
            }
        V2Layout(); FitPanels(); G.Invalidate();
        if (!_v2Loading && !_test) { _v2SaveTm.Stop(); _v2SaveTm.Start(); }
    }

    /// the user closed a window: after the second one a small note tells where to get them back
    void V2UserClosed(DockPanel p)
    {
        if (!TestV2 || _v2WinBtn == null) return;
        Control at = Modern ? _v2WinBtn : _gear!;
        V2FlyToWindows();
        if (_v2Toasted) return;
        if (_dock!.Panels.Count(x => x.Open) > 1) return;
        _v2Toasted = true;
        V2Toast.ShowNear(at, "Closed some windows?", Modern ? "Bring them back from this button" : "Bring them back from ⚙ > Windows");
    }

    /// a spark flies from the ✕ just clicked to the Windows button (not when the window was closed in the menu itself)
    bool _fromMenu;
    /// Modern: to the ▤ Windows button of the rail. Classic: to ⚙ (its menu has Windows), which then blinks orange
    void V2FlyToWindows()
    {
        Control b = Modern ? _v2WinBtn! : _gear!;
        Action arrived = Modern ? _v2WinBtn!.Pulse : GearPulse;
        if (_fromMenu || _test || !b.Visible) { arrived(); return; }
        FlyDot.Fly(this, Cursor.Position, b.PointToScreen(new Point(b.Width / 2, b.Height / 2)), arrived);
    }

    /// ⚙ blinks orange a few times (Classic: "your closed window is in here")
    System.Windows.Forms.Timer? _gearTm; int _gearBlinks; Color _gearBack;
    public int GearBlinked;                      // for the robot test
    void GearPulse()
    {
        if (_gear == null) return;
        GearBlinked++;
        if (_gearTm == null)
        {
            _gearBack = _gear.BackColor;
            _gearTm = new System.Windows.Forms.Timer { Interval = 220 };
            _gearTm.Tick += (_, _) =>
            {
                _gearBlinks--;
                _gear.BackColor = _gearBlinks > 0 && _gearBlinks % 2 == 1 ? Theme.Orange : _gearBack;
                if (_gearBlinks <= 0) { _gearTm.Stop(); _gear.BackColor = _gearBack; }
            };
        }
        _gearBlinks = 7; _gear.BackColor = Theme.Orange; _gearTm.Start();
    }

    // ---- ready-made arrangements
    static readonly string[] V2Presets = { "Standard", "Two sides", "Side by side", "Map only" };

    void V2Preset(string name)
    {
        bool was = _v2Loading; _v2Loading = true;
        try
        {
            _dock!.Close(_dpActions!, quiet: true, force: true); _dock.CloseAll();
            switch (name)
            {
                case "Standard": _dock.Show(_dpMaps!); _dock.Show(_dpProps!); _dock.Show(_dpChecks!); break;
                case "Two sides": _dock.Show(_dpMaps!); _dock.Show(_dpProps!); _dock.Show(_dpChecks!, _hostR); break;
                case "Side by side":
                    _dock.Show(_dpMaps!); _dock.Show(_dpProps!);
                    _dock.DockTo(_dpChecks!, new DockDrop(_hostL!, _dpProps!.Group, "right", Rectangle.Empty)); break;
                case "Map only": break;
            }
        }
        finally { _v2Loading = was; }
        int cl = _hostL!.Columns.Count, cr = _hostR!.Columns.Count;
        _v2Cols["dockL"] = cl; _v2Cols["dockR"] = cr;
        _sizes["dockL"] = 300 + 290 * Math.Max(0, cl - 1); _sizes["dockR"] = 300 + 290 * Math.Max(0, cr - 1);
        ApplySizes(false); V2Layout();
        if (!_test) { _v2SaveTm.Stop(); _v2SaveTm.Start(); }
    }

    /// Tab: hide every window (the map gets all the room) / bring them back
    void V2ToggleFocus()
    {
        if (Mode == "3d" && V3.Docked) { V3ToggleFocus(); return; }
        if (_dock!.Panels.Any(p => p.Open && !p.NoClose))
        {
            _v2Hidden = V2State(); _dock.CloseAll();
            Say("Windows hidden: the map has all the room. Press F4 to bring them back");
        }
        else
        {
            if (_v2Hidden != null) V2ApplyState(_v2Hidden); else V2Preset("Standard");
            Say("Windows are back");
        }
    }

    // ---- the Windows button's menu
    void V2WindowsMenu(Control at)
    {
        V2Toast.HideNow();
        var m = DarkMenu.Make();
        m.ShowCheckMargin = true;
        V2FillWindows(m.Items);
        LastMenu = m;
        m.Show(at.PointToScreen(new Point(at.Width + 4, at.Height)), ToolStripDropDownDirection.AboveRight);
    }

    /// the bottom bar's Layout button: the layout of the whole window, then the windows
    void V2LayoutMenu(Control at)
    {
        var m = DarkMenu.Make();
        m.ShowCheckMargin = true;
        m.Items.Add(new ToolStripMenuItem(Lang.T("Layout of the window")) { Enabled = false });
        LayoutItems(m.Items);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem(Lang.T("Windows")) { Enabled = false });
        V2FillWindows(m.Items);
        DarkMenu.Item(m.Items, "Settings", () => SetMode("settings"));
        LastMenu = m;
        m.Show(at.PointToScreen(new Point(at.Width, 0)), ToolStripDropDownDirection.AboveLeft);
    }

    void V2FillWindows(ToolStripItemCollection items)
    {
        var mgr = Mode == "3d" && V3.Docked ? _dock3! : _dock!;        // the 3D tab has windows of its own
        foreach (var p in mgr.Panels.Where(q => q.Key != "actions"))      // Actions is hidden for now (Save / Play / Build are in the bottom bar)
        {
            var dp = p;
            var mi = DarkMenu.Item(items, p.Key == "checks" ? "Checks" : p.Title, () => { _fromMenu = true; try { if (dp.Open) mgr.Close(dp); else mgr.Show(dp); } finally { _fromMenu = false; } }, false, !p.NoClose);
            mi.Checked = p.Open;
        }
        items.Add(new ToolStripSeparator());
        if (mgr != _dock) { DarkMenu.Item(items, "Hide or show all windows   (F4)", V2ToggleFocus); DarkMenu.Item(items, "Reset windows", V2ResetWindows); return; }   // the saved layouts are the map tabs'
        var lay = DarkMenu.Sub(items, "Window layouts");
        foreach (var n in V2Presets) { string nn = n; DarkMenu.Item(lay.DropDownItems, nn, () => V2Preset(nn)); }
        var saved = DockFileLoad().Obj("layouts");
        if (saved is { Count: > 0 })
        {
            lay.DropDownItems.Add(new ToolStripSeparator());
            foreach (var k in saved.Keys.OrderBy(x => x, StringComparer.Ordinal))
            {
                string kk = k;
                var it = new ToolStripMenuItem(kk) { ForeColor = Theme.Text };
                it.Click += (_, _) => { if (DockFileLoad().Obj("layouts")?.Obj(kk) is { } st) { V2ApplyState(st); V2SaveNow(); Say($"Window layout '{kk}' loaded"); } };
                lay.DropDownItems.Add(it);
            }
        }
        lay.DropDownItems.Add(new ToolStripSeparator());
        DarkMenu.Item(lay.DropDownItems, "Save this arrangement as...", V2SaveNamed);
        if (saved is { Count: > 0 })
        {
            var del = DarkMenu.Sub(lay.DropDownItems, "Delete a saved arrangement");
            foreach (var k in saved.Keys.OrderBy(x => x, StringComparer.Ordinal))
            {
                string kk = k;
                var it = new ToolStripMenuItem(kk) { ForeColor = Theme.Bad };
                it.Click += (_, _) => { var f = DockFileLoad(); f.Obj("layouts")?.Remove(kk); try { Json.Save(f, DockFile); } catch (Exception) { } Say($"Window layout '{kk}' deleted"); };
                del.DropDownItems.Add(it);
            }
        }
        DarkMenu.Item(items, "Hide or show all windows   (F4)", V2ToggleFocus);
        DarkMenu.Item(items, "Reset windows", V2ResetWindows);
    }

    void V2SaveNamed()
    {
        string? n = Ask("Save arrangement", "Name of this window arrangement:", "")?.Trim();
        if (string.IsNullOrEmpty(n)) return;
        var f = DockFileLoad(); var l = f.Obj("layouts") ?? new JObj();
        l[n] = V2State(); f["layouts"] = l; f["auto"] = V2State();
        try { Json.Save(f, DockFile); Say($"Window layout '{n}' saved"); } catch (Exception e) { Say("Could not save: " + e.Message, Theme.Bad); }
    }

    public void V2ResetWindows()
    {
        V2Preset("Standard");
        V3DockReset();
        Say("Windows are back where they started");
    }
}
