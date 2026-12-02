// Research helper (look only): for each sound of the Sounds sub-tab, follow the game's own chain: proxy (audio.bin) -> entity
// (audioentities.bin) -> audio objects (audio.bin) -> .dat files in root.pak -> bank list (datbanklists.wbl) -> the bank (root_streaming.pak)
// and the sounds inside it.
namespace Bmb.Core;

public static partial class CarSoundPreview
{
    static uint ProxyRef(Kslf k, int oi)
    {
        var o = k.Objects[oi];
        foreach (int a in KslfWrite.RefSlots(k))
            if (a >= o.Data && a < o.Data + o.DSize) { uint v = B.U32(k.Data, a); if (v < k.Refs.Length) return k.Refs[v].Uid; }
        throw new InvalidDataException("no reference");
    }

    /// the uid of the entity a sound entry (proxy) points at
    public static uint ProxyDef(Kslf au, uint proxy) => ProxyRef(au, au.ObjOf(proxy));

    /// the bank file name (ENV_crowd_small.baf) a placed sound (its audio.bin uid) plays from, or null
    public static string? AmbBankName(uint proxy, Pak root)
    {
        string xt = Path.Combine(Paths.Unpacked, "xt");
        var en = new Kslf(File.ReadAllBytes(Path.Combine(xt, "audioentities.bin")));
        var au = new Kslf(File.ReadAllBytes(Path.Combine(xt, "audio.bin")));
        var top = en.Top(en.Objects[en.ObjOf(ProxyRef(au, au.ObjOf(proxy)))]);
        string[] seps = { "\n", "\r", "\0" };
        string wbl = B.Latin1.GetString(root.Read("\\audio\\datbanklists.wbl") ?? Array.Empty<byte>());
        foreach (uint u in OwnSound.AudioObjects(top).Distinct())
        {
            if (!au.Top(au.Objects[au.ObjOf(u)]).TryGetValue("filename", out var f) || f is not string file) continue;
            var line = wbl.Split(seps, StringSplitOptions.None).FirstOrDefault(l => l.StartsWith(file, StringComparison.OrdinalIgnoreCase));
            var bn = (line ?? "").Split(',', ';').Skip(1).Select(q => q.Trim()).FirstOrDefault(q => q.EndsWith(".baf", StringComparison.OrdinalIgnoreCase));
            if (bn != null) return bn;
        }
        return null;
    }

    public static List<string> AmbProbe(Pak root)
    {
        var o = new List<string>();
        string xt = Path.Combine(Paths.Unpacked, "xt");
        var en = new Kslf(File.ReadAllBytes(Path.Combine(xt, "audioentities.bin")));
        var au = new Kslf(File.ReadAllBytes(Path.Combine(xt, "audio.bin")));
        string wbl = B.Latin1.GetString(root.Read("\\audio\\datbanklists.wbl") ?? Array.Empty<byte>());
        char[] seps = { '\n', '\r', '\0' };
        using var st = new Pak(Path.Combine(Paths.Game, "cache", "root_streaming.pak"));
        foreach (var it in Emitters.Sounds)
        {
            try
            {
                uint def = ProxyRef(au, au.ObjOf(it.Uid));
                var top = en.Top(en.Objects[en.ObjOf(def)]);
                string name = top.TryGetValue("name", out var n) ? n as string ?? "?" : "?";
                var uids = OwnSound.AudioObjects(top).Distinct().ToList();
                o.Add($"{it.Id,-10} {it.Uid:X8} entity {name}, {uids.Count} audio objects");
                foreach (uint u in uids)
                {
                    string? file = null;
                    try { if (au.Top(au.Objects[au.ObjOf(u)]).TryGetValue("filename", out var f)) file = f as string; } catch (Exception) { }
                    o.Add($"     obj {u:X8} file {file}");
                    if (file == null) continue;
                    var dat = root.Read("\\audio\\dat\\" + file.ToLowerInvariant());
                    if (dat == null) { o.Add("       (no .dat in root pack)"); continue; }
                    string stem = Path.GetFileNameWithoutExtension(file);
                    var line = wbl.Split(seps).FirstOrDefault(l => l.StartsWith(stem + ".dat", StringComparison.OrdinalIgnoreCase));
                    o.Add($"       wbl line: {line}");
                    foreach (var bn in (line ?? "").Split(',', ';').Skip(1).Select(q => q.Trim()).Where(q => q.EndsWith(".baf", StringComparison.OrdinalIgnoreCase)))
                    {
                        var se = st.Find("\\" + bn.ToLowerInvariant());
                        if (se != null) o.Add($"         streaming entry: size {se.Size} stored {se.ZSize} unk {se.Unk:X} esize {st.ESize:X}");
                        byte[]? bd = null;
                        try { bd = se == null ? root.Read("\\audio\\" + bn.ToLowerInvariant()) : se.ZSize == se.Size ? st.Stored(se).ToArray() : st.Read(se); }
                        catch (InvalidDataException x) { o.Add("         read failed: " + x.Message); }
                        if (bd == null) { o.Add($"         bank {bn}: not found"); continue; }
                        var b = SoundBank.Read(bd);
                        o.Add($"         bank {bn}: {bd.Length} bytes, {b.Waves.Count} sounds");
                        foreach (var w in b.Waves.Take(8))
                            o.Add($"           {w.Name} fmt {w.Format} ch {w.Channels} {w.Samples / (double)Math.Max(1, w.Rate):0.00}s {w.Rate}Hz size {w.Size}");
                    }
                }
            }
            catch (Exception e) { o.Add($"{it.Id,-10} {it.Uid:X8} FAILED: {e.GetType().Name} {e.Message}"); }
        }
        return o;
    }
}
