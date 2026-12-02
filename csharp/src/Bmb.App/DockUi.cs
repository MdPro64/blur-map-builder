// A small docking system for the "test v2" layout (like the panels of After Effects):
//   - a panel (DockPanel) lives in a group (DockGroup = a title strip with tabs + the panel's content); groups are stacked top to bottom
//     in a column (DockColumn); a dock host (DockHost, at the left or the right of the window) holds one or more columns side by side
//   - drag a tab out of the window = it floats as its own window (DockFloat); drag a tab (or a floating window by its title bar) over a
//     group: an orange preview shows where it lands - left / right part = a new column beside it, top / bottom part = above / below it
//     in the same column, middle (or the tab strip) = a tab in that group
//   - ✕ closes a panel; the Windows menu (MainForm) opens it again; the whole arrangement can be saved as JSON (SaveState / LoadState)
using System.Drawing.Drawing2D;
using Bmb.Core;

namespace Bmb.App;

public sealed class DockPanel
{
    public string Key = "", Title = "";
    public Control Content = null!;
    public Color? TitleColor;
    public string DefaultHost = "L";
    public double DefaultWeight = 1;
    public DockGroup? Group;
    public DockFloat? Float;
    public bool Open => Group != null || Float != null;
    public Size FloatSize = new(340, 460);
    public string? Sub;                       // a small label in the title strip that stays visible when the window is minimised (the map's name)
    public Action<Control>? SubClick;         // click on that label
    public bool NoClose;                      // the window has no ✕ and stays (the Actions window)
    public int FixedBody;                     // > 0: the window is exactly this high (plus its title strip), not a share of the column
}

public readonly record struct DockDrop(DockHost Host, DockGroup? Group, string Zone, Rectangle Screen);

/// a vertical stack of groups with sashes between them
public sealed class DockColumn : Panel
{
    public readonly List<DockGroup> Groups = new();
    readonly List<DockSash> _sashes = new();
    public DockHost? Host;
    public double Weight = 1;
    public DockGroup? Maximized;              // this group takes the column, the others fold to their title strips
    public DockColumn() { BackColor = Theme.Bg; }

    public void Add(DockGroup g, int index = -1)
    {
        if (index < 0 || index > Groups.Count) index = Groups.Count;
        Groups.Insert(index, g); Controls.Add(g); g.Column = this;
        Rebuild();
    }

    public void Remove(DockGroup g)
    {
        Groups.Remove(g); Controls.Remove(g); g.Column = null;
        if (Maximized == g) Maximized = null;
        if (Groups.Count == 0) { Host?.RemoveColumn(this); Dispose(); return; }
        Rebuild();
    }

