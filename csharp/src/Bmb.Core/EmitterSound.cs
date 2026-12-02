// A placed sound with the player's own recording (Sounds sub-tab, "Use my own sound"). The same recipe as a car's own engine sound
// (OwnSound.cs): a copy of the game's sound for it = a copy of its bank (every recording in it is the player's sound), copies of the .dat
// file that plays it, a new audio object + a copy of the entity + a new sound entry (proxy) in audio.bin / audioentities.bin, and a line
// in datbanklists.wbl. The map's AudioActor then points at the new proxy. A copy's names are as long as the game's (the .dat keeps its layout):
// "ENV_crowd_small" -> "zq0_crowd_small". world.json, a sound: "own": "file.wav" (in maps\cars\sounds), "own_once": true = plays once per
// recording instead of looping. NOT heard in game yet (the game may only load these banks from its streaming pack).
namespace Bmb.Core;

public static class EmitterSound
{
    const uint Uid0 = 0xBA600000;      // 8 uids per own sound: 0-3 audio objects, 6 entity, 7 proxy
    const string Pre = "zq";

    public sealed class Custom
    {
        public string Key = "", File = "", Id = ""; public bool Once; public int Index; public OwnSound.Plan Plan = new(); public byte[] SrcBank = Array.Empty<byte>(); public string SrcBankFile = "";
    }

    static readonly List<Custom> _all = new();
    static readonly object _lock = new();

    public static string KeyOf(JObj e) => $"{e.Str("id")}|{e.Str("own")}|{(e.Truthy("own_once") ? 1 : 0)}";
    public static string? OwnPath(JObj e) => e.Truthy("own") && System.IO.File.Exists(OwnSound.FilePath(e.Str("own")!)) ? OwnSound.FilePath(e.Str("own")!) : null;

    /// the sound entry (proxy) a placed sound plays: its own copy when it has the player's sound (after Prepare), else the game's
    public static uint ProxyUid(JObj e, uint game)
    {
        lock (_lock)
        {
            var key = KeyOf(e);
            var c = _all.FirstOrDefault(q => q.Key == key);
            return c != null ? c.Plan.NewProxy : game;
        }
    }

    public static bool Any { get { lock (_lock) return _all.Count > 0; } }

    /// finds the placed sounds with an own file in the whole world and makes the plan of each (once per different sound)
    public static void Prepare(JObj wld, Action<string> log)
    {
        lock (_lock)
        {
            _all.Clear();
            var list = new List<JObj>();
            foreach (var loc in wld.Objs("locations"))
                foreach (var m in loc.Objs("maps"))
                    foreach (var e in Emitters.List(m, "sound"))
                    {
                        if (e.Truthy("own") && OwnPath(e) == null) log($"placed sound {e.Str("id")}: your sound file {e.Str("own")} is missing - the game sound stays");
                        if (OwnPath(e) != null && Emitters.Sound(e.Str("id")) != null) list.Add(e);
                    }
            if (list.Count == 0) return;
            try
            {
                using var root = new Pak(Paths.RootOriginal);
                foreach (var e in list)
                {
                    string key = KeyOf(e);
                    if (_all.Any(q => q.Key == key)) continue;
                    if (_all.Count >= 36) { log("placed sounds: at most 36 different own sounds - the rest keep the game sound"); break; }
                    try
                    {
                        var c = new Custom { Key = key, File = e.Str("own")!, Id = e.Str("id")!, Once = e.Truthy("own_once"), Index = _all.Count };
                        MakePlan(c, root);
                        _all.Add(c);
                        log($"placed sound {c.Id}: own sound {c.File} ({(c.Once ? "once" : "looped")}) on bank {c.Plan.NewBank} ({c.Plan.Engine} -> {OwnSound.Rename(c.Plan.Engine, c.Index, Pre)})");
                    }
                    catch (Exception x) when (x is IOException or InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException)
                    { log($"placed sound {e.Str("id")}: own sound not made ({x.Message}) - the game sound stays"); }
                }
            }
            catch (Exception x) when (x is IOException or InvalidDataException) { log("placed sounds: the game's sound files could not be read (" + x.Message + ")"); }
        }
    }

    /// the game's sound bank file for a bank name: the streaming pack has the ENV_ ones (stored as they are), the root pack the rest
    static (byte[] Data, string Path)? ReadBank(string bank, Pak root)
    {
        string n = bank.ToLowerInvariant() + ".baf";
        string sp = Path.Combine(Paths.Game, "cache", "root_streaming.pak");
        if (File.Exists(sp))
        {
            using var st = new Pak(sp);
            var e = st.Find("\\" + n);
            if (e != null) return (e.ZSize == e.Size ? st.Stored(e).ToArray() : st.Read(e)!, "\\" + n);
        }
        var d = root.Read("\\audio\\" + n);
        return d == null ? null : (d, "\\audio\\" + n);
    }

