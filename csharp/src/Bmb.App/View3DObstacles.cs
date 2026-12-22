// The 3D tab's Obstacles window: things on the road, put there automatically or picked and placed by hand. They are normal
// placed objects (move, turn, delete, Ctrl+Z like any other), marked "obs": "auto" / "hand".
using Bmb.Core;

namespace Bmb.App;

public sealed partial class View3D
{
    Panel? _obPanel; Label _obInfo = null!, _obOwn = null!, _obHandInfo = null!; ListBox _obList = null!; CheckBox _obOld = null!; readonly List<CheckBox> _obSolids = new(); readonly List<(string Kind, Button B)> _obHandBtns = new();
    readonly ObstacleOpt _obOpt = new() { Kinds = new() { "container", "barrier", "barrel", "cone" } };
    readonly List<string> _obKeys = new(); bool _obFilling, _obPickOwn;
    /// placing obstacles by hand: a click in the view puts one, facing across the road
    public bool ObHand { get; private set; }
    string? _obHandKind;

    public Panel ObstaclePanel() => _obPanel ??= BuildObstacles();

    Panel BuildObstacles()
    {
        // three pages: Automatic (the program picks the places), By hand (you click), On the road (the list)
        var box = new Panel { BackColor = Pn, Dock = DockStyle.Fill };
        var dim = ColorTranslator.FromHtml("#8a98a8"); var small = new Font("Segoe UI", 8.5f);
        TableLayoutPanel Grid(int cols)
        {
            var t = new TableLayoutPanel { ColumnCount = cols, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, BackColor = Pn, Margin = new Padding(0), GrowStyle = TableLayoutPanelGrowStyle.AddRows };
            for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
            return t;
        }
        T Fill<T>(T c, int h = 32) where T : Control { c.AutoSize = false; c.Dock = DockStyle.Fill; c.Height = h; c.MinimumSize = new Size(0, h); c.Margin = new Padding(2); return c; }
        // a page that scrolls with the program's own scroll bar; everything in it is as wide as the window
        (ScrollHost Host, Action<Control> Add) Page()
        {
            var page = new Panel { BackColor = Pn, AutoScroll = true, Padding = new Padding(0, 0, 0, 8) };
            var rows = Grid(1); rows.Dock = DockStyle.None; rows.Location = new Point(10, 4); page.Controls.Add(rows);
            var host = new ScrollHost { Dock = DockStyle.Fill, BackColor = Pn }; host.Take(page);
            // as wide as the window, with or without a scroll bar
            void Wide() { int w = Math.Max(160, host.Width - 24); if (rows.MaximumSize.Width == w) return; rows.MinimumSize = new Size(0, 0); rows.MaximumSize = new Size(w, 0); rows.MinimumSize = new Size(w, 0); }
            host.Resize += (_, _) => Wide(); Wide();
            return (host, c => rows.Controls.Add(c));
        }
        Label Head(string t) => new() { Text = t, AutoSize = true, ForeColor = ColorTranslator.FromHtml("#8fb6e0"), Font = Theme.Bold, Margin = new Padding(0, 10, 0, 3) };
        Label Note(string t) => new() { Text = t, AutoSize = true, Dock = DockStyle.Fill, ForeColor = dim, Font = small, Margin = new Padding(2, 2, 0, 4) };
        Control Line(string label, Control c)
        {
            var t = Grid(2); t.ColumnStyles[0] = new ColumnStyle(SizeType.Absolute, 96); t.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 100);
            t.Controls.Add(new Label { Text = label, AutoSize = false, Dock = DockStyle.Fill, Height = 28, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Fg, Margin = new Padding(0) });
            c.Dock = DockStyle.Fill; t.Controls.Add(c);
            return t;
        }
        ComboBox Pick((string Key, string Text)[] items, Action<string> set)
        {
            var c = Theme.Combo(140); c.Items.AddRange(items.Select(i => (object)i.Text).ToArray()); c.SelectedIndex = 0;
            c.SelectedIndexChanged += (_, _) => set(items[Math.Max(0, c.SelectedIndex)].Key);
            return c;
        }

