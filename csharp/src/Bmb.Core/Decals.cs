namespace Bmb.Core;

/// badges and stickers of an imported body (pictures with see-through parts). The game's pictures for body parts have no see-through layer,
/// so each badge is laid over the colour of the body right behind it. One material often holds every badge of the car (front, rear, sides):
/// each separate badge looks for its own spot of the body, or a badge set whose middle lies in the cabin would get the cabin's black.
/// A badge over a grille has bars and gaps behind it, so no one colour fits: that badge is cut out along the edge of its picture instead.
static class Decals
{
    const int MaxGroups = 4;            // badges of one material with about the same colour behind them share a picture

    static double Srgb(double v) { v = Math.Clamp(v, 0, 1); return v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055; }
    static GlbMat? MatOf(Glb g, GlbPart p) => p.Mat >= 0 && p.Mat < g.Materials.Count ? g.Materials[p.Mat] : null;

    sealed class Tri { public double[] A = null!, B = null!, C = null!, N = null!; public double[]? Ua, Ub, Uc; public GlbMat M = null!; public double[] Lo = null!, Hi = null!; }

    static double[] V(double[] a, int i) => new[] { a[3 * i], a[3 * i + 1], a[3 * i + 2] };
    static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    static double[] Normal(double[] a, double[] b, double[] c)
    {
        var u = Sub(b, a); var v = Sub(c, a);
        double x = u[1] * v[2] - u[2] * v[1], y = u[2] * v[0] - u[0] * v[2], z = u[0] * v[1] - u[1] * v[0], l = Math.Sqrt(x * x + y * y + z * z);
        return l < 1e-14 ? new double[3] : new[] { x / l, y / l, z / l };
    }