    static void MakePlan(Custom c, Pak root)
    {
        var it = Emitters.Sound(c.Id)!;
        string xt = Path.Combine(Paths.Unpacked, "xt");
        var en = new Kslf(File.ReadAllBytes(Path.Combine(xt, "audioentities.bin")));
        var au = new Kslf(File.ReadAllBytes(Path.Combine(xt, "audio.bin")));
        uint defUid = CarSoundPreview.ProxyDef(au, it.Uid);
        var def = en.Top(en.Objects[en.ObjOf(defUid)]);
        var p = new OwnSound.Plan { Car = c.Index, Prefix = Pre, Target = "sound", OldProxy = it.Uid };
        p.Engine = def.TryGetValue("name", out var n) && n is string ns ? ns : throw new InvalidDataException("the sound has no name");
        string wbl = B.Latin1.GetString(root.Read(OwnSound.BankList) ?? throw new FileNotFoundException(OwnSound.BankList));
        uint first = Uid0 + 8 * (uint)c.Index; int k = 0;
        foreach (uint u in OwnSound.AudioObjects(def).Distinct())
        {
            string? file = au.Top(au.Objects[au.ObjOf(u)]).TryGetValue("filename", out var f) ? f as string : null;
            if (file == null || k >= 4) continue;
            if (p.Bank == "")
            {
                var line = wbl.Split(';').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(file + ",", StringComparison.OrdinalIgnoreCase));
                var bn = line?.Split(',').Skip(1).FirstOrDefault(q => q.EndsWith(".baf", StringComparison.OrdinalIgnoreCase));
                if (bn != null) p.Bank = bn[..^4];
            }
            p.Dats.Add((u, first + (uint)k, file, OwnSound.Rename(Path.GetFileNameWithoutExtension(file), c.Index, Pre) + Path.GetExtension(file)));
            k++;
        }
        if (p.Dats.Count == 0 || p.Bank == "") throw new InvalidDataException($"no bank found for the sound {c.Id}");
        p.NewBank = OwnSound.Rename(p.Bank, c.Index, Pre);
        p.NewDef = Uid0 + 8 * (uint)c.Index + 6; p.NewProxy = Uid0 + 8 * (uint)c.Index + 7;
        var bk = ReadBank(p.Bank, root) ?? throw new FileNotFoundException(p.Bank + ".baf");
        c.SrcBank = bk.Data; c.SrcBankFile = bk.Path; c.Plan = p;
    }

    /// the gamedata side: the sound tables with the copies in them
    public static void AddTables(Dictionary<string, byte[]> files, Action<string> log)
    {
        List<Custom> all; lock (_lock) all = _all.ToList();
        if (all.Count == 0) return;
        byte[] Rd(string n) => files.TryGetValue("gamedata/xt/" + n, out var d) ? d : File.ReadAllBytes(Path.Combine(Paths.Unpacked, "xt", n));
        byte[] au = Rd("audio.bin"), en = Rd("audioentities.bin");
        foreach (var c in all) (au, en) = OwnSound.AddEntries(c.Plan, au, en);
        files["gamedata/xt/audio.bin"] = au; files["gamedata/xt/audioentities.bin"] = en;
        log($"own sounds of placed sounds: {all.Count} sound entry copies in audio.bin / audioentities.bin");
    }

    /// the root pack's new names (each first a copy of an existing file, filled in later)
    public static IEnumerable<KeyValuePair<string, string>> Aliases()
    {
        List<Custom> all; lock (_lock) all = _all.ToList();
        var o = new List<KeyValuePair<string, string>>();
        foreach (var c in all)
        {
            string like = @"\audio\dat\" + c.Plan.Dats[0].OldFile.ToLowerInvariant();
            string bn = c.Plan.NewBank.ToLowerInvariant() + ".baf";
            o.Add(new(@"\" + bn, like));           // where the streamed banks are
            o.Add(new(@"\audio\" + bn, like));      // and where the other banks are (the game may look in either)
            foreach (var d in c.Plan.Dats) o.Add(new(@"\audio\dat\" + d.NewFile.ToLowerInvariant(), like));
        }
        return o.GroupBy(q => q.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    /// the root pack's new files: the bank copies, the .dat copies, and the game's bank list with their lines added
    /// (files may already hold a bank list made for the custom cars: the lines are added to that one)
    public static List<KeyValuePair<string, byte[]>> Files(Pak root, IEnumerable<KeyValuePair<string, byte[]>> already, Action<string> log)
    {
        List<Custom> all; lock (_lock) all = _all.ToList();
        var o = new List<KeyValuePair<string, byte[]>>();
        if (all.Count == 0) return o;
        string? list = null;
        foreach (var kv in already) if (string.Equals(kv.Key, OwnSound.BankList, StringComparison.OrdinalIgnoreCase)) list = B.Latin1.GetString(kv.Value);
        list ??= B.Latin1.GetString(root.Read(OwnSound.BankList) ?? throw new FileNotFoundException(OwnSound.BankList));
        foreach (var c in all)
        {
            try
            {
                var p = c.Plan;
                var bank = MakeBank(c.SrcBank, p.NewBank, OwnSound.ReadWav(OwnPath(Pick(c))!), c.Once);
                string bn = p.NewBank.ToLowerInvariant() + ".baf";
                o.Add(new(@"\" + bn, bank)); o.Add(new(@"\audio\" + bn, bank));
                foreach (var (_, _, oldFile, newFile) in p.Dats)
                {
                    var dat = (byte[])root.Read(@"\audio\dat\" + oldFile.ToLowerInvariant())!.Clone();
                    Replace(dat, Path.GetFileNameWithoutExtension(oldFile), Path.GetFileNameWithoutExtension(newFile), true);   // its own name (any case)
                    Replace(dat, p.Bank, p.NewBank);                  // the bank name exactly: the sounds in it ("env_crowd_small_01") keep their names
                    o.Add(new(@"\audio\dat\" + newFile.ToLowerInvariant(), dat));
                }
                list = OwnSound.AddToBankList(list, p);
            }
            catch (Exception x) when (x is IOException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
            { log($"placed sound {c.Id}: own sound files not made ({x.Message})"); }
        }
        o.Add(new(OwnSound.BankList, B.Latin1.GetBytes(list)));
        log($"own sounds of placed sounds: {all.Count} bank copies written ({string.Join(", ", all.Select(c => c.Plan.NewBank))})");
        return o;
    }

    static JObj Pick(Custom c) => new() { ["own"] = c.File };

    /// every place the name a is in d becomes b (same length); anyCase: the .dat writes its own name as "AMB_Crowd_small" for the file
    /// "AMB_Crowd_Small.dat". NOT for the bank name: the sound names in the bank start with it in lower case
    static void Replace(byte[] d, string a, string b, bool anyCase = false)
    {
        if (a.Length != b.Length || a.Length == 0) return;
        var x = B.Latin1.GetBytes(anyCase ? a.ToLowerInvariant() : a); var y = B.Latin1.GetBytes(b);
        for (int i = 0; i + x.Length <= d.Length; i++)
        {
            bool hit = true;
            for (int k = 0; k < x.Length && hit; k++) { byte c = d[i + k]; if (anyCase && c >= (byte)'A' && c <= (byte)'Z') c += 32; hit = c == x[k]; }
            if (hit) { y.CopyTo(d, i); i += x.Length - 1; }
        }
    }

    /// a copy of a game bank named newName: every 4-bit recording in it is the player's sound, as long as the game's one
    /// (looped, or once and then quiet), as loud as the game's; the names and the layout stay
    public static byte[] MakeBank(byte[] game, string newName, float[] own, bool once)
    {
        var bank = SoundBank.Read(game);
        int hdr = (int)B.U32(game, 4);
        var o = new ByteBuf(game.Length);
        o.Add(game.AsSpan(0, hdr));
        for (int i = 0; i < 34; i++) o[18 + i] = 0;
        var nb = B.Latin1.GetBytes(newName); for (int i = 0; i < Math.Min(33, nb.Length); i++) o[18 + i] = nb[i];
        int at = hdr; var heads = new List<int>();
        foreach (var w in bank.Waves) { heads.Add(o.Len); int size = (int)B.U32(game, at + 4); o.Add(game.AsSpan(at, size)); at += size; }
        for (int k = 0; k < bank.Waves.Count; k++)
        {
            var w = bank.Waves[k];
            byte[] data = game.AsSpan(w.Off, w.Size).ToArray(); int samples = w.Samples;
            if (w.Format == 7 && bank.Decode(w) is { } orig && orig.Length >= 64)
            {
                int n = (orig.Length / 64) * 64, rate = w.Rate > 0 ? w.Rate : 48000;
                double speed = 48000.0 / rate;
                float[] made;
                if (!once) made = OwnSound.Loop(own, speed, n);
                else
                {
                    int len = Math.Min(n, Math.Max(64, (int)(own.Length / speed)));
                    var part = OwnSound.Resample(own, speed, len);
                    int fade = Math.Min(len / 8, 480); for (int i = 0; i < fade; i++) part[len - 1 - i] *= (float)i / fade;
                    made = new float[n]; Array.Copy(part, made, len);
                }
                float g;
                if (once) { float po = orig.Max(Math.Abs), pm = made.Max(Math.Abs); g = pm > 1e-6f ? Math.Clamp(po / pm, 0.05f, 4f) : 1; }
                else g = OwnSound.Rms(orig) / Math.Max(OwnSound.Rms(made), 1e-6f);
                for (int i = 0; i < made.Length; i++) made[i] = Math.Clamp(made[i] * g, -0.98f, 0.98f);
                data = OwnSound.EncodeVag(made); samples = made.Length;
                if (w.Channels == 2)
                {
                    var st = new byte[data.Length * 2];
                    for (int b = 0; b < data.Length / 33; b++) { Array.Copy(data, b * 33, st, b * 66, 33); Array.Copy(data, b * 33, st, b * 66 + 33, 33); }
                    data = st;
                }
            }
            int h = heads[k];
            o.Put(h + 44, (uint)(o.Len + 8)); o.Put(h + 48, (uint)data.Length);
            if (w.Format == 7) o.Put(h + 68, (uint)samples);
            o.Add(B.Latin1.GetBytes("DATA")); o.AddU32((uint)data.Length + 8); o.Add(data);
        }
        return o.ToArray();
    }
}
