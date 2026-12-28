namespace Bmb.Core;

/// custom wheels with their own pictures and colours. The rim ring inside a car model uses a metal material without a picture (it can only be
/// one flat colour), so the .glb's rim goes into a wheel face file instead: one with room for a picture, a copy of it for every custom car.
/// The game draws that file at all four corners (turned round on the right side) at the size and depth in the car's record.
public static class WheelFaces
{
    /// the game car whose wheel face file is filled: the most points in a part with a picture, and a 256 x 256 picture
    const string Donor = "Ford_Bronco_OffRoad";
    static readonly string[] DonorPics = { "alloy", "bronco_spin" };

    public sealed class Plan
    {
        public byte[] Face = null!;
        /// the car record's numbers for this face: size front / rear, depth front / rear
        public double ScaleF, ScaleR, DepthF, DepthR;
        /// what is left for the car model itself (the tyre, when it keeps the game's rubber)
        public CustomWheels Rest = null!;
    }

    /// why this car's wheels can not show their own pictures (one plain colour then), or null
    public static string? Problem(JObj car) { string? s = null; return CarWheels.Wanted(car) && For(car, n => s ??= n) == null ? s?.Trim().Trim('(', ')') : null; }

    static readonly Dictionary<string, (Plan? P, List<string> Notes)> _cache = new();
    static readonly object _lock = new();

    static string Key(JObj car)
    {
        static string F(string? n) { if (n == null) return ""; string p = CarWheels.PathOf(n); return n + "|" + (File.Exists(p) ? File.GetLastWriteTimeUtc(p).Ticks : 0); }
        static string Q(JObj q) => $"{CarWheels.SizeOf(q):R}|{q.Int("turn")}|{q.Truthy("flip")}";
        return string.Join("/", Paths.RootOriginal, F(CarWheels.FrontFile(car)), F(CarWheels.RearFile(car)), Q(CarWheels.FitOf(car, false)), Q(CarWheels.FitOf(car, true)), car.Str("base"), car.Str("wheels"), car.Truthy("body_glb"));
    }