    void Rebuild()
    {
        foreach (var s in _sashes) { Controls.Remove(s); s.Dispose(); }
        _sashes.Clear();
        for (int i = 0; i < Groups.Count - 1; i++) { int k = i; var s = new DockSash(false, (dy, a, b) => MoveSash(k, dy, a, b), () => (Groups[k].Weight, Groups[k + 1].Weight)); _sashes.Add(s); Controls.Add(s); }
        DoLayout(); Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

    public const int SashH = 6;
    int Avail => Math.Max(50, Height - SashH * Math.Max(0, Groups.Count - 1));

    /// the height a group has no say in (minimised, folded by a maximised neighbour, or a fixed-size window), or -1 = it shares the rest
    int FixedH(DockGroup g)
    {
        int head = g.HeadHeight;
        if (Maximized != null) return g == Maximized ? -1 : head;
        if (g.Minimized) return head;
        return g.Active is { FixedBody: > 0 } p ? head + p.FixedBody : -1;
    }

    public void DoLayout()
    {
        int n = Groups.Count; if (n == 0 || Width < 20 || Height < 20) return;
        var fh = Groups.Select(FixedH).ToList();
        int avail = Math.Max(50, Height - SashH * (n - 1) - fh.Where(h => h >= 0).Sum());
        double tot = Math.Max(0.0001, Groups.Where((g, i) => fh[i] < 0).Sum(g => g.Weight));
        var hs = new int[n];
        for (int i = 0; i < n; i++) hs[i] = fh[i] >= 0 ? fh[i] : Math.Max(40, (int)(avail * Groups[i].Weight / tot));
        int rest = Height - SashH * (n - 1) - hs.Sum();                      // rounding: the last shared group takes it
        int at = Array.FindLastIndex(fh.ToArray(), h => h < 0); if (at < 0) at = n - 1;
        hs[at] = Math.Max(fh[at] >= 0 ? fh[at] : 40, hs[at] + rest);
        int y = 0;
        for (int i = 0; i < n; i++)
        {
            Groups[i].SetBounds(0, y, Width, hs[i]); y += hs[i];
            if (i < n - 1) { _sashes[i].SetBounds(0, y, Width, SashH); y += SashH; }
        }
    }

    void MoveSash(int i, int dy, double wa0, double wb0)
    {
        if (i < 0 || i + 1 >= Groups.Count) return;
        double tot = Groups.Sum(g => g.Weight), per = tot / Avail, min = tot * 0.08;
        double a = wa0 + dy * per, b = wb0 - dy * per;
        if (a < min) { b -= min - a; a = min; }
        if (b < min) { a -= min - b; b = min; }
        Groups[i].Weight = a; Groups[i + 1].Weight = b;
        DoLayout();
    }
}

/// the dock area at one side of the window: columns side by side
public sealed class DockHost : Panel
{
    public readonly List<DockColumn> Columns = new();
    readonly List<DockSash> _sashes = new();
    public bool Dragging;
    public string Side = "L";
    public DockHost()
    {
        BackColor = Theme.Bg; Padding = new Padding(4);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// every group of every column, top to bottom, left to right
    public List<DockGroup> Groups => Columns.SelectMany(c => c.Groups).ToList();

    public void AddColumn(DockColumn c, int index = -1)
    {
        if (index < 0 || index > Columns.Count) index = Columns.Count;
        Columns.Insert(index, c); Controls.Add(c); c.Host = this;
        Rebuild();
    }

    public void RemoveColumn(DockColumn c)
    {
        Columns.Remove(c); Controls.Remove(c); c.Host = null;
        Rebuild();
    }

    void Rebuild()
    {
        foreach (var s in _sashes) { Controls.Remove(s); s.Dispose(); }
        _sashes.Clear();
        for (int i = 0; i < Columns.Count - 1; i++) { int k = i; var s = new DockSash(true, (dx, a, b) => MoveSash(k, dx, a, b), () => (Columns[k].Weight, Columns[k + 1].Weight)); _sashes.Add(s); Controls.Add(s); }
        DoLayout(); Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

    public const int SashW = 6;
    int Avail => Math.Max(50, Width - Padding.Horizontal - SashW * Math.Max(0, Columns.Count - 1));

    public void DoLayout()
    {
        int n = Columns.Count; if (n == 0 || Width < 20 || Height < 20) return;
        double tot = Columns.Sum(c => c.Weight);
        int x = Padding.Left, y = Padding.Top, h = Height - Padding.Vertical, avail = Avail;
        for (int i = 0; i < n; i++)
        {
            int w = i == n - 1 ? Math.Max(60, Width - Padding.Right - x) : Math.Max(60, (int)(avail * Columns[i].Weight / tot));
            Columns[i].SetBounds(x, y, w, h); x += w;
            if (i < n - 1) { _sashes[i].SetBounds(x, y, SashW, h); x += SashW; }
        }
    }

    void MoveSash(int i, int dx, double wa0, double wb0)
    {
        if (i < 0 || i + 1 >= Columns.Count) return;
        double tot = Columns.Sum(c => c.Weight), per = tot / Avail, min = tot * 0.12;
        double a = wa0 + dx * per, b = wb0 - dx * per;
        if (a < min) { b -= min - a; a = min; }
        if (b < min) { a -= min - b; b = min; }
        Columns[i].Weight = a; Columns[i + 1].Weight = b;
        DoLayout();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        if (Columns.Count == 0 && Dragging)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(6, 6, Width - 13, Height - 13);
            using var pen = new Pen(Theme.Orange, 2) { DashStyle = DashStyle.Dash };
            using (var p = Look.RoundPath(r, 10)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Lang.T("Drop a window here"), Theme.Ui, Rectangle.Round(r), Theme.Orange, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }
}

/// a thin bar between two neighbours (vertical = between two columns, else between two groups)
public sealed class DockSash : Control
{
    readonly bool _vert; readonly Action<int, double, double> _move; readonly Func<(double, double)> _weights;
    int _p0; double _wa, _wb; bool _down;
    public DockSash(bool vertical, Action<int, double, double> move, Func<(double, double)> weights)
    {
        _vert = vertical; _move = move; _weights = weights; Cursor = vertical ? Cursors.SizeWE : Cursors.SizeNS; BackColor = Theme.Bg;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    int Pos => _vert ? MousePosition.X : MousePosition.Y;
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; _p0 = Pos; (_wa, _wb) = _weights(); Capture = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (_down) _move(Pos - _p0, _wa, _wb); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        using var b = new SolidBrush(_down ? Theme.Orange : Theme.GlassHi);
        if (_vert) e.Graphics.FillRectangle(b, Width / 2 - 1, Height / 2 - 14, 2, 28); else e.Graphics.FillRectangle(b, Width / 2 - 14, Height / 2 - 1, 28, 2);
    }
}

/// one box in a column: a tab strip + the content of the chosen tab
public sealed class DockGroup : Panel
{
    public readonly List<DockPanel> Tabs = new();
    public DockPanel? Active;
    public DockColumn? Column;
    public DockHost? Host => Column?.Host;
    public double Weight = 1;
    public bool Minimized;
    public readonly DockManager Mgr;
    readonly DockHeader _head;
    readonly Panel _body = new() { Dock = DockStyle.Fill, BackColor = Theme.Panel };

    public DockGroup(DockManager m)
    {
        Mgr = m; BackColor = Theme.Panel;
        _head = new DockHeader(this) { Dock = DockStyle.Top, Height = 30 };
        Controls.Add(_body); Controls.Add(_head);
        void Round() { if (Width > 0 && Height > 0) { using var p = Look.RoundPath(new RectangleF(0, 0, Width, Height), 9); Region = new Region(p); } }
        SizeChanged += (_, _) => Round();
    }

    public void AddTab(DockPanel p, int index = -1)
    {
        if (index < 0 || index > Tabs.Count) index = Tabs.Count;
        Tabs.Insert(index, p); p.Group = this;
        Activate(p);
    }

    public void RemoveTab(DockPanel p)
    {
        int i = Tabs.IndexOf(p);
        if (i < 0) return;
        _body.Controls.Remove(p.Content);
        Tabs.Remove(p); p.Group = null;
        if (Tabs.Count == 0) { Column?.Remove(this); Dispose(); return; }
        if (Active == p) { Active = null; Activate(Tabs[Math.Min(i, Tabs.Count - 1)]); }
        _head.Invalidate();
    }

    public void Activate(DockPanel p)
    {
        if (Active != null && Active != p) _body.Controls.Remove(Active.Content);
        Active = p;
        p.Content.Dock = DockStyle.Fill; p.Content.Visible = true;
        if (p.Content.Parent != _body) _body.Controls.Add(p.Content);
        _head.Invalidate();
    }

    public void Detach() { if (Active != null) _body.Controls.Remove(Active.Content); }
    public void Reattach() { if (Active != null && Active.Content.Parent != _body) { Active.Content.Dock = DockStyle.Fill; _body.Controls.Add(Active.Content); } }
    public void RefreshHead() => _head.Invalidate();
    public int HeadHeight => _head.Height;
    public bool CanMaximize => Active is not { FixedBody: > 0 };
}

public sealed class DockHeader : Control
{
    readonly DockGroup _g;
    readonly List<(DockPanel P, Rectangle R)> _rects = new();
    DockPanel? _arm; Point _down; bool _drag; Rectangle _close;
    static readonly Font F = new("Segoe UI Semibold", 9f);

    public DockHeader(DockGroup g)
    {
        _g = g;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Panel2;
    }

    Rectangle _min, _max, _sub;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Panel2); g.SmoothingMode = SmoothingMode.AntiAlias;
        _rects.Clear();
        // buttons at the right: minimise, maximise, close
        bool canClose = _g.Active is not { NoClose: true };
        int rx = Width - 26;
        _close = canClose ? new Rectangle(rx, 5, 20, 20) : Rectangle.Empty; if (canClose) rx -= 24;
        bool canMax = _g.CanMaximize;
        _max = canMax ? new Rectangle(rx, 5, 20, 20) : Rectangle.Empty; if (canMax) rx -= 24;
        _min = new Rectangle(rx, 5, 20, 20);
        int right = _min.Left - 6;
        int x = 6;
        foreach (var p in _g.Tabs)
        {
            string t = Lang.T(p.Title);
            int w = TextRenderer.MeasureText(t, F, new Size(999, 99), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 22;
            var r = new Rectangle(x, 0, w, Height); _rects.Add((p, r));
            bool act = p == _g.Active;
            Color tc = p.TitleColor ?? (act ? Color.White : Color.FromArgb(150, 176, 204));
            TextRenderer.DrawText(g, t, F, r, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (act) using (var b = new SolidBrush(Theme.Orange)) g.FillRectangle(b, r.X + 8, Height - 3, r.Width - 16, 3);
            x += w;
        }
        // the label that stays when the window is folded (the map's name)
        _sub = Rectangle.Empty;
        if (_g.Active?.Sub is { Length: > 0 } sub && right - x - 6 > 50)
        {
            _sub = new Rectangle(x + 4, 4, right - x - 6, Height - 8);
            using (var path = Look.RoundPath(_sub, 7)) { using var bg = new SolidBrush(_subHot ? Theme.GlassHi : Theme.Glass); g.FillPath(bg, path); }
            using (var sq = Look.RoundPath(new RectangleF(_sub.X + 8, _sub.Y + _sub.Height / 2f - 4, 8, 8), 2)) using (var ob = new SolidBrush(Theme.Orange)) g.FillPath(ob, sq);
            TextRenderer.DrawText(g, sub, F, new Rectangle(_sub.X + 22, _sub.Y, _sub.Width - 38, _sub.Height), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            float cx = _sub.Right - 10, cy = _sub.Y + _sub.Height / 2f;
            using var ab = new SolidBrush(Theme.Head);
            g.FillPolygon(ab, new[] { new PointF(cx - 3.5f, cy - 1.5f), new PointF(cx + 3.5f, cy - 1.5f), new PointF(cx, cy + 2.5f) });
        }
        // button glyphs
        using var pen = new Pen(Color.FromArgb(150, 176, 204), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        void Hot(Rectangle r, bool on) { if (on) using (var b = new SolidBrush(Color.FromArgb(50, 255, 255, 255))) using (var p = Look.RoundPath(r, 5)) g.FillPath(b, p); }
        Hot(_min, _hot == 1); Hot(_max, _hot == 2); Hot(_close, _hot == 3);
        var m = _min; var cm = new PointF(m.X + 10, m.Y + 10);
        if (_g.Minimized) { g.DrawLine(pen, cm.X - 4, cm.Y - 1, cm.X, cm.Y + 3); g.DrawLine(pen, cm.X, cm.Y + 3, cm.X + 4, cm.Y - 1); }       // a "v": open it again
        else g.DrawLine(pen, cm.X - 4, cm.Y + 3, cm.X + 4, cm.Y + 3);
        if (canMax)
        {
            var q = new RectangleF(_max.X + 5.5f, _max.Y + 5.5f, 9, 9);
            if (_g.Column?.Maximized == _g) { g.DrawRectangle(pen, q.X + 2, q.Y - 1, 7, 7); g.DrawRectangle(pen, q.X - 1, q.Y + 2, 7, 7); }   // two squares: back to the normal size
            else g.DrawRectangle(pen, q.X, q.Y, q.Width, q.Height);
        }
        if (!_close.IsEmpty)
        {
            var cc = new PointF(_close.X + 10, _close.Y + 10);
            g.DrawLine(pen, cc.X - 4, cc.Y - 4, cc.X + 4, cc.Y + 4); g.DrawLine(pen, cc.X + 4, cc.Y - 4, cc.X - 4, cc.Y + 4);
        }
    }

    int _hot; bool _subHot;
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = 0; _subHot = false; Invalidate(); }

    DockPanel? At(Point pt) { foreach (var (p, r) in _rects) if (r.Contains(pt)) return p; return null; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (!_close.IsEmpty && _close.Contains(e.Location) && _g.Active != null) { var p = _g.Active; BeginInvoke(() => _g.Mgr.Close(p)); return; }
        if (_min.Contains(e.Location)) { BeginInvoke(() => _g.Mgr.ToggleMinimize(_g)); return; }
        if (!_max.IsEmpty && _max.Contains(e.Location)) { BeginInvoke(() => _g.Mgr.ToggleMaximize(_g)); return; }
        if (!_sub.IsEmpty && _sub.Contains(e.Location) && _g.Active?.SubClick is { } sc) { var ctl = this; BeginInvoke(() => sc(ctl)); return; }
        var t = At(e.Location) ?? _g.Active;
        if (t == null) return;
        if (t != _g.Active) _g.Activate(t);
        _arm = t; _down = MousePosition;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = _min.Contains(e.Location) ? 1 : (!_max.IsEmpty && _max.Contains(e.Location)) ? 2 : (!_close.IsEmpty && _close.Contains(e.Location)) ? 3 : 0; bool sh = !_sub.IsEmpty && _sub.Contains(e.Location);
        if (h != _hot || sh != _subHot) { _hot = h; _subHot = sh; Cursor = sh ? Cursors.Hand : Cursors.Default; Invalidate(); }
        if (_arm != null && (MouseButtons & MouseButtons.Left) != 0 && !_drag)
        {
            var d = new Size(MousePosition.X - _down.X, MousePosition.Y - _down.Y);
            if (Math.Abs(d.Width) + Math.Abs(d.Height) > 8) { _drag = true; Capture = true; _g.Mgr.BeginDrag(_arm); }
        }
        if (_drag) _g.Mgr.DragMove(MousePosition);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_drag)
        {
            _drag = false; Capture = false;
            var p = _arm; var pt = MousePosition; _arm = null;
            if (p != null) BeginInvoke(() => _g.Mgr.EndDrag(p, pt));
        }
        _arm = null;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (_min.Contains(e.Location) || _max.Contains(e.Location) || _close.Contains(e.Location) || _sub.Contains(e.Location)) return;
        var p = At(e.Location) ?? _g.Active;
        if (p != null) { var pt = MousePosition; BeginInvoke(() => _g.Mgr.Float(p, new Point(pt.X - 40, pt.Y - 10))); }
    }
}

/// a panel as its own window
public sealed class DockFloat : Form
{
    public readonly DockPanel P; readonly DockManager _m;
    public bool Quiet;                       // closed by the program (docked), not by the user
    bool _cap, _moved;
    public DockFloat(DockManager m, DockPanel p)
    {
        _m = m; P = p;
        Text = Lang.T(p.Title); BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.Ui;
        FormBorderStyle = FormBorderStyle.SizableToolWindow; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        MinimumSize = new Size(220, 120);
        Look.Dress(this);
    }
    protected override void WndProc(ref Message msg)
    {
        // WM_NCLBUTTONDOWN on the caption: Windows runs the whole drag inside base.WndProc, so the flag is set before it
        if (msg.Msg == 0x00A1 && msg.WParam == 2) { _cap = true; _moved = false; }
        base.WndProc(ref msg);
        if (msg.Msg == 0x0216 && _cap) { _moved = true; _m.FloatMoving(this); }              // WM_MOVING
        else if (msg.Msg == 0x0232 && _cap)                                                  // WM_EXITSIZEMOVE
        {
            _cap = false;
            if (_moved) BeginInvoke(() => _m.FloatDropped(this));
        }
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!Quiet && P.NoClose) { e.Cancel = true; return; }          // a window that stays: its ✕ does nothing
        if (!Quiet && !e.Cancel) { Quiet = true; _m.FloatClosed(this); }
    }
}

/// the orange rectangle that shows where a window will land (clicks go through it)
public sealed class DockPreview : Form
{
    public DockPreview()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
        BackColor = Theme.Orange; Opacity = 0.42;
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020; return c; } }   // no activate, tool window, click-through
}

public sealed class DockManager
{
    public readonly Form Owner;
    public readonly DockHost Left, Right;
    public readonly List<DockPanel> Panels = new();
    public Action? Changed;
    public Action<DockPanel>? UserClosed;           // the user closed a window (✕, its title bar button or the Windows menu)
    DockPreview? _prev;