        // ---- page 1
        var (auto, a) = Page();
        a(Head("1  WHAT"));
        var ks = Grid(2);
        foreach (var k in Layout.ObstacleKinds)
        {
            string key = k.Key;
            var c = Theme.Check(k.Name, _obOpt.Kinds.Contains(key), v => { if (v) _obOpt.Kinds.Add(key); else _obOpt.Kinds.Remove(key); });
            c.ForeColor = Fg; c.Font = small; Look.Tip(c, k.Name); c.AutoSize = false; c.AutoEllipsis = true; c.Dock = DockStyle.Fill; c.Height = 24; c.Margin = new Padding(0); ks.Controls.Add(c);
        }
        a(ks);
        var own = Grid(2);
        own.Controls.Add(Look.Tip(Fill(Theme.Btn("＋ My own object", () => { StopPlacing(); _obPickOwn = true; ObRefresh(); })), "Then click an object in the Object library: it joins the automatic obstacles"));
        own.Controls.Add(Fill(Theme.Btn("✖ Forget mine", () => { _obOpt.Own.Clear(); _obPickOwn = false; ObRefresh(); })));
        a(own);
        _obOwn = Note(""); _obOwn.ForeColor = ColorTranslator.FromHtml("#f0e080"); a(_obOwn);
        a(Head("2  WHERE"));
        var n = new Spin("", _obOpt.Spots, 1, 1, 40, "0"); n.Set += v => _obOpt.Spots = (int)v; a(Line("How many", n));
        a(Line("Side", Pick(new[] { ("mix", "Everywhere"), ("left", "Left side"), ("middle", "Middle"), ("right", "Right side") }, v => _obOpt.Where = v)));
        a(Line("Shape", Pick(new[] { ("mix", "Mixed"), ("one", "One thing"), ("group", "Small group"), ("slalom", "Slalom"), ("gate", "Gate (drive between)") }, v => _obOpt.Shape = v)));
        a(Head("3  GO"));
        CheckBox Solid()
        {
            var c = Theme.Check("Solid: big things stop a car", _obOpt.Solid, v => { _obOpt.Solid = v; foreach (var q in _obSolids) if (q.Checked != v) q.Checked = v; });
            c.ForeColor = Fg; _obSolids.Add(c);
            return Look.Tip(c, "On: containers, barriers, vehicles and skips stand like a wall. Off: cars push them away or break them. Barrels, cones, crates and tyres always break or roll away");
        }
        a(Solid());
        var go = Grid(2); go.Controls.Add(Fill(Theme.Colored("✔ Place them", "#1f9d55", () => ObAuto(false)), 36));
        go.Controls.Add(Look.Tip(Fill(Theme.Colored("✖ Delete all", "#c0392b", ObRemoveAll), 36), ObAllTip)); a(go);
        var go2 = Grid(2);
        go2.Controls.Add(Look.Tip(Fill(Theme.Btn("🎲 Other places", () => ObAuto(true))), "Takes the automatic ones away and puts new ones somewhere else"));
        go2.Controls.Add(Fill(Theme.Btn("✖ Remove automatic", () => ObClear("auto"))));
        a(go2);
        a(Note("Placing again replaces the automatic ones. Things you placed by hand stay."));

        // ---- page 2
        var (hand, h) = Page();
        h(Head("CLICK WHAT YOU WANT, THEN CLICK ON THE ROAD"));
        var hg = Grid(2);
        foreach (var (key, name) in Layout.ObstacleKinds.Select(k => (k.Key, k.Name)).Append(("", "From the library")))
        {
            string k = key; var b = Fill(Theme.Btn(name, () => { if (ObHand && _obHandKind == k) StopPlacing(); else { _obHandKind = k; ObHandStart(); } }), 34);
            _obHandBtns.Add((k, b)); hg.Controls.Add(b);
        }
        h(hg);
        h(Solid());
        _obHandInfo = Note(""); _obHandInfo.ForeColor = ColorTranslator.FromHtml("#f0e080"); h(_obHandInfo);
        h(Note("Press Esc or the orange button to stop. Move, turn or delete one like any other object (G, R, Delete)."));

