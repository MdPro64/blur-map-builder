// The Obstacles window's automatic part: picks spots along the road and puts real library objects there (you can move or
// delete each one afterwards). Always leaves a way past, keeps off the start, branches, power-ups and what already stands there.
namespace Bmb.Core;

/// the kinds of things the window offers. Loose = breaks / rolls away; Fixed = scenery shapes that get a solid box
public sealed record ObstacleKind(string Key, string Name, string[] Loose, string[] Fixed);
public sealed class ObstacleOpt { public int Spots = 8; public string Where = "mix", Shape = "mix"; public bool Solid = true; public int Seed = 1; public List<string> Kinds = new(), Own = new(); }
public sealed class ObstacleSpot { public string Id = ""; public double X, Z, H, Turn; public bool Solid; }

public static partial class Layout
{
    public static readonly ObstacleKind[] ObstacleKinds =
    {
        new("container", "Containers", new[] { "movable:60E6B507", "movable:76895A67", "movable:29A045DD", "movable:51495A34", "movable:C43ABF1F", "movable:F171EFE8" },
            new[] { "scenery:C382DB5A", "scenery:B3C0805D", "scenery:08FE3F82", "scenery:2B92399D", "scenery:011AFD8D", "scenery:62319D4E" }),
        new("barrier", "Concrete barriers", new[] { "movable:E03C95F7", "movable:603748C7", "breakable:3CB95E14" }, new[] { "scenery:E4DCAC8A", "scenery:52307FE0", "scenery:3ADDCC06", "scenery:44A8330D" }),
        new("vehicle", "Parked cars and vans", new[] { "breakable:42D32111", "breakable:A787A054", "breakable:B4D96810" }, new[] { "scenery:ED15F806", "scenery:320C6AF6", "scenery:5F57D8CC", "scenery:A088A2AB" }),
        new("skip", "Skips and big crates", new[] { "breakable:430995DE", "breakable:0165A302", "movable:9F5A5168" }, new[] { "scenery:75FD7D2B", "scenery:3B2D6F2A", "scenery:309B5839", "scenery:71C49C69" }),
        new("barrel", "Barrels", new[] { "breakable:5DA4430E", "movable:21CBC207" }, Array.Empty<string>()),
        new("cone", "Cones", new[] { "breakable:A099EA98", "breakable:8F87F731", "movable:C1E41420" }, Array.Empty<string>()),
        new("crate", "Crates and pallets", new[] { "breakable:D12228CE", "breakable:9A155434", "breakable:730F46A8", "breakable:B250C1FA" }, Array.Empty<string>()),
        new("tyre", "Tyres", new[] { "movable:3365369F" }, Array.Empty<string>()),
    };

