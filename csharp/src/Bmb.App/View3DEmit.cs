// The 3D tab's "Sounds" and "Particles" sub-tabs: small spheres you place, click and drag; each is a sound or an effect of the game's own
// (Emitters.cs), fixed in place or attached to one of your moving objects (it then follows the object, like the train sounds of the game).
// Particles can run all the time or start when a car drives through a trigger box.
using Bmb.Core;

namespace Bmb.App;

public sealed partial class View3D
{
    public bool SoundTab => Active && SceneMode == "3d" && Sub == "sound";
    public bool FxTab => Active && SceneMode == "3d" && Sub == "fx";
    public bool EmitTab => SoundTab || FxTab;
    /// objects are drawn moving (Animation, Sounds and Particles sub-tabs)
    public bool AnimOn => AnimTab || EmitTab;
    string EmKind => Sub == "sound" ? "sound" : "fx";
    public int EmSel = -1;
    public bool EmPlacing, EmTrigPlacing;
    string _emNewId = "";
    int _emDrag = -1; bool _emDragMoved; (int X, int Y) _emDragFrom;
    Label? _emTime;
    RadioButton _subSound = null!, _subFx = null!;
    // the move / turn handles of the picked sound or effect
    string _emMode = "move";                       // "move" | "rotate" (effects only)
    string? _emDragAxis, _emHot;                   // "x" | "up" | "z" | "ring"
    double[] _emDragC0 = new double[3], _emDragDir = new double[3]; double _emDragLn, _emDragA0, _emDragYaw0, _emOrient; (double X, double Y) _emDragSd, _emDragSc;
    // the look of the effects (a rough picture; the game draws the real one)
    bool _fxPlay; double _fxT; System.Windows.Forms.Timer? _fxTimer;

    static Color Col(Rgba c) => Color.FromArgb(255, (int)(c.R * 255), (int)(c.G * 255), (int)(c.B * 255));
    static readonly Rgba SoundCol = new(.25f, .8f, 1f), FxCol = new(1f, .55f, .15f);

    // ---- the data
    List<object?>? EmList(string kind, bool create = false)
    {
        string key = Emitters.Key(kind);
        var l = D.Map.Arr(key);
        if (l == null && create) { l = new List<object?>(); D.Map[key] = l; }
        return l;
    }
    JObj? EmAt(int i) => EmList(EmKind) is { } l && i >= 0 && i < l.Count ? l[i] as JObj : null;
    EmitterItem? EmItem(JObj e, string kind) => kind == "sound" ? Emitters.Sound(e.Str("id")) : Emitters.FxItem(e.Str("id"));

    // A linked sound / effect is measured FROM ITS OBJECT: lx, ly, lz = its place in the object's own frame (turned with the object), "rot" = its
    // turn relative to the object. So it follows the object when the object is moved or turned in the Objects sub-tab, and while it animates.
    // x, y, z (and "wrot") are the same place worked out in the world for when the object stands at its first spot: that is what the build uses.
    static double[] Rot(double d, double dx, double dz) { double c = Math.Cos(d), s = Math.Sin(d); return new[] { c * dx + s * dz, -s * dx + c * dz }; }
    static double Wrap(double deg) { deg %= 360; return Math.Round(deg > 180 ? deg - 360 : deg <= -180 ? deg + 360 : deg, 1); }

    /// the object a linked emitter is measured from, as it stands at the preview time (false = not linked / the object does not move)
    bool EmParent(JObj e, out double[] P, out double T)
    {
        P = Array.Empty<double>(); T = 0;
        if (e.Str("link") is not { } k || AnimOf(k) == null || !e.ContainsKey("lx") || !_rest.TryGetValue(k, out var r)) return false;
        if (PoseOf(k) is { } po) { P = po.P; T = po.Turn; } else { P = r.P; T = r.T; }
        return true;
    }

    /// where it is drawn: attached ones follow their object's pose at the preview time
    double[] EmPos(JObj e)
    {
        if (EmParent(e, out var P, out var T)) { var o = Rot(T, e.Num("lx"), e.Num("lz")); return V(P[0] + o[0], P[1] + e.Num("ly"), P[2] + o[1]); }
        return V(e.Num("x"), e.Num("y"), e.Num("z"));
    }

    /// the way an effect faces, in the world (radians; 0 = +Z)
    double EmYaw(JObj e) => e.Num("rot") * Math.PI / 180 + (EmParent(e, out _, out var T) ? T : 0);

    /// a drawn place stored back (in the object's frame when it is linked)
    void EmStore(JObj e, double[] disp)
    {
        if (EmParent(e, out var P, out var T)) { var o = Rot(-T, disp[0] - P[0], disp[2] - P[2]); e["lx"] = Math.Round(o[0], 2); e["ly"] = Math.Round(disp[1] - P[1], 2); e["lz"] = Math.Round(o[1], 2); }
        else { e["x"] = Math.Round(disp[0], 2); e["y"] = Math.Round(disp[1], 2); e["z"] = Math.Round(disp[2], 2); }
        EmSync();
    }

    static void Put(JObj e, string f, double v) { v = Math.Round(v, 2); if (!e.ContainsKey(f) || Math.Abs(e.Num(f) - v) > 1e-9) e[f] = v; }

    /// the world place / turn of every linked emitter from where its object stands at rest now (run after every change and scene rebuild)
    public void EmSync()
    {
        if (D?.Map == null) return;
        foreach (string kind in new[] { "sound", "fx" })
            foreach (var e in Emitters.List(D.Map, kind))
            {
                if (e.Str("link") is not { } k || AnimOf(k) == null || !_rest.TryGetValue(k, out var r)) continue;
                if (!e.ContainsKey("lx"))
                {
                    // first time (or a new object): measure it from where it is now
                    var o = Rot(-r.T, e.Num("x") - r.P[0], e.Num("z") - r.P[2]);
                    e["lx"] = Math.Round(o[0], 2); e["ly"] = Math.Round(e.Num("y") - r.P[1], 2); e["lz"] = Math.Round(o[1], 2);
                    e["rot"] = Wrap(e.Num("rot") - r.T * 180 / Math.PI);
                }
                var w = Rot(r.T, e.Num("lx"), e.Num("lz"));
                Put(e, "x", r.P[0] + w[0]); Put(e, "y", r.P[1] + e.Num("ly")); Put(e, "z", r.P[2] + w[1]);
                Put(e, "wrot", e.Num("rot") + r.T * 180 / Math.PI);
            }
    }