        // ---- page 3
        var list = new Panel { BackColor = Pn, Padding = new Padding(10, 6, 8, 6), Dock = DockStyle.Fill };
        _obList = new ListBox { BackColor = ColorTranslator.FromHtml("#08111f"), ForeColor = Fg, BorderStyle = BorderStyle.None, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended };
        _obList.SelectedIndexChanged += (_, _) =>
        {
            if (_obFilling) return;
            var keys = _obList.SelectedIndices.Cast<int>().Where(i => i < _obKeys.Count).Select(i => _obKeys[i]).Where(k => k.StartsWith("obj:")).ToList();
            StopPlacing();
            if (keys.Count == 1) Select(keys[0]); else if (keys.Count > 1) SetMulti(keys);
        };
        var lh = new ScrollHost { Dock = DockStyle.Fill, BackColor = _obList.BackColor }; lh.Take(_obList);
        var lb = Grid(2); lb.Dock = DockStyle.Bottom;
        lb.Controls.Add(Fill(Theme.Btn("🎯 Look at it", () => { if (PickOf(Sel) is { } p) { Target = (double[])p.Pos.Clone(); Dist = Math.Min(Dist, 60); G.Invalidate(); } })));
        lb.Controls.Add(Fill(Theme.Btn("✖ Delete picked", ObDeletePicked)));
        var all = Look.Tip(Fill(Theme.Colored("✖ Delete all", "#c0392b", ObRemoveAll)), ObAllTip); lb.Controls.Add(all); lb.SetColumnSpan(all, 2);
        _obOld = Theme.Check("Also the builder's old fixed set", false, v => { if (_obFilling) return; D.Snapshot(); D.Map["obstacles"] = v; D.Touched(); Dirty(); Edited?.Invoke(); Ensure(); });
        _obOld.ForeColor = Fg; Look.Tip(_obOld, "The old Obstacles tick of the map tab: containers, barriers and barrels at fixed places, made at the build. You can not move them");
        lb.Controls.Add(_obOld); lb.SetColumnSpan(_obOld, 2);
        list.Controls.Add(lh); list.Controls.Add(lb); lh.BringToFront();