    /// where the automatic obstacles go. `m` = the map without the earlier automatic ones
    public static List<ObstacleSpot> AutoObstacles(Road road, AidInfo info, JObj m, ObstacleOpt opt)
    {
        var res = new List<ObstacleSpot>(); var cat = Catalog(); var rnd = new Random(opt.Seed);
        var pools = new List<List<(string Id, bool Solid)>>();
        foreach (var k in ObstacleKinds.Where(k => opt.Kinds.Contains(k.Key)))
        {
            bool fix = opt.Solid && k.Fixed.Length > 0;
            var ids = (fix ? k.Fixed : k.Loose).Where(cat.ContainsKey).Select(i => (i, fix)).ToList();
            if (ids.Count > 0) pools.Add(ids);
        }
        foreach (var id in opt.Own.Where(cat.ContainsKey)) pools.Add(new() { (id, opt.Solid && cat[id].Str("kind") is "scenery" or "import") });
        if (pools.Count == 0 || opt.Spots <= 0) return res;
        var net = Network.Get(m, road);
        var (s0, s1) = LineS(road, info); double L = road.Length;
        var busy = net.BusyRanges().Select(b => (A: b.Item1 * 4.0 - 40, B: b.Item2 * 4.0 + 40)).ToList();
        var solidOld = Obstacles(road, info, m);
        var picks = PickupSpots(road, info, m).Spots.Select(p => (p.X, p.Z)).ToList();
        int tiles = (TileSpotsK(road, info, m), TileFree).Item2;
        int lamps = LampMax(m) - m.Objs("objects").Count(o => cat.GetValueOrDefault(o.Str("id") ?? "")?.Str("kind") == "breakable");

        bool Put(double s, double latWish, List<(string Id, bool Solid)> pool, List<ObstacleSpot> into, List<(double A, double B)> taken)
        {
            var (id, solid) = pool[rnd.Next(pool.Count)]; var e = cat[id];
            var lo = e.Arr("lo"); var hi = e.Arr("hi");
            if (lo == null || hi == null) return false;
            double x0 = Json.D(lo[0]), x1 = Json.D(hi[0]), z0 = Json.D(lo[2]), z1 = Json.D(hi[2]), wx = x1 - x0, wz = z1 - z0;
            double ss = road.Closed ? Py.Mod(s, L) : s;
            if (ss < 0 || ss > L || road.TiltDeg(ss) != 0 || Math.Abs(road.PitchAt(ss)) > 0.05) return false;
            if (s - s0 < 120 || s1 - s < 60) return false;
            foreach (var (a, b) in busy) foreach (double sh in road.Closed ? new[] { 0.0, L, -L } : new[] { 0.0 }) if (a <= ss + sh && ss + sh <= b) return false;
            double half = road.WAt(ss) / 2, big = Math.Max(wx, wz), small = Math.Min(wx, wz);
            bool across = big < half - 4;                       // the long side across the road, or along it on a narrow road
            double wid = across ? big : small;
            if (2 * half - wid < 10) return false;              // no way past
            var (_, _, head) = road.At(ss);
            double turn = head + ((wx >= wz) == across ? 0 : HalfPi) + (rnd.NextDouble() - 0.5) * 0.35 + (rnd.Next(2) == 0 ? 0 : Math.PI);
            double lat = Math.Clamp(latWish + (rnd.NextDouble() - 0.5) * half * 0.15, -(half - wid / 2 - 0.5), half - wid / 2 - 0.5);
            double aa = lat - wid / 2 - 0.6, bb = lat + wid / 2 + 0.6;
            // the way past, with what this spot already has beside it
            double cur = -half, way = 0;
            foreach (var (a, b) in taken.Append((aa, bb)).OrderBy(q => q.Item1)) { way = Math.Max(way, a - cur); cur = Math.Max(cur, b); }
            if (Math.Max(way, half - cur) < 9) return false;
            var (x, z, _) = road.At(ss, lat);
            double r = Math.Sqrt(wx * wx + wz * wz) / 2;
            foreach (var o in solidOld) if (o.Poly.Any(p => Sq(p.X - x) + Sq(p.Z - z) < Sq(r + 6))) return false;
            foreach (var (px, pz) in picks) if (Sq(px - x) + Sq(pz - z) < Sq(r + 5)) return false;
            foreach (var q in res.Concat(into)) if (Sq(q.X - x) + Sq(q.Z - z) < Sq(r + 2)) return false;
            string kind = e.Str("kind") ?? "";
            if (kind == "breakable") { if (lamps < 1) return false; lamps--; }
            else { int need = kind == "import" ? Math.Max(1, (int)e.Int("pieces")) : 1; if (tiles < need) return false; tiles -= need; }
            // library models are not all centred on their own middle: the middle of the box goes on the spot
            double mx = (x0 + x1) / 2, mz = (z0 + z1) / 2, c = Math.Cos(turn), n = Math.Sin(turn);
            into.Add(new ObstacleSpot { Id = id, X = x - (mx * c + mz * n), Z = z - (-mx * n + mz * c), H = Math.Max(0, road.HAt(ss, lat)), Turn = turn, Solid = solid });
            taken.Add((aa, bb));
            return true;
        }

        for (int k = 0; k < opt.Spots; k++)
        {
            double gap = (s1 - s0) / (opt.Spots + 1), s = s0 + gap * (k + 1);
            for (int t = 0; t < 12; t++)
            {
                double at = s + (rnd.NextDouble() - 0.5) * gap * 0.7, w = road.WAt(road.Closed ? Py.Mod(at, L) : Math.Clamp(at, 0, L));
                string where = opt.Where == "mix" ? new[] { "left", "middle", "right" }[rnd.Next(3)] : opt.Where;
                string shape = opt.Shape == "mix" ? new[] { "one", "one", "group", "slalom", "gate" }[rnd.Next(5)] : opt.Shape;
                double lat = (where == "left" ? -1 : where == "right" ? 1 : 0) * w / 4;
                var pool = pools[rnd.Next(pools.Count)]; var got = new List<ObstacleSpot>(); var here = new List<(double, double)>();
                bool ok = Put(at, lat, pool, got, here);
                if (!ok) continue;
                if (shape == "group") for (int q = 0; q < 3; q++) Put(at + (q - 1) * 5, lat + (q % 2 == 0 ? -4 : 4), pools[rnd.Next(pools.Count)], got, here);
                else if (shape == "slalom")
                {
                    int side = lat != 0 ? Math.Sign(lat) : rnd.Next(2) == 0 ? -1 : 1;
                    for (int q = 1; q <= 2; q++) Put(at + q * 45, (q % 2 == 1 ? -side : side) * w / 4, pool, got, new());
                }
                else if (shape == "gate") Put(at, lat <= 0 ? w / 2 : -w / 2, pool, got, here);
                res.AddRange(got);
                break;
            }
        }
        return res;
    }
}