    public DockManager(Form owner, DockHost left, DockHost right) { Owner = owner; Left = left; Right = right; }

    DockHost[] Hosts => new[] { Left, Right };

    public void ToggleMinimize(DockGroup g)
    {
        g.Minimized = !g.Minimized;
        if (g.Minimized && g.Column?.Maximized == g) g.Column.Maximized = null;
        g.Column?.DoLayout(); g.RefreshHead(); Changed?.Invoke();
    }

    public void ToggleMaximize(DockGroup g)
    {
        var col = g.Column; if (col == null) return;
        if (col.Maximized == g) col.Maximized = null; else { col.Maximized = g; g.Minimized = false; }
        col.DoLayout(); foreach (var x in col.Groups) x.RefreshHead(); Changed?.Invoke();
    }

    // ---- opening / closing
    public void Show(DockPanel p, DockHost? host = null)
    {
        if (p.Open) { if (p.Float != null) { p.Float.Show(); p.Float.Activate(); } return; }
        host ??= p.DefaultHost == "R" ? Right : Left;
        var g = new DockGroup(this) { Weight = p.DefaultWeight };
        DockColumn col;
        if (host.Columns.Count == 0) { col = new DockColumn(); host.AddColumn(col); } else col = host.Columns[^1];
        col.Add(g); g.AddTab(p);
        Changed?.Invoke();
    }

