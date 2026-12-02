using System.Text.RegularExpressions;

namespace Bmb.Core;

/// a custom wheel read from a .glb: the tyre and the rim ring as triangles (3 corners x 3 numbers each) with a normal per corner,
/// in a unit space: centre 0, diameter 1, the axle along x, the rim's dished side towards +x
public sealed class WheelShape
{
    public double[] TyreP = Array.Empty<double>(), TyreN = Array.Empty<double>(), RimP = Array.Empty<double>(), RimN = Array.Empty<double>();
    public int TyreTris => TyreP.Length / 9;
    public int RimTris => RimP.Length / 9;
    /// how the .glb was split: "by material name" or "by radius"
    public string Split = "";
}

/// a car's custom wheels (car["wheel_glb"] for the front, car["wheel_glb_r"] for the rear, else the front's; car["wheel_fit"] /
/// car["wheel_fit_r"] = {size, turn, flip}): each wheel's shape and its size factor
public sealed class CustomWheels
{
    public WheelShape Front = null!, Rear = null!;
    public double SizeF = 1, SizeR = 1;
    public string FrontName = "", RearName = "";
    public WheelShape Of(bool rear) => rear ? Rear : Front;
    public double Size(bool rear) => rear ? SizeR : SizeF;
}

public static class CarWheels
{
    public const double MinSize = 0.4, MaxSize = 2.0;

    public static string? FrontFile(JObj car) => car.Truthy("wheel_glb") ? car.Str("wheel_glb") : car.Truthy("wheel_glb_r") ? car.Str("wheel_glb_r") : null;
    public static string? RearFile(JObj car) => car.Truthy("wheel_glb_r") ? car.Str("wheel_glb_r") : FrontFile(car);
    public static bool Wanted(JObj car) => FrontFile(car) != null;
    public static string PathOf(string name) => Path.Combine(Paths.Tracks, "cars", name);
    /// the fit of the front wheels (when only one file is given, the rear uses it too, so it follows the front's fit)
    public static JObj FitOf(JObj car, bool rear) => (rear && car.Truthy("wheel_glb_r") ? car.Obj("wheel_fit_r") : car.Obj("wheel_fit")) ?? new JObj();
    public static double SizeOf(JObj fit) => Math.Max(MinSize, Math.Min(MaxSize, fit.ContainsKey("size") ? fit.Num("size") : 1.0));

    static readonly Dictionary<string, WheelShape> _cache = new();
    static readonly object _lock = new();

    /// the car's custom wheels, or null (no custom wheels, or a file that can not be read: said in the log)
    public static CustomWheels? Load(JObj car, Action<string>? log)
    {
        var f = FrontFile(car);
        if (f == null) return null;
        try
        {
            var o = new CustomWheels { FrontName = f, RearName = RearFile(car)! };
            o.Front = Shape(PathOf(f), FitOf(car, false)); o.SizeF = SizeOf(FitOf(car, false));
            if (o.RearName == f && !car.Truthy("wheel_glb_r")) { o.Rear = o.Front; o.SizeR = o.SizeF; }
            else { o.Rear = Shape(PathOf(o.RearName), FitOf(car, true)); o.SizeR = SizeOf(FitOf(car, true)); }
            return o;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ImportProblem or FormatException or UnauthorizedAccessException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            log?.Invoke($"custom car {car.Str("name")}: the custom wheels are not used ({e.Message})");
            return null;
        }
    }

    public static WheelShape Shape(string path, JObj fit)
    {
        string key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + (int)fit.Int("turn") + "|" + fit.Truthy("flip");
        lock (_lock) if (_cache.TryGetValue(key, out var hit)) return hit;
        var s = Read(path, (int)fit.Int("turn"), fit.Truthy("flip"));
        lock (_lock) { if (_cache.Count > 40) _cache.Clear(); _cache[key] = s; }
        return s;
    }

