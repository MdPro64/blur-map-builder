// Test v2: the 3D tab's object library, object list and triangle budget as windows you can drag, resize, tab and float,
// like the windows of the map tabs. They have their own two columns and their own saved arrangement ("auto3" in the dock file).
using Bmb.Core;

namespace Bmb.App;

public sealed partial class View3D
{
    bool _docked;
    (Control Home, int Lib, int Outl) _dockHome;
    /// the object library / object list live in dock windows, not at the sides of the 3D view
    public bool Docked => _docked;

    public (Control Lib, Control Objs, Control Budget) DockOut()
    {
        if (_animCol != null && _outl.Parent == _animCol) AnimColumn(false);
        _docked = true;
        var c = _lib.Parent!;
        _dockHome = (c, c.Controls.GetChildIndex(_lib), c.Controls.GetChildIndex(_outl));
        c.Controls.Remove(_lib); c.Controls.Remove(_outl);
        _libSash.Visible = _outlSash.Visible = false;
        _outl.Controls.Remove(_budget!); _budget!.Docked = true;
        _libTitle.Visible = false;                       // the window's own title says it
        return (_lib, _outl, _budget);
    }

    public void DockBack()
    {
        if (!_docked) return;
        if (_animCol != null && _outl.Parent == _animCol) AnimColumn(false);
        _docked = false;
        _lib.Parent?.Controls.Remove(_lib); _outl.Parent?.Controls.Remove(_outl); _budget!.Parent?.Controls.Remove(_budget);
        var (home, li, oi) = _dockHome;
        _lib.Dock = DockStyle.Left; _outl.Dock = DockStyle.Right;
        home.Controls.Add(_lib); home.Controls.Add(_outl);
        foreach (var (ctl, i) in new[] { (_lib, li), (_outl, oi) }.OrderBy(x => x.Item2)) home.Controls.SetChildIndex(ctl, Math.Min(i, home.Controls.Count - 1));
        _budget.Docked = false; _budget.Visible = true;
        _outl.Controls.Add(_budget); _outl.Controls.SetChildIndex(_budget, 1);          // above the help lines, under the list
        _libTitle.Visible = true;
        ShowPanels(Active, SceneMode);
    }
}

public sealed partial class MainForm
{
    DockHost? _h3L, _h3R; Splitter? _s3L, _s3R; DockManager? _dock3;
    DockPanel? _dpLib, _dpObjs, _dpBudget;
    bool _v3Loading;
    readonly Dictionary<string, int> _v3Cols = new() { ["dock3L"] = 0, ["dock3R"] = 0 };

    void V3DockBuild()
    {
        _h3L = new DockHost { Dock = DockStyle.Left, Width = 300, Side = "L", Visible = false };
        _h3R = new DockHost { Dock = DockStyle.Right, Width = 280, Side = "R", Visible = false };
        _s3L = Sash(DockStyle.Left, "dock3L", _h3L, 300); _s3R = Sash(DockStyle.Right, "dock3R", _h3R, 280);
        _s3L.Visible = _s3R.Visible = false;
        _body.Controls.Add(_s3L); _body.Controls.Add(_h3L); _body.Controls.Add(_s3R); _body.Controls.Add(_h3R);
        _dock3 = new DockManager(this, _h3L, _h3R) { Changed = V3DockChanged, UserClosed = _ => { if (_v2WinBtn != null) V2FlyToWindows(); } };
    }

    void V3DockAttach()
    {
        var (lib, objs, budget) = V3.DockOut();
        FoldSuspend("library", true); FoldSuspend("objects", true);
        _dpLib = new DockPanel { Key = "lib", Title = "Object library", Content = lib, DefaultHost = "L" };
        _dpObjs = new DockPanel { Key = "objs", Title = "Objects in this map", Content = objs, DefaultHost = "R", DefaultWeight = 3 };
        _dpBudget = new DockPanel { Key = "budget", Title = "Triangle budget", Content = budget, DefaultHost = "R", FixedBody = BudgetChart.DockedHeight };
        _dock3!.Panels.Clear(); _dock3.Panels.AddRange(new[] { _dpLib, _dpObjs, _dpBudget });
        var st = _test ? null : DockFileLoad().Obj("auto3");
        _v3Loading = true;
        try
        {
            if (st != null)
            {
                if (st.ContainsKey("widthL")) _sizes["dock3L"] = st.Int("widthL");
                if (st.ContainsKey("widthR")) _sizes["dock3R"] = st.Int("widthR");
                _dock3.LoadState(st);
            }
            else foreach (var p in _dock3.Panels) _dock3.Show(p);
        }
        finally { _v3Loading = false; }
        _v3Cols["dock3L"] = _h3L!.Columns.Count; _v3Cols["dock3R"] = _h3R!.Columns.Count;
        ApplySizes(false);
    }