    public void Close(DockPanel p, bool quiet = false, bool force = false)
    {
        if (p.NoClose && !force) return;
        bool was = p.Open;
        Detach(p);
        p.Content.Visible = false;
        Changed?.Invoke();
        if (was && !quiet) UserClosed?.Invoke(p);
    }

    /// takes the panel out of where it is (a group or a floating window)
    void Detach(DockPanel p)
    {
        p.Group?.RemoveTab(p);
        if (p.Float is { } f) { f.Controls.Remove(p.Content); f.Quiet = true; p.Float = null; f.Close(); }
    }

    // ---- dragging a docked tab
    public void BeginDrag(DockPanel p)
    {
        foreach (var h in Hosts) h.Dragging = true;
        Changed?.Invoke();
        _prev ??= new DockPreview();
    }

    public void DragMove(Point screen) => Preview(Hit(screen), screen);

    public void EndDrag(DockPanel p, Point screen)
    {
        var d = Hit(screen);
        HidePreview();
        foreach (var h in Hosts) h.Dragging = false;
        if (d != null) DockTo(p, d.Value);
        else { Detach(p); Float(p, new Point(screen.X - 60, screen.Y - 14), true); }
        Changed?.Invoke();
    }

    // ---- floating windows
    public void Float(DockPanel p, Point screen, bool already = false, Size? size = null)
    {
        var sz = size ?? (p.Group != null ? new Size(Math.Max(260, p.Group.Width), Math.Max(220, p.Group.Height)) : p.FloatSize);
        if (!already) Detach(p);
        p.FloatSize = sz;
        var f = new DockFloat(this, p) { Location = screen, Size = sz };
        p.Content.Dock = DockStyle.Fill; p.Content.Visible = true;
        f.Controls.Add(p.Content);
        p.Float = f;
        f.Show(Owner);
        Changed?.Invoke();
    }