    static bool TyreName(string n) { n = n.ToLowerInvariant(); return n.Contains("tyre") || n.Contains("tire") || n.Contains("rubber") || n.Contains("tread"); }

    /// read a .glb wheel: the axle (the thinnest direction of its box, shifted by turn) becomes x, centred, diameter 1; tyre / rim split
    /// by material name (tyre, tire, rubber, tread), else by radius (the outer ring is the tyre)
    public static WheelShape Read(string path, int turn, bool flip)
    {
        var g = ModelImport.ReadGlb(path);
        var (parts, _, _) = ModelImport.GameSpace(g);
        var P = new List<double>(); var N = new List<double>(); var nameTyre = new List<bool>();
        bool anyTyreName = false, anyOther = false;
        foreach (var p in parts)
        {
            string mn = p.Mat >= 0 && p.Mat < g.Materials.Count ? g.Materials[p.Mat].Name : "";
            bool ty = TyreName(mn);
            for (int t = 0; t + 2 < p.Tri.Length; t += 3)
            {
                int a = p.Tri[t], b = p.Tri[t + 1], c = p.Tri[t + 2];
                if (a == b || b == c || a == c) continue;
                double[] f = FaceNormal(p.Pos, a, b, c);
                foreach (int v in new[] { a, b, c })
                {
                    P.Add(p.Pos[3 * v]); P.Add(p.Pos[3 * v + 1]); P.Add(p.Pos[3 * v + 2]);
                    if (p.Nrm.Length >= 3 * v + 3 && (p.Nrm[3 * v] != 0 || p.Nrm[3 * v + 1] != 0 || p.Nrm[3 * v + 2] != 0)) { N.Add(p.Nrm[3 * v]); N.Add(p.Nrm[3 * v + 1]); N.Add(p.Nrm[3 * v + 2]); }
                    else { N.Add(f[0]); N.Add(f[1]); N.Add(f[2]); }
                }
                nameTyre.Add(ty);
                if (ty) anyTyreName = true; else anyOther = true;
            }
        }
        int nt = nameTyre.Count;
        if (nt == 0) throw new ImportProblem("No triangles found in this wheel .glb.");
        double[] lo = { 1e30, 1e30, 1e30 }, hi = { -1e30, -1e30, -1e30 };
        for (int i = 0; i < P.Count; i++) { lo[i % 3] = Math.Min(lo[i % 3], P[i]); hi[i % 3] = Math.Max(hi[i % 3], P[i]); }
        int thin = 0;
        for (int i = 1; i < 3; i++) if (hi[i] - lo[i] < hi[thin] - lo[thin]) thin = i;
        int a0 = (thin + ((turn % 3) + 3) % 3) % 3, b0 = (a0 + 1) % 3, c0 = (a0 + 2) % 3;     // a cyclic shuffle keeps the handedness (the winding)
        double dia = Math.Max(hi[b0] - lo[b0], hi[c0] - lo[c0]);
        if (dia < 1e-9) throw new ImportProblem("This wheel .glb is flat or empty.");
        double ca = (lo[a0] + hi[a0]) / 2, cb = (lo[b0] + hi[b0]) / 2, cc = (lo[c0] + hi[c0]) / 2;
        var Q = new double[P.Count]; var R = new double[P.Count];
        for (int i = 0; i < P.Count; i += 3)
        {
            Q[i] = (P[i + a0] - ca) / dia; Q[i + 1] = (P[i + b0] - cb) / dia; Q[i + 2] = (P[i + c0] - cc) / dia;
            R[i] = N[i + a0]; R[i + 1] = N[i + b0]; R[i + 2] = N[i + c0];
        }
        var isTyre = new bool[nt]; string how;
        if (anyTyreName && anyOther) { for (int t = 0; t < nt; t++) isTyre[t] = nameTyre[t]; how = "by material name"; }
        else
        {
            for (int t = 0; t < nt; t++)
            {
                double y = 0, z = 0;
                for (int k = 0; k < 3; k++) { y += Q[9 * t + 3 * k + 1] / 3; z += Q[9 * t + 3 * k + 2] / 3; }
                isTyre[t] = Math.Sqrt(y * y + z * z) >= 0.36;       // the diameter is 1: the outer ring (beyond 72% of the radius) is the tyre
            }
            how = "by radius";
        }
        var s = new WheelShape { Split = how };
        var tp = new List<double>(); var tn = new List<double>(); var rp = new List<double>(); var rn = new List<double>();
        for (int t = 0; t < nt; t++)
        {
            var (pl, nl) = isTyre[t] ? (tp, tn) : (rp, rn);
            for (int k = 0; k < 9; k++) { pl.Add(Q[9 * t + k]); nl.Add(R[9 * t + k]); }
        }
        s.TyreP = tp.ToArray(); s.TyreN = tn.ToArray(); s.RimP = rp.ToArray(); s.RimN = rn.ToArray();
        // the dished side of the rim (where most of it lies) faces outwards (+x); "flip" turns it the other way
        double mx = 0; for (int i = 0; i < s.RimP.Length; i += 3) mx += s.RimP[i];
        if (mx < 0 ^ flip) { Mirror(s.TyreP, s.TyreN); Mirror(s.RimP, s.RimN); }
        return s;
    }

