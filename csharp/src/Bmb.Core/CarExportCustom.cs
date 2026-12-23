// One of the user's own cars saved as a .glb, as the Custom car tab shows it: its body (the imported .glb after the fit, or the
// game car's) on its wheels (the game's or its own). Same axes as CarExport (x = side, y = up, -z = forward).
using System.Text;

namespace Bmb.Core;

public static class CarExportCustom
{
    /// triangles with one look: 9 floats a triangle (game space), 6 uv floats a triangle when it has the picture
    public sealed record Layer(string Object, string Look, float[] Tri, float[]? Uv, byte[] Rgb, float Alpha = 1f);

    /// parts = CarUi.CarParts(car); body = the imported body (null = the game car's own body)
    public static List<Layer> Layers(CarUi.Parts parts, byte[] paint, CarModel.Body? body, bool clearGlass)
    {
        var o = new List<Layer>();
        foreach (var (kind, tri) in parts.Kinds)
        {
            if (tri.Length < 9) continue;
            if (body != null && kind is "glb" or "glbglass")
            {
                bool glass = kind == "glbglass";
                // the same triangles in the same order as CarParts took them: see-through glass on its own
                var ids = Enumerable.Range(0, body.Tri.Length / 9).Where(t => (clearGlass && t < body.Glass.Length && body.Glass[t]) == glass).ToList();
                bool Painted(int n) => !glass && parts.GlbPaint != null && n < parts.GlbPaint.Length && parts.GlbPaint[n];
                var tex = new List<float>(); var uv = new List<float>(); var pnt = new List<float>();
                for (int n = 0; n < ids.Count && 9 * n + 8 < tri.Length; n++)
                {
                    var to = Painted(n) ? pnt : tex;
                    for (int k = 0; k < 9; k++) to.Add(tri[9 * n + k]);
                    if (!Painted(n)) for (int k = 0; k < 6; k++) uv.Add(body.Uv[6 * ids[n] + k]);
                }
                var white = new byte[] { 255, 255, 255 };
                var plain = body.Image != null ? white : new byte[] { 217, 217, 217 };
                if (tex.Count > 0) o.Add(new(glass ? "glass" : "body", glass ? "glass" : "body (picture)", tex.ToArray(), body.Image != null ? uv.ToArray() : null, plain, glass ? 0.4f : 1f));
                if (pnt.Count > 0) o.Add(new("body paint", "body paint", pnt.ToArray(), null, paint));
                continue;
            }
            var (obj, col, alpha) = kind switch
            {
                "paint" => ("body paint", paint, 1f),
                "glass" => ("glass", new byte[] { 70, 95, 120 }, 0.4f),
                "light" => ("lights", new byte[] { 225, 225, 210 }, 1f),
                "tyre" => ("tyres", new byte[] { 24, 24, 26 }, 1f),
                "rim" => ("rims", new byte[] { 175, 180, 190 }, 1f),
                _ => ("trim " + kind, new byte[] { 38, 40, 46 }, 1f),
            };
            // custom wheels bring their own colour for every triangle: one look per colour
            var own = kind == "tyre" ? parts.TyreRgb : kind == "rim" ? parts.RimRgb : null;
            if (own == null || own.Length != tri.Length / 3) { o.Add(new(obj, obj, tri, null, col, alpha)); continue; }
            foreach (var g in Enumerable.Range(0, tri.Length / 9).GroupBy(t => (R: own[3 * t] & 0xF0, G: own[3 * t + 1] & 0xF0, B: own[3 * t + 2] & 0xF0)))
            {
                var t0 = g.First();
                o.Add(new(obj, $"{obj} {g.Key.R:X2}{g.Key.G:X2}{g.Key.B:X2}", g.SelectMany(t => tri.Skip(9 * t).Take(9)).ToArray(), null, new[] { own[3 * t0], own[3 * t0 + 1], own[3 * t0 + 2] }, alpha));
            }
        }
        return o;
    }