    public void FloatMoving(DockFloat f)
    {
        if (!Left.Dragging || !Right.Dragging) { foreach (var h in Hosts) h.Dragging = true; Changed?.Invoke(); }   // empty columns show while dragging
        _prev ??= new DockPreview();
        Preview(Hit(Control.MousePosition), Control.MousePosition, quiet: true);
    }

    public void FloatDropped(DockFloat f)
    {
        var d = Hit(Control.MousePosition);
        HidePreview();
        foreach (var h in Hosts) h.Dragging = false;
        if (d != null) DockTo(f.P, d.Value);
        Changed?.Invoke();
    }

    public void FloatClosed(DockFloat f)
    {
        f.P.Float = null; f.Controls.Remove(f.P.Content); f.P.Content.Visible = false;
        Changed?.Invoke();
        UserClosed?.Invoke(f.P);
    }

    // ---- where would it land
    public DockDrop? Hit(Point pt)
    {
        foreach (var h in Hosts)
        {
            if (!h.Visible) continue;
            var hr = h.RectangleToScreen(h.ClientRectangle);
            if (!hr.Contains(pt)) continue;
            foreach (var g in h.Groups)
            {
                var gr = g.RectangleToScreen(g.ClientRectangle);
                if (!gr.Contains(pt)) continue;
                double rx = (pt.X - gr.Left) / (double)gr.Width, ry = (pt.Y - gr.Top) / (double)gr.Height;
                if (pt.Y < gr.Top + g.HeadHeight) return new DockDrop(h, g, "tab", gr);
                if (rx < 0.2) return new DockDrop(h, g, "left", new Rectangle(gr.Left, gr.Top, gr.Width / 3, gr.Height));
                if (rx > 0.8) return new DockDrop(h, g, "right", new Rectangle(gr.Right - gr.Width / 3, gr.Top, gr.Width / 3, gr.Height));
                if (ry < 0.28) return new DockDrop(h, g, "above", new Rectangle(gr.Left, gr.Top, gr.Width, gr.Height / 3));
                if (ry > 0.72) return new DockDrop(h, g, "below", new Rectangle(gr.Left, gr.Bottom - gr.Height / 3, gr.Width, gr.Height / 3));
                return new DockDrop(h, g, "tab", gr);
            }
            return new DockDrop(h, null, "end", hr);
        }
        return null;
    }

