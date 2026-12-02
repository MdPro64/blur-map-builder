// A small orange spark that flies in a curve from where a window was closed to the rail's Windows button, so the eye
// learns where to bring it back. It is a see-through, click-through window of its own (per-pixel alpha), gone after the flight.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Bmb.App;

public sealed class FlyDot : Form
{
    [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SZ { public int W, H; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr w, IntPtr dst, ref PT pos, ref SZ size, IntPtr src, ref PT srcPos, int key, ref BLEND blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

    const double Ms = 800, Tail = 0.28;
    readonly PointF _a, _c, _b;                       // start, control point, end (inside this window)
    readonly System.Diagnostics.Stopwatch _clock = new();
    readonly System.Windows.Forms.Timer _tm = new() { Interval = 12 };
    readonly Action? _arrived;
    bool _told;

    FlyDot(Point from, Point to, Action? arrived)
    {
        _arrived = arrived;
        float dx = to.X - from.X, dy = to.Y - from.Y, len = Math.Max(1, MathF.Sqrt(dx * dx + dy * dy));
        float nx = -dy / len, ny = dx / len;                       // sideways of the straight line ...
        if (nx < 0) { nx = -nx; ny = -ny; }                        // ... bulging to the right, away from the rail
        float bulge = Math.Clamp(len * 0.35f, 60f, 260f);
        var c = new PointF((from.X + to.X) / 2f + nx * bulge, (from.Y + to.Y) / 2f + ny * bulge);
        int x0 = (int)Math.Min(Math.Min(from.X, to.X), c.X) - 30, y0 = (int)Math.Min(Math.Min(from.Y, to.Y), c.Y) - 30;
        int x1 = (int)Math.Max(Math.Max(from.X, to.X), c.X) + 30, y1 = (int)Math.Max(Math.Max(from.Y, to.Y), c.Y) + 30;
        _a = new PointF(from.X - x0, from.Y - y0); _b = new PointF(to.X - x0, to.Y - y0); _c = new PointF(c.X - x0, c.Y - y0);
        AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(x0, y0, x1 - x0, y1 - y0);
        _tm.Tick += (_, _) => Frame();
        FormClosed += (_, _) => _tm.Dispose();
    }

    public static void Fly(Form owner, Point from, Point to, Action? arrived = null)
    {
        var f = new FlyDot(from, to, arrived);
        f.Show(owner);
        f._clock.Start(); f._tm.Start(); f.Frame();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x00080000 | 0x08000000 | 0x00000080 | 0x00000020; return p; } }   // layered, no activate, tool window, click-through

    PointF At(double t)
    {
        float u = (float)Math.Clamp(t, 0, 1); u = u * u * (3 - 2 * u);             // starts and lands gently
        float v = 1 - u;
        return new PointF(v * v * _a.X + 2 * v * u * _c.X + u * u * _b.X, v * v * _a.Y + 2 * v * u * _c.Y + u * u * _b.Y);
    }

    void Frame()
    {
        double t = _clock.Elapsed.TotalMilliseconds / Ms;
        if (t >= 1 && !_told) { _told = true; _arrived?.Invoke(); }
        if (t >= 1 + Tail) { _tm.Stop(); Close(); return; }
        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            void Dot(PointF p, float r, int alpha, Color col) { using var br = new SolidBrush(Color.FromArgb(alpha, col)); g.FillEllipse(br, p.X - r, p.Y - r, 2 * r, 2 * r); }
            const int n = 26;
            for (int k = n; k >= 1; k--)                           // the tail, thinner and fainter towards its end
            {
                double tk = t - Tail * k / n;
                if (tk < 0 || tk > 1) continue;
                float q = 1 - k / (float)n;
                Dot(At(tk), 1.5f + 4f * q, (int)(20 + 150 * q), Theme.Orange);
            }
            if (t <= 1)
            {
                var h = At(t);
                for (int k = 5; k >= 1; k--) Dot(h, 6 + k * 2.2f, 22, Theme.Orange);
                Dot(h, 7, 255, Theme.Orange);
                Dot(h, 3, 255, Color.FromArgb(255, 235, 210));
            }
        }
        Put(bmp);
    }

    void Put(Bitmap bmp)
    {
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hbmp = IntPtr.Zero, old = IntPtr.Zero;
        try
        {
            hbmp = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(mem, hbmp);
            var pos = new PT { X = Left, Y = Top }; var size = new SZ { W = bmp.Width, H = bmp.Height }; var src = new PT();
            var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, 2);
        }
        finally
        {
            if (hbmp != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(hbmp); }
            DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