    /// the nearest spot of a triangle: the part of b and of c in it, and how far (squared)
    static (double V, double W, double D2) Nearest(double[] p, Tri t)
    {
        double[] ab = Sub(t.B, t.A), ac = Sub(t.C, t.A), ap = Sub(p, t.A);
        double d1 = Dot(ab, ap), d2 = Dot(ac, ap), v, w;
        if (d1 <= 0 && d2 <= 0) { v = 0; w = 0; }
        else
        {
            var bp = Sub(p, t.B); double d3 = Dot(ab, bp), d4 = Dot(ac, bp);
            var cp = Sub(p, t.C); double d5 = Dot(ab, cp), d6 = Dot(ac, cp);
            double vc = d1 * d4 - d3 * d2, vb = d5 * d2 - d1 * d6, va = d3 * d6 - d5 * d4;
            if (d3 >= 0 && d4 <= d3) { v = 1; w = 0; }
            else if (vc <= 0 && d1 >= 0 && d3 <= 0) { v = d1 / (d1 - d3 + 1e-30); w = 0; }
            else if (d6 >= 0 && d5 <= d6) { v = 0; w = 1; }
            else if (vb <= 0 && d2 >= 0 && d6 <= 0) { v = 0; w = d2 / (d2 - d6 + 1e-30); }
            else if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) { w = (d4 - d3) / (d4 - d3 + (d5 - d6) + 1e-30); v = 1 - w; }
            else { double k = 1 / (va + vb + vc + 1e-30); v = vb * k; w = vc * k; }
        }
        double q = 0; for (int i = 0; i < 3; i++) { double e = t.A[i] + ab[i] * v + ac[i] * w - p[i]; q += e * e; }
        return (v, w, q);
    }

    /// the colour (0..255) the body picture will hold at a spot of a triangle: a small patch of its picture, or its plain colour
    static double[] ColourAt(Tri t, double v, double w)
    {
        var m = t.M; var im = m.Image;
        if (im == null || t.Ua == null) return new[] { 255 * Srgb(m.Colour[0]), 255 * Srgb(m.Colour[1]), 255 * Srgb(m.Colour[2]) };
        double u0 = t.Ua[0] * (1 - v - w) + t.Ub![0] * v + t.Uc![0] * w, v0 = t.Ua[1] * (1 - v - w) + t.Ub[1] * v + t.Uc[1] * w;
        int cx = (int)Math.Floor((u0 - Math.Floor(u0)) * im.W), cy = (int)Math.Floor((v0 - Math.Floor(v0)) * im.H), r = Math.Max(1, im.W / 128), n = 0;
        var o = new double[3];
        for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                int at = 3 * ((((y % im.H) + im.H) % im.H) * im.W + ((x % im.W) + im.W) % im.W);
                for (int q = 0; q < 3; q++) o[q] += im.Px[at + q]; n++;
            }
        for (int q = 0; q < 3; q++) o[q] = o[q] / n * Math.Clamp(m.Colour[q], 0, 1);
        return o;
    }

    /// nothing of this triangle would be seen (every spot of it is see-through)
    static bool Clear(GlbPart p, int t, Rgba a)
    {
        const int S = 12;
        for (int i = 0; i <= S; i++)
            for (int j = 0; i + j <= S; j++)
            {
                double b = i / (double)S, c = j / (double)S, u = 0, v = 0;
                for (int k = 0; k < 3; k++) { double w = k == 0 ? 1 - b - c : k == 1 ? b : c; int q = p.Tri[t + k]; u += w * p.Uv[2 * q]; v += w * p.Uv[2 * q + 1]; }
                int x = Math.Min(a.W - 1, (int)((u - Math.Floor(u)) * a.W)), y = Math.Min(a.H - 1, (int)((v - Math.Floor(v)) * a.H));
                if (a.Px[4 * (y * a.W + x) + 3] > 12) return false;
            }
        return true;
    }

    const int CutRoom = 900;            // triangles all cut-out badges of a car may have together

    static double AlphaAt(Rgba a, double u, double v)
    {
        // (exactly 1 is the far edge, not the near one again)
        double x = (u is >= 0 and <= 1 ? u : u - Math.Floor(u)) * a.W - 0.5, y = (v is >= 0 and <= 1 ? v : v - Math.Floor(v)) * a.H - 0.5; int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y); double fx = x - x0, fy = y - y0;
        double P(int i, int j) => a.Px[4 * (Math.Clamp(j, 0, a.H - 1) * a.W + Math.Clamp(i, 0, a.W - 1)) + 3];
        return (P(x0, y0) * (1 - fx) + P(x0 + 1, y0) * fx) * (1 - fy) + (P(x0, y0 + 1) * (1 - fx) + P(x0 + 1, y0 + 1) * fx) * fy;
    }

    /// a flat cut-out with fewer triangles: points inside go, points on its edge go where the edge stays within tol picture dots
    static List<int[]> Thin(List<int[]> tris, double[][] at, double tol)
    {
        double Area(int a, int b, int c) => (at[b][0] - at[a][0]) * (at[c][1] - at[a][1]) - (at[c][0] - at[a][0]) * (at[b][1] - at[a][1]);
        int n = at.Length; var of = new HashSet<int[]>[n]; for (int i = 0; i < n; i++) of[i] = new();
        double way = Math.Sign(tris.Sum(t => Area(t[0], t[1], t[2])));
        tris = tris.Where(t => Area(t[0], t[1], t[2]) * way > 1e-9).ToList();
        foreach (var t in tris) foreach (int v in t) of[v].Add(t);
        static (int, int) E(int a, int b) => a < b ? (a, b) : (b, a);
        var off = new Dictionary<(int, int), double>();          // how far an edge already is from the real outline
        bool any = true;
        for (int pass = 0; pass < 40 && any; pass++)
        {
            any = false;
            for (int v = 0; v < n; v++)
            {
                if (of[v].Count == 0) continue;
                var near = new Dictionary<int, int>(); foreach (var t in of[v]) foreach (int w in t) if (w != v) near[w] = near.GetValueOrDefault(w) + 1;
                var rim = near.Where(q => q.Value == 1).Select(q => q.Key).ToList();
                if (rim.Count != 0 && rim.Count != 2) continue;
                double drift = 0;
                if (rim.Count == 2)
                {
                    double[] a = at[rim[0]], b = at[rim[1]], p = at[v]; double dx = b[0] - a[0], dy = b[1] - a[1], l = dx * dx + dy * dy; if (l < 1e-12) continue;
                    double k = Math.Clamp(((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l, 0, 1), ex = a[0] + k * dx - p[0], ey = a[1] + k * dy - p[1];
                    drift = Math.Sqrt(ex * ex + ey * ey) + Math.Max(off.GetValueOrDefault(E(v, rim[0])), off.GetValueOrDefault(E(v, rim[1]))); if (drift > tol) continue;
                }
                int best = -1; double bestQ = 0;
                foreach (int u in rim.Count == 2 ? rim : near.Keys.ToList())
                {
                    if (rim.Count == 2 && of[rim[0]].Any(t => t.Contains(rim[1]) && !t.Contains(v))) break;       // would close a hole
                    if (near.Keys.Count(w => w != u && of[u].Any(t => t.Contains(w))) != (rim.Count == 2 ? 1 : 2)) continue;
                    double q = double.MaxValue;
                    foreach (var t in of[v])
                    {
                        if (t.Contains(u)) continue;
                        int[] r = t.Select(w => w == v ? u : w).ToArray(); double ar = Area(r[0], r[1], r[2]) * way, len = 0;
                        for (int i = 0; i < 3; i++) len = Math.Max(len, Math.Pow(at[r[i]][0] - at[r[(i + 1) % 3]][0], 2) + Math.Pow(at[r[i]][1] - at[r[(i + 1) % 3]][1], 2));
                        q = Math.Min(q, ar / Math.Max(1e-12, len));
                    }
                    if (q > 0.01 && q > bestQ) { bestQ = q; best = u; }
                }
                if (best < 0) continue;
                foreach (var t in of[v].ToList())
                {
                    if (t.Contains(best)) { foreach (int w in t) of[w].Remove(t); t[0] = -1; continue; }
                    t[Array.IndexOf(t, v)] = best; of[best].Add(t);
                }
                of[v].Clear(); any = true;
                if (rim.Count == 2) off[E(rim[0], rim[1])] = drift;
            }
            tris.RemoveAll(t => t[0] < 0);
        }
        return tris;
    }

    /// one triangle of a badge cut fine along what is seen of its picture: its points (place, direction, picture spot) and small triangles
    sealed class Piece { public List<double> Pos = new(), Nrm = new(), Uv = new(); public List<int[]> Tri = new(); public double[][] Flat = null!; public double Dot; }

    static List<Piece> Shape(GlbPart p, List<int> ts, Rgba al)
    {
        bool hasN = p.Nrm.Length == p.Pos.Length; var res = new List<Piece>();
        // as fine as this badge needs: a picture can hold one badge or fifty
        double ext = 1; foreach (int ax in new[] { 0, 1 }) { var q = ts.SelectMany(t => new[] { p.Uv[2 * p.Tri[3 * t] + ax], p.Uv[2 * p.Tri[3 * t + 1] + ax], p.Uv[2 * p.Tri[3 * t + 2] + ax] }); ext = Math.Max(ext, (q.Max() - q.Min()) * (ax == 0 ? al.W : al.H)); }
        double cell = Math.Max(1, ext / 90), dot = ext / 640;
        foreach (int t in ts)
        {
            var pc = new Piece { Dot = dot }; var pos = pc.Pos; var nrm = pc.Nrm; var uvs = pc.Uv; var raw = pc.Tri;
            int[] c = { p.Tri[3 * t], p.Tri[3 * t + 1], p.Tri[3 * t + 2] };
            double Len(int a, int b) { double x = (p.Uv[2 * a] - p.Uv[2 * b]) * al.W, y = (p.Uv[2 * a + 1] - p.Uv[2 * b + 1]) * al.H; return Math.Sqrt(x * x + y * y); }
            int n = Math.Clamp((int)Math.Ceiling(Math.Max(Len(c[0], c[1]), Math.Max(Len(c[1], c[2]), Len(c[2], c[0]))) / cell), 1, 128);
            // a spot = its shares of the triangle's three corners
            (double B, double C, double F) At(double b, double q)
            {
                double a = 1 - b - q;
                return (b, q, AlphaAt(al, a * p.Uv[2 * c[0]] + b * p.Uv[2 * c[1]] + q * p.Uv[2 * c[2]], a * p.Uv[2 * c[0] + 1] + b * p.Uv[2 * c[1] + 1] + q * p.Uv[2 * c[2] + 1]) - 110);
            }
            var made = new Dictionary<(long, long), int>();
            int Point((double B, double C, double F) s)
            {
                var key = ((long)Math.Round(s.B * 1e6), (long)Math.Round(s.C * 1e6));
                if (made.TryGetValue(key, out int id)) return id;
                double[] w = { 1 - s.B - s.C, s.B, s.C };
                for (int i = 0; i < 3; i++) { double v = 0, m = 0; for (int k = 0; k < 3; k++) { v += w[k] * p.Pos[3 * c[k] + i]; if (hasN) m += w[k] * p.Nrm[3 * c[k] + i]; } pos.Add(v); nrm.Add(m); }
                for (int i = 0; i < 2; i++) uvs.Add(w[0] * p.Uv[2 * c[0] + i] + w[1] * p.Uv[2 * c[1] + i] + w[2] * p.Uv[2 * c[2] + i]);
                return made[key] = pos.Count / 3 - 1;
            }
            void Keep(params (double B, double C, double F)[] q)
            {
                var o = new List<int>();
                for (int i = 0; i < 3; i++)
                {
                    var a = q[i]; var b = q[(i + 1) % 3];
                    if (a.F >= 0) o.Add(Point(a));
                    if (a.F >= 0 != b.F >= 0)
                    {
                        // the same from both sides; a cut right beside a corner is moved onto it (no needles)
                        double k = a.F / (a.F - b.F); if (k < 0.12) k = 0; else if (k > 0.88) k = 1;
                        o.Add(Point((a.B + (b.B - a.B) * k, a.C + (b.C - a.C) * k, 0)));
                    }
                }
                o = o.Where((v, i) => v != o[(i + 1) % o.Count]).ToList();
                for (int i = 1; i + 1 < o.Count; i++) if (o[0] != o[i] && o[i] != o[i + 1] && o[0] != o[i + 1]) raw.Add(new[] { o[0], o[i], o[i + 1] });
            }
            var g = new (double B, double C, double F)[n + 1, n + 1];
            for (int i = 0; i <= n; i++) for (int j = 0; i + j <= n; j++) g[i, j] = At(i / (double)n, j / (double)n);
            for (int i = 0; i < n; i++)
                for (int j = 0; i + j < n; j++)
                {
                    Keep(g[i, j], g[i + 1, j], g[i, j + 1]);
                    if (i + j + 1 < n) Keep(g[i + 1, j], g[i + 1, j + 1], g[i, j + 1]);
                }
            if (raw.Count == 0) continue;
            pc.Flat = Enumerable.Range(0, pos.Count / 3).Select(k => new[] { uvs[2 * k] * al.W, uvs[2 * k + 1] * al.H }).ToArray(); res.Add(pc);
        }
        return res;
    }

    /// the cut-out badge with as few triangles as the outline allows (tol 1 = about 1/640 of the badge)
    static GlbPart CutOut(GlbPart p, List<Piece> fine, double tol)
    {
        var pos = new List<double>(); var nrm = new List<double>(); var uv = new List<double>(); var tri = new List<int>(); bool hasN = p.Nrm.Length == p.Pos.Length;
        foreach (var c in fine)
        {
            var id = new Dictionary<int, int>();
            foreach (var t in Thin(c.Tri.Select(q => (int[])q.Clone()).ToList(), c.Flat, tol * c.Dot))
                foreach (int v in t)
                {
                    if (!id.TryGetValue(v, out int k)) { k = id[v] = pos.Count / 3; for (int i = 0; i < 3; i++) { pos.Add(c.Pos[3 * v + i]); nrm.Add(c.Nrm[3 * v + i]); } uv.Add(c.Uv[2 * v]); uv.Add(c.Uv[2 * v + 1]); }
                    tri.Add(k);
                }
        }
        return new GlbPart { Pos = pos.ToArray(), Nrm = hasN ? nrm.ToArray() : p.Nrm, Uv = uv.ToArray(), Tri = tri.ToArray(), Mat = p.Mat };
    }

    /// a badge's picture with the colour at its edge carried on outwards, so the rim of a cut-out badge shows no other colour
    static Pic Spread(GlbMat m)
    {
        var a = m.Alpha!; int w = a.W, h = a.H; var c = new double[w * h * 3]; var has = new bool[w * h]; var sum = new double[3]; int n = 0;
        for (int i = 0; i < w * h; i++)
        {
            if (a.Px[4 * i + 3] < 170) continue;
            has[i] = true; n++; for (int q = 0; q < 3; q++) { c[3 * i + q] = a.Px[4 * i + q] * Math.Clamp(m.Colour[q], 0, 1); sum[q] += c[3 * i + q]; }
        }
        for (int step = 0; step < Math.Max(8, w / 40); step++)
        {
            var next = (bool[])has.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, k = 0; if (has[i]) continue; double r = 0, g = 0, b = 0;
                    for (int yy = Math.Max(0, y - 1); yy <= Math.Min(h - 1, y + 1); yy++) for (int xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++) { int j = yy * w + xx; if (!has[j]) continue; r += c[3 * j]; g += c[3 * j + 1]; b += c[3 * j + 2]; k++; }
                    if (k == 0) continue;
                    c[3 * i] = r / k; c[3 * i + 1] = g / k; c[3 * i + 2] = b / k; next[i] = true;
                }
            has = next;
        }
        var o = new byte[w * h * 3];
        for (int i = 0; i < w * h; i++) for (int q = 0; q < 3; q++) o[3 * i + q] = (byte)Math.Clamp(has[i] ? c[3 * i + q] : sum[q] / Math.Max(1, n), 0, 255);
        return new Pic(w, h, o);
    }

    /// a part whose triangles are cut where the picture starts over (so every triangle lies in ONE copy of it), and the triangles that hold many
    /// copies (a grille's fine mesh): those can only show the picture's average
    static (GlbPart P, List<int> Many) Unwrap(GlbPart p)
    {
        var pos = new List<double>(); var nrm = new List<double>(); var uv = new List<double>(); var tri = new List<int>(); var many = new List<int>(); bool hasN = p.Nrm.Length == p.Pos.Length;
        for (int t = 0; t + 2 < p.Tri.Length; t += 3)
        {
            // a corner = place 3, direction 3, picture spot 2
            var poly = Enumerable.Range(0, 3).Select(k => { int v = p.Tri[t + k]; return new[] { p.Pos[3 * v], p.Pos[3 * v + 1], p.Pos[3 * v + 2], hasN ? p.Nrm[3 * v] : 0, hasN ? p.Nrm[3 * v + 1] : 0, hasN ? p.Nrm[3 * v + 2] : 0, p.Uv[2 * v], p.Uv[2 * v + 1] }; }).ToList();
            double[] lo = { poly.Min(c => c[6]), poly.Min(c => c[7]) }, hi = { poly.Max(c => c[6]), poly.Max(c => c[7]) };
            void Out(List<double[]> q, double ou, double ov, bool one = true)
            {
                int f = pos.Count / 3;
                foreach (var c in q) { for (int i = 0; i < 3; i++) { pos.Add(c[i]); nrm.Add(c[3 + i]); } uv.Add(one ? Math.Clamp(c[6] - ou, 0, 1) : c[6]); uv.Add(one ? Math.Clamp(c[7] - ov, 0, 1) : c[7]); }
                for (int i = 1; i + 1 < q.Count; i++) { tri.Add(f); tri.Add(f + i); tri.Add(f + i + 1); }
            }
            if (!(hi[0] - lo[0] < 1e6 && hi[1] - lo[1] < 1e6) || hi[0] - lo[0] > 2.5 || hi[1] - lo[1] > 2.5) { many.Add(tri.Count / 3); Out(poly, 0, 0, false); continue; }
            const double e = 1e-4;
            // the copies it lies in (one it only touches does not count: that would make needles)
            int u0 = (int)Math.Floor(lo[0] + e), u1 = Math.Max(u0, (int)Math.Ceiling(hi[0] - e) - 1), v0 = (int)Math.Floor(lo[1] + e), v1 = Math.Max(v0, (int)Math.Ceiling(hi[1] - e) - 1);
            for (int cu = u0; cu <= u1; cu++)
                for (int cv = v0; cv <= v1; cv++)
                {
                    var q = poly;
                    foreach (var (ax, at, side) in new[] { (6, (double)cu, 1), (6, cu + 1.0, -1), (7, (double)cv, 1), (7, cv + 1.0, -1) })
                    {
                        if (ax == 6 ? (side > 0 ? cu == u0 : cu == u1) : (side > 0 ? cv == v0 : cv == v1)) continue;      // nothing sticks out there
                        var o = new List<double[]>();
                        for (int i = 0; i < q.Count; i++)
                        {
                            var a = q[i]; var b = q[(i + 1) % q.Count]; double da = side * (a[ax] - at), db = side * (b[ax] - at);
                            if (da >= 0) o.Add(a);
                            if (da >= 0 != db >= 0) { double k = da / (da - db); o.Add(a.Zip(b, (x, y) => x + (y - x) * k).ToArray()); }
                        }
                        q = o; if (q.Count < 3) break;
                    }
                    if (q.Count < 3) continue;
                    double flat = 0; for (int i = 1; i + 1 < q.Count; i++) flat += Math.Abs((q[i][6] - q[0][6]) * (q[i + 1][7] - q[0][7]) - (q[i + 1][6] - q[0][6]) * (q[i][7] - q[0][7]));
                    if (flat > 1e-7 || (u0 == u1 && v0 == v1)) Out(q, cu, cv);
                }
        }
        return (new GlbPart { Pos = pos.ToArray(), Nrm = hasN ? nrm.ToArray() : p.Nrm, Uv = uv.ToArray(), Tri = tri.ToArray(), Mat = p.Mat }, many);
    }

    static readonly double[][] Few = { new[] { 1 / 3.0, 1 / 3.0 } };
    static readonly double[][] Lots = Enumerable.Range(0, 5).SelectMany(i => Enumerable.Range(0, 5 - i).Select(j => new[] { (i + 0.33) / 5, (j + 0.33) / 5 })).ToArray();

    /// how much of these triangles is seen: per looked-at spot its alpha 0..255
    static List<double> Look(GlbPart p, IEnumerable<int> ts, Rgba al) => ts.SelectMany(t => Lots.Select(s =>
    {
        int a = p.Tri[3 * t], b = p.Tri[3 * t + 1], c = p.Tri[3 * t + 2]; double w = 1 - s[0] - s[1];
        return AlphaAt(al, w * p.Uv[2 * a] + s[0] * p.Uv[2 * b] + s[1] * p.Uv[2 * c], w * p.Uv[2 * a + 1] + s[0] * p.Uv[2 * b + 1] + s[1] * p.Uv[2 * c + 1]);
    })).ToList();

    static double AreaOf(GlbPart p, int t)
    {
        double[] a = V(p.Pos, p.Tri[3 * t]), u = Sub(V(p.Pos, p.Tri[3 * t + 1]), a), v = Sub(V(p.Pos, p.Tri[3 * t + 2]), a);
        return 0.5 * Math.Sqrt(Math.Max(0, Dot(u, u) * Dot(v, v) - Dot(u, v) * Dot(u, v)));
    }

    /// one badge: its part, its triangles, and the body colour behind it
    sealed class Badge { public GlbPart P = null!; public List<int> Ts = null!; public GlbMat M = null!; public double[] Bg = null!; public List<double[]>? PerTri; public bool Cut; public double Size; }

    /// the parts with every badge either cut out to its shape or laid over the body colour behind it, and the finished picture of each such part.
    /// size = how long the thing is in the game (m): a .glb can be in any unit
    public static (List<GlbPart> Parts, Dictionary<GlbPart, Pic> Pics) OnBody(Glb g, List<GlbPart> parts, Action<string>? log = null, double size = 4.6)
    {
        var pics = new Dictionary<GlbPart, Pic>();
        if (!parts.Any(p => MatOf(g, p) is { Decal: true })) return (parts, pics);
        static double Off(double[] a, double[] b) => Math.Max(Math.Abs(a[0] - b[0]), Math.Max(Math.Abs(a[1] - b[1]), Math.Abs(a[2] - b[2])));
        double[] lo = { 1e30, 1e30, 1e30 }, hi = { -1e30, -1e30, -1e30 };
        foreach (var p in parts) for (int i = 0; i < p.Pos.Length; i++) { lo[i % 3] = Math.Min(lo[i % 3], p.Pos[i]); hi[i % 3] = Math.Max(hi[i % 3], p.Pos[i]); }
        double m1 = Math.Max(1e-9, Enumerable.Range(0, 3).Max(i => hi[i] - lo[i]) / size);          // one metre in the .glb's own unit

        // one picture for the body AND the windows: the triangles that are evenly half-clear are windows, not badges: real glass
        foreach (var m in g.Materials.Where(q => q.Decal && !GlbMat.BadgeName(q.Name)).ToList())
        {
            int mi = g.Materials.IndexOf(m); double seen = 0; int num = 0; var cut = new Dictionary<GlbPart, List<int>>();
            foreach (var p in parts.Where(q => q.Mat == mi))
            {
                var ts = new List<int>();
                for (int t = 0; t < p.Tri.Length / 3; t++)
                {
                    var a = Look(p, new[] { t }, m.Alpha!); int half = a.Count(v => v * m.A is > 8 and < 220);
                    if (half < 0.8 * a.Count || a.Any(v => v * m.A > 240) || a.Max() - a.Min() > 70) continue;
                    ts.Add(t);
                }
                if (ts.Count == 0) continue;
                cut[p] = ts; seen += ts.Sum(t => AreaOf(p, t)); num += ts.Count;
            }
            if (seen < 0.05 * m1 * m1) continue;
            int gi = g.Materials.Count;
            g.Materials.Add(new GlbMat { Name = m.Name + " (glass)", Glass = true, Colour = new[] { 0.05, 0.06, 0.07 }, A = 0.4, Rough = 0.05, Metal = 0 });
            var next = new List<GlbPart>();
            foreach (var p in parts)
            {
                if (!cut.TryGetValue(p, out var ts)) { next.Add(p); continue; }
                var isGlass = ts.ToHashSet(); var rest = Enumerable.Range(0, p.Tri.Length / 3).Where(t => !isGlass.Contains(t)).ToList();
                if (rest.Count > 0) next.Add(Some(p, rest));
                var w = Some(p, ts); w.Mat = gi; next.Add(w);
            }
            parts = next;
            log?.Invoke($"   {m.Name}: {num} half-clear triangles are windows: see-through glass");
        }

        // a material with a see-through layer that is solid nearly everywhere it is used (a car skin with a few clear dots) is no badge
        var solid = new HashSet<GlbMat>();
        foreach (var grp in parts.Where(p => MatOf(g, p) is { Decal: true }).GroupBy(p => MatOf(g, p)!))
        {
            double all = 0, open = 0; int count = grp.Sum(p => p.Tri.Length / 3), step = Math.Max(1, count / 3000);
            foreach (var p in grp) for (int t = 0; t < p.Tri.Length / 3; t += step) { double a = AreaOf(p, t); all += a; open += a * Look(p, new[] { t }, grp.Key.Alpha!).Count(v => v < 200) / Lots.Length; }
            if (grp.Key.A > 0.95 && open < 0.02 * all) { solid.Add(grp.Key); log?.Invoke($"   {grp.Key.Name}: its see-through layer is not used on the car: solid"); }
        }
        bool IsBadge(GlbMat? m) => m is { Decal: true } && !solid.Contains(m);

        var body = new List<Tri>();
        foreach (var p in parts)
        {
            var m = MatOf(g, p);
            if (m == null || IsBadge(m) || m.Glass) continue;
            for (int t = 0; t + 2 < p.Tri.Length; t += 3)
            {
                int a = p.Tri[t], b = p.Tri[t + 1], c = p.Tri[t + 2];
                var q = new Tri { A = V(p.Pos, a), B = V(p.Pos, b), C = V(p.Pos, c), M = m };
                q.N = Normal(q.A, q.B, q.C); if (q.N[0] == 0 && q.N[1] == 0 && q.N[2] == 0) continue;
                if (p.Uv.Length >= 2 * Math.Max(a, Math.Max(b, c)) + 2) { q.Ua = new[] { p.Uv[2 * a], p.Uv[2 * a + 1] }; q.Ub = new[] { p.Uv[2 * b], p.Uv[2 * b + 1] }; q.Uc = new[] { p.Uv[2 * c], p.Uv[2 * c + 1] }; }
                q.Lo = new double[3]; q.Hi = new double[3];
                for (int i = 0; i < 3; i++) { q.Lo[i] = Math.Min(q.A[i], Math.Min(q.B[i], q.C[i])); q.Hi[i] = Math.Max(q.A[i], Math.Max(q.B[i], q.C[i])); }
                body.Add(q);
            }
        }

        // the body colour behind one spot of a badge: the nearest surface that faces the same way (one that does not counts as further off)
        (double[] C, double Far) Behind(double[] p, double[] n)
        {
            double best = double.MaxValue; Tri? bt = null; double bv = 0, bw = 0;
            foreach (var t in body)
            {
                double k = Math.Abs(Dot(n, t.N)) >= 0.6 ? 1 : 9, box = 0;
                for (int i = 0; i < 3; i++) { double e = p[i] < t.Lo[i] ? t.Lo[i] - p[i] : p[i] > t.Hi[i] ? p[i] - t.Hi[i] : 0; box += e * e; }
                if (box * k >= best) continue;
                var (v, w, d2) = Nearest(p, t);
                if (d2 * k < best) { best = d2 * k; bt = t; bv = v; bw = w; }
            }
            return bt == null ? (new double[] { 24, 24, 24 }, 1e9) : (ColourAt(bt, bv, bw), Math.Sqrt(best) / m1);
        }

        var o = new List<GlbPart>(); int clear = 0, mesh = 0;
        var badges = new List<Badge>();
        // how many spots of all badges can be looked at in a moment
        double looks = 2.5e7 / Math.Max(1000, body.Count), decalTris = parts.Where(p => IsBadge(MatOf(g, p))).Sum(p => p.Tri.Length / 3);
        foreach (var p0 in parts)
        {
            var m = MatOf(g, p0);
            if (!IsBadge(m)) { o.Add(p0); continue; }
            var (p, many) = Unwrap(p0); var al = m!.Alpha!;
            var skip = new HashSet<int>(many);
            // triangles that share a spot belong to one badge
            int nt = p.Tri.Length / 3; var root = Enumerable.Range(0, nt).ToArray(); double grid = 2000 / m1;
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            var at = new Dictionary<(long, long, long), int>(); var keep = new bool[nt];
            for (int t = 0; t < nt; t++)
            {
                if (skip.Contains(t)) continue;
                keep[t] = !Clear(p, 3 * t, al); if (!keep[t]) { clear++; continue; }
                for (int k = 0; k < 3; k++)
                {
                    int v = p.Tri[3 * t + k]; var key = ((long)Math.Round(p.Pos[3 * v] * grid), (long)Math.Round(p.Pos[3 * v + 1] * grid), (long)Math.Round(p.Pos[3 * v + 2] * grid));
                    if (at.TryGetValue(key, out int q)) root[Find(t)] = Find(q); else at[key] = t;
                }
            }
            if (many.Count > 0)
            {
                // a fine mesh drawn by a picture that repeats: its average over what is behind (one colour)
                double sa = 0; var sc = new double[3]; int np = al.W * al.H;
                for (int i = 0; i < np; i++) { double a = al.Px[4 * i + 3] / 255.0 * Math.Clamp(m.A, 0, 1); sa += a; for (int q = 0; q < 3; q++) sc[q] += a * al.Px[4 * i + q] * Math.Clamp(m.Colour[q], 0, 1); }
                var seen = new List<double[]>(); int step = Math.Max(1, many.Count / 12);
                for (int i = 0; i < many.Count; i += step) { double[] a = V(p.Pos, p.Tri[3 * many[i]]), b = V(p.Pos, p.Tri[3 * many[i] + 1]), c = V(p.Pos, p.Tri[3 * many[i] + 2]); var (col, far) = Behind(new[] { (a[0] + b[0] + c[0]) / 3, (a[1] + b[1] + c[1]) / 3, (a[2] + b[2] + c[2]) / 3 }, Normal(a, b, c)); seen.Add(far > 0.03 ? new double[] { 16, 16, 16 } : col); }
                var bg = Mid(seen); var px = new byte[48]; for (int i = 0; i < 48; i++) px[i] = (byte)Math.Clamp(sc[i % 3] / np + bg[i % 3] * (1 - sa / np), 0, 255);
                var part = Some(p, many); part.Uv = new double[p.Uv.Length]; Array.Fill(part.Uv, 0.5); pics[part] = new Pic(4, 4, px); o.Add(part); mesh += many.Count;
            }
            foreach (var isl in Enumerable.Range(0, nt).Where(t => keep[t]).GroupBy(Find))
            {
                var ts = isl.ToList(); var b = new Badge { P = p, Ts = ts, M = m, Size = ts.Sum(t => AreaOf(p, t)) }; badges.Add(b);
                var spot = ts.Count <= 64 && decalTris * 8 < looks ? Lots : Few; int share = Math.Max(1, (int)(looks * ts.Count / Math.Max(1, decalTris))), step = Math.Max(1, (ts.Count + share - 1) / share);
                var seen = new List<double[]>(); int far = 0; var dist = new List<double>(); var per = step == 1 && ts.Count > 4 ? new List<double[]>() : null;
                for (int i = 0; i < ts.Count; i += step)
                {
                    double[] a = V(p.Pos, p.Tri[3 * ts[i]]), e = V(p.Pos, p.Tri[3 * ts[i] + 1]), c = V(p.Pos, p.Tri[3 * ts[i] + 2]), nn = Normal(a, e, c); int from = seen.Count;
                    foreach (var s in spot)
                    {
                        double w0 = 1 - s[0] - s[1]; var (col, d) = Behind(new[] { w0 * a[0] + s[0] * e[0] + s[1] * c[0], w0 * a[1] + s[0] * e[1] + s[1] * c[1], w0 * a[2] + s[0] * e[2] + s[1] * c[2] }, nn);
                        seen.Add(col); dist.Add(d); if (d > 0.02) far++;
                    }
                    per?.Add(Mid(seen.GetRange(from, seen.Count - from)));
                }
                // the middle value, not the mean: one spot over a dark gap does not darken the badge
                b.Bg = Mid(seen);
                int odd = seen.Count(s => Off(s, b.Bg) > 40); bool uneven = 5 * odd > seen.Count;
                // a picture that is half-clear in large areas (a shadow, tinted foil, a fade) has no edge to cut along
                var va = Look(p, ts.Count > 200 ? ts.Where((_, i) => i % (ts.Count / 200 + 1) == 0) : ts, al).Where(v => v > 20).ToList(); bool soft = va.Count == 0 || va.Count(v => v < 200) > 0.45 * va.Count || m.A < 0.3;
                // (dark trim shines in another way than the badge: its colour behind a badge still shows as a box)
                b.Cut = !soft && (uneven || 5 * far > seen.Count || b.Bg.Max() < 60);
                if (uneven && per != null) b.PerTri = per;
                // a badge that lies exactly in the body's surface would flicker: 2 mm out
                dist.Sort();
                if (dist[dist.Count / 2] < 0.0008 && p.Nrm.Length == p.Pos.Length) foreach (int v in ts.SelectMany(t => new[] { p.Tri[3 * t], p.Tri[3 * t + 1], p.Tri[3 * t + 2] }).Distinct()) for (int i = 0; i < 3; i++) p.Pos[3 * v + i] += 0.002 * m1 * p.Nrm[3 * v + i];
            }
        }

        // cut out as finely as the room allows; what does not fit stays flat. A body that fills the car model keeps its flat badges
        int room = Math.Min(CutRoom, 14000 - o.Sum(p => p.Tri.Length / 3) - badges.Sum(b => b.Ts.Count));
        var cuts = badges.Where(b => b.Cut).OrderByDescending(b => b.Size).ToList(); var done = new List<(Badge B, GlbPart P)>();
        if (cuts.Count > 60) { foreach (var b in cuts.Skip(60)) b.Cut = false; cuts = cuts.Take(60).ToList(); }
        if (room < 60) cuts.Clear();
        var fine = cuts.Select(b => (B: b, Fine: Shape(b.P, b.Ts, b.M.Alpha!))).ToList(); double tol = 1;
        for (; cuts.Count > 0; tol *= 1.6)
        {
            done = fine.Select(q => (q.B, CutOut(q.B.P, q.Fine, tol))).ToList(); int sum = done.Sum(q => q.Item2.Tri.Length / 3);
            if (sum <= room) break;
            if (tol < 8) continue;
            // still too many: the biggest badges first, as long as there is room
            var fit = new List<(Badge, GlbPart)>(); int left = room; foreach (var q in done) { int n = q.P.Tri.Length / 3; if (n > left) continue; left -= n; fit.Add(q); }
            done = fit; break;
        }
        var own = new Dictionary<GlbMat, Pic>(); var isCut = done.Select(q => q.B).ToHashSet();
        foreach (var (b, part) in done)
        {
            if (part.Tri.Length == 0) continue;
            if (!own.TryGetValue(b.M, out var pic)) own[b.M] = pic = Spread(b.M);
            pics[part] = pic; o.Add(part);
        }

        // the rest: flat over the body colour behind, badges of one picture over about the same colour together
        var flat = new List<(GlbPart P, GlbMat M, double[] Bg, List<int> Ts, double Size)>();
        foreach (var b in badges.Where(b => !isCut.Contains(b)))
        {
            // a big sticker over panels of different colours: every triangle its own
            var bits = b.PerTri != null ? b.Ts.Select((t, i) => (Bg: b.PerTri[i], Ts: new List<int> { t })) : new[] { (b.Bg, b.Ts) };
            foreach (var (bg, ts) in bits)
            {
                int k = flat.FindIndex(q => q.P == b.P && Off(q.Bg, bg) < 16);
                if (k < 0) flat.Add((b.P, b.M, bg, ts.ToList(), ts.Sum(t => AreaOf(b.P, t)))); else { flat[k].Ts.AddRange(ts); flat[k] = flat[k] with { Size = flat[k].Size + ts.Sum(t => AreaOf(b.P, t)) }; }
            }
        }
        // every colour behind makes one more picture in the car's one texture: a few in all, at most MaxGroups a material
        var tones = new List<(GlbMat M, double[] Bg)>(); int most = Math.Max(2, Math.Min(MaxGroups, 8 / Math.Max(1, flat.Select(q => q.M).Distinct().Count())));
        foreach (var q in flat.OrderByDescending(q => q.Size))
            if (!tones.Any(t => t.M == q.M && Off(t.Bg, q.Bg) < 16) && tones.Count(t => t.M == q.M) < most) tones.Add((q.M, q.Bg));
        var made = tones.ToDictionary(t => t.Bg, t => (Pic?)null); var used = new Dictionary<double[], int>();
        foreach (var q in flat)
        {
            var bg = tones.Where(t => t.M == q.M).OrderBy(t => Off(t.Bg, q.Bg)).First().Bg; var part = Some(q.P, q.Ts); o.Add(part);
            pics[part] = made[bg] ??= Over(q.M, bg); used[bg] = used.GetValueOrDefault(bg) + q.Ts.Count;
        }
        foreach (var (m, bg) in tones) log?.Invoke($"   badges: {m.Name}: {used.GetValueOrDefault(bg)} triangles over body colour {bg[0]:0} {bg[1]:0} {bg[2]:0}");
        if (done.Count > 0) log?.Invoke($"   badges: {done.Count} over a grille, a gap or dark parts cut out to their shape ({done.Sum(q => q.P.Tri.Length / 3)} triangles, detail {1 / tol:0.00})");
        if (cuts.Count > done.Count || (room < 60 && badges.Any(b => b.Cut))) log?.Invoke($"   badges: {badges.Count(b => b.Cut) - done.Count} more should be cut out, but the car model has no room left for them (flat over one colour instead)");
        if (mesh > 0) log?.Invoke($"   see-through mesh: {mesh} triangles with a picture that repeats many times: shown as its average colour");
        if (clear > 0) log?.Invoke($"   badges: {clear} fully see-through triangles left out");
        Crop(o, pics);
        return (o, pics);
    }

    /// every picture gets the same room in the car's one texture: a small badge on a big sheet would be a few dots. Only the used piece is kept
    static void Crop(List<GlbPart> parts, Dictionary<GlbPart, Pic> pics)
    {
        foreach (var grp in parts.Where(pics.ContainsKey).GroupBy(p => pics[p]).ToList())
        {
            var img = grp.Key; double[] lo = { 1, 1 }, hi = { 0, 0 };
            foreach (var p in grp) foreach (int v in p.Tri) for (int q = 0; q < 2; q++) { lo[q] = Math.Min(lo[q], p.Uv[2 * v + q]); hi[q] = Math.Max(hi[q], p.Uv[2 * v + q]); }
            if (!(lo[0] >= 0 && lo[1] >= 0 && hi[0] <= 1 && hi[1] <= 1)) continue;
            int x0 = Math.Max(0, (int)(lo[0] * img.W) - 3), y0 = Math.Max(0, (int)(lo[1] * img.H) - 3), x1 = Math.Min(img.W, (int)Math.Ceiling(hi[0] * img.W) + 3), y1 = Math.Min(img.H, (int)Math.Ceiling(hi[1] * img.H) + 3), w = x1 - x0, h = y1 - y0;
            if (w < 8 || h < 8 || (double)w * h > 0.8 * img.W * img.H) continue;
            var px = new byte[w * h * 3]; for (int y = 0; y < h; y++) Array.Copy(img.Px, 3 * ((y + y0) * img.W + x0), px, 3 * y * w, 3 * w);
            var pic = new Pic(w, h, px);
            foreach (var p in grp)
            {
                // (the parts of one badge material share their list of spots: each gets its own)
                var uv = new double[p.Uv.Length]; foreach (int v in p.Tri) { uv[2 * v] = Math.Clamp((p.Uv[2 * v] * img.W - x0) / w, 0, 1); uv[2 * v + 1] = Math.Clamp((p.Uv[2 * v + 1] * img.H - y0) / h, 0, 1); }
                p.Uv = uv; pics[p] = pic;
            }
        }
    }

    static double[] Mid(List<double[]> l) => Enumerable.Range(0, 3).Select(q => l.Select(s => s[q]).OrderBy(x => x).ElementAt(l.Count / 2)).ToArray();
    static GlbPart Some(GlbPart p, List<int> ts) => new() { Pos = p.Pos, Nrm = p.Nrm, Uv = p.Uv, Mat = p.Mat, Tri = ts.OrderBy(t => t).SelectMany(t => new[] { p.Tri[3 * t], p.Tri[3 * t + 1], p.Tri[3 * t + 2] }).ToArray() };
    static Pic Over(GlbMat m, double[] bg)
    {
        var src = m.Alpha!; var rgb = new byte[src.W * src.H * 3];
        for (int i = 0; i < src.W * src.H; i++)
        {
            double a = src.Px[4 * i + 3] / 255.0 * Math.Clamp(m.A, 0, 1);
            for (int q = 0; q < 3; q++) rgb[3 * i + q] = (byte)Math.Clamp(src.Px[4 * i + q] * Math.Clamp(m.Colour[q], 0, 1) * a + bg[q] * (1 - a), 0, 255);
        }
        return new Pic(src.W, src.H, rgb);
    }
}