    /// this car's wheels as a face file, or null (no custom wheels, or they can not be made this way: the notes say why)
    public static Plan? For(JObj car, Action<string>? log = null)
    {
        if (!CarWheels.Wanted(car)) return null;
        string key = Key(car); var notes = new List<string>(); Plan? p;
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var hit)) { p = hit.P; notes = hit.Notes; }
            else
            {
                try { p = Make(car, notes); }
                catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException) { notes.Add($"   (wheel pictures: {e.Message})"); p = null; }
                if (_cache.Count > 12) _cache.Clear();
                _cache[key] = (p, notes);
            }
        }
        if (log != null) foreach (var n in notes) log(n);
        return p;
    }

    static Plan? Make(JObj car, List<string> notes)
    {
        var cw = CarWheels.Load(car, null);
        if (cw == null) return null;
        if (!ReferenceEquals(cw.Front, cw.Rear)) { notes.Add("   (front and rear wheels are different files: the rims show one plain colour. Use one .glb for all four wheels to see its pictures)"); return null; }
        using var root = new Pak(Paths.RootOriginal);
        string bas = car.Str("base")!, wheelCar = car.Truthy("wheels") ? car.Str("wheels")! : bas, modelCar = car.Truthy("body_glb") ? CarGlb.Container : bas;
        var body = CarModel.ModelBytes(root, CarModel.ModelPath(modelCar)); var wheelModel = CarModel.ModelBytes(root, CarModel.ModelPath(wheelCar));
        var f = CarGlb.WheelSpot(body, wheelModel, "frontright"); var r = CarGlb.WheelSpot(body, wheelModel, "backright");
        if (f == null || r == null) return null;
        double diaF = f.Value.Dia * cw.SizeF, diaR = r.Value.Dia * cw.SizeR, k = CarBuild.WheelScale(wheelCar);
        if (!(k > 0.01) || !(diaF > 0.05) || !(diaR > 0.05)) return null;

        var s = cw.Front; double unit = diaF / k;
        // the tyre too when it has a picture of its own (or the .glb does not say what is tyre) and it all fits; else it stays the game's rubber
        bool tyreToo = s.TyreTris > 0 && (s.TyrePicture || s.Split == "by radius");
        byte[]? face = null; bool tyreIn = false, less = false;
        var donor = CarModel.ModelBytes(root, CarBuild.FaceFile(Donor));
        if (tyreToo) { face = Fill(donor, s, unit, true, false, out _); tyreIn = face != null; }
        face ??= Fill(donor, s, unit, false, true, out less);
        if (face == null) { notes.Add("   (the rim has too many triangles to show its pictures: it shows one plain colour. Make it smaller in Blender - Decimate)"); return null; }
        var p = new Plan
        {
            Face = face, ScaleF = k, ScaleR = k * diaR / diaF, DepthF = f.Value.Out, DepthR = r.Value.Out,
            Rest = cw.With(tyreIn ? s.Without(true, true) : s.Without(false, true)),
        };
        // the tyre that stays in the car model must fit there too: tried now, so the record and the model always agree
        var trial = (byte[])body.Clone();
        if (!CarGlb.SwapCustomWheels(trial, body, root, wheelCar, _ => { }, p.Rest)) return null;
        notes.Add($"   custom wheels: rim{(tyreIn ? " and tyre" : "")} with the .glb's own pictures and colours{(less ? " (made a little simpler to fit)" : "")}{(tyreIn ? "" : ", tyre with the game's rubber")}");
        return p;
    }

    /// look only (bmbcli wheelface): a wheel face file's parts as triangles: spot (3), direction (3), picture spot (2) a corner, best and farthest detail
    public static List<(string El, bool Pic, float[] Near, int FarTris)> Read(byte[] d)
    {
        var M = CpModel.Read(d); var o = new List<(string, bool, float[], int)>();
        foreach (var r in CarGlb.Rooms(M).Meshes)
        {
            if (r.S < 0 || M.VStreams[r.S].Def[0].Type != 9) continue;
            var vs = M.VStreams[r.S]; int fs = M.FStreams[r.M.FaceStream].Start, vb = r.M.VOffset[0] / vs.Bytes, p = 0, uv = -1, nr = -1;
            foreach (var (t, ch, _) in vs.Def) { if (t == 9 && ch == 5) uv = p; if (t == 11 && ch == 3) nr = p; p += t == 6 ? 12 : t == 9 ? 8 : 4; }
            List<float> Take(int lod)
            {
                var q = r.M.Data1[lod]; var l = new List<float>(); int I(int i) => B.U16(d, fs + 2 * (q.FaceOff + i));
                for (int i = 0; i + 2 < q.FaceCount; i++)
                {
                    int a = I(i), b = I(i + 1), c = I(i + 2); if (a == b || b == c || a == c) continue;
                    foreach (int v in i % 2 == 0 ? new[] { a, b, c } : new[] { b, a, c })
                    {
                        int at = vs.Start + vs.Bytes * (vb + v);
                        for (int k = 0; k < 3; k++) l.Add((float)BitConverter.ToHalf(d, at + 2 * k));
                        for (int k = 0; k < 3; k++) l.Add(nr < 0 ? 0 : (d[at + nr + k] - 127) / 127f);
                        for (int k = 0; k < 2; k++) l.Add(uv < 0 ? 0 : (float)BitConverter.ToHalf(d, at + uv + 2 * k));
                    }
                }
                return l;
            }
            o.Add((r.El, uv >= 0, Take(0).ToArray(), Take(r.M.Data1.Count - 1).Count / 24));
        }
        return o;
    }

    struct Pt { public double X, Y, Z, Nx, Ny, Nz, U, V; public bool Matte; }

    /// the donor file with this wheel in it, or null when it does not fit
    static byte[]? Fill(byte[] donor, WheelShape s, double unit, bool tyre, bool simplify, out bool less)
    {
        less = false;
        var d = (byte[])donor.Clone(); var M = CpModel.Read(d); var (rows, _) = CarGlb.Rooms(M);
        // the parts with a picture: the biggest is the wheel, the other one is what the game shows while it spins fast (both get the wheel)
        var pic = rows.Where(r => r.S >= 0 && r.M.FaceType == 1 && M.VStreams[r.S].Def.Any(q => q.Type == 9 && q.Channel == 5)).OrderByDescending(r => r.M.Data1[0].VCount).ToList();
        if (pic.Count != 2 || pic[0].S != pic[1].S || pic[0].M.FaceStream != pic[1].M.FaceStream) return null;
        var vs = M.VStreams[pic[0].S]; int vbase = pic[0].M.VOffset[0] / vs.Bytes;
        // both parts' rooms together, when they lie side by side (each part's points count from its own start)
        var v0 = pic.Select(r => { int o = r.M.VOffset[0] / vs.Bytes - vbase; return (A: o + r.M.Data1.Min(q => q.VOff), B: o + r.M.Data1.Max(q => q.VOff + q.VCount)); }).ToList();
        if (v0[0].A < 0) return null;
        var i0 = pic.Select(r => (A: r.M.Data1[0].FaceOff, B: r.M.Data1[0].FaceOff + CarGlb.IndexRoom(r.M))).ToList();
        int va = v0[0].A, vb = v0[0].B, ia = i0[0].A, ib = i0[0].B;
        if (v0[1].A == vb) vb = v0[1].B; else if (v0[1].B == va) va = v0[1].A;
        if (i0[1].A == ib) ib = i0[1].B; else if (i0[1].B == ia) ia = i0[1].A;
        int vroom = Math.Min(vb - va, 65000), iroom = ib - ia;

        List<Pt> pts; List<(int A, int B, int C)> tris;
        (pts, tris) = Weld(s, tyre, false);
        if (tris.Count == 0) return null;
        var strip = CarGlb.Stripify(tris);
        if (pts.Count > vroom || strip.Count > iroom)
        {
            if (!simplify) return null;
            bool ok = false;
            foreach (bool smooth in new[] { false, true })
            {
                var (p1, t1) = smooth ? Weld(s, tyre, true) : (pts, tris);
                double want = vroom;
                for (int k = 0; k < 6 && !ok; k++, want *= 0.88)
                {
                    var (p2, t2) = Simplify(p1, t1, (int)want);
                    if (p2.Count > want + 1) break;                 // it can not get this small without breaking its shape
                    var st = CarGlb.Stripify(t2);
                    if (p2.Count <= vroom && st.Count <= iroom) { pts = p2; tris = t2; strip = st; ok = true; }
                }
                if (ok) break;
            }
            if (!ok) return null;
            less = true;
        }

        var off = new Dictionary<(int, int), int>(); int o0 = 0;
        foreach (var (t, ch, _) in vs.Def) { off.TryAdd((t, ch), o0); o0 += t == 6 ? 12 : t == 9 ? 8 : 4; }
        if (!off.TryGetValue((9, 0), out int ap) || !off.TryGetValue((11, 3), out int an) || !off.TryGetValue((9, 5), out int au) || !off.TryGetValue((11, 9), out int al)) return null;
        static byte N8(double n) => (byte)Math.Clamp(Py.Round(127 + 127 * n), 0, 254);
        for (int i = 0; i < pts.Count; i++)
        {
            // the file is a left wheel: its outer side looks to -x (turned round, not mirrored: writing on the wheel stays readable)
            var q = pts[i]; int at = vs.Start + vs.Bytes * (vbase + va + i); double nx = -q.Nx, ny = q.Ny, nz = -q.Nz;
            B.Put(d, at + ap, (Half)(-q.X * unit)); B.Put(d, at + ap + 2, (Half)(q.Y * unit)); B.Put(d, at + ap + 4, (Half)(-q.Z * unit)); B.Put(d, at + ap + 6, (Half)0.0);
            d[at + an] = N8(nx); d[at + an + 1] = N8(ny); d[at + an + 2] = N8(nz); d[at + an + 3] = 0;
            B.Put(d, at + au, (Half)q.U); B.Put(d, at + au + 2, (Half)q.V); B.Put(d, at + au + 4, (Half)0.0); B.Put(d, at + au + 6, (Half)0.0);
            var (l0, l1, l2, l3) = CarGlb.LightBytes(nx, ny, nz);
            d[at + al] = q.Matte ? (byte)10 : l0; d[at + al + 1] = l1; d[at + al + 2] = l2; d[at + al + 3] = l3;       // rubber: hardly any reflection
        }
        int fa = M.FStreams[pic[0].M.FaceStream].Start;
        for (int i = 0; i < iroom; i++) B.Put(d, fa + 2 * (ia + i), (ushort)(va + strip[Math.Min(i, strip.Count - 1)]));
        var lods = CarGlb.LodRecords(donor, M);
        foreach (var r in rows)
        {
            int ix = M.MeshInfos.IndexOf(r.M); bool wheel = r.M == pic[0].M || r.M == pic[1].M;
            for (int lod = 0; lod < r.M.Data1.Count; lod++)
            {
                if (!wheel)
                {
                    // the donor's own metal part draws nothing
                    var q = r.M.Data1[lod]; int f1 = M.FStreams[r.M.FaceStream].Start;
                    for (int i = 0; i < q.FaceCount; i++) B.Put(d, f1 + 2 * (q.FaceOff + i), (ushort)q.VOff);
                    continue;
                }
                if (!lods.TryGetValue((ix, lod), out int at)) return null;
                if (lod == r.M.Data1.Count - 1 && r.M != pic[0].M)
                {
                    // the fast-spin part counts its points from the same start as the wheel
                    if (B.I32(d, at + 36) != r.M.VOffset[0]) return null;
                    B.Put(d, at + 36, pic[0].M.VOffset[0]);
                }
                B.Put(d, at, (uint)ia); B.Put(d, at + 4, (uint)iroom); B.Put(d, at + 8, (uint)va); B.Put(d, at + 12, (uint)pts.Count);
            }
        }
        double bx = 0, br = 0; foreach (var q in pts) { bx = Math.Max(bx, Math.Abs(q.X)); br = Math.Max(br, Math.Sqrt(q.Y * q.Y + q.Z * q.Z)); }
        bx = bx * unit + 0.02; br = br * unit + 0.02;
        CarGlb.ShowFar(d, M, pic.Select(r => r.M), null); CarGlb.ShowAllSides(d, M, null, null);
        CarGlb.SetBoxes(d, M, new[] { -bx, -br, -br, bx, br, br });
        int put = 0;
        var im = new Rgba(s.Image!.W, s.Image.H);
        for (int i = 0; i < im.W * im.H; i++) { im.Px[4 * i] = s.Image.Px[3 * i]; im.Px[4 * i + 1] = s.Image.Px[3 * i + 1]; im.Px[4 * i + 2] = s.Image.Px[3 * i + 2]; im.Px[4 * i + 3] = 255; }
        foreach (var name in DonorPics)
            foreach (var l in Skins.Levels(d, name))
            {
                var enc = Skins.Encode(im.Resize(l.W, l.H), l.Fmt, l.Mips, l.Size);
                if (enc.Length != l.Size) return null;
                enc.CopyTo(d, l.At); put++;
            }
        return put >= 2 ? d : null;
    }

    /// corners with the same spot, direction and picture spot are one point; smooth: every spot gets one direction (for simplifying)
    static (List<Pt>, List<(int A, int B, int C)>) Weld(WheelShape s, bool tyre, bool smooth)
    {
        var pts = new List<Pt>(); var tris = new List<(int, int, int)>(); var ids = new Dictionary<(int, int, int, int, int, int, int, int, bool), int>();
        void Take(double[] p, double[] n, double[] uv, bool[] matte, bool rubber)
        {
            for (int t = 0; 9 * t + 8 < p.Length; t++)
            {
                var c = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    int i = 9 * t + 3 * k, u = 6 * t + 2 * k; double l = Math.Sqrt(n[i] * n[i] + n[i + 1] * n[i + 1] + n[i + 2] * n[i + 2]) + 1e-9;
                    var q = new Pt { X = p[i], Y = p[i + 1], Z = p[i + 2], Nx = n[i] / l, Ny = n[i + 1] / l, Nz = n[i + 2] / l, U = uv[u], V = uv[u + 1], Matte = rubber || matte[t] };
                    static int R(double v, double m) => (int)Math.Round(v * m);
                    var key = (R(q.X, 5000), R(q.Y, 5000), R(q.Z, 5000), smooth ? 0 : R(q.Nx, 6), smooth ? 0 : R(q.Ny, 6), smooth ? 0 : R(q.Nz, 6), R(q.U, 1024), R(q.V, 1024), q.Matte);
                    if (!ids.TryGetValue(key, out int id)) { id = pts.Count; ids[key] = id; pts.Add(q); }
                    c[k] = id;
                }
                if (c[0] != c[1] && c[1] != c[2] && c[0] != c[2]) tris.Add((c[0], c[1], c[2]));
            }
        }
        Take(s.RimP, s.RimN, s.RimUv, s.RimMatte, false);
        if (tyre) Take(s.TyreP, s.TyreN, s.TyreUv, s.TyreMatte, true);
        if (smooth) Smooth(pts, tris);
        return (pts, tris);
    }

    static void Smooth(List<Pt> pts, List<(int A, int B, int C)> tris)
    {
        static (int, int, int) K(Pt p) => ((int)Math.Round(p.X * 5000), (int)Math.Round(p.Y * 5000), (int)Math.Round(p.Z * 5000));
        var sum = new Dictionary<(int, int, int), double[]>();
        foreach (var (a, b, c) in tris)
        {
            var n = Cross(pts[a], pts[b], pts[c]);
            foreach (int v in new[] { a, b, c }) { var k = K(pts[v]); if (!sum.TryGetValue(k, out var q)) sum[k] = q = new double[3]; for (int i = 0; i < 3; i++) q[i] += n[i]; }
        }
        for (int i = 0; i < pts.Count; i++)
        {
            if (!sum.TryGetValue(K(pts[i]), out var q)) continue;
            double l = Math.Sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2]); if (l < 1e-14) continue;
            var p = pts[i]; p.Nx = q[0] / l; p.Ny = q[1] / l; p.Nz = q[2] / l; pts[i] = p;
        }
    }

    static double[] Cross(Pt a, Pt b, Pt c)
    {
        double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        return new[] { uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx };
    }

    /// fewer points: a point slides onto a neighbour where that changes the shape least. Points on the open edge of the shape, on a hard edge or
    /// on a picture seam stay, so holes, sharp edges and pictures keep their form.
    static (List<Pt>, List<(int A, int B, int C)>) Simplify(List<Pt> pts, List<(int A, int B, int C)> tris, int want)
    {
        int n = pts.Count, live = n;
        if (n <= want) return (pts, tris);
        var T = tris.Select(t => new[] { t.A, t.B, t.C }).ToArray(); var dead = new bool[T.Length];
        var of = new HashSet<int>[n]; for (int i = 0; i < n; i++) of[i] = new();
        for (int t = 0; t < T.Length; t++) foreach (int v in T[t]) of[v].Add(t);
        var spots = new Dictionary<(int, int, int), int>();
        (int, int, int) K(int i) => ((int)Math.Round(pts[i].X * 5000), (int)Math.Round(pts[i].Y * 5000), (int)Math.Round(pts[i].Z * 5000));
        for (int i = 0; i < n; i++) spots[K(i)] = spots.GetValueOrDefault(K(i)) + 1;
        var edges = new Dictionary<(int, int), int>();
        foreach (var t in T) for (int k = 0; k < 3; k++) { int a = t[k], b = t[(k + 1) % 3]; var e = a < b ? (a, b) : (b, a); edges[e] = edges.GetValueOrDefault(e) + 1; }
        var free = new bool[n]; for (int i = 0; i < n; i++) free[i] = spots[K(i)] == 1;
        foreach (var (e, c) in edges) if (c != 2) { free[e.Item1] = false; free[e.Item2] = false; }
        // how far a spot is off the planes that met in a point (squared, by area)
        var Q = new double[n][]; for (int i = 0; i < n; i++) Q[i] = new double[10];
        foreach (var t in T)
        {
            var c = Cross(pts[t[0]], pts[t[1]], pts[t[2]]); double l = Math.Sqrt(c[0] * c[0] + c[1] * c[1] + c[2] * c[2]); if (l < 1e-16) continue;
            double a = c[0] / l, b = c[1] / l, g = c[2] / l, w = -(a * pts[t[0]].X + b * pts[t[0]].Y + g * pts[t[0]].Z);
            var q = new[] { a * a, a * b, a * g, a * w, b * b, b * g, b * w, g * g, g * w, w * w };
            foreach (int v in t) for (int i = 0; i < 10; i++) Q[v][i] += q[i] * l;
        }
        double Err(int v, int u)
        {
            double x = pts[u].X, y = pts[u].Y, z = pts[u].Z; double E(double[] q) => q[0] * x * x + 2 * q[1] * x * y + 2 * q[2] * x * z + 2 * q[3] * x + q[4] * y * y + 2 * q[5] * y * z + 2 * q[6] * y + q[7] * z * z + 2 * q[8] * z + q[9];
            double dx = x - pts[v].X, dy = y - pts[v].Y, dz = z - pts[v].Z;
            return Math.Max(0, E(Q[v]) + E(Q[u])) + 1e-7 * (dx * dx + dy * dy + dz * dz);
        }
        bool Can(int v, int u)
        {
            int shared = 0;
            foreach (int t in of[v])
            {
                if (T[t].Contains(u)) { shared++; continue; }
                var c0 = Cross(pts[T[t][0]], pts[T[t][1]], pts[T[t][2]]);
                var q = T[t].Select(k => k == v ? u : k).ToArray(); var c1 = Cross(pts[q[0]], pts[q[1]], pts[q[2]]);
                double l0 = Math.Sqrt(c0[0] * c0[0] + c0[1] * c0[1] + c0[2] * c0[2]), l1 = Math.Sqrt(c1[0] * c1[0] + c1[1] * c1[1] + c1[2] * c1[2]);
                if (l1 < 1e-12 || (c0[0] * c1[0] + c0[1] * c1[1] + c0[2] * c1[2]) < 0.3 * l0 * l1) return false;     // it would fold over
            }
            if (shared != 2) return false;
            return of[v].SelectMany(t => T[t]).Distinct().Count(w => w != v && w != u && of[u].Any(t => T[t].Contains(w))) == 2;        // no pinched surface
        }
        var heap = new PriorityQueue<(int V, int U, int Ver), double>(); var ver = new int[n]; var gone = new bool[n];
        void Push(int v)
        {
            if (!free[v] || gone[v]) return;
            foreach (int u in of[v].SelectMany(t => T[t]).Distinct()) if (u != v && pts[u].Matte == pts[v].Matte) heap.Enqueue((v, u, ver[v]), Err(v, u));
        }
        for (int i = 0; i < n; i++) Push(i);
        live = Enumerable.Range(0, n).Count(i => of[i].Count > 0);
        while (live > want && heap.TryDequeue(out var h, out _))
        {
            var (v, u, vv) = h;
            if (gone[v] || gone[u] || ver[v] != vv || !Can(v, u)) continue;
            foreach (int t in of[v].ToList())
            {
                if (T[t].Contains(u)) { dead[t] = true; foreach (int w in T[t]) of[w].Remove(t); }
                else { for (int k = 0; k < 3; k++) if (T[t][k] == v) T[t][k] = u; of[u].Add(t); }
            }
            gone[v] = true; of[v].Clear(); live--;
            for (int i = 0; i < 10; i++) Q[u][i] += Q[v][i];
            foreach (int w in of[u].SelectMany(t => T[t]).Distinct().ToList()) { ver[w]++; Push(w); }
        }
        var map = new Dictionary<int, int>(); var op = new List<Pt>(); var ot = new List<(int, int, int)>();
        int Id(int v) { if (!map.TryGetValue(v, out int i)) { i = op.Count; map[v] = i; op.Add(pts[v]); } return i; }
        for (int t = 0; t < T.Length; t++) if (!dead[t] && T[t][0] != T[t][1] && T[t][1] != T[t][2] && T[t][0] != T[t][2]) ot.Add((Id(T[t][0]), Id(T[t][1]), Id(T[t][2])));
        return (op, ot);
    }
}