    void Preview(DockDrop? d, Point cursor, bool quiet = false)
    {
        if (_prev == null) return;
        if (d == null)
        {
            _prev.BackColor = Color.FromArgb(120, 130, 150); _prev.Opacity = 0.25;
            if (quiet) { if (_prev.Visible) _prev.Hide(); return; }       // a floating window follows the cursor itself
            _prev.SetBounds(cursor.X - 120, cursor.Y - 12, 240, 150);
        }
        else { _prev.BackColor = Theme.Orange; _prev.Opacity = 0.42; _prev.SetBounds(d.Value.Screen.X, d.Value.Screen.Y, d.Value.Screen.Width, d.Value.Screen.Height); }
        if (!_prev.Visible) _prev.Show();
    }

    void HidePreview() { _prev?.Hide(); }

    // ---- landing
    public void DockTo(DockPanel p, DockDrop d)
    {
        if (d.Group != null && d.Group.Tabs.Count == 1 && d.Group.Tabs[0] == p) return;           // onto itself
        Detach(p);
        var host = d.Host;
        var near = d.Group is { IsDisposed: false, Column: not null } ng ? ng : null;
        double Avg(IEnumerable<double> ws) { var l = ws.ToList(); return l.Count > 0 ? l.Average() : p.DefaultWeight; }
        if (d.Zone == "tab" && near != null) near.AddTab(p);
        else if (d.Zone is "above" or "below" && near != null)
        {
            var col = near.Column!;
            var g = new DockGroup(this) { Weight = Avg(col.Groups.Select(x => x.Weight)) };
            col.Add(g, col.Groups.IndexOf(near) + (d.Zone == "below" ? 1 : 0)); g.AddTab(p);
        }
        else if (d.Zone is "left" or "right" && near != null)
        {
            var col = new DockColumn { Weight = Avg(host.Columns.Select(x => x.Weight)) };
            host.AddColumn(col, host.Columns.IndexOf(near.Column!) + (d.Zone == "right" ? 1 : 0));
            var g = new DockGroup(this) { Weight = 1 }; col.Add(g); g.AddTab(p);
        }
        else
        {
            DockColumn col;
            if (host.Columns.Count == 0) { col = new DockColumn(); host.AddColumn(col); } else col = host.Columns[^1];
            var g = new DockGroup(this) { Weight = Avg(col.Groups.Select(x => x.Weight)) };
            col.Add(g); g.AddTab(p);
        }
        Changed?.Invoke();
    }