    /// follow another object (or none): it keeps its place in the world, then is measured from the new object
    void EmLinkTo(string? nk, string say)
    {
        var e = EmAt(EmSel); if (e == null) return;
        D.Snapshot();
        if (e.ContainsKey("wrot")) e["rot"] = Wrap(e.Num("wrot"));
        foreach (var f in new[] { "lx", "ly", "lz", "wrot" }) e.Remove(f);
        if (nk == null) e.Remove("link"); else e["link"] = nk;
        EmCommit(say);
    }

    void EmCommit(string say)
    {
        EmSync();
        D.Touched(); Edited?.Invoke();
        _f.Say(say + " - Ctrl+Z undoes, Build + install puts it in the game");
        EmSettings(); G.Invalidate();
    }

    void EmAddAt(double[] at, string? link = null)
    {
        var items = Emitters.Of(EmKind);
        var item = items.FirstOrDefault(i => i.Id == _emNewId) ?? items[0];
        D.Snapshot();
        var l = EmList(EmKind, true)!;
        var e = new JObj { ["id"] = item.Id, ["x"] = Math.Round(at[0], 2), ["y"] = Math.Round(at[1], 2), ["z"] = Math.Round(at[2], 2) };
        if (link != null) e["link"] = link;
        if (EmKind == "fx") e["start"] = "race";
        l.Add(e); EmSel = l.Count - 1;
        EmCommit($"{(EmKind == "sound" ? "Sound" : "Effect")} added: {item.Name}");
    }

    void EmField(string field, object? v, string say)
    {
        var e = EmAt(EmSel); if (e == null) return;
        D.Snapshot();
        if (v == null) e.Remove(field); else e[field] = v;
        EmCommit(say);
    }

    void EmDelete()
    {
        var l = EmList(EmKind);
        if (l == null || EmSel < 0 || EmSel >= l.Count) { _f.Say("Click one of the spheres (or the list) first"); return; }
        D.Snapshot();
        l.RemoveAt(EmSel);
        if (l.Count == 0) D.Map.Remove(Emitters.Key(EmKind));
        EmSel = Math.Min(EmSel, l.Count - 1);
        EmCommit("Deleted");
    }

    void EmDuplicate()
    {
        var e = EmAt(EmSel); var l = EmList(EmKind);
        if (e == null || l == null) return;
        D.Snapshot();
        var c = Share.Copy(e);
        if (c.ContainsKey("lx")) c["lx"] = Math.Round(e.Num("lx") + 6, 2); else c["x"] = Math.Round(e.Num("x") + 6, 2);
        l.Add(c); EmSync(); EmSel = l.Count - 1;
        EmCommit("Copied (moved 6 m to the side)");
    }

    void EmFrame(int i)
    {
        var e = EmAt(i); if (e == null) return;
        Target = EmPos(e); Dist = Math.Clamp(Dist, 40, 120); DriveT = null; CamAnim = null; G.Invalidate();
    }

    // ---- for the robot test
    public void EmitAddTest(double[] at, string? link) => EmAddAt(at, link);
    public int EmCountOf(string kind) => EmList(kind)?.Count ?? 0;
    public JObj? EmGet(string kind, int i) => EmList(kind) is { } l && i >= 0 && i < l.Count ? l[i] as JObj : null;
    public (int X, int Y)? EmScreenOf(string kind, int i) { var e = EmGet(kind, i); if (e == null || Screen(EmPos(e)) is not { } s) return null; return ((int)s.X, (int)s.Y); }
    public void EmFieldTest(string f, object? v) => EmField(f, v, "test");
    public void EmSelect(int i) { EmSel = i; EmSettings(); G.Invalidate(); }
    public void EmitDeleteTest() => EmDelete();
    public (int X, int Y)? EmHandleScreen(string n)
    {
        if (EmGeom() is not { } g) return null;
        var d = AxisDir(n, g.Tn);
        return Screen(V(g.C[0] + d[0] * g.Ln * .6, g.C[1] + d[1] * g.Ln * .6, g.C[2] + d[2] * g.Ln * .6)) is { } s ? ((int)s.X, (int)s.Y) : null;
    }
    public double[]? EmPosOf(string kind, int i) => EmGet(kind, i) is { } e ? EmPos(e) : null;
    public double AnimKeyY(string key, double t) => (AnimOf(key)?.Arr("keys") ?? new()).OfType<JObj>().Where(k => Math.Abs(k.Num("t") - t) < 1e-6).Select(k => k.Num("y")).DefaultIfEmpty(double.NaN).First();
    public void FxPlayTest() => FxPlayToggle();
    public bool FxPlaying => _fxPlay;
    public (int X, int Y)? KeyDotScreen(string key, int i)
    {
        var ks = AnimOf(key) is { } a ? AnimEval.Keys(a) : null;
        if (ks == null || i >= ks.Count || Screen(V(ks[i].Num("x"), ks[i].Num("y") + .4, ks[i].Num("z"))) is not { } s) return null;
        return ((int)s.X, (int)s.Y);
    }

