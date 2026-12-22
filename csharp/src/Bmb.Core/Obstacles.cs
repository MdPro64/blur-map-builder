// What stands in the cars' way, and the AI path around it. One list for everything: the red boxes on the AI path tab, the AI's
// corridor in the build and the Obstacles window all use Layout.Obstacles, so what you see is what the AI knows.
namespace Bmb.Core;

/// one thing on the road, from above: its hit box turned the way it stands. Hard = it stops a car; else it breaks or rolls away
public sealed class Obstacle { public string Key = ""; public List<(double X, double Z)> Poly = new(); public double Y0, Y1; public bool Hard; }

public static partial class Layout
{
    const double ObMargin = 2.5, ObGrid = 0.5, ObSlope = 0.3;

    /// everything solid / breakable / movable that stands on a road the cars drive on, at car height
    public static List<Obstacle> Obstacles(Road road, AidInfo info, JObj m)
    {
        var all = new List<Obstacle>();
        var edits = m.Obj("edits"); var seen = new HashSet<string>(); var cat = Catalog(); var objs = m.Arr("objects");
        void One(string key, double x, double y, double z, double turn, double rx, double rz, double[] k, bool moves)
        {
            string kind = key.Split(':')[0];
            if (kind != "block" && IsFixed(key) || moves) return;
            bool solid = edits?.Obj(key)?.Truthy("solid") == true;
            string cls = kind;
            if (kind == "obj") cls = objs != null && int.TryParse(key[4..], out int n) && n < objs.Count ? cat.GetValueOrDefault(((JObj)objs[n]!).Str("id") ?? "")?.Str("kind") ?? "" : "";
            // game scenery and imported models are only a shape until they are ticked Solid: cars drive through them
            bool counts = solid || cls is "block" or "movable" or "breakable" or "animated" or "lamp" or "barrier" or "billboard" or "flashing" or "light" or "barrel" or "rwbarrier" or "cone";
            if (!counts || !seen.Add(key)) return;
            var b = ObjectBoxOf(m, key);
            if (b == null) return;
            double y1 = Math.Max(b[3], solid ? b[2] + 1.0 : b[3]);
            var A = ActorAxes3(turn, rx, rz);
            var o = new Obstacle { Key = key, Y0 = 1e9, Y1 = -1e9 };
            var pts = new List<(double X, double Z)>();
            foreach (double px in new[] { b[0], b[1] }) foreach (double py in new[] { b[2], y1 }) foreach (double pz in new[] { b[4], b[5] })
            {
                double lx = px * k[0], ly = py * k[1], lz = pz * k[2], h = y + lx * A[0][1] + ly * A[1][1] + lz * A[2][1];
                pts.Add((x + lx * A[0][0] + ly * A[1][0] + lz * A[2][0], z + lx * A[0][2] + ly * A[1][2] + lz * A[2][2]));
                o.Y0 = Math.Min(o.Y0, h); o.Y1 = Math.Max(o.Y1, h);
            }
            o.Poly = Hull(pts);
            double vol = Math.Abs((b[1] - b[0]) * k[0] * (b[3] - b[2]) * k[1] * (b[5] - b[4]) * k[2]);
            o.Hard = solid || cls == "block" || (kind == "obj" && vol > 3.0);
            if (o.Poly.Count >= 3) all.Add(o);
        }
        var one = new[] { 1.0, 1.0, 1.0 };
        if (m.Truthy("obstacles") || objs is { Count: > 0 } || edits is { Count: > 0 })
        {
            var (ts, tk) = TileSpotsK(road, info, m);
            for (int i = 0; i < ts.Count; i++) One(tk[i], ts[i].X, ts[i].Y, ts[i].Z, ts[i].Turn, ts[i].Rx, ts[i].Pitch + ts[i].Rz, ts[i].Scale, ts[i].Anim != null);
            var (ls, lk) = LampSpotsK(road, info, m);
            for (int i = 0; i < ls.Count; i++) One(lk[i], ls[i].X, ls[i].Y, ls[i].Z, ls[i].Turn, ls[i].Rx, ls[i].Rz, one, false);
        }
        int w = 0;
        foreach (var (pts, h) in CustomWalls(m))
        {
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                double dx = b[0] - a[0], dz = b[2] - a[2], l = Math.Sqrt(dx * dx + dz * dz);
                if (l < 0.05) continue;
                double nx = -dz / l * 0.3, nz = dx / l * 0.3;
                all.Add(new Obstacle { Key = $"wall:{w}", Hard = true, Y0 = Math.Min(a[1], b[1]), Y1 = Math.Max(a[1], b[1]) + h, Poly = new() { (a[0] + nx, a[2] + nz), (b[0] + nx, b[2] + nz), (b[0] - nx, b[2] - nz), (a[0] - nx, a[2] - nz) } });
            }
            w++;
        }
        if (all.Count == 0) return all;
        var on = new HashSet<Obstacle>();
        foreach (var r in Network.Get(m, road).Drivable())
            foreach (var l in ObstacleSpans(r, all)) if (l != null) foreach (var s in l) on.Add(s.O);
        return all.Where(on.Contains).ToList();
    }

    static List<(double X, double Z)> Hull(List<(double X, double Z)> pts)
    {
        var p = pts.Distinct().OrderBy(q => q.X).ThenBy(q => q.Z).ToList();
        if (p.Count < 3) return p;
        static double Cr((double X, double Z) o, (double X, double Z) a, (double X, double Z) b) => (a.X - o.X) * (b.Z - o.Z) - (a.Z - o.Z) * (b.X - o.X);
        var h = new List<(double X, double Z)>();
        for (int pass = 0; pass < 2; pass++)
        {
            int start = h.Count;
            foreach (var q in p)
            {
                while (h.Count >= start + 2 && Cr(h[^2], h[^1], q) <= 1e-9) h.RemoveAt(h.Count - 1);
                h.Add(q);
            }
            h.RemoveAt(h.Count - 1);
            p.Reverse();
        }
        return h;
    }

    /// per road station: what stands across the road there (side to side, m from the middle). null = nothing
    static List<(double A, double B, Obstacle O)>?[] ObstacleSpans(Road r, List<Obstacle> obs)
    {
        int n = r.Count;
        var res = new List<(double, double, Obstacle)>?[n];
        const double pad = 3.0;       // half the way to the next station + a little
        foreach (var o in obs)
        {
            double cx = o.Poly.Average(p => p.X), cz = o.Poly.Average(p => p.Z), rad = o.Poly.Max(p => Math.Sqrt(Sq(p.X - cx) + Sq(p.Z - cz)));
            for (int i = 0; i < n; i++)
            {
                var (x, z) = r.Centre[i]; double half = r.WidthAt[i] / 2;
                if (Sq(x - cx) + Sq(z - cz) > Sq(half + rad + pad)) continue;
                var (fx, fz) = r.Forward(i); var (sx, sz) = r.Side(i);
                var loc = o.Poly.Select(p => (F: (p.X - x) * fx + (p.Z - z) * fz, L: (p.X - x) * sx + (p.Z - z) * sz)).ToList();
                double a = 1e9, b = -1e9;
                void Hit(double l) { a = Math.Min(a, l); b = Math.Max(b, l); }
                for (int k = 0; k < loc.Count; k++)
                {
                    var p = loc[k]; var q = loc[(k + 1) % loc.Count];
                    if (Math.Abs(p.F) <= pad) Hit(p.L);
                    foreach (double c in new[] { -pad, pad })
                        if ((p.F - c) * (q.F - c) < 0) Hit(p.L + (q.L - p.L) * (c - p.F) / (q.F - p.F));
                }
                if (a > half || b < -half || a > b) continue;
                double g = Fe.GroundY + r.HAt(r.Dist[i], Math.Clamp((a + b) / 2, -half, half));
                if (o.Y1 < g + 0.3 || o.Y0 > g + 2.2) continue;      // flat on the road, or the cars pass under it (a bridge crossing too)
                (res[i] ??= new()).Add((a, b, o));
            }
        }
        return res;
    }

    /// The AI's corridor along `r` inside `lim` (side to side at each station): a path that swings around what stands on the road,
    /// early enough and through the widest way, and the free room beside it. `want` = the line you drew (null = the whole road),
    /// `lane` = its width. Nothing on the road = null
    static List<(double Lo, double Hi)>? ClearCorridor(Road r, List<Obstacle> obs, IList<(double Lo, double Hi)> lim, IList<double>? want, double lane)
    {
        var spans = ObstacleSpans(r, obs);
        if (spans.All(s => s == null)) return null;
        int n = r.Count, nc = (int)Math.Ceiling((lim.Max(l => l.Hi) - lim.Min(l => l.Lo)) / ObGrid) + 1;
        double g0 = lim.Min(l => l.Lo);
        double Lat(int c) => g0 + c * ObGrid;
        var cost = new double[n][];
        Parallel.For(0, n, i =>
        {
            var row = cost[i] = new double[nc];
            double lo = lim[i].Lo, hi = lim[i].Hi;
            // the free ways at this station (hard things only), for how wide each one is
            var cuts = (spans[i] ?? new()).Where(s => s.O.Hard).OrderBy(s => s.A).ToList();
            var ways = new List<(double A, double B)>(); double cur = lo;
            foreach (var s in cuts) { if (s.A - ObMargin > cur) ways.Add((cur, s.A - ObMargin)); cur = Math.Max(cur, s.B + ObMargin); }
            if (cur < hi) ways.Add((cur, hi));
            for (int c = 0; c < nc; c++)
            {
                double x = Lat(c), v = 0;
                if (x < lo - 0.26 || x > hi + 0.26) v += 5000 * (1 + Math.Max(lo - x, x - hi));
                if (spans[i] != null)
                {
                    var way = ways.Where(q => q.A <= x && x <= q.B).ToList();
                    if (way.Count == 0) v += 1000 + 20 * (ways.Count > 0 ? ways.Min(q => Math.Min(Math.Abs(q.A - x), Math.Abs(q.B - x))) : 0);
                    else { v += 40 / Math.Max(way[0].B - way[0].A, 1.0); double near = Math.Min(x - way[0].A, way[0].B - x); if (near < 3) v += Sq(3 - near); }
                    foreach (var s in spans[i]!) if (!s.O.Hard && s.A - ObMargin < x && x < s.B + ObMargin) v += 60;
                }
                if (want != null) v += 0.15 * Math.Abs(x - want[i]); else v += 0.004 * Math.Abs(x - (lo + hi) / 2);
                row[c] = v;
            }
        });
        int[] Run(int first)       // the cheapest way along the road; first >= 0: starts and ends there (a lap)
        {
            var best = (double[])cost[0].Clone(); var from = new sbyte[n][];
            if (first >= 0) for (int c = 0; c < nc; c++) if (c != first) best[c] = 1e15;
            for (int i = 1; i < n; i++)
            {
                var nw = new double[nc]; var f = from[i] = new sbyte[nc];
                for (int c = 0; c < nc; c++)
                {
                    double b = 1e18; int bd = 0;
                    for (int d = -2; d <= 2; d++)
                    {
                        int p = c + d;
                        if (p < 0 || p >= nc) continue;
                        double v = best[p] + 0.3 * d * d;
                        if (v < b) { b = v; bd = d; }
                    }
                    nw[c] = b + cost[i][c]; f[c] = (sbyte)bd;
                }
                best = nw;
            }
            var path = new int[n];
            path[n - 1] = first >= 0 ? first : Array.IndexOf(best, best.Min());
            for (int i = n - 1; i > 0; i--) path[i - 1] = path[i] + from[i][path[i]];
            return path;
        }
        var way0 = Run(-1);
        if (r.Closed)
        {
            // where a lap crosses the start: settle it with the free run's two ends
            int c0 = (way0[0] + way0[n - 1]) / 2;
            var ends = new[] { way0[0], way0[n - 1], c0 };
            way0 = Run(ends.OrderBy(c => cost[0][c] + cost[n - 1][c]).First());
        }
        var pathL = way0.Select(Lat).ToArray();
        for (int t = 0; t < 2; t++)       // the grid's little steps out
        {
            var s = (double[])pathL.Clone();
            for (int i = 1; i + 1 < n; i++) if (spans[i] == null) pathL[i] = (s[i - 1] + 2 * s[i] + s[i + 1]) / 4;
        }
        var lo2 = new double[n]; var hi2 = new double[n];
        for (int i = 0; i < n; i++)
        {
            double lo = lim[i].Lo, hi = lim[i].Hi, x = pathL[i];
            if (want != null) { lo = Math.Max(lo, x - lane / 2); hi = Math.Min(hi, x + lane / 2); }
            foreach (var s in spans[i] ?? new())
            {
                double a = s.A - ObMargin, b = s.B + ObMargin;
                if (a >= x) hi = Math.Min(hi, a);
                else if (b <= x) lo = Math.Max(lo, b);
                else if (s.O.Hard) { lo = Math.Max(lo, x - 2); hi = Math.Min(hi, x + 2); }      // no way past: straight at the best spot
            }
            lo2[i] = Math.Min(lo, x); hi2[i] = Math.Max(hi, x);
        }
        // the room closes and opens slowly, so the cars start to move over before they are there
        for (int lap = 0; lap < (r.Closed ? 2 : 1); lap++)
        {
            for (int i = 1; i < n; i++) { double d = ObSlope * (r.Dist[i] - r.Dist[i - 1]); lo2[i] = Math.Max(lo2[i], lo2[i - 1] - d); hi2[i] = Math.Min(hi2[i], hi2[i - 1] + d); }
            for (int i = n - 2; i >= 0; i--) { double d = ObSlope * (r.Dist[i + 1] - r.Dist[i]); lo2[i] = Math.Max(lo2[i], lo2[i + 1] - d); hi2[i] = Math.Min(hi2[i], hi2[i + 1] + d); }
            if (r.Closed) { double a = Math.Max(lo2[0], lo2[n - 1]), b = Math.Min(hi2[0], hi2[n - 1]); lo2[0] = lo2[n - 1] = a; hi2[0] = hi2[n - 1] = b; }
        }
        var res = new List<(double, double)>(n);
        for (int i = 0; i < n; i++)
        {
            double a = lo2[i], b = hi2[i];
            if (b - a < 4.0) { double c = (a + b) / 2; c = Math.Max(lim[i].Lo + 2, Math.Min(lim[i].Hi - 2, c)); a = c - 2; b = c + 2; }
            res.Add((a, b));
        }
        return res;
    }

    /// for the AI's other ways (branches, the second lane of a split): the same swing around things. null = the road is free there
    public static List<(double Lo, double Hi)>? ClearWay(Road r, List<Obstacle> obs, IList<(double Lo, double Hi)> lim) => obs.Count == 0 ? null : ClearCorridor(r, obs, lim, null, 0);
}