    static double[] FaceNormal(double[] pos, int a, int b, int c)
    {
        double ux = pos[3 * b] - pos[3 * a], uy = pos[3 * b + 1] - pos[3 * a + 1], uz = pos[3 * b + 2] - pos[3 * a + 2];
        double vx = pos[3 * c] - pos[3 * a], vy = pos[3 * c + 1] - pos[3 * a + 1], vz = pos[3 * c + 2] - pos[3 * a + 2];
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z) + 1e-12;
        return new[] { x / l, y / l, z / l };
    }

    /// x -> -x: the winding turns round (corners 2 and 3 swap) and the normals' x flips
    static void Mirror(double[] p, double[] n)
    {
        for (int i = 0; i < p.Length; i += 3) { p[i] = -p[i]; n[i] = -n[i]; }
        for (int t = 0; t + 8 < p.Length; t += 9)
            for (int k = 0; k < 3; k++)
            {
                (p[t + 3 + k], p[t + 6 + k]) = (p[t + 6 + k], p[t + 3 + k]);
                (n[t + 3 + k], n[t + 6 + k]) = (n[t + 6 + k], n[t + 3 + k]);
            }
    }

    /// the wheel in the car: diameter metres, outward = sigma (+1 / -1) along x, centred on c. Corner lists, like the shape's.
    public static (double[] P, double[] N) Instance(double[] p, double[] n, double diameter, int sigma, double[] c)
    {
        var P = new double[p.Length]; var N = new double[n.Length];
        for (int i = 0; i < p.Length; i += 3)
        {
            P[i] = sigma * p[i] * diameter + c[0]; P[i + 1] = p[i + 1] * diameter + c[1]; P[i + 2] = p[i + 2] * diameter + c[2];
            N[i] = sigma * n[i]; N[i + 1] = n[i + 1]; N[i + 2] = n[i + 2];
        }
        if (sigma < 0)
            for (int t = 0; t + 8 < P.Length; t += 9)
                for (int k = 0; k < 3; k++)
                {
                    (P[t + 3 + k], P[t + 6 + k]) = (P[t + 6 + k], P[t + 3 + k]);
                    (N[t + 3 + k], N[t + 6 + k]) = (N[t + 6 + k], N[t + 3 + k]);
                }
        return (P, N);
    }

    /// the triangles split into sectors round the axle (x): the game's tyre has more than one part to fill
    public static List<(double[] P, double[] N)> Sectors((double[] P, double[] N) w, int parts, double[] c)
    {
        var ps = Enumerable.Range(0, parts).Select(_ => (new List<double>(), new List<double>())).ToList();
        for (int t = 0; t + 8 < w.P.Length; t += 9)
        {
            double y = (w.P[t + 1] + w.P[t + 4] + w.P[t + 7]) / 3 - c[1], z = (w.P[t + 2] + w.P[t + 5] + w.P[t + 8]) / 3 - c[2];
            int k = Math.Min(parts - 1, (int)((Math.Atan2(z, y) + Math.PI) / (2 * Math.PI) * parts));
            for (int q = 0; q < 9; q++) { ps[k].Item1.Add(w.P[t + q]); ps[k].Item2.Add(w.N[t + q]); }
        }
        return ps.Select(q => (q.Item1.ToArray(), q.Item2.ToArray())).Where(q => q.Item1.Length > 0).ToList();
    }

    /// corner lists -> points, normals, faces (corners with the same spot and the same direction are one point)
    public static (double[] Pts, double[] Nrm, List<(int, int, int)> Faces) Weld(double[] p, double[] n)
    {
        int nc = p.Length / 3;
        var ids = new Dictionary<(long, long, long, int, int, int), int>(); var pts = new List<double>(); var nrm = new List<double>(); var idx = new int[nc];
        for (int i = 0; i < nc; i++)
        {
            var k = ((long)Math.Round(p[3 * i] / 1e-4), (long)Math.Round(p[3 * i + 1] / 1e-4), (long)Math.Round(p[3 * i + 2] / 1e-4), (int)Math.Round(n[3 * i] * 8), (int)Math.Round(n[3 * i + 1] * 8), (int)Math.Round(n[3 * i + 2] * 8));
            if (!ids.TryGetValue(k, out int id))
            {
                id = pts.Count / 3; ids[k] = id;
                pts.Add(p[3 * i]); pts.Add(p[3 * i + 1]); pts.Add(p[3 * i + 2]);
                double l = Math.Sqrt(n[3 * i] * n[3 * i] + n[3 * i + 1] * n[3 * i + 1] + n[3 * i + 2] * n[3 * i + 2]) + 1e-9;
                nrm.Add(n[3 * i] / l); nrm.Add(n[3 * i + 1] / l); nrm.Add(n[3 * i + 2] / l);
            }
            idx[i] = id;
        }
        var faces = new List<(int, int, int)>();
        for (int i = 0; i + 2 < nc; i += 3) if (idx[i] != idx[i + 1] && idx[i + 1] != idx[i + 2] && idx[i] != idx[i + 2]) faces.Add((idx[i], idx[i + 1], idx[i + 2]));
        return (pts.ToArray(), nrm.ToArray(), faces);
    }

    /// the rim's face file with every triangle collapsed to nothing (a custom wheel draws its own rim: the game's face must not show)
    public static byte[] BlankFace(byte[] model)
    {
        var d = (byte[])model.Clone();
        var M = CpModel.Read(d);
        foreach (var m in M.MeshInfos)
        {
            if (m.FaceStream < 0 || m.FaceStream >= M.FStreams.Count) continue;
            var fs = M.FStreams[m.FaceStream];
            foreach (var d1 in m.Data1)
                for (int i = 0; i < d1.FaceCount; i++) B.Put(d, fs.Start + 2 * (d1.FaceOff + i), (ushort)d1.VOff);
        }
        return d;
    }

    /// the wheel for the car picture: tyre and rim triangles (x y z, 9 floats a triangle) at a wheel spot
    public static (float[] Tyre, float[] Rim) Preview(CustomWheels w, bool rear, double diameter, int sigma, double[] centre)
    {
        var s = w.Of(rear); double dia = diameter * w.Size(rear);
        float[] F(double[] p, double[] n) { var (P, _) = Instance(p, n, dia, sigma, centre); return P.Select(v => (float)v).ToArray(); }
        return (F(s.TyreP, s.TyreN), F(s.RimP, s.RimN));
    }
}