    /// the layers as .glb bytes; png = the body's picture (null = none). The tyres stand on y = 0, the car's middle at x = z = 0
    public static byte[] Write(List<Layer> layers, byte[]? png)
    {
        if (layers.Count == 0) throw new InvalidDataException("this car has no triangles to save");
        var lo = new[] { float.MaxValue, float.MaxValue, float.MaxValue }; var hi = new[] { float.MinValue, float.MinValue, float.MinValue };
        foreach (var l in layers) for (int i = 0; i < l.Tri.Length; i++) { lo[i % 3] = Math.Min(lo[i % 3], l.Tri[i]); hi[i % 3] = Math.Max(hi[i % 3], l.Tri[i]); }
        float cx = (lo[0] + hi[0]) / 2, ground = lo[1], cz = (lo[2] + hi[2]) / 2;

        var bin = new MemoryStream();
        var views = new List<string>(); var accs = new List<string>(); var mats = new List<string>();
        var objects = new List<(string Name, List<string> Prims)>();
        string F(float v) => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        float Lin(byte c) { double v = c / 255.0; return (float)(v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)); }
        int View(byte[] b, int? target)
        {
            while (bin.Length % 4 != 0) bin.WriteByte(0);
            views.Add($"{{\"buffer\":0,\"byteOffset\":{bin.Length},\"byteLength\":{b.Length}{(target != null ? $",\"target\":{target}" : "")}}}");
            bin.Write(b);
            return views.Count - 1;
        }
        int Floats(List<float> v, int comps, bool minMax)
        {
            var b = new byte[v.Count * 4]; Buffer.BlockCopy(v.ToArray(), 0, b, 0, b.Length);
            string mm = "";
            if (minMax)
            {
                var a = Enumerable.Repeat(float.MaxValue, comps).ToArray(); var z = Enumerable.Repeat(float.MinValue, comps).ToArray();
                for (int i = 0; i < v.Count; i++) { a[i % comps] = Math.Min(a[i % comps], v[i]); z[i % comps] = Math.Max(z[i % comps], v[i]); }
                mm = $",\"min\":[{string.Join(",", a.Select(F))}],\"max\":[{string.Join(",", z.Select(F))}]";
            }
            accs.Add($"{{\"bufferView\":{View(b, 34962)},\"componentType\":5126,\"count\":{v.Count / comps},\"type\":\"VEC{comps}\"{mm}}}");
            return accs.Count - 1;
        }
        foreach (var l in layers)
        {
            bool tex = png != null && l.Uv != null;
            var pos = new List<float>(); var uv = new List<float>(); var idx = new List<int>();
            var seen = new Dictionary<(float, float, float, float, float), int>();
            for (int t = 0; t + 8 < l.Tri.Length; t += 9)
                foreach (int k in new[] { 0, 2, 1 })        // z turns round, so the winding does too
                {
                    float x = l.Tri[t + 3 * k] - cx, y = l.Tri[t + 3 * k + 1] - ground, z = -(l.Tri[t + 3 * k + 2] - cz);
                    float u = tex ? l.Uv![t / 9 * 6 + 2 * k] : 0, v = tex ? l.Uv![t / 9 * 6 + 2 * k + 1] : 0;
                    if (!seen.TryGetValue((x, y, z, u, v), out int at))
                    {
                        seen[(x, y, z, u, v)] = at = pos.Count / 3;
                        pos.Add(x); pos.Add(y); pos.Add(z);
                        if (tex) { uv.Add(u); uv.Add(v); }
                    }
                    idx.Add(at);
                }
            var ib = new byte[idx.Count * 4]; Buffer.BlockCopy(idx.ToArray(), 0, ib, 0, ib.Length);
            int pa = Floats(pos, 3, true), ua = tex ? Floats(uv, 2, false) : -1;
            accs.Add($"{{\"bufferView\":{View(ib, 34963)},\"componentType\":5125,\"count\":{idx.Count},\"type\":\"SCALAR\"}}");
            int ia = accs.Count - 1;
            string colour = string.Join(",", new[] { Lin(l.Rgb[0]), Lin(l.Rgb[1]), Lin(l.Rgb[2]), l.Alpha }.Select(F));
            mats.Add($"{{\"name\":\"{l.Look}\",\"doubleSided\":true,\"pbrMetallicRoughness\":{{\"baseColorFactor\":[{colour}],\"metallicFactor\":0.2,\"roughnessFactor\":0.5{(tex ? ",\"baseColorTexture\":{\"index\":0}" : "")}}}{(l.Alpha < 1 ? ",\"alphaMode\":\"BLEND\"" : "")}}}");
            var obj = objects.FirstOrDefault(q => q.Name == l.Object);
            if (obj.Prims == null) objects.Add(obj = (l.Object, new()));
            obj.Prims.Add($"{{\"attributes\":{{\"POSITION\":{pa}{(tex ? $",\"TEXCOORD_0\":{ua}" : "")}}},\"indices\":{ia},\"material\":{mats.Count - 1}}}");
        }
        string pictures = "";
        if (png != null && layers.Any(l => l.Uv != null))
            pictures = $",\"images\":[{{\"bufferView\":{View(png, null)},\"mimeType\":\"image/png\"}}],\"textures\":[{{\"source\":0}}]";
        while (bin.Length % 4 != 0) bin.WriteByte(0);
        string json = "{\"asset\":{\"version\":\"2.0\",\"generator\":\"Blur Map Builder\"},\"scene\":0," +
            $"\"scenes\":[{{\"nodes\":[{string.Join(",", Enumerable.Range(0, objects.Count))}]}}]," +
            $"\"nodes\":[{string.Join(",", objects.Select((q, i) => $"{{\"name\":\"{q.Name}\",\"mesh\":{i}}}"))}]," +
            $"\"meshes\":[{string.Join(",", objects.Select(q => $"{{\"name\":\"{q.Name}\",\"primitives\":[{string.Join(",", q.Prims)}]}}"))}]," +
            $"\"materials\":[{string.Join(",", mats)}],\"accessors\":[{string.Join(",", accs)}],\"bufferViews\":[{string.Join(",", views)}]," +
            $"\"buffers\":[{{\"byteLength\":{bin.Length}}}]{pictures}}}";
        var js = Encoding.UTF8.GetBytes(json.PadRight((Encoding.UTF8.GetByteCount(json) + 3) / 4 * 4));
        var o = new MemoryStream();
        var w = new BinaryWriter(o);
        w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + js.Length + 8 + bin.Length));
        w.Write((uint)js.Length); w.Write(0x4E4F534Au); w.Write(js);
        w.Write((uint)bin.Length); w.Write(0x004E4942u); w.Write(bin.ToArray());
        return o.ToArray();
    }
}
