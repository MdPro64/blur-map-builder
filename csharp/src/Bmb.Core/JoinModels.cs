// "More room": small imported models that stand near each other (trees, bushes ...) are joined into one model at the build. They
// look and stand exactly as placed, but the game gets a few objects instead of hundreds: less work for it, more places on the map.
// Objects that are animated, Solid, or alone in their part of the map stay as they are.
namespace Bmb.Core;

public sealed class Joined { public int Slot, K, Mat, Objects; public JObj Entry = null!; public List<double[]> Verts = new(); public List<int> Strip = new(); public double X, Z; public uint Def => ModelImport.Uids(Slot, K).Def; public uint Model => ModelImport.Uids(Slot, K).Model; }

public static class JoinModels
{
    public const double Cell = 250.0; public const int SmallTris = 1200;
    /// the joined models take the import slots from the top down (own-size copies stop below)
    public const int SlotLast = 255, SlotFirst = 241;
    static readonly Dictionary<string, (DateTime T, List<Piece3> P)> _pieces = new();
    static volatile Dictionary<JObj, (HashSet<int> Objs, List<Joined> Models)> _build = new(ReferenceEqualityComparer.Instance);
    public static IEnumerable<Joined> All => _build.Values.SelectMany(b => b.Models);

    static List<Piece3> PiecesOf(JObj e)
    {
        string f = Path.Combine(ModelImport.Folder, e.Str("model")!); var t = File.GetLastWriteTimeUtc(f);
        lock (_pieces)
        {
            if (_pieces.TryGetValue(f, out var had) && had.T == t) return had.P;
            var p = ModelImport.Pieces(ModelImport.GameSpace(ModelImport.ReadGlb(f)).Parts);
            _pieces[f] = (t, p);
            return p;
        }
    }

    /// what the build joins on this map: the objects (numbers in m["objects"]) and the models they become.
    /// make = false: only how many (the editor's counters)
    public static (HashSet<int> Objs, List<Joined> Models) Plan(JObj m, bool make)
    {
        var gone = new HashSet<int>(); var res = new List<Joined>();
        if (!Layout.MoreRoom(m)) return (gone, res);
        var objs = m.Objs("objects").ToList(); var edits = m.Obj("edits"); var cat = Layout.Catalog();
        var groups = new Dictionary<(string, int, int), List<(int N, double X, double Y, double Z, double Turn, double Rx, double Rz, double[] S)>>();
        for (int n = 0; n < objs.Count; n++)
        {
            var o = objs[n]; string id = o.Str("id") ?? "";
            if (o.Obj("anim") != null || !cat.TryGetValue(id, out var e) || e.Str("kind") != "import" || e.Int("tris") > SmallTris) continue;
            var ed = edits?.Obj($"obj:{n}") ?? new JObj();
            if (ed.Truthy("solid") || ed.Truthy("hidden")) continue;
            double[] s = { 1, 1, 1 };
            if (ed.ContainsKey("scale")) s = ed["scale"] is List<object?> l ? new[] { Json.D(l[0]), Json.D(l[1]), Json.D(l[2]) } : Enumerable.Repeat(Json.D(ed["scale"]), 3).ToArray();
            if (s.Min() <= 0) continue;
            double x = o.Num("x") + ed.Num("dx"), y = Fe.GroundY + o.Num("h") + ed.Num("dy"), z = o.Num("z") + ed.Num("dz");
            var key = (id, (int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell));
            if (!groups.TryGetValue(key, out var g)) groups[key] = g = new();
            g.Add((n, x, y, z, o.Num("turn") + ed.Num("turn"), ed.Num("rx"), ed.Num("rz"), s));
        }
        foreach (var ((id, _, _), g) in groups)
        {
            if (g.Count < 2) continue;
            var e = cat[id]; List<Piece3> ps;
            try { ps = PiecesOf(e); } catch (Exception ex) when (ex is IOException or ImportProblem or InvalidDataException) { continue; }
            double ax = g.Average(q => q.X), az = g.Average(q => q.Z);
            var mine = new List<Joined>();
            foreach (var mat in ps.GroupBy(p => p.Mat))
            {
                Joined? cur = null; int nv = 0, ns = 0;
                foreach (var q in g)
                    foreach (var p in mat)
                    {
                        int join = ns > 0 ? 2 + ns % 2 : 0;
                        if (cur == null || nv + p.Verts.Count > ModelImport.VCap || ns + join + p.Strip.Count > ModelImport.ICap)
                        { cur = new Joined { Entry = e, Mat = mat.Key, X = ax, Z = az }; mine.Add(cur); nv = ns = join = 0; }
                        cur.Objects++;
                        if (make) Add(cur, p, q.X - ax, q.Y - Fe.GroundY, q.Z - az, Layout.ActorAxes3(q.Turn, q.Rx, q.Rz), q.S);
                        nv += p.Verts.Count; ns += join + p.Strip.Count;
                    }
            }
            if (mine.Count >= g.Count * ps.Count) continue;         // nothing saved
            res.AddRange(mine); foreach (var q in g) gone.Add(q.N);
        }
        return (gone, res);
    }

    static void Add(Joined j, Piece3 p, double x, double y, double z, double[][] A, double[] s)
    {
        int b = j.Verts.Count;
        foreach (var v in p.Verts)
        {
            double lx = v[0] * s[0], ly = v[1] * s[1], lz = v[2] * s[2], nx = v[3] / s[0], ny = v[4] / s[1], nz = v[5] / s[2];
            double l = Math.Max(Math.Sqrt(nx * nx + ny * ny + nz * nz), 1e-12); nx /= l; ny /= l; nz /= l;
            j.Verts.Add(new[]
            {
                x + lx * A[0][0] + ly * A[1][0] + lz * A[2][0], y + lx * A[0][1] + ly * A[1][1] + lz * A[2][1], z + lx * A[0][2] + ly * A[1][2] + lz * A[2][2],
                nx * A[0][0] + ny * A[1][0] + nz * A[2][0], nx * A[0][1] + ny * A[1][1] + nz * A[2][1], nx * A[0][2] + ny * A[1][2] + nz * A[2][2], v[6], v[7],
            });
        }
        var st = j.Strip;
        if (st.Count > 0) { st.Add(st[^1]); st.Add(b + p.Strip[0]); if (st.Count % 2 != 0) st.Add(b + p.Strip[0]); }
        foreach (int i in p.Strip) st.Add(b + i);
    }

    /// at the start of a build: every map's joined models with their own numbers
    public static void Prepare(JObj wld, Action<string> log)
    {
        var b = new Dictionary<JObj, (HashSet<int> Objs, List<Joined> Models)>(ReferenceEqualityComparer.Instance); int k = 0;      // swapped in whole: the editor may be asking right now
        foreach (var loc in wld.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                var plan = Plan(m, true);
                if (plan.Models.Count == 0) continue;
                if (k + plan.Models.Count > (SlotLast - SlotFirst + 1) * 128) { log($"{m.Str("name")}: too many joined models, its small models stay separate"); continue; }
                foreach (var j in plan.Models) { j.Slot = SlotLast - k / 128; j.K = k % 128; k++; }
                b[m] = plan;
                log($"{m.Str("name")}: {plan.Objs.Count} small models joined into {plan.Models.Count} (More room)");
            }
        _build = b;
    }

    /// the build's plan of this map (null outside a build: the editor shows every object itself)
    public static (HashSet<int> Objs, List<Joined> Models)? Building(JObj m) => _build.TryGetValue(m, out var p) ? p : null;
}