    void V3DockDetach()
    {
        if (!V3.Docked) return;
        _v3Loading = true;
        try { _dock3!.CloseAll(); } finally { _v3Loading = false; }
        _h3L!.Visible = _h3R!.Visible = _s3L!.Visible = _s3R!.Visible = false;
        V3.DockBack();
        FoldSuspend("library", false); FoldSuspend("objects", false);
        ApplySizes(false);
    }

    JObj? V3DockState()
    {
        if (_dock3 == null || !V3.Docked) return null;
        var st = _dock3.SaveState();
        st["widthL"] = (long)Sz("dock3L", 300); st["widthR"] = (long)Sz("dock3R", 280);
        return st;
    }

    /// the 3D windows back where they start: the library at the left, the object list + triangle budget at the right
    void V3DockReset()
    {
        if (_dock3 == null || !V3.Docked) return;
        _v3Loading = true;
        try { _dock3.CloseAll(); foreach (var p in _dock3.Panels) _dock3.Show(p); }
        finally { _v3Loading = false; }
        _v3Cols["dock3L"] = _h3L!.Columns.Count; _v3Cols["dock3R"] = _h3R!.Columns.Count;
        _sizes["dock3L"] = 300; _sizes["dock3R"] = 280;
        ApplySizes(false); V3DockLayout(); V2WinGlow();
        if (!_test) { _v2SaveTm.Stop(); _v2SaveTm.Start(); }
    }

    JObj? _v3Hidden;
    void V3ToggleFocus()
    {
        if (_dock3!.Panels.Any(p => p.Open))
        {
            _v3Hidden = V3DockState(); _dock3.CloseAll();
            Say("Windows hidden: the map has all the room. Press F4 to bring them back");
        }
        else
        {
            if (_v3Hidden != null) { _v3Loading = true; try { _dock3.LoadState(_v3Hidden); } finally { _v3Loading = false; } V3DockChanged(); }
            else V3DockReset();
            Say("Windows are back");
        }
    }

    /// the rail's Windows button glows more with every window of this tab that is closed
    void V2WinGlow()
    {
        if (_v2WinBtn == null || _dock == null) return;
        DockManager? m = Mode is "2d" or "surface" or "ai" or "land" or "collision" ? _dock : Mode == "3d" && V3.Docked && V3.Sub == "objects" ? _dock3 : null;
        _v2WinBtn.Glow = m == null ? 0 : m.Panels.Count(p => p.Key != "actions" && !p.Open);
    }

    void V3DockChanged()
    {
        if (!TestV2) return;
        if (!_v3Loading)
            foreach (var (name, h) in new[] { ("dock3L", _h3L!), ("dock3R", _h3R!) })
            {
                int n = h.Columns.Count;
                if (_v3Cols[name] == n) continue;
                _v3Cols[name] = n;
                if (n > 0) _sizes[name] = 290 + 280 * (n - 1);
            }
        V3DockLayout(); ApplySizes(false); G.Invalidate();
        if (!_v3Loading && !_test) { _v2SaveTm.Stop(); _v2SaveTm.Start(); }
    }

    /// the 3D windows show in the 3D tab's Objects part only
    public void V3DockLayout()
    {
        if (_dock3 == null) return;
        bool on = TestV2 && Mode == "3d" && V3.Sub == "objects";
        foreach (var (h, s) in new[] { (_h3L!, _s3L!), (_h3R!, _s3R!) })
        {
            bool vis = on && (h.Groups.Count > 0 || h.Dragging);
            h.Visible = vis; s.Visible = vis && h.Groups.Count > 0;
            if (vis && h.Groups.Count == 0) h.Width = 150;
        }
        foreach (var p in _dock3.Panels) if (p.Float != null) p.Float.Visible = on;
        V2WinGlow();
    }

    // ---- a side panel that moved into a dock window has no fold arrow of its own
    readonly Dictionary<string, (Control Panel, Button Arrow, bool Left)> _foldsOff = new();
    void FoldSuspend(string name, bool off)
    {
        if (off && _folds.Remove(name, out var f))
        {
            _foldsOff[name] = f;
            foreach (Control c in f.Panel.Controls) c.Visible = c != f.Arrow;
        }
        else if (!off && _foldsOff.Remove(name, out var g)) { _folds[name] = g; g.Arrow.Visible = true; FoldShow(); }
    }
}
