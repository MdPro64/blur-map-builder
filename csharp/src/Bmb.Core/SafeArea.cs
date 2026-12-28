namespace Bmb.Core;

/// how far a car can leave the road before the game puts it back: the game does that when the car leaves the path file's "Logic" band.
/// map["safe_area"] = { "extra": metres outside the road edge on both sides, "points": [{ "x", "z" }, ...] }; a point pulls the edge of the
/// area to where it stands (its side of the road), blending back to "extra" along the road. Nothing set = the band is the road itself.
public static class SafeArea
{
    public const double MaxExtra = 150, Reach = 80;

    public static double Extra(JObj m) => Math.Clamp(m.Obj("safe_area")?.Num("extra") ?? 0, 0, MaxExtra);
    public static bool On(JObj m) => Extra(m) > 0 || (m.Obj("safe_area")?.Arr("points")?.Count ?? 0) > 0;

    /// each point: how far along the road, its side (-1 / 1), how far outside the road edge
    public static List<(double S, int Side, double Off)> Points(Road road, JObj m)
    {
        var o = new List<(double, int, double)>();
        foreach (var p in m.Obj("safe_area")?.Objs("points") ?? Enumerable.Empty<JObj>())
        {
            var (s, lat) = road.Project(p.Num("x"), p.Num("z"));
            o.Add((s, lat < 0 ? -1 : 1, Math.Clamp(Math.Abs(lat) - road.WAt(s) / 2, 0, MaxExtra)));
        }
        return o;
    }

    /// the wished metres outside the road edge at every road point of one side
    static double[] Wish(Road road, List<(double S, int Side, double Off)> pts, int side, double extra)
    {
        int n = road.Count; var o = new double[n]; double len = road.Length;
        var mine = pts.Where(p => p.Side == side).OrderBy(p => p.S).ToList();
        static double Ease(double t) => t * t * (3 - 2 * t);
        for (int i = 0; i < n; i++)
        {
            o[i] = extra;
            if (mine.Count == 0) continue;
            double s = road.Dist[i];
            // the nearest point behind and ahead (round the lap on a lap track)
            (double D, double Off)? back = null, front = null;
            foreach (var p in mine)
            {
                double b = s - p.S, f = p.S - s;
                if (road.Closed) { b = Py.Mod(b, len); f = Py.Mod(f, len); }
                if (b >= 0 && (back == null || b < back.Value.D)) back = (b, p.Off);
                if (f >= 0 && (front == null || f < front.Value.D)) front = (f, p.Off);
            }
            if (back is { } x && front is { } y && x.D + y.D <= 2 * Reach) o[i] = x.D + y.D < 1e-6 ? x.Off : x.Off + (y.Off - x.Off) * Ease(x.D / (x.D + y.D));
            else if (back is { } q && q.D < Reach) o[i] = q.Off + (extra - q.Off) * Ease(q.D / Reach);
            else if (front is { } w && w.D < Reach) o[i] = w.Off + (extra - w.Off) * Ease(w.D / Reach);
        }
        return o;
    }

    /// the band (metres left / right of the road's middle) made wider as the map asks. The edge never goes past the middle between two parts of
    /// the road, nor past the centre of a bend: there the game would not know which way the car goes and put it back again and again.
    public static List<(double Lo, double Hi)> Widen(Road road, JObj m, IList<(double Lo, double Hi)>? band = null)
    {
        int n = road.Count;
        var o = Enumerable.Range(0, n).Select(i => band != null ? band[i] : (Lo: -road.WidthAt[i] / 2, Hi: road.WidthAt[i] / 2)).ToList();
        if (!On(m)) return o;
        var pts = Points(road, m); double extra = Extra(m);
        var off = new[] { Wish(road, pts, -1, extra), Wish(road, pts, 1, extra) };
        for (int q = 0; q < 2; q++) { var f = off[q]; int side = q == 0 ? -1 : 1; Parallel.For(0, n, i => f[i] = Room(road, i, side, f[i])); }
        List<(double Lo, double Hi)> Made()
        {
            // no jumps along the road
            const double Slope = 1.5 * Road.Step;
            foreach (var f in off)
                for (int turn = 0; turn < (road.Closed ? 2 : 1); turn++)
                {
                    for (int i = 0; i < n; i++) if (i > 0 || road.Closed) f[i] = Math.Min(f[i], f[(i + n - 1) % n] + Slope);
                    for (int i = n - 1; i >= 0; i--) if (i < n - 1 || road.Closed) f[i] = Math.Min(f[i], f[(i + 1) % n] + Slope);
                }
            return o.Select((b, i) => (Math.Min(b.Lo, -road.WidthAt[i] / 2 - off[0][i]), Math.Max(b.Hi, road.WidthAt[i] / 2 + off[1][i]))).ToList();
        }
        // an edge that still runs backwards somewhere is pulled in there
        var made = Made();
        for (int turn = 0; turn < 40; turn++)
        {
            var e = Edges(road, made); bool bad = false;
            for (int q = 0; q < 2; q++)
            {
                var p = q == 0 ? e.L : e.R; var hit = new HashSet<int>();
                for (int i = 0; i < (road.Closed ? n : n - 1); i++)
                {
                    int k = (i + 1) % n; var (fx, fz) = road.Forward(i);
                    if ((p[k].X - p[i].X) * fx + (p[k].Z - p[i].Z) * fz >= 0) continue;
                    for (int d = -4; d <= 5; d++) { int a = i + d; if (road.Closed) a = (int)Py.Mod(a, n); if (a >= 0 && a < n && off[q][a] > 0) hit.Add(a); }
                }
                foreach (int a in hit) off[q][a] = off[q][a] < 1 ? 0 : off[q][a] * 0.8;
                bad |= hit.Count > 0;
            }
            if (!bad) break;
            made = Made();
        }
        return made;
    }

    static (List<(double X, double Z)> L, List<(double X, double Z)> R) Edges(Road road, IList<(double Lo, double Hi)> band)
    {
        var b = GenAid.BandPoints(road, band);
        return (b.Select(q => (q.X, q.Z)).ToList(), b.Select(q => (q.X - q.Fz * q.W, q.Z + q.Fx * q.W)).ToList());
    }

    /// the most of these metres outside the edge where this spot of the road is still the nearest one, even a bit further out (Keep): at
    /// the very centre of a bend the edge would stand still or run backwards
    const double Keep = 0.8;
    static double Room(Road road, int i, int side, double want)
    {
        if (want <= 0) return 0;
        double half = road.WidthAt[i] / 2; var (cx, cz) = road.Centre[i]; var (sx, sz) = road.Side(i);
        bool Ok(double off)
        {
            double lat = (half + off) / Keep, x = cx + side * sx * lat, z = cz + side * sz * lat, need = Math.Max(0, lat - 0.5); need *= need;
            foreach (var (kx, kz) in road.Centre) { double dx = kx - x, dz = kz - z; if (dx * dx + dz * dz < need) return false; }
            return true;
        }
        if (Ok(want)) return want;
        double lo = 0, hi = want;
        for (int k = 0; k < 8; k++) { double mid = (lo + hi) / 2; if (Ok(mid)) lo = mid; else hi = mid; }
        return lo;
    }

    /// both edges as the build writes them (for drawing)
    public static (List<(double X, double Z)> L, List<(double X, double Z)> R) Outline(Road road, JObj m, IList<(double Lo, double Hi)>? band = null)
        => Edges(road, Widen(road, m, band));
}