    // ---- the sub-tab buttons
    void MakeEmitRadios(TableLayoutPanel subs)
    {
        _subSound = Theme.Radio("♪ Sounds - beta", "#2a3a52", () => SetSub("sound"));
        _subFx = Theme.Radio("✺ Particles - beta", "#2a3a52", () => SetSub("fx"));
        foreach (var r in new[] { _subSound, _subFx }) { r.Font = Theme.Bold; r.FlatAppearance.CheckedBackColor = ColorTranslator.FromHtml("#c08a1a"); }
        Look.Tip(_subSound, "Place sounds of the game on the map: fixed, or following one of your moving objects");
        Look.Tip(_subFx, "Place smoke, fire, sparks, water ... of the game: always on, or started by a trigger box; fixed or on a moving object");
        subs.ColumnCount = 4; subs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); subs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        subs.Controls.Add(_subSound, 2, 0); subs.Controls.Add(_subFx, 3, 0);
    }

    // ---- the panel (right column)
    public void EmSettings()
    {
        if (_animSet == null || !EmitTab) return;
        _animSet.SuspendLayout();
        foreach (Control c in _animSet.Controls.Cast<Control>().ToList()) c.Dispose();
        _animSet.Controls.Clear();
        bool snd = EmKind == "sound";
        int w = Math.Max(120, _animSet.ClientSize.Width - 16);
        Color dim = ColorTranslator.FromHtml("#8a97a6");
        Control host = _animSet;                       // the picked one goes into a card of its own
        Label L(string t, Color? c = null, bool bold = false) { var l = new Label { Text = Lang.T(t), AutoSize = true, MaximumSize = new Size(w, 0), ForeColor = c ?? Fg, Font = bold ? Theme.Bold : Theme.Ui, Margin = new Padding(2, 4, 2, 2), UseMnemonic = false }; host.Controls.Add(l); return l; }
        Button Btn(string t, string bg, Action a, string? tip = null) { var b = Theme.Colored(Lang.T(t), bg, a); b.AutoSize = false; b.Width = w - (host == _animSet ? 0 : 14); b.Height = 28; b.TextAlign = ContentAlignment.MiddleLeft; if (tip != null) Look.Tip(b, tip); host.Controls.Add(b); return b; }
        FlowLayoutPanel Row() { var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), BackColor = Color.Transparent }; host.Controls.Add(f); return f; }

        L(snd ? "SOUNDS" : "PARTICLES", snd ? Col(SoundCol) : Col(FxCol), true);
        L(snd ? "⚠ BETA: sounds are still under work." : "⚠ BETA: particles are still under work.", Theme.Warn);
        L(snd ? "Sounds of the game, placed as small spheres. Click a sphere to pick it, drag it to move it (Ctrl + drag = up / down)."
              : "Effects of the game (smoke, fire, sparks, water ...) as small spheres. Click one to pick it, drag it to move it (Ctrl + drag = up / down).", dim);

        // add
        var items = Emitters.Of(EmKind);
        if (_emNewId == "" || items.All(i => i.Id != _emNewId)) _emNewId = items[0].Id;
        var cb = Theme.Combo(w); Look.DarkCombo(cb); cb.DropDownStyle = ComboBoxStyle.DropDownList; cb.DropDownHeight = 360;
        foreach (var it in items) cb.Items.Add($"{it.Group}  -  {it.Name}");
        cb.SelectedIndex = Math.Max(0, Array.FindIndex(items, i => i.Id == _emNewId));
        cb.SelectedIndexChanged += (_, _) => _emNewId = items[Math.Max(0, cb.SelectedIndex)].Id;
        L("New one:", Fg, true); _animSet.Controls.Add(cb);
        Btn(EmPlacing ? "…  click in the 3D view (Esc = cancel, Shift = keep adding)" : snd ? "＋  Add a sound: click in the 3D view" : "＋  Add an effect: click in the 3D view", EmPlacing ? "#8a5a1a" : "#2d4a6e", () => { EmPlacing = !EmPlacing; EmTrigPlacing = false; G.Cursor = EmPlacing ? Cursors.Cross : Cursors.Default; EmSettings(); },
            "Then click on the ground or on an object where it should be");
        Btn("＋  Add at the middle of the view", "#24324a", () => { var t = Target; EmAddAt(V(t[0], t[1] + (snd ? 2 : 0.5), t[2])); });

        // preview of moving objects
        var pr = Row();
        var play = Theme.Colored("▶ Play / pause", "#24324a", AnimPlayToggle); Look.Tip(play, "Plays the movement of your animated objects, so you see sounds and effects that are attached to them follow");
        pr.Controls.Add(play);
        pr.Controls.Add(Theme.Colored("⏮", "#24324a", () => { AnimStop(); PlayT = 0; AnimTimeMoved(); }));
        _emTime = new Label { Text = $"{PlayT:0.00} s", AutoSize = true, ForeColor = ColorTranslator.FromHtml("#ffd23b"), Font = Theme.Bold, Margin = new Padding(8, 7, 2, 0) };
        pr.Controls.Add(_emTime);
        if (!snd) Btn(_fxPlay ? "■  Stop the effect preview" : "▶  Play the effects (a rough look)", _fxPlay ? "#8a5a1a" : "#2d4a6e", FxPlayToggle,
            "Shows roughly how each effect looks. The game draws the real one, so it may differ a little when you race");

        // the list
        var list = EmList(EmKind) ?? new List<object?>();
        L($"On this map: {list.Count}", ColorTranslator.FromHtml("#7fd0ff"), true);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is not JObj e) continue;
            var it = EmItem(e, EmKind);
            int idx = i;
            string t = $"{(i == EmSel ? "▶ " : "● ")}{it?.Name ?? "?"}" + (!snd && e.Str("start") == "trigger" ? "  ⬚" : "") + (e.Str("link") != null ? $"   [{e.Str("link")}]" : "");
            Btn(t, i == EmSel ? "#3a5a8a" : "#24324a", () => { EmSel = idx; EmPlacing = false; EmTrigPlacing = false; EmSettings(); G.Invalidate(); });
        }
        if (list.Count == 0) L("Nothing placed yet.", dim);

        // the picked one
        var sel = EmAt(EmSel);
        if (sel != null)
        {
            var item = EmItem(sel, EmKind);
            var card = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = ColorTranslator.FromHtml("#2a313c"), Padding = new Padding(6, 2, 6, 6), Margin = new Padding(0, 8, 0, 4), MaximumSize = new Size(w, 0) };
            _animSet.Controls.Add(card); host = card;
            L("PICKED: " + (item?.Name ?? "?"), ColorTranslator.FromHtml("#f0e080"), true);
            var tc = Theme.Combo(w); Look.DarkCombo(tc); tc.DropDownStyle = ComboBoxStyle.DropDownList; tc.DropDownHeight = 360;
            foreach (var it in items) tc.Items.Add($"{it.Group}  -  {it.Name}");
            tc.SelectedIndex = Math.Max(0, Array.FindIndex(items, i => i.Id == sel.Str("id")));
            tc.SelectedIndexChanged += (_, _) => { string nid = items[Math.Max(0, tc.SelectedIndex)].Id; if (nid != sel.Str("id")) EmField("id", nid, "Changed to " + items[tc.SelectedIndex].Name); };
            L("Kind:"); host.Controls.Add(tc); tc.Width = w - 14;

            // hear it (a rough idea: the game's own script picks the sound and when it plays)
            if (snd)
            {
                var ai = AmbSound.Of(sel.Str("id"));
                if (ai == null) L("The game's sound files were not found, so it can not be played here.", dim);
                else
                {
                    if (_sndWave >= ai.Waves.Count || _sndWaveFor != sel.Str("id")) { _sndWave = 0; _sndWaveFor = sel.Str("id"); }
                    if (ai.Waves.Count > 1)
                    {
                        var wc = Theme.Combo(w); Look.DarkCombo(wc); wc.DropDownStyle = ComboBoxStyle.DropDownList;
                        foreach (var (nm, sec) in ai.Waves) wc.Items.Add($"{nm}  ({sec:0.#} s)");
                        wc.SelectedIndex = _sndWave;
                        wc.SelectedIndexChanged += (_, _) => { _sndWave = Math.Max(0, wc.SelectedIndex); SndStop(); };
                        L("Which recording:"); host.Controls.Add(wc); wc.Width = w - 14;
                    }
                    SndBtn = Btn(SndPlaying ? "■  Stop" : "▶  Hear it", SndPlaying ? "#8a5a1a" : "#2d4a6e", SndToggle,
                        "Plays one of the game's recordings for this sound. In the game its own script picks them and loops them, and it gets quieter with distance");
                }
                // the player's own recording instead of the game's
                L("MY OWN SOUND", ColorTranslator.FromHtml("#7fd0ff"), true);
                string? ownFile = sel.Str("own") ?? sel.Str("own_file");
                var useOwn = Theme.Check("Use my own sound here", sel.Truthy("own"), on =>
                {
                    if (on && ownFile == null) { EmImportOwn(); return; }
                    if (on) EmField("own", ownFile, "Your own sound: " + ownFile);
                    else EmField("own", null, "The game's sound again");
                });
                useOwn.ForeColor = Fg; host.Controls.Add(useOwn);
                Btn("⇩  Import a sound (.wav / .mp3)...", "#24324a", EmImportOwn, "A recording to play instead of the game's sound. It is used for every recording of this sound, so keep it short and steady for a loop. Set after Build + install; tell it apart from the game's with Hear it");
                if (ownFile != null) L("File: " + ownFile, dim);
                if (sel.Truthy("own"))
                {
                    var once = Theme.Check("Plays once, not looping", sel.Truthy("own_once"), on => EmField("own_once", on ? true : null, on ? "Plays once" : "Loops"));
                    once.ForeColor = Fg; host.Controls.Add(once);
                    L("In the game it comes through Build + install; not heard in the game yet.", dim);
                }
            }

            // linked to a moving object
            L("Follows a moving object:");
            var lk = Theme.Combo(w); Look.DarkCombo(lk); lk.DropDownStyle = ComboBoxStyle.DropDownList;
            var moving = AnimatedKeys();
            lk.Items.Add("No: it stays where it is");
            foreach (var k in moving) lk.Items.Add(ObjName(k));
            string? cur = sel.Str("link");
            int ci = cur == null ? 0 : moving.IndexOf(cur) + 1;
            if (cur != null && ci == 0) { lk.Items.Add($"{cur} (does not move any more)"); ci = lk.Items.Count - 1; }
            lk.SelectedIndex = ci;
            lk.SelectedIndexChanged += (_, _) =>
            {
                int s = lk.SelectedIndex;
                string? nk = s <= 0 ? null : s - 1 < moving.Count ? moving[s - 1] : cur;
                if (nk != cur) EmLinkTo(nk, nk == null ? "Fixed again" : "Follows " + nk);
            };
            host.Controls.Add(lk); lk.Width = w - 14;
            if (moving.Count == 0) L("Tip: make an object move first (Animation sub-tab), then it can be picked here.", dim);

            if (sel.ContainsKey("lx"))
            {
                // measured from the object: these numbers turn with it and follow it when it is moved in the Objects sub-tab
                var xs = new Spin("Across (m)", sel.Num("lx"), 1, -10000, 10000, "0.##"); xs.Set += v => EmField("lx", Math.Round(v, 2), "Moved"); host.Controls.Add(xs);
                var hs = new Spin("Up from it (m)", sel.Num("ly"), 0.5, -1000, 1000, "0.##"); hs.Set += v => EmField("ly", Math.Round(v, 2), "Moved"); host.Controls.Add(hs);
                var zs = new Spin("Along (m)", sel.Num("lz"), 1, -10000, 10000, "0.##"); zs.Set += v => EmField("lz", Math.Round(v, 2), "Moved"); host.Controls.Add(zs);
                L("Measured from the object: it turns with it and goes where the object goes.", dim);
            }
            else
            {
                var xs = new Spin("X (m)", sel.Num("x"), 1, -100000, 100000, "0.##"); xs.Set += v => EmField("x", Math.Round(v, 2), "Moved"); host.Controls.Add(xs);
                var hs = new Spin("Height (m)", sel.Num("y") - Ground, 0.5, -1000, 10000, "0.##"); hs.Set += v => EmField("y", Math.Round(Ground + v, 2), "Moved"); host.Controls.Add(hs);
                var zs = new Spin("Z (m)", sel.Num("z"), 1, -100000, 100000, "0.##"); zs.Set += v => EmField("z", Math.Round(v, 2), "Moved"); host.Controls.Add(zs);
            }

            // the handles in the 3D view
            var mr = Row();
            var m1 = Theme.Radio("✥ Move", "#24324a", () => { _emMode = "move"; G.Invalidate(); }); m1.Checked = _emMode == "move"; mr.Controls.Add(m1);
            if (!snd) { var m2 = Theme.Radio("↻ Turn", "#24324a", () => { _emMode = "rotate"; G.Invalidate(); }); m2.Checked = _emMode == "rotate"; mr.Controls.Add(m2); }
            Look.Tip(m1, "Drag the coloured arrows in the 3D view (G)");
            if (!snd)
            {
                var ts = new Spin(sel.ContainsKey("lx") ? "Turn from object (°)" : "Turn (°)", sel.Num("rot"), 15, -3600, 3600, "0.#"); ts.Set += v => EmField("rot", Wrap(v), "Turned"); host.Controls.Add(ts);
            }

            if (!snd)
            {
                bool trig = sel.Str("start") == "trigger";
                var sr = Row();
                var r1 = Theme.Radio("keeps going", "#24324a", () => EmField("start", "race", "Runs all the time")); r1.Checked = !trig; sr.Controls.Add(r1);
                var r2 = Theme.Radio("trigger box", "#24324a", () =>
                {
                    var e2 = EmAt(EmSel); if (e2 == null) return;
                    D.Snapshot(); e2["start"] = "trigger";
                    bool place = e2.Obj("trigger") == null;
                    EmTrigPlacing = place; EmPlacing = false; G.Cursor = place ? Cursors.Cross : Cursors.Default;
                    EmCommit(place ? "Starts by a trigger box: click on the road to place it" : "Starts by a trigger box");
                });
                r2.Checked = trig; sr.Controls.Add(r2);
                Look.Tip(r2, "Starts when your car drives through an invisible box");
                if (trig)
                {
                    var t = sel.Obj("trigger");
                    Btn(EmTrigPlacing ? "…  click on the road (Esc = cancel)" : t == null ? "⬚  Place the trigger box" : "⬚  Move the trigger box", EmTrigPlacing ? "#8a5a1a" : "#5a3a1a", () => { EmTrigPlacing = !EmTrigPlacing; EmPlacing = false; G.Cursor = EmTrigPlacing ? Cursors.Cross : Cursors.Default; EmSettings(); });
                    if (t != null)
                    {
                        var ws = new Spin("Box width (m)", t.Num("w", 40), 5, 5, 400, "0"); ws.Set += v => EmTrigSize("w", v); host.Controls.Add(ws);
                        var ds = new Spin("Box length (m)", t.Num("d", 40), 5, 5, 400, "0"); ds.Set += v => EmTrigSize("d", v); host.Controls.Add(ds);
                    }
                    else L("No box yet: until you place one, it runs all the time.", Theme.Warn);
                }
            }
            var br = Row();
            br.Controls.Add(Theme.Colored("⌖ Show", "#24324a", () => EmFrame(EmSel)));
            br.Controls.Add(Theme.Colored("⧉ Copy", "#24324a", EmDuplicate));
            br.Controls.Add(Theme.Colored("✖ Delete", "#5a2a2a", EmDelete));
            host = _animSet;
        }
        L(snd ? "These are sounds the game already has. Some belong to one city and may stay silent on your map: pick the ones that play, and tell us the ones that do not."
              : "These are effects the game already has. They are drawn by the game, so they only show when you race.", ColorTranslator.FromHtml("#6f7c8a"));
        _animSet.ResumeLayout();
    }

    // ---- hearing a sound in the builder
    int _sndWave; string? _sndWaveFor;
    System.Media.SoundPlayer? _sndPlayer;
    System.Windows.Forms.Timer? _sndEnd;
    public Button? SndBtn;
    public bool SndPlaying => _sndPlayer != null;

    void EmImportOwn()
    {
        string? path = _f.PickFile("Sound (.wav or .mp3)", OwnSound.Filter);
        if (path == null) { EmSettings(); return; }
        string name;
        try { OwnSound.ReadWav(path); name = OwnSound.Import(path); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { _f.Say("This sound can't be used: " + e.Message, Theme.Bad); EmSettings(); return; }
        D.Snapshot();
        var sl = EmAt(EmSel); if (sl == null) return;
        sl["own"] = name; sl["own_file"] = name;
        EmCommit("Your own sound " + name + " is on this sound");
    }

    public void SndStop()
    {
        _sndEnd?.Stop();
        _sndPlayer?.Stop(); _sndPlayer?.Dispose(); _sndPlayer = null;
        if (SndBtn != null && !SndBtn.IsDisposed) { SndBtn.Text = Lang.T("▶  Hear it"); SndBtn.BackColor = ColorTranslator.FromHtml("#2d4a6e"); }
    }

    public void SndToggle()
    {
        if (SndPlaying) { SndStop(); return; }
        var e = EmAt(EmSel); if (e == null || EmKind != "sound") return;
        byte[]? wav = null;
        try
        {
            if (EmitterSound.OwnPath(e) is { } own)
            {
                var x = OwnSound.ReadWav(own); int n = Math.Min(x.Length, 48000 * 20);
                wav = OwnSound.Wav16(x.AsSpan(0, n).ToArray());
            }
            else wav = AmbSound.Wav(e.Str("id"), _sndWave);
        }
        catch (Exception x) when (x is IOException or InvalidDataException or InvalidOperationException or ArgumentException) { }
        if (wav == null) { _f.Say("This sound can not be played here.", Theme.Warn); return; }
        _sndPlayer = new System.Media.SoundPlayer(new MemoryStream(wav));
        _sndPlayer.Play();
        int rate = BitConverter.ToInt32(wav, 28);
        _sndEnd ??= new System.Windows.Forms.Timer();
        _sndEnd.Interval = Math.Max(200, (int)((wav.Length - 44) * 1000L / Math.Max(1, rate)) + 250);
        _sndEnd.Tick -= SndEnded; _sndEnd.Tick += SndEnded; _sndEnd.Start();
        if (SndBtn != null) { SndBtn.Text = Lang.T("■  Stop"); SndBtn.BackColor = ColorTranslator.FromHtml("#8a5a1a"); }
    }

    void SndEnded(object? s, EventArgs e) => SndStop();

    void FxPlayToggle()
    {
        _fxPlay = !_fxPlay;
        if (_fxTimer == null)
        {
            _fxTimer = new System.Windows.Forms.Timer { Interval = 33 };
            _fxTimer.Tick += (_, _) => { if (!_fxPlay || !FxTab) { _fxTimer!.Stop(); return; } _fxT += 0.033; G.Invalidate(); };
        }
        _fxTimer.Enabled = _fxPlay;
        EmSettings(); G.Invalidate();
    }

    void EmTrigSize(string f, double v)
    {
        var e = EmAt(EmSel); if (e == null || e.Obj("trigger") is not { } t) return;
        D.Snapshot(); t[f] = Math.Round(v);
        EmCommit($"Trigger box {t.Num("w", 40):0} x {t.Num("d", 40):0} m");
    }

    // ---- the mouse in 3D
    bool EmitClick(int x, int y)
    {
        if (EmTrigPlacing && EmAt(EmSel) is { } te)
        {
            var h = PointUnder(x, y);
            if (h == null) return true;
            D.Snapshot();
            var t = te.Obj("trigger") ?? new JObj { ["w"] = 40.0, ["h"] = 20.0, ["d"] = 40.0 };
            t["x"] = Math.Round(h[0], 2); t["y"] = Math.Round(h[1] + 1, 2); t["z"] = Math.Round(h[2], 2);
            te["trigger"] = t; te["start"] = "trigger";
            EmTrigPlacing = false; G.Cursor = Cursors.Default;
            EmCommit("Trigger box placed: the effect starts when your car drives through it");
            return true;
        }
        if (EmPlacing)
        {
            var h = PointUnder(x, y);
            if (h == null) return true;
            EmAddAt(V(h[0], h[1] + (EmKind == "sound" ? 2.0 : 0.5), h[2]));
            if ((Control.ModifierKeys & Keys.Shift) == 0) { EmPlacing = false; G.Cursor = Cursors.Default; EmSettings(); }
            return true;
        }
        if (EmAt(EmSel) is { } pe && EmHandleAt(x, y) is { } hn && EmGeom() is { } g && Screen(g.C) is { } sc)
        {
            _emDragAxis = hn; _emDragMoved = false; _emDragFrom = (x, y); _emDragC0 = g.C; _emDragLn = g.Ln; _emDragSc = (sc.X, sc.Y);
            if (hn == "ring")
            {
                _emDragA0 = Math.Atan2(y - sc.Y, x - sc.X); _emDragYaw0 = pe.Num("rot");
                var p0 = Screen(V(g.C[0] + g.Ln * .85, g.C[1], g.C[2])); var p1 = Screen(V(g.C[0] + g.Ln * .85 * Math.Cos(.3), g.C[1], g.C[2] + g.Ln * .85 * Math.Sin(.3)));
                _emOrient = p0 != null && p1 != null && (p0.Value.X - sc.X) * (p1.Value.Y - sc.Y) - (p0.Value.Y - sc.Y) * (p1.Value.X - sc.X) < 0 ? -1 : 1;
            }
            else
            {
                _emDragDir = AxisDir(hn, g.Tn);
                var se = Screen(V(g.C[0] + _emDragDir[0] * g.Ln, g.C[1] + _emDragDir[1] * g.Ln, g.C[2] + _emDragDir[2] * g.Ln));
                _emDragSd = se == null ? (0, 0) : (se.Value.X - sc.X, se.Value.Y - sc.Y);
            }
            return true;
        }
        int best = -1; double bd = 18;
        var l = EmList(EmKind);
        for (int i = 0; l != null && i < l.Count; i++)
        {
            if (l[i] is not JObj e || Screen(EmPos(e)) is not { } s) continue;
            double d = Math.Sqrt(Math.Pow(s.X - x, 2) + Math.Pow(s.Y - y, 2));
            if (d < bd) { bd = d; best = i; }
        }
        if (best >= 0)
        {
            EmSel = best; _emDrag = best; _emDragMoved = false; _emDragFrom = (x, y);
            EmSettings(); G.Invalidate();
            return true;
        }
        if (EmSel != -1) { EmSel = -1; EmSettings(); G.Invalidate(); }
        return true;
    }

    // ---- the handles of the picked one (move arrows, or a turn ring for an effect)
    (double[] C, double Ln, double Tn)? EmGeom()
    {
        var e = EmAt(EmSel); if (e == null) return null;
        var c = EmPos(e);
        var s = Screen3(c); if (s == null) return null;
        var a = Unproject(s.Value.X, s.Value.Y, s.Value.Z); var b = Unproject(s.Value.X + 90, s.Value.Y, s.Value.Z);
        if (a == null || b == null) return null;
        return (c, Dist3(a, b), EmParent(e, out _, out var T) ? T : 0);
    }

    static double[] AxisDir(string n, double T) => n == "x" ? V(Math.Cos(T), 0, -Math.Sin(T)) : n == "up" ? V(0, 1, 0) : V(Math.Sin(T), 0, Math.Cos(T));
    static readonly Dictionary<string, Rgba> AxisCol = new() { ["x"] = new Rgba(.95f, .25f, .25f), ["up"] = new Rgba(.3f, .5f, 1f), ["z"] = new Rgba(.4f, .85f, .3f), ["ring"] = new Rgba(.3f, .5f, 1f) };

    List<double[]> EmRing(double[] c, double r)
    {
        var l = new List<double[]>();
        for (int i = 0; i <= 48; i++) { double q = 2 * Math.PI * i / 48; l.Add(V(c[0] + r * Math.Cos(q), c[1], c[2] + r * Math.Sin(q))); }
        return l;
    }

    string? EmHandleAt(int mx, int my)
    {
        if (!EmitTab || EmGeom() is not { } g || Screen(g.C) is not { } sc) return null;
        double SegD((double X, double Y) a, (double X, double Y) b)
        {
            double vx = b.X - a.X, vy = b.Y - a.Y, t = Math.Max(0, Math.Min(1, ((mx - a.X) * vx + (my - a.Y) * vy) / Math.Max(vx * vx + vy * vy, 1e-9)));
            return Math.Sqrt(Math.Pow(mx - a.X - t * vx, 2) + Math.Pow(my - a.Y - t * vy, 2));
        }
        if (_emMode == "rotate" && EmKind == "fx")
        {
            var pts = EmRing(g.C, g.Ln * .85).Select(p => Screen(p)).ToList();
            double dd = double.MaxValue;
            for (int i = 0; i + 1 < pts.Count; i++) if (pts[i] != null && pts[i + 1] != null) dd = Math.Min(dd, SegD(pts[i]!.Value, pts[i + 1]!.Value));
            return dd < 8 ? "ring" : null;
        }
        string? best = null; double bd = 9;
        foreach (var n in new[] { "x", "up", "z" })
        {
            var d = AxisDir(n, g.Tn);
            var se = Screen(V(g.C[0] + d[0] * g.Ln, g.C[1] + d[1] * g.Ln, g.C[2] + d[2] * g.Ln));
            if (se == null) continue;
            double dd = SegD(sc, se.Value);
            if (dd < bd) { bd = dd; best = n; }
        }
        return best;
    }

    bool EmitMove(int x, int y)
    {
        if (_emDragAxis != null && EmitTab)
        {
            var he = EmAt(EmSel);
            if (he == null) { _emDragAxis = null; return false; }
            if (!_emDragMoved)
            {
                if (Math.Abs(x - _emDragFrom.X) + Math.Abs(y - _emDragFrom.Y) < 3) return true;
                D.Snapshot(); _emDragMoved = true;
            }
            if (_emDragAxis == "ring")
            {
                double da = Math.Atan2(y - _emDragSc.Y, x - _emDragSc.X) - _emDragA0;
                while (da > Math.PI) da -= 2 * Math.PI; while (da < -Math.PI) da += 2 * Math.PI;
                he["rot"] = Wrap(_emDragYaw0 - da * _emOrient * 180 / Math.PI);
                EmSync();
            }
            else
            {
                double sl = _emDragSd.X * _emDragSd.X + _emDragSd.Y * _emDragSd.Y;
                if (sl < 4) return true;
                double t = ((x - _emDragFrom.X) * _emDragSd.X + (y - _emDragFrom.Y) * _emDragSd.Y) / sl * _emDragLn;
                EmStore(he, V(_emDragC0[0] + _emDragDir[0] * t, _emDragC0[1] + _emDragDir[1] * t, _emDragC0[2] + _emDragDir[2] * t));
            }
            G.Invalidate();
            return true;
        }
        if (_emDrag < 0 && EmitTab && EmSel >= 0)
        {
            var hot = EmHandleAt(x, y);
            if (hot != _emHot) { _emHot = hot; G.Invalidate(); }
        }
        if (_emDrag < 0 || !EmitTab) return false;
        var e = EmAt(_emDrag);
        if (e == null) { _emDrag = -1; return false; }
        if (!_emDragMoved)
        {
            if (Math.Abs(x - _emDragFrom.X) + Math.Abs(y - _emDragFrom.Y) < 4) return true;
            D.Snapshot(); _emDragMoved = true;
        }
        var disp = EmPos(e);
        double[] nd;
        if ((Control.ModifierKeys & Keys.Control) != 0)
        {
            nd = V(disp[0], disp[1] - (y - _emDragFrom.Y) * Math.Max(0.05, Dist / 700), disp[2]);
            _emDragFrom = (x, y);
        }
        else
        {
            var h = GroundHit(x, y, disp[1]);
            if (h == null) return true;
            nd = V(h[0], disp[1], h[2]);
        }
        EmStore(e, nd);
        G.Invalidate();
        return true;
    }

    bool EmitUp()
    {
        if (_emDragAxis != null)
        {
            bool mv = _emDragMoved; _emDragAxis = null; _emDragMoved = false;
            if (mv) { D.Touched(); Edited?.Invoke(); _f.Say("Moved - Ctrl+Z undoes, Build + install puts it in the game"); }
            EmSettings();
            return true;
        }
        if (_emDrag < 0) return false;
        bool moved = _emDragMoved; _emDrag = -1; _emDragMoved = false;
        if (moved) { D.Touched(); Edited?.Invoke(); _f.Say("Moved - Ctrl+Z undoes, Build + install puts it in the game"); }
        EmSettings();
        return true;
    }

    bool EmitKey(Keys key)
    {
        if (!EmitTab) return false;
        switch (key)
        {
            case Keys.Delete when EmSel >= 0: EmDelete(); return true;
            case Keys.Escape when EmPlacing || EmTrigPlacing: EmPlacing = false; EmTrigPlacing = false; G.Cursor = Cursors.Default; EmSettings(); G.Invalidate(); return true;
            case Keys.Space: AnimPlayToggle(); return true;
            case Keys.G when EmSel >= 0: _emMode = "move"; EmSettings(); G.Invalidate(); return true;
            case Keys.R when EmSel >= 0 && EmKind == "fx": _emMode = "rotate"; EmSettings(); G.Invalidate(); return true;
        }
        return false;
    }

    // ---- drawn in 3D
    static void Sphere(Batch b, double[] c, double r, Rgba col, int lat = 8, int lon = 14)
    {
        for (int i = 0; i < lat; i++)
        {
            double a0 = Math.PI * i / lat - Math.PI / 2, a1 = Math.PI * (i + 1) / lat - Math.PI / 2;
            for (int j = 0; j < lon; j++)
            {
                double t0 = 2 * Math.PI * j / lon, t1 = 2 * Math.PI * (j + 1) / lon;
                double[][] q = { Pt(a0, t0), Pt(a0, t1), Pt(a1, t1), Pt(a1, t0) };
                foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
                {
                    var n = q[k]; double sh = 0.42 + 0.58 * Math.Max(0, n[0] * 0.4 + n[1] * 0.8 + n[2] * 0.45);
                    b.Add((float)(c[0] + n[0] * r), (float)(c[1] + n[1] * r), (float)(c[2] + n[2] * r), new Rgba((float)(col.R * sh), (float)(col.G * sh), (float)(col.B * sh), col.A));
                }
            }
        }
        static double[] Pt(double a, double t) => new[] { Math.Cos(a) * Math.Cos(t), Math.Sin(a), Math.Cos(a) * Math.Sin(t) };
    }

    void EmitOverlays()
    {
        if (!EmitTab) return;
        var tri = new Batch(); var lines = new Batch(); var ghost = new Batch();
        double R = Math.Clamp(Dist / 90, 0.8, 40);
        foreach (string kind in new[] { "sound", "fx" })
        {
            bool curKind = kind == EmKind;
            var l = EmList(kind); if (l == null) continue;
            for (int i = 0; i < l.Count; i++)
            {
                if (l[i] is not JObj e) continue;
                var p = EmPos(e); bool sel = curKind && i == EmSel;
                var col = kind == "sound" ? SoundCol : FxCol;
                if (!curKind) col = new Rgba(col.R, col.G, col.B, .28f);
                Sphere(tri, p, R * (sel ? 1.3 : 1), sel ? new Rgba(1f, .92f, .25f) : col);
                if (curKind) Sphere(ghost, p, R * (sel ? 1.3 : 1), sel ? new Rgba(1f, .92f, .25f, .35f) : new Rgba(col.R, col.G, col.B, .35f), 6, 10);          // seen through walls too
                var dim = new Rgba(col.R, col.G, col.B, curKind ? .55f : .2f);
                lines.Add((float)p[0], (float)p[1], (float)p[2], dim); lines.Add((float)p[0], (float)Ground, (float)p[2], dim);
                if (e.Str("link") is { } k && PickOf(k) is { } po)
                {
                    var pp = po.Pos; var lc = new Rgba(.8f, .8f, .8f, curKind ? .6f : .2f);
                    lines.Add((float)p[0], (float)p[1], (float)p[2], lc); lines.Add((float)pp[0], (float)(pp[1] + 1), (float)pp[2], lc);
                }
                if (sel)
                {
                    var rc = new Rgba(1f, .92f, .25f);
                    for (int s = 0; s < 28; s++)
                    {
                        double a0 = 2 * Math.PI * s / 28, a1 = 2 * Math.PI * (s + 1) / 28, rr = R * 2;
                        lines.Add((float)(p[0] + rr * Math.Cos(a0)), (float)p[1], (float)(p[2] + rr * Math.Sin(a0)), rc); lines.Add((float)(p[0] + rr * Math.Cos(a1)), (float)p[1], (float)(p[2] + rr * Math.Sin(a1)), rc);
                    }
                }
                if (kind == "fx" && e.Str("start") == "trigger" && e.Obj("trigger") is { } t && curKind)
                {
                    double x = t.Num("x"), y = t.Num("y", Ground), z = t.Num("z"), hw = t.Num("w", 40) / 2, hd = t.Num("d", 40) / 2, h = t.Num("h", 20) / 2;
                    var cs = new List<double[]>();
                    foreach (double yy in new[] { y - h, y + h }) foreach (double zz in new[] { z - hd, z + hd }) foreach (double xx in new[] { x - hw, x + hw }) cs.Add(V(xx, yy, zz));
                    BoxLines(cs, sel ? new Rgba(1, .45f, .15f) : new Rgba(1, .45f, .15f, .5f));
                    lines.Add((float)p[0], (float)p[1], (float)p[2], new Rgba(1, .45f, .15f, .5f)); lines.Add((float)x, (float)y, (float)z, new Rgba(1, .45f, .15f, .5f));
                }
            }
        }
        // the picked one: facing arrow (effects) and the move arrows / turn ring
        var hl = new Batch(); var hp = new Batch();
        if (EmAt(EmSel) is { } se && EmGeom() is { } g)
        {
            var c = g.C;
            if (EmKind == "fx")
            {
                double yw = EmYaw(se), fx = Math.Sin(yw), fz = Math.Cos(yw), len = g.Ln * 1.1;
                var tip = V(c[0] + fx * len, c[1], c[2] + fz * len); var ac = new Rgba(1f, .92f, .25f);
                lines.Add((float)c[0], (float)c[1], (float)c[2], ac); lines.Add((float)tip[0], (float)tip[1], (float)tip[2], ac);
                foreach (int sd in new[] { -1, 1 })
                { lines.Add((float)tip[0], (float)tip[1], (float)tip[2], ac); lines.Add((float)(tip[0] - fx * len * .22 + sd * fz * len * .12), (float)tip[1], (float)(tip[2] - fz * len * .22 - sd * fx * len * .12), ac); }
            }
            Rgba Hc(string n) => n == (_emDragAxis ?? _emHot) ? new Rgba(1, .9f, .2f) : AxisCol[n];
            if (_emMode == "rotate" && EmKind == "fx")
            {
                var ring = EmRing(c, g.Ln * .85);
                for (int i = 0; i + 1 < ring.Count; i++) { hl.Add((float)ring[i][0], (float)ring[i][1], (float)ring[i][2], Hc("ring")); hl.Add((float)ring[i + 1][0], (float)ring[i + 1][1], (float)ring[i + 1][2], Hc("ring")); }
            }
            else
                foreach (var n in new[] { "x", "up", "z" })
                {
                    var d = AxisDir(n, g.Tn); var end = V(c[0] + d[0] * g.Ln, c[1] + d[1] * g.Ln, c[2] + d[2] * g.Ln);
                    hl.Add((float)c[0], (float)c[1], (float)c[2], Hc(n)); hl.Add((float)end[0], (float)end[1], (float)end[2], Hc(n));
                    hp.Add((float)end[0], (float)end[1], (float)end[2], Hc(n));
                }
        }
        // a rough picture of the effects while they play
        var parts = new SortedDictionary<int, Batch>();
        if (FxTab && _fxPlay)
        {
            var fl = EmList("fx");
            for (int i = 0; fl != null && i < fl.Count; i++) if (fl[i] is JObj fe && Emitters.FxItem(fe.Str("id")) is { } fi) FxParticles(parts, EmPos(fe), EmYaw(fe), fi.Id, i);
        }
        GL.glDisable(GL.DEPTH_TEST);
        ghost.Draw(GL.TRIANGLES);
        GL.glEnable(GL.DEPTH_TEST);
        tri.Draw(GL.TRIANGLES);
        foreach (var (size, pb) in parts) { GL.glPointSize(size); pb.Draw(GL.POINTS); }
        GL.glPointSize(1);
        GL.glDisable(GL.DEPTH_TEST);
        GL.glLineWidth(1.5f); lines.Draw(GL.LINES);
        GL.glLineWidth(3.5f); hl.Draw(GL.LINES); GL.glLineWidth(1);
        GL.glPointSize(9); hp.Draw(GL.POINTS); GL.glPointSize(1);
        GL.glEnable(GL.DEPTH_TEST);
    }

    // ---- the look of an effect (small moving points; each kind has its own way)
    static double Rnd(int i, int k) { uint h = (uint)(i * 73856093 ^ k * 19349663 ^ 0x5bd1e995); h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216.0; }

    void FxParticles(SortedDictionary<int, Batch> parts, double[] c, double yaw, string id, int seed)
    {
        // n, life (s), up speed, spread, forward speed, gravity, size (px), colour at birth, colour at death, burst (each goes its own way)
        (int N, double Life, double Up, double Spread, double Fw, double Grav, int Size, Rgba A, Rgba B, bool Burst) s;
        if (id is "fire" or "flames" or "lantern" or "flare") s = (28, 1.0, id == "flames" ? 5 : 3, id == "flames" ? 1.4 : .5, 0, 0, 7, new Rgba(1, .85f, .2f), new Rgba(.9f, .15f, .05f), false);
        else if (id is "sparks" or "welding" or "flash") s = (34, .8, 5, 1, 1, -9, 4, new Rgba(1, 1, .7f), new Rgba(1, .5f, .1f), true);
        else if (id.StartsWith("fireworks")) s = (44, 2.2, 15, 1, 3, -7, 5, new Rgba(1, .9f, .4f), new Rgba(1, .2f, .3f), true);
        else if (id.StartsWith("steam")) s = (22, 2.0, 3, .9, id == "steam_vent" ? 4 : 0, 0, 9, new Rgba(.95f, .95f, 1), new Rgba(.8f, .8f, .85f), false);
        else if (id is "fountain" or "splash" or "spray_boat" or "floodgate") s = (30, 1.6, 7, .9, id == "spray_boat" ? 5 : 0, -9.8, 5, new Rgba(.75f, .9f, 1), new Rgba(.35f, .6f, .95f), true);
        else if (id is "leaves" or "litter") s = (16, 3.0, .6, 2.5, 5, 0, 6, id == "leaves" ? new Rgba(.45f, .7f, .2f) : new Rgba(.7f, .7f, .65f), new Rgba(.5f, .45f, .3f), false);
        else if (id.StartsWith("dust") || id is "heli_dust" or "mist") s = (22, 3.0, 1, 3.5, 2, 0, 11, new Rgba(.75f, .65f, .5f), new Rgba(.6f, .55f, .45f), false);
        else s = (24, 3.5, 2.6, 1.4, 0, 0, 10, id.Contains("light") ? new Rgba(.85f, .85f, .85f) : new Rgba(.3f, .3f, .3f), id.Contains("red") ? new Rgba(.8f, .3f, .25f) : new Rgba(.55f, .55f, .55f), false);
        if (!parts.TryGetValue(s.Size, out var b)) parts[s.Size] = b = new Batch();
        double fx = Math.Sin(yaw), fz = Math.Cos(yaw);
        for (int i = 0; i < s.N; i++)
        {
            double ph = (i / (double)s.N + _fxT / s.Life + Rnd(seed, 9)) % 1.0, a = ph * s.Life;
            double rx = Rnd(i, 1) * 2 - 1, rz = Rnd(i, 2) * 2 - 1, ry = .3 + Rnd(i, 3) * .7;
            double x, y, z;
            if (s.Burst)
            {
                double sp = s.Up * (.5 + Rnd(i, 4) * .5);
                x = (rx * sp * .6 * s.Spread + fx * s.Fw) * a; z = (rz * sp * .6 * s.Spread + fz * s.Fw) * a;
                y = ry * sp * a + .5 * s.Grav * a * a;
            }
            else
            {
                double k = ph;
                x = rx * s.Spread * k + fx * s.Fw * a; z = rz * s.Spread * k + fz * s.Fw * a; y = s.Up * a * (.6 + .4 * Rnd(i, 5)) + .5 * s.Grav * a * a;
            }
            float al = (float)Math.Clamp((1 - ph) * 1.2, 0, .9);
            var col = new Rgba((float)(s.A.R + (s.B.R - s.A.R) * ph), (float)(s.A.G + (s.B.G - s.A.G) * ph), (float)(s.A.B + (s.B.B - s.A.B) * ph), al);
            b.Add((float)(c[0] + x), (float)(c[1] + Math.Max(y, s.Grav < 0 ? -c[1] + Ground : -1e9)), (float)(c[2] + z), col);
        }
    }
}