    public void CloseAll() { foreach (var p in Panels.ToList()) if (p.Open) Close(p, quiet: true); }

    public void RefreshTitles()
    {
        foreach (var p in Panels) { p.Group?.RefreshHead(); if (p.Float != null) p.Float.Text = Lang.T(p.Title); }
    }

    // ---- saving the arrangement
    public JObj SaveState()
    {
        JObj Host(DockHost h) => new()
        {
            ["cols"] = h.Columns.Select(c => (object?)new JObj
            {
                ["w"] = Math.Round(c.Weight, 3),
                ["max"] = c.Maximized == null ? -1L : (long)c.Groups.IndexOf(c.Maximized),
                ["groups"] = c.Groups.Select(g => (object?)new JObj
                {
                    ["w"] = Math.Round(g.Weight, 3),
                    ["tabs"] = g.Tabs.Select(t => (object?)t.Key).ToList(),
                    ["active"] = g.Active?.Key,
                    ["min"] = g.Minimized,
                }).ToList(),
            }).ToList(),
        };
        var st = new JObj { ["L"] = Host(Left), ["R"] = Host(Right) };
        st["floats"] = Panels.Where(p => p.Float != null).Select(p => (object?)new JObj { ["key"] = p.Key, ["x"] = (long)p.Float!.Left, ["y"] = (long)p.Float.Top, ["w"] = (long)p.Float.Width, ["h"] = (long)p.Float.Height }).ToList();
        return st;
    }

