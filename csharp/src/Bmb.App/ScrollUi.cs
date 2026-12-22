// A scroll bar in the program's colours for the docked windows of test v2. The content keeps its own (Windows) scrolling and mouse
// wheel; its real bar is pushed out of sight (the content is a bit wider than the box that clips it) and a slim themed bar is drawn
// over the right edge and follows it.
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Bmb.App;

public sealed class ScrollHost : Panel
{
    [StructLayout(LayoutKind.Sequential)] struct SCROLLINFO { public uint cbSize, fMask; public int nMin, nMax; public uint nPage; public int nPos, nTrackPos; }
    [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr h, int bar, ref SCROLLINFO si);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref Point p);

    Control? _c;
    readonly DarkScrollBar _bar = new();
    readonly System.Windows.Forms.Timer _tm = new() { Interval = 40 };
    int _range, _page, _pos;
    static int Sbw => SystemInformation.VerticalScrollBarWidth + 2;

    public ScrollHost()
    {
        BackColor = Theme.Panel;
        _bar.Scrolled += Set;
        Controls.Add(_bar);
        _tm.Tick += (_, _) => Poll();
        VisibleChanged += (_, _) => _tm.Enabled = Visible && IsHandleCreated;
        HandleCreated += (_, _) => _tm.Enabled = Visible;
        Disposed += (_, _) => _tm.Dispose();
    }

    /// the content (a scrolling panel, a rich text box, a list box); it is taken out of its old parent
    public void Take(Control c)
    {
        _c = c;
        c.Dock = DockStyle.None;
        if (c is RichTextBox r) r.ScrollBars = RichTextBoxScrollBars.ForcedVertical;       // always there (hidden), so the text wraps at the visible width
        else if (c is ListBox l) l.ScrollAlwaysVisible = true;
        if (c.Parent != this) Controls.Add(c);
        c.Visible = true; _bar.BringToFront();
        Fit();
    }

    /// the content leaves (back to a normal parent)
    public void Release()
    {
        if (_c is RichTextBox r) r.ScrollBars = RichTextBoxScrollBars.Vertical;
        else if (_c is ListBox l) l.ScrollAlwaysVisible = false;
        if (_c != null && _c.Parent == this) Controls.Remove(_c);
        _c = null;
    }

    void Fit()
    {
        if (_c == null) return;
        _c.SetBounds(0, 0, Width + Sbw, Height);
        _bar.SetBounds(Width - 11, 3, 9, Math.Max(10, Height - 6));
        _bar.BringToFront();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }

    void Poll()
    {
        if (_c == null || !_c.IsHandleCreated || !Visible) return;
        var si = new SCROLLINFO { cbSize = (uint)Marshal.SizeOf<SCROLLINFO>(), fMask = 0x17 };       // SIF_ALL
        if (!GetScrollInfo(_c.Handle, 1, ref si)) { _bar.Visible = false; return; }
        _range = si.nMax - si.nMin + 1; _page = (int)si.nPage; _pos = si.nPos - si.nMin;
        bool need = _range > _page + (_c is ListBox ? 0 : 1) && _page > 0;
        if (_c is ScrollableControl { AutoScroll: true, VerticalScroll.Visible: false }) need = false;      // Windows keeps the old numbers of a bar that is gone
        if (_bar.Visible != need) _bar.Visible = need;
        if (need) _bar.SetThumb(_range, _page, _pos);
    }

    void Set(int pos)
    {
        if (_c == null) return;
        pos = Math.Max(0, Math.Min(pos, _range - _page));
        if (_c is ListBox l) l.TopIndex = pos;
        else if (_c is RichTextBox rb) { var p = new Point(0, pos); SendMessage(rb.Handle, 0x04DE, IntPtr.Zero, ref p); }       // EM_SETSCROLLPOS
        else if (_c is ScrollableControl sc) sc.AutoScrollPosition = new Point(0, pos);
        Poll();
    }
}

public sealed class DarkScrollBar : Control
{
    public event Action<int>? Scrolled;
    int _range = 1, _page = 1, _pos;
    bool _hot, _down; int _grab;
    public DarkScrollBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent; Cursor = Cursors.Default; Visible = false;
    }
    public void SetThumb(int range, int page, int pos) { if (range == _range && page == _page && pos == _pos) return; _range = range; _page = page; _pos = pos; Invalidate(); }

    RectangleF Thumb()
    {
        float h = Height, th = Math.Max(28, h * _page / Math.Max(1, _range));
        float y = (_range - _page) <= 0 ? 0 : (h - th) * _pos / (_range - _page);
        return new RectangleF(1, y, Width - 2, th);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var tr = new SolidBrush(Color.FromArgb(70, 6, 12, 22))) using (var p = Look.RoundPath(new RectangleF(1, 0, Width - 2, Height), 4)) g.FillPath(tr, p);
        var t = Thumb();
        using var b = new SolidBrush(_down ? Theme.Orange : _hot ? Color.FromArgb(150, 176, 204) : Theme.GlassHi);
        using var tp = Look.RoundPath(t, 4); g.FillPath(b, tp);
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var t = Thumb();
        if (e.Y >= t.Top && e.Y <= t.Bottom) _grab = (int)(e.Y - t.Top);
        else { _grab = (int)(t.Height / 2); Move(e.Y); }
        _down = true; Capture = true; Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_down) Move(e.Y); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Capture = false; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Scrolled?.Invoke(_pos - Math.Sign(e.Delta) * Math.Max(1, _page / 6)); }

    void Move(int y)
    {
        float th = Thumb().Height, span = Height - th;
        if (span <= 0) return;
        float f = Math.Max(0, Math.Min(1, (y - _grab) / span));
        Scrolled?.Invoke((int)Math.Round(f * (_range - _page)));
    }
}