        // ---- the page buttons + the count
        var body = new Panel { Dock = DockStyle.Fill, BackColor = Pn }; body.Controls.Add(auto); body.Controls.Add(hand); body.Controls.Add(list);
        var pages = new Control[] { auto, hand, list };
        void Go(int i) { if (i != 1) StopPlacing(); for (int q = 0; q < 3; q++) pages[q].Visible = q == i; }
        var tabs = Grid(3); tabs.Padding = new Padding(8, 6, 8, 0);
        string[] names = { "Automatic", "By hand", "On the road" };
        for (int i = 0; i < 3; i++) { int q = i; var r = Fill(Theme.Radio(names[i], null, () => Go(q))); r.TextAlign = ContentAlignment.MiddleCenter; r.Checked = i == 0; tabs.Controls.Add(r); }
        _obInfo = new Label { AutoSize = false, Height = 24, Dock = DockStyle.Top, ForeColor = ColorTranslator.FromHtml("#f0e080"), Padding = new Padding(10, 4, 4, 0), AutoEllipsis = true };
        box.Controls.Add(body); box.Controls.Add(_obInfo); box.Controls.Add(tabs); body.BringToFront();
        Go(0);
        return box;
    }

    public List<int> ObIndexes(string? how) => D.Map.Objs("objects").Select((o, i) => (o, i)).Where(q => q.o.Str("obs") is { } h && (how == null || h == how)).Select(q => q.i).ToList();

    void ObHandStart()
    {
        _obPickOwn = false;
        string? id = null;
        if (_obHandKind is { Length: > 0 } hk)
        {
            var k = Layout.ObstacleKinds.First(q => q.Key == hk); var ids = (_obOpt.Solid && k.Fixed.Length > 0 ? k.Fixed : k.Loose).Where(Layout.Catalog().ContainsKey).ToList();
            if (ids.Count > 0) id = ids[Random.Shared.Next(ids.Count)];
        }
        StopPlacing(); Select(null);
        ObHand = true;
        if (id != null) { Placing = Layout.Catalog()[id]; G.Cursor = Cursors.Cross; Info($"Placing {Placing.Str("name")}: click where it should stand", YellowInfo); }
        ObRefresh();
    }

    /// StopPlacing: the hand mode ends with it
    void ObStop() { if (!ObHand && !_obPickOwn) return; ObHand = false; _obPickOwn = false; ObRefresh(); }

    /// a click in the object library while this window waits for one. true = taken
    bool ObLibrary(JObj e)
    {
        if (_obPickOwn)
        {
            if (!Terrain.IsRamp(e) && !_obOpt.Own.Contains(e.Str("id")!)) _obOpt.Own.Add(e.Str("id")!);
            _obPickOwn = false; ObRefresh();
            return true;
        }
        return false;
    }

    /// the placed object as an obstacle: across the road, solid when it is only a shape and Solid is on
    void ObHandPlace(double[] p, JObj e)
    {
        double turn = 0, best = 1e18;
        if (D.Road() is { } rr)
            foreach (var q in Network.Get(D.Map, rr).Drivable())
                for (int i = 0; i < q.Count; i++) { double d = Math.Pow(q.Centre[i].X - p[0], 2) + Math.Pow(q.Centre[i].Z - p[2], 2); if (d < best) { best = d; turn = q.Heading[i]; } }
        double mx = 0, mz = 0;
        if (e.Arr("lo") is { } lo && e.Arr("hi") is { } hi)
        {
            double wx = Json.D(hi[0]) - Json.D(lo[0]), wz = Json.D(hi[2]) - Json.D(lo[2]);
            if (wz > wx) turn += Math.PI / 2;
            mx = (Json.D(lo[0]) + Json.D(hi[0])) / 2; mz = (Json.D(lo[2]) + Json.D(hi[2])) / 2;
        }
        double c = Math.Cos(turn), s = Math.Sin(turn);
        var objs = ObjsCopy(); var edits = EditsCopy();
        objs.Add(new JObj { ["id"] = e.Str("id"), ["x"] = Py.RoundN(p[0] - (mx * c + mz * s), 2), ["z"] = Py.RoundN(p[2] - (-mx * s + mz * c), 2), ["h"] = Py.RoundN(Math.Max(0, p[1] - Ground), 2), ["turn"] = Py.RoundN(turn, 4), ["group"] = "Obstacles", ["obs"] = "hand" });
        string key = "obj:" + (objs.Count - 1);
        if (_obOpt.Solid && e.Str("kind") is "scenery" or "import") edits[key] = new JObj { ["solid"] = true };
        Sel = key;
        SetObjects(objs, edits);
        if (_obHandKind is { Length: > 0 }) { string? keep = Sel; ObHandNext(); Sel = keep; }
    }

    /// the next one of the same kind (another colour)
    void ObHandNext()
    {
        var k = Layout.ObstacleKinds.First(q => q.Key == _obHandKind); var ids = _obOpt.Solid && k.Fixed.Length > 0 ? k.Fixed : k.Loose;
        if (!ids.Contains(Placing?.Str("id"))) return;             // one picked from the library stays
        ids = ids.Where(Layout.Catalog().ContainsKey).ToArray();
        Placing = Layout.Catalog()[ids[Random.Shared.Next(ids.Length)]];
    }

    public int ObAuto(bool shuffle)
    {
        StopPlacing(); Select(null);
        var road = D.Road(); var info = D.Info();
        if (road == null || info == null) return 0;
        if (_obOpt.Kinds.Count + _obOpt.Own.Count == 0) { Info("Tick at least one kind of obstacle first", YellowInfo); return 0; }
        if (shuffle) _obOpt.Seed = Random.Shared.Next(1, 1 << 30);
        var (objs, edits) = Without(ObIndexes("auto").ToHashSet(), EditsCopy());
        // a copy of the map without the earlier automatic ones: that is what the new ones must keep clear of
        var m = Share.Copy(D.Map); m["objects"] = objs; m["edits"] = edits;
        List<ObstacleSpot> spots;
        try { spots = Layout.AutoObstacles(road, info, m, _obOpt); }
        catch (Exception e) when (e is not OutOfMemoryException) { _pendingMoved = null; Info("Could not place obstacles: " + e.Message, YellowInfo); return 0; }
        foreach (var s in spots)
        {
            objs.Add(new JObj { ["id"] = s.Id, ["x"] = Py.RoundN(s.X, 2), ["z"] = Py.RoundN(s.Z, 2), ["h"] = Py.RoundN(s.H, 2), ["turn"] = Py.RoundN(s.Turn, 4), ["group"] = "Obstacles (auto)", ["obs"] = "auto" });
            if (s.Solid) edits["obj:" + (objs.Count - 1)] = new JObj { ["solid"] = true };
        }
        SetObjects(objs, edits);
        Info(spots.Count == 0 ? "No free place found: the road is too narrow, too steep or already full" : $"{spots.Count} automatic obstacles placed - Ctrl+Z undoes", YellowInfo);
        return spots.Count;
    }

    void ObClear(string? how)
    {
        var gone = ObIndexes(how).ToHashSet();
        StopPlacing(); Select(null);
        if (gone.Count == 0) { Info("There is nothing to remove", YellowInfo); return; }
        var (o, e) = Without(gone, EditsCopy());
        SetObjects(o, e);
        Info($"{gone.Count} obstacles removed - Ctrl+Z undoes", YellowInfo);
    }

    const string ObAllTip = "Everything in the On the road list goes: automatic, placed by hand, normal objects on the road, and the builder's old fixed set. Ctrl+Z brings it back";
    /// everything the list shows, in one undo step: also normal placed objects on the road and the old fixed set
    void ObRemoveAll()
    {
        StopPlacing(); Select(null);
        var gone = ObIndexes(null).ToHashSet(); bool old = D.Map.Truthy("obstacles");
        if (D.Road() is { } road && D.Info() is { } info)
            foreach (var q in Layout.Obstacles(road, info, D.Map)) if (q.Key.StartsWith("obj:")) gone.Add(int.Parse(q.Key[4..]));
        if (gone.Count == 0 && !old) { Info("There is nothing to remove", YellowInfo); return; }
        var (o, e) = Without(gone, EditsCopy());
        SetObjects(o, e, () => D.Map["obstacles"] = false);
        Info("All obstacles removed - Ctrl+Z undoes", YellowInfo);
    }

    void ObDeletePicked()
    {
        var gone = _obList.SelectedIndices.Cast<int>().Where(i => i < _obKeys.Count).Select(i => _obKeys[i]).Where(k => k.StartsWith("obj:")).Select(k => int.Parse(k[4..])).ToHashSet();
        if (gone.Count == 0) { Info("Pick one in the list first", YellowInfo); return; }
        Select(null);
        var (o, e) = Without(gone, EditsCopy());
        SetObjects(o, e);
    }

    /// the list and the texts, after every change of the map
    void ObRefresh()
    {
        if (_obPanel == null) return;
        _obFilling = true;
        try
        {
            var road = D.Road(); var info = D.Info();
            var obs = road != null && info != null ? Layout.Obstacles(road, info, D.Map) : new();
            var objs = D.Map.Arr("objects"); var cat = Layout.Catalog();
            _obKeys.Clear(); _obList.BeginUpdate(); _obList.Items.Clear();
            foreach (var g in obs.Where(o => o.Key.StartsWith("obj:")).OrderByDescending(o => o.Hard))
            {
                var o = (JObj)objs![int.Parse(g.Key[4..])]!; string name = cat.GetValueOrDefault(o.Str("id") ?? "")?.Str("name") ?? g.Key;
                string how = o.Str("obs") switch { "auto" => "automatic", "hand" => "by hand", _ => "placed object" };
                _obKeys.Add(g.Key); _obList.Items.Add($"{(g.Hard ? "■" : "▫")} {name}  ({Lang.T(how)})");
            }
            // the builder's own things as one line: they can not be picked
            int set = obs.Count(o => !o.Key.StartsWith("obj:") && !o.Key.StartsWith("wall:"));
            if (set > 0) { _obKeys.Add(""); _obList.Items.Add($"·  {Lang.T("the builder's old fixed set")}: {set}"); }
            _obList.EndUpdate();
            _obInfo.Text = obs.Count == 0 ? "No obstacles on the road" : $"{obs.Count(o => o.Hard)} stop a car, {obs.Count(o => !o.Hard)} break or roll away";
            _obOwn.Text = _obPickOwn ? "Now click an object in the Object library" : _obOpt.Own.Count == 0 ? "" : string.Join(", ", _obOpt.Own.Select(i => cat.GetValueOrDefault(i)?.Str("name") ?? i));
            _obOwn.Visible = _obOwn.Text != ""; _obHandInfo.Visible = ObHand;
            foreach (var (k, b) in _obHandBtns) b.BackColor = ObHand && _obHandKind == k ? Theme.Orange : Theme.Glass;
            _obHandInfo.Text = !ObHand ? "" : _obHandKind == "" && Placing == null ? "Now click an object in the Object library" : "Now click on the road";
            _obOld.Checked = D.Map.Truthy("obstacles");
        }
        catch (Exception e) when (e is not OutOfMemoryException) { _obInfo.Text = e.Message; }
        finally { _obFilling = false; }
    }
}