    public void LoadState(JObj st)
    {
        CloseAll();
        DockPanel? By(string? k) => Panels.FirstOrDefault(p => p.Key == k);
        foreach (var (side, host) in new[] { ("L", Left), ("R", Right) })
        {
            if (st.Obj(side)?.Arr("cols") is not { } cols) continue;
            foreach (JObj cj in cols.OfType<JObj>())
            {
                var col = new DockColumn { Weight = cj.Num("w", 1) };
                bool any = false;
                foreach (JObj gj in (cj.Arr("groups") ?? new()).OfType<JObj>())
                {
                    var tabs = (gj.Arr("tabs") ?? new()).Select(o => By(o as string)).Where(p => p != null && !p.Open).Select(p => p!).ToList();
                    if (tabs.Count == 0) continue;
                    if (!any) { host.AddColumn(col); any = true; }
                    var g = new DockGroup(this) { Weight = gj.Num("w", 1) };
                    col.Add(g);
                    foreach (var t in tabs) g.AddTab(t);
                    if (By(gj.Str("active")) is { } a && g.Tabs.Contains(a)) g.Activate(a);
                    g.Minimized = gj.Truthy("min");
                }
                int mx = (int)cj.Num("max", -1);
                if (any && mx >= 0 && mx < col.Groups.Count) col.Maximized = col.Groups[mx];
                if (any) col.DoLayout();
            }
        }
        foreach (JObj fj in (st.Arr("floats") ?? new()).OfType<JObj>())
            if (By(fj.Str("key")) is { Open: false } p) Float(p, new Point((int)fj.Num("x"), (int)fj.Num("y")), true, new Size((int)fj.Num("w", 340), (int)fj.Num("h", 420)));
        Changed?.Invoke();
    }
}
