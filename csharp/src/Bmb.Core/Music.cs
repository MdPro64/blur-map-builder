// Race music: the player's own songs in the race music, next to (or instead of) the game's 23. Ported to C# from Blur Music
// Pack by Ov3r-MAG1STR4L (https://github.com/Ov3r-MAG1STR4L/blur-music-pack, used with the author's permission): its .baf bank
// layout, the music_controller.dat object stream, the looping shuffle, the in-game plugin (musicctl.lua, assets\) and its
// graph hooks, and the effects modes of the final mix.
//
// A playlist = a folder of songs in maps\music\. Each song is read by Windows (Mp3.ReadAll: mp3, m4a, wma, flac, wav ...),
// made 48 kHz stereo, set to -9 LUFS (a bit above the game's own songs, so it cuts through the engines), limited, encoded
// in the game's ADPCM once (kept in a cache by the file's content) and added at the end of ingamemusic.baf.
// music_controller.dat (JBOA) gets one sound object per song (a copy of InGameMusic22) with its mixer input and stop line; the
// race music becomes a looping shuffle (a new order at each build, each session starting at a random point of it); the
// plugin (amax\plugins\musicctl) knows the order and each song's length: it shows a "now playing" banner (titles in hud.loc)
// and skips to the next song (L3 twice, the 9 / 0 key) through the "Music" option value (MusicType p + 2 / 1000 + p).
// finalsubmix.dat / finalperksubmix.dat: the game's effects on the sound on / partial / off. ingameui.baf: the skip sound.
//
// Files: the controller, the two graphs and ingameui.baf go into the root pack the build makes anyway (rebrn\root.pak), the
// titles into hud.loc (rebrn\gamedata.pak); the bank is too big for it and stays where the game reads it, \ingamemusic.baf in
// cache\root_streaming.pak (stored, not compressed): the install step patches that pak from a kept original
// (base\root_streaming.pak.original), only when the music changed.
// Normal Blur reads the same bank and the same amax\plugins, so its cache\root.pak gets the same root files (Skins.InstallNormal,
// from base\music_installed\): the plugin would drive an untouched controller otherwise. Its banner titles need the opt-in
// loose gamedata (hud.loc is in the signed cache\gamedata.pak): InstallNormalNames.
using System.Security.Cryptography;
using System.Text;

namespace Bmb.Core;

public static partial class Music
{
    public const string Folder = "music";
    public static string Dir => Path.Combine(Paths.Tracks, Folder);
    public static readonly string[] Ext = { ".mp3", ".m4a", ".aac", ".wma", ".wav", ".flac" };     // what Windows itself can read
    public const string BankName = "\\ingamemusic.baf", ControllerName = "\\audio\\dat\\music_controller.dat";
    const double Lufs = -9.0;
    const float Limit = 0.89f;                       // peak limit after the gain (-1 dBFS)
    const int GroupMax = 32;
    public const int OriginalSongs = 23, OriginalWaves = 24;
    const string Version = "bmb-music-1";            // changes the cache key when the encoding changes
    const uint FF = 0xFFFF, F1 = 0x3F800000;

    // ---- the player's settings: maps\music\music.json = { "playlists": [folder names], "originals": true } ----------------

    static string SettingsFile => Path.Combine(Dir, "music.json");
    public static JObj Load()
    {
        try { if (File.Exists(SettingsFile) && Json.Load(SettingsFile) is JObj o) return o; } catch (Exception) { }
        return new JObj();
    }
    public static void Save(JObj m)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(SettingsFile, Json.Dumps(m, 1));
    }
    public static List<string> Chosen(JObj m) => (m.Arr("playlists") ?? new()).OfType<string>().Where(p => LinkOf(m, p) != null || Directory.Exists(PlaylistDir(p))).ToList();

    // ---- a playlist that plays a folder of the player's where it is (nothing copied): "folders": { name: path }, and the songs
    // of it the player took out of the playlist ("left_out": { name: [paths in the folder] }: their files are never touched)
    public const int FolderMax = 150;                // songs read from such a folder (the game's music file ends at 2 GB, about 180 songs)
    static string? LinkOf(JObj m, string name) => m.Obj("folders")?.Str(name) is { Length: > 0 } p ? p : null;
    public static string? LinkOf(string name) => LinkOf(Load(), name);
    public static void Link(JObj m, string name, string folder)
    {
        if (m.Obj("folders") == null) m["folders"] = new JObj();
        m.Obj("folders")![name] = Path.GetFullPath(folder);
    }
    public static void Unlink(JObj m, string name)
    {
        m.Obj("folders")?.Remove(name); m.Obj("left_out")?.Remove(name);
        m["playlists"] = (m.Arr("playlists") ?? new()).OfType<string>().Where(x => x != name).Cast<object?>().ToList();
    }
    public static void LeaveOut(JObj m, string name, IEnumerable<string> files)
    {
        if (LinkOf(m, name) is not { } root) return;
        if (m.Obj("left_out") == null) m["left_out"] = new JObj();
        var l = (m.Obj("left_out")!.Arr(name) ?? new()).OfType<string>().ToList();
        l.AddRange(files.Select(f => Path.GetRelativePath(root, f)));
        m.Obj("left_out")![name] = l.Distinct(StringComparer.OrdinalIgnoreCase).Cast<object?>().ToList();
    }
    /// the songs in a folder and its subfolders, by path, at most `max`
    public static List<string> SongsIn(string folder, int max)
    {
        if (!Directory.Exists(folder)) return new();
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 6 };
        return Directory.EnumerateFiles(folder, "*", opt).Where(f => Ext.Contains(Path.GetExtension(f).ToLowerInvariant())).Take(max)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }
    /// the game's own 23 race songs stay in the pick (on unless turned off)
    public static bool Originals(JObj m) => !m.ContainsKey("originals") || m.Truthy("originals");

    /// the playlist folders in maps\music\, by name
    public static List<string> Playlists()
    {
        var own = Directory.Exists(Dir) ? Directory.GetDirectories(Dir).Select(Path.GetFileName).Where(n => n != null && !n.StartsWith('.')).Select(n => n!) : Enumerable.Empty<string>();
        return own.Concat(Load().Obj("folders")?.Keys.ToList() ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string PlaylistDir(string name) => Path.Combine(Dir, name);

    /// the songs of a playlist folder, in name order
    public static List<string> Songs(string playlist)
    {
        var m = Load();
        if (LinkOf(m, playlist) is { } link)
        {
            var left = (m.Obj("left_out")?.Arr(playlist) ?? new()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            return SongsIn(link, FolderMax).Where(f => !left.Contains(Path.GetRelativePath(link, f))).ToList();
        }
        string d = PlaylistDir(playlist);
        if (!Directory.Exists(d)) return new();
        return Directory.GetFiles(d).Where(f => Ext.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// the songs the build adds: the chosen playlists' songs, each file once (same content = same song)
    public static List<string> Wanted(JObj m)
    {
        var seen = new HashSet<string>(); var o = new List<string>();
        foreach (var p in Chosen(m))
            foreach (var f in Songs(p))
                if (seen.Add(FileKey(f))) o.Add(f);
        return o;
    }

    /// the build changes the music: own songs chosen
    public static bool On(JObj m) => AllWanted(m).Count > 0;

    static readonly Dictionary<string, (DateTime, long, string)> _keys = new();
    static string FileKey(string f)
    {
        var fi = new FileInfo(f);
        lock (_keys)
            if (_keys.TryGetValue(f, out var k) && k.Item1 == fi.LastWriteTimeUtc && k.Item2 == fi.Length) return k.Item3;
        using var s = File.OpenRead(f);
        string h = Convert.ToHexString(SHA1.HashData(s));
        lock (_keys) _keys[f] = (fi.LastWriteTimeUtc, fi.Length, h);
        return h;
    }

    // ---- one song: read, 48 kHz stereo, loudness, limiter, ADPCM (cached) ----------------------------------------------

    public static string CacheDir => Path.Combine(Paths.Work, "music_cache");      // kept between builds

    /// (ADPCM bytes, samples per channel) of a song, from the cache when it was already made
    public static (byte[] Data, int Samples) Encoded(string path, Action<string>? log = null)
    {
        string key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(FileKey(path) + "|" + Lufs + "|" + Version)));
        string dp = Path.Combine(CacheDir, key + ".adpcm"), np = Path.Combine(CacheDir, key + ".n");
        if (File.Exists(dp) && File.Exists(np) && int.TryParse(File.ReadAllText(np), out int n0)) return (File.ReadAllBytes(dp), n0);
        log?.Invoke($"  preparing (once only): {Path.GetFileName(path)}");
        var (l, r) = Stereo48(path);
        double loud = Loudness(l, r);
        float gain = double.IsFinite(loud) ? (float)Math.Pow(10, (Lufs - loud) / 20) : 1f;
        log?.Invoke($"    {l.Length / 48000.0 / 60:0.0} min, {loud:0.0} LUFS -> volume {(double.IsFinite(loud) ? Lufs - loud : 0):+0.0;-0.0} dB");
        for (int i = 0; i < l.Length; i++) { l[i] *= gain; r[i] *= gain; }
        Limiter(l, r);
        var data = EncodeStereo(l, r);
        Directory.CreateDirectory(CacheDir);
        File.WriteAllBytes(dp + ".part", data); File.Move(dp + ".part", dp, true);
        File.WriteAllText(np, l.Length.ToString());
        return (data, l.Length);
    }

    /// the song as two 48 kHz channels (mono = the same in both; more than two = the first two)
    public static (float[] L, float[] R) Stereo48(string path)
    {
        var (x, ch, rate) = Mp3.ReadAll(path);
        int n = x.Length / ch;
        var l = new float[n]; var r = new float[n];
        for (int i = 0; i < n; i++) { l[i] = x[i * ch]; r[i] = x[i * ch + (ch > 1 ? 1 : 0)]; }
        if (rate != 48000) { l = Resample(l, rate, 48000); r = Resample(r, rate, 48000); }
        return (l, r);
    }

    /// windowed-sinc resampling (Blackman, 32 taps a side), with the cut-off below both rates' half
    public static float[] Resample(float[] x, int from, int to)
    {
        long n = (long)x.Length * to / from;
        var o = new float[n];
        double step = (double)from / to, cut = Math.Min(1.0, (double)to / from);
        const int Half = 32;
        double half = Half / cut;
        Parallel.For(0, (int)((n + 4095) / 4096), blk =>
        {
            long a = blk * 4096L, b = Math.Min(n, a + 4096);
            for (long i = a; i < b; i++)
            {
                double c = i * step;
                int lo = (int)Math.Ceiling(c - half), hi = (int)Math.Floor(c + half);
                double s = 0, w = 0;
                for (int k = lo; k <= hi; k++)
                {
                    if (k < 0 || k >= x.Length) continue;
                    double t = k - c, wt;
                    double sinc = t == 0 ? 1 : Math.Sin(Math.PI * t * cut) / (Math.PI * t * cut);
                    double u = (t + half) / (2 * half);
                    wt = sinc * (0.42 - 0.5 * Math.Cos(2 * Math.PI * u) + 0.08 * Math.Cos(4 * Math.PI * u));
                    s += x[k] * wt; w += wt;
                }
                o[i] = w != 0 ? (float)(s / w) : 0;
            }
        });
        return o;
    }

    /// integrated loudness (ITU-R BS.1770: K-weighting, 400 ms blocks, 75 % overlap, -70 LUFS and -10 LU gates) at 48 kHz
    public static double Loudness(float[] l, float[] r)
    {
        double[] kl = KWeight(l), kr = KWeight(r);
        int block = 19200, hop = 4800;
        var z = new List<double>();
        for (int s = 0; s + block <= kl.Length; s += hop)
        {
            double sum = 0;
            for (int i = s; i < s + block; i++) sum += kl[i] * kl[i] + kr[i] * kr[i];
            z.Add(sum / block);
        }
        if (z.Count == 0) return double.NegativeInfinity;
        double L(double ms) => -0.691 + 10 * Math.Log10(ms);
        var abs = z.Where(m => m > 0 && L(m) > -70).ToList();
        if (abs.Count == 0) return double.NegativeInfinity;
        double rel = L(abs.Average()) - 10;
        var gated = abs.Where(m => L(m) > rel).ToList();
        return gated.Count == 0 ? double.NegativeInfinity : L(gated.Average());
    }

    static double[] KWeight(float[] x)
    {
        // the two BS.1770 filters at 48 kHz: high shelf (+4 dB) then high pass (RLB)
        double[] b1 = { 1.53512485958697, -2.69169618940638, 1.19839281085285 }, a1 = { -1.69065929318241, 0.73248077421585 };
        double[] b2 = { 1.0, -2.0, 1.0 }, a2 = { -1.99004745483398, 0.99007225036621 };
        var y = new double[x.Length];
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0, z1 = 0, z2 = 0, w1 = 0, w2 = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double v = x[i];
            double s = b1[0] * v + b1[1] * x1 + b1[2] * x2 - a1[0] * y1 - a1[1] * y2;
            x2 = x1; x1 = v; y2 = y1; y1 = s;
            double t = b2[0] * s + b2[1] * z1 + b2[2] * z2 - a2[0] * w1 - a2[1] * w2;
            z2 = z1; z1 = s; w2 = w1; w1 = t;
            y[i] = t;
        }
        return y;
    }

    /// peaks above Limit pulled down with a short look-ahead (2 ms) and a smooth release (80 ms); both channels together
    public static void Limiter(float[] l, float[] r)
    {
        int n = l.Length, look = 96;
        var need = new float[n];
        for (int i = 0; i < n; i++) { float p = Math.Max(Math.Abs(l[i]), Math.Abs(r[i])); need[i] = p > Limit ? Limit / p : 1f; }
        // the lowest gain needed in the next `look` samples (sliding minimum), so the gain is already down when a peak comes
        var g = new float[n];
        var dq = new LinkedList<int>();
        for (int i = n - 1; i >= 0; i--)
        {
            while (dq.Count > 0 && need[dq.Last!.Value] >= need[i]) dq.RemoveLast();
            dq.AddLast(i);
            while (dq.First!.Value > i + look) dq.RemoveFirst();
            g[i] = need[dq.First.Value];
        }
        float rel = (float)Math.Exp(-1.0 / (0.08 * 48000)), cur = 1f;
        for (int i = 0; i < n; i++)
        {
            cur = g[i] < cur ? g[i] : g[i] + (cur - g[i]) * rel;
            float a = Math.Clamp(l[i] * cur, -1f, 1f), b = Math.Clamp(r[i] * cur, -1f, 1f);
            l[i] = a; r[i] = b;
        }
    }

    /// the game's stereo ADPCM: 33-byte frames of 64 samples, one frame of each channel in turn
    public static byte[] EncodeStereo(float[] l, float[] r)
    {
        byte[] el = null!, er = null!;
        Parallel.Invoke(() => el = OwnSound.EncodeVag(l), () => er = OwnSound.EncodeVag(r));
        var o = new byte[el.Length + er.Length];
        for (int f = 0; f < el.Length / 33; f++)
        {
            Buffer.BlockCopy(el, f * 33, o, f * 66, 33);
            Buffer.BlockCopy(er, f * 33, o, f * 66 + 33, 33);
        }
        return o;
    }

    // ---- the bank (.baf "BANK" v4) ----------------------------------------------------------------------------------------

    public sealed record Wave(string Name, uint Codec, int Entry, int EntrySize, int Start, int Size);

    public static List<Wave> Waves(byte[] b)
    {
        if (Encoding.ASCII.GetString(b, 0, 4) != "BANK") throw new InvalidDataException("not a sound bank");
        int off = (int)B.U32(b, 4), count = (int)B.U32(b, 12);
        var o = new List<Wave>();
        for (int i = 0; i < count; i++)
        {
            if (Encoding.ASCII.GetString(b, off, 4) != "WAVE") throw new InvalidDataException($"sound bank: no WAVE at {off:X}");
            int size = (int)B.U32(b, off + 4);
            string name = Encoding.ASCII.GetString(b, off + 12, 32).Split('\0')[0];
            o.Add(new(name, B.U32(b, off + 8), off, size, (int)B.U32(b, off + 0x2C), (int)B.U32(b, off + 0x30)));
            off += size;
        }
        return o;
    }

    /// the bank with stereo ADPCM songs (name, data, samples per channel) added at its end: their entries go after the last
    /// entry (every sound moved one 0x800 page further when there is no room), the data 0x800-aligned after a 'DATA' + size
    public static byte[] AddWaves(byte[] b, IReadOnlyList<(string Name, byte[] Data, int Samples)> add)
    {
        var w = Waves(b);
        int first = w.Min(x => x.Start);
        var last = w[^1];
        int endEntries = last.Entry + last.EntrySize;
        int need = endEntries + 0x4C * add.Count - (first - 8);
        int pages = need > 0 ? (need + 0x7FF) / 0x800 : 0;
        long total = b.Length + (long)pages * 0x800;
        foreach (var a in add) total += 0x800 + a.Data.Length + 0x800;
        if (total > int.MaxValue - 0x100000) throw new InvalidDataException("too many songs: the race music would be over 2 GB (take some out)");
        var ms = new MemoryStream((int)total);
        ms.Write(b, 0, first - 8);
        ms.Write(new byte[pages * 0x800]);
        ms.Write(b, first - 8, b.Length - (first - 8));
        var buf = ms.GetBuffer();
        int shift = pages * 0x800;
        foreach (var x in w) B.Put(buf, x.Entry + 0x2C, (uint)(x.Start + shift));
        var sib = w.Last(x => x.Codec == 7);
        var proto = b.AsSpan(sib.Entry, 0x4C).ToArray();
        int at = endEntries;
        foreach (var (name, data, samples) in add)
        {
            long len = ms.Length;
            int pad = (int)((0x800 - (len + 8) % 0x800) % 0x800);
            ms.Position = len; ms.Write(new byte[pad]);
            ms.Write(Encoding.ASCII.GetBytes("DATA")); ms.Write(BitConverter.GetBytes((uint)(data.Length + 8)));
            int start = (int)ms.Length;
            ms.Write(data); ms.Write(new byte[(0x800 - data.Length % 0x800) % 0x800]);
            buf = ms.GetBuffer();
            var e = (byte[])proto.Clone();
            B.Put(e, 4, 0x4Cu);
            Array.Clear(e, 0x0C, 0x20);
            Encoding.ASCII.GetBytes(name).CopyTo(e, 0x0C);
            B.Put(e, 0x2C, (uint)start); B.Put(e, 0x30, (uint)data.Length);
            B.Put(e, 0x40, 48000u); B.Put(e, 0x44, (uint)samples);
            e[0x4B] = 2;
            e.CopyTo(buf, at);
            at += 0x4C;
        }
        var outp = ms.ToArray();
        B.Put(outp, 12, (uint)(w.Count + add.Count));
        return outp;
    }

    /// a bank sound name from the file name: letters and digits, at most 28 + a number, not used yet
    public static string WaveName(string path, HashSet<string> used)
    {
        string b0 = new string(Path.GetFileNameWithoutExtension(path).Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray());
        if (b0.Length > 28) b0 = b0[..28];
        if (b0.Length == 0) b0 = "Track";
        string name = b0; int k = 2;
        while (used.Contains(name.ToLowerInvariant())) name = b0 + k++;
        used.Add(name.ToLowerInvariant());
        return name;
    }

    // ---- the music controller (JBOA object stream) -------------------------------------------------------------------------

    public sealed class Jboa
    {
        public List<uint> W; public uint Count; readonly byte[] _head; readonly List<byte> _names;
        public Jboa(byte[] b)
        {
            if (Encoding.ASCII.GetString(b, 0, 4) != "JBOA") throw new InvalidDataException("not a JBOA file");
            int size = (int)B.U32(b, 8);
            Count = B.U32(b, 0x10);
            W = new List<uint>((size - 0x14) / 4);
            for (int i = 0x14; i < size; i += 4) W.Add(B.U32(b, i));
            _head = b[..0x14];
            _names = b[size..].ToList();
        }

        /// offset of s in the name table (added at its end when missing)
        public uint Name(string s)
        {
            var key = Encoding.ASCII.GetBytes(s + "\0");
            var arr = _names.ToArray();
            int k = arr.AsSpan().IndexOf(key);
            while (k > 0 && arr[k - 1] != 0)
            {
                int n = arr.AsSpan(k + 1).IndexOf(key);
                k = n < 0 ? -1 : k + 1 + n;
            }
            if (k < 0) { k = _names.Count; _names.AddRange(key); }
            return (uint)k;
        }

        /// word index of the object (type word) named `name`
        public int Find(uint typ, string name)
        {
            uint n = Name(name);
            int hit = -1;
            for (int i = 0; i < W.Count - 1; i++)
                if (W[i] == typ && W[i + 1] == n) { if (hit >= 0) throw new InvalidDataException($"music controller: two objects {name}"); hit = i; }
            return hit >= 0 ? hit : throw new InvalidDataException($"music controller: no object {name} (type {typ})");
        }

        /// (word index of the script, its code words)
        public (int At, List<uint> Code) Code(string name)
        {
            int s = Find(189, name);
            return (s, W.GetRange(s + 3, (int)(W[s + 2] & 0xFFFF)));
        }

        public void SetCode(int s, List<uint> old, List<uint> nw)
        {
            W[s + 2] = (W[s + 2] & 0xFFFF0000) | (uint)nw.Count;
            W.RemoveRange(s + 3, old.Count);
            W.InsertRange(s + 3, nw);
        }

        /// the name table split at its zeros (object i of the game's own file is named [i + 1])
        public List<string> NameList() => Encoding.ASCII.GetString(_names.ToArray()).Split('\0').ToList();
        /// the name at an offset of the name table
        public string NameAt(uint off) { var a = _names.ToArray(); int e = Array.IndexOf(a, (byte)0, (int)off); return Encoding.ASCII.GetString(a, (int)off, (e < 0 ? a.Length : e) - (int)off); }

        public byte[] Build()
        {
            var o = new byte[0x14 + W.Count * 4 + _names.Count];
            _head.CopyTo(o, 0);
            for (int i = 0; i < W.Count; i++) B.Put(o, 0x14 + i * 4, W[i]);
            B.Put(o, 8, (uint)(0x14 + W.Count * 4));
            B.Put(o, 0x10, Count);
            _names.ToArray().CopyTo(o, 0x14 + W.Count * 4);
            return o;
        }
    }

    // script opcode -> length in words: 0x1000 obj arg = trigger, 0x1002 obj = store, 0x1004 val = push, 0x1101 target = jump if
    // true, 0x1200 script = call, 0x1202 = end, 0x1317 obj val = compare
    static readonly Dictionary<uint, int> Ops = new() { [0x1000] = 3, [0x1002] = 2, [0x1004] = 2, [0x1101] = 2, [0x1200] = 2, [0x1202] = 1, [0x1317] = 3 };

    static List<(int P, uint Op)> ScriptOps(List<uint> code)
    {
        var o = new List<(int, uint)>(); int p = 0;
        while (p < code.Count)
        {
            if (!Ops.TryGetValue(code[p], out int n)) throw new InvalidDataException($"music controller: unknown script step {code[p]:X} (changed by another tool?)");
            o.Add((p, code[p])); p += n;
        }
        return o;
    }

    static uint F32(float v) => BitConverter.SingleToUInt32Bits(v);

    /// the sound objects of the game's race songs, in selector order (from the untouched play script); a play script that is
    /// not the game's = the controller was changed already (another music tool)
    public static List<uint> OriginalTracks(Jboa j)
    {
        var (_, code) = j.Code("InGameLicensedMusicPlayScript");
        int n = (code.Count - 1) / 9;
        if (code.Count != 9 * n + 1 || code[5 * n] != 0x1202 || n != OriginalSongs)
            throw new InvalidDataException("the game's music controller is not the original one (another music tool changed it?): put the original game files back first");
        return Enumerable.Range(0, n).Select(k => code[5 * n + 1 + 4 * k + 1] >> 16).ToList();
    }

    /// sound object InGameMusic<suffix> (a copy of InGameMusic22) playing wave `wave`, its mixer input and its stop line
    public static uint AddTrack(Jboa j, string suffix, string wave)
    {
        int s = j.Find(60, "InGameMusic22");
        var obj = j.W.GetRange(s, 14);
        if (obj[2] != j.Name("InGameMusic") || obj[10] != 29) throw new InvalidDataException("music controller: InGameMusic22 is not as expected");
        obj[1] = j.Name("InGameMusic" + suffix); obj[3] = j.Name(wave);
        uint nw = j.Count;
        j.W.AddRange(obj); j.Count++;
        // mixer: [73, name, FF, 0, FF, 1.0, count<<16] + count * 17 words, the last word = (19 << 16) | track object
        s = j.Find(73, "InGameLicensedMusicMixer");
        int m = (int)(j.W[s + 6] >> 16);
        int last = s + 7 + 17 * (m - 1);
        var entry = j.W.GetRange(last, 17);
        if (entry[0] != 88 || entry[12] != 88 || entry[16] >> 16 != 19) throw new InvalidDataException("music controller: the music mixer is not as expected");
        entry[16] = (19u << 16) | nw;
        j.W[s + 6] = (uint)(m + 1) << 16;
        j.W.InsertRange(last + 17, entry);
        // stop script: [189, name, len|len<<16] + n * [4096, obj, 1] + [0x1202]
        s = j.Find(189, "InGameLicensedMusicStopScript");
        int ln = (int)(j.W[s + 2] & 0xFFFF);
        if (j.W[s + 2] >> 16 != ln || j.W[s + 2 + ln] != 0x1202) throw new InvalidDataException("music controller: the stop script is not as expected");
        j.W.InsertRange(s + 2 + ln, new uint[] { 0x1000, nw << 16, 1 });
        j.W[s + 2] = (uint)(ln + 3) | ((uint)(ln + 3) << 16);
        return nw;
    }

    /// index of an ORIGINAL object (object i is named names[i + 1]; objects added later break this rule)
    public static uint ObjIndex(Jboa j, string name)
    {
        var names = j.NameList();
        int k = names.IndexOf(name) - 1;
        if (k < 0 || k >= j.Count) throw new InvalidDataException($"music controller: no object {name}");
        return (uint)k;
    }

    static InvalidDataException Bad(string what) => new($"music controller: {what} is not as expected (changed by another tool?)");

    /// race music = a shuffle that loops: one random order (drawn at each build), every song once, then the same order again.
    /// State = a new variable InGameMusicShuffleIndex. Play script: a switch on it, each body plays its song then stores the next
    /// index. NextTrack just calls play; RaceStart no longer draws the game's selector. Returns the order and the ids
    /// (index variable, started variable, play script) the later steps need
    public static (List<uint> Order, (uint Var, uint Started, uint Play) Ids) ShuffleLoop(Jboa j, List<uint> objs, IReadOnlyList<int> perm)
    {
        var order = perm.Select(i => objs[i]).ToList();
        uint v = j.Count;
        j.W.AddRange(new[] { 20u, j.Name("InGameMusicShuffleIndex"), 0u }); j.Count++;
        int n = order.Count;
        var code = new List<uint>();
        for (int k = 0; k < n; k++) code.AddRange(new[] { 0x1317u, v << 16, F32(k), 0x1101u, (uint)(5 * n + 1 + 8 * k) });
        code.Add(0x1202);
        for (int k = 0; k < n; k++) code.AddRange(new[] { 0x1000u, order[k] << 16, 0u, 0x1004u, F32((k + 1) % n), 0x1002u, v << 16, 0x1202u });
        var (sPlay, old) = j.Code("InGameLicensedMusicPlayScript");
        j.SetCode(sPlay, old, code);
        var (sNt, nt) = j.Code("InGameLicensedMusicNextTrackScript");
        if (nt[0] != 0x1000 || nt[^3] != 0x1200 || nt[^1] != 0x1202) throw Bad("the next-track script");
        uint sel0 = nt[1] >> 16;
        j.SetCode(sNt, nt, nt.Skip(nt.Count - 3).ToList());
        var (sRs, rs) = j.Code("RaceStartScript");
        var at = ScriptOps(rs).Where(q => q.P + 2 < rs.Count && rs[q.P] == 0x1000 && rs[q.P + 1] == sel0 << 16 && rs[q.P + 2] == 0).ToList();
        if (at.Count != 1) throw Bad("the race start script");
        int cut = at[0].P;
        var rs2 = rs.Take(cut).Concat(rs.Skip(cut + 3)).ToList();
        foreach (var (q, op) in ScriptOps(rs2)) if (op == 0x1101 && rs2[q + 1] > cut) rs2[q + 1] -= 3;
        j.SetCode(sRs, rs, rs2);
        var ids = RandomStart(j, v, sel0, nt[^2] >> 16, n);
        return (order, ids);
    }

    /// each game session starts at a random point of the order: a new script MusicShuffleStartScript draws the game's own random
    /// selector (unused by the shuffle) at the first song of a session and sets the index from it, then calls play; afterwards
    /// it only calls play. Every `call play` of NextTrack and RaceStart now goes through it
    static (uint, uint, uint) RandomStart(Jboa j, uint v, uint sel, uint play, int n)
    {
        int m = Math.Min(n, GroupMax);
        var starts = Enumerable.Range(0, m).Select(k => k * n / m).ToList();
        int s = j.Find(33, "InGameMusicSelectorIndex");
        if (j.W[s + 2] != FF || j.W[s + 3] != 0 || sel != ObjIndex(j, "InGameMusicSelectorIndex")) throw Bad("the race-music selector");
        int old = (int)j.W[s + 4];
        j.W[s + 4] = (uint)m;
        j.W.RemoveRange(s + 5, 8 * old);
        j.W.InsertRange(s + 5, Enumerable.Range(0, m).SelectMany(k => new[] { FF, F32(k), FF, F1, FF, 0u, FF, F1 }));
        uint started = j.Count;
        j.W.AddRange(new[] { 20u, j.Name("MusicShuffleStarted"), 0u }); j.Count++;
        // [started == 1 -> CALL] [started = 1] [draw] [m cases] [end]  [m bodies: index = start, call play]  CALL: call play
        var code = new List<uint> { 0x1317, started << 16, F1, 0x1101, 0, 0x1004, F1, 0x1002, started << 16, 0x1000, sel << 16, 0 };
        int body0 = code.Count + 5 * m + 1;
        for (int k = 0; k < m; k++) code.AddRange(new[] { 0x1317u, sel << 16, F32(k), 0x1101u, (uint)(body0 + 7 * k) });
        code.Add(0x1202);
        foreach (int st in starts) code.AddRange(new[] { 0x1004u, F32(st), 0x1002u, v << 16, 0x1200u, play << 16, 0x1202u });
        code[4] = (uint)code.Count;
        code.AddRange(new[] { 0x1200u, play << 16, 0x1202u });
        uint init = j.Count;
        j.W.AddRange(new[] { 189u, j.Name("MusicShuffleStartScript"), (uint)code.Count }); j.W.AddRange(code); j.Count++;
        int calls = 0;
        foreach (var name in new[] { "InGameLicensedMusicNextTrackScript", "RaceStartScript" })
        {
            var (sc, c) = j.Code(name);
            var nw = c.ToList();
            foreach (var (q, _) in ScriptOps(c)) if (c[q] == 0x1200 && c[q + 1] == play << 16) { nw[q + 1] = init << 16; calls++; }
            j.SetCode(sc, c, nw);
        }
        if (calls < 2) throw Bad("the race-music calls");
        return (v, started, play);
    }

    /// the songs the play script plays from index 0, in turn (the check of ShuffleLoop)
    public static List<uint> ShuffleSequence(Jboa j, int steps)
    {
        var (_, code) = j.Code("InGameLicensedMusicPlayScript");
        float idx = 0; var o = new List<uint>();
        for (int t = 0; t < steps; t++)
        {
            int p = 0;
            while (code[p] == 0x1317 && BitConverter.UInt32BitsToSingle(code[p + 2]) != idx) p += 5;
            if (code[p] != 0x1317) throw new InvalidDataException("race music: the check of the shuffle failed (an index with no song)");
            int b = (int)code[p + 4];
            o.Add(code[b + 1] >> 16);
            idx = BitConverter.UInt32BitsToSingle(code[b + 4]);
        }
        return o;
    }

    public const int ForceBase = 1000;     // MusicType ForceBase + p (set by the plugin): RaceStart stops what plays and starts position p

    /// RaceStartScript: if MusicType == p + 2 (set by the in-game plugin), the shuffle starts at position p
    static void PositionStart(Jboa j, int n, (uint Var, uint Started, uint Play) ids)
    {
        uint mt = ObjIndex(j, "MusicType");
        var (s, rs) = j.Code("RaceStartScript");
        var calls = ScriptOps(rs).Where(q => q.Op == 0x1200).Select(q => q.P).ToList();
        if (calls.Count != 1) throw Bad("the race start script");
        int ins = calls[0];
        var nw = rs.ToList();
        foreach (var (q, op) in ScriptOps(rs)) if (op == 0x1101 && rs[q + 1] >= ins) nw[q + 1] = rs[q + 1] + (uint)(5 * n);
        int body0 = rs.Count + 5 * n;
        nw.InsertRange(ins, Enumerable.Range(0, n).SelectMany(p => new[] { 0x1317u, mt << 16, F32(p + 2), 0x1101u, (uint)(body0 + 11 * p) }));
        for (int p = 0; p < n; p++)
            nw.AddRange(new[] { 0x1004u, F1, 0x1002u, ids.Started << 16, 0x1004u, F32(p), 0x1002u, ids.Var << 16, 0x1200u, ids.Play << 16, 0x1202u });
        j.SetCode(s, rs, nw);
    }

    /// RaceStartScript: if MusicType == ForceBase + p, stop what plays and start position p (tests right before the "already
    /// playing" test). The plugin uses it to start a race on a song it knows for sure
    static void ForceStart(Jboa j, int n, (uint Var, uint Started, uint Play) ids)
    {
        uint mt = ObjIndex(j, "MusicType"), playing = ObjIndex(j, "InGameMusicPlayingVariable"), stop = ObjIndex(j, "InGameLicensedMusicStopScript");
        var (s, rs) = j.Code("RaceStartScript");
        var at = ScriptOps(rs).Where(q => q.P + 2 < rs.Count && rs[q.P] == 0x1317 && rs[q.P + 1] == playing << 16 && rs[q.P + 2] == F1).Select(q => q.P).ToList();
        if (at.Count != 1) throw Bad("the race start script");
        int ins = at[0];
        var nw = rs.ToList();
        foreach (var (q, op) in ScriptOps(rs)) if (op == 0x1101 && rs[q + 1] >= ins) nw[q + 1] = rs[q + 1] + (uint)(5 * n);
        int body0 = rs.Count + 5 * n;
        nw.InsertRange(ins, Enumerable.Range(0, n).SelectMany(p => new[] { 0x1317u, mt << 16, F32(ForceBase + p), 0x1101u, (uint)(body0 + 17 * p) }));
        for (int p = 0; p < n; p++)
            nw.AddRange(new[] { 0x1200u, stop << 16, 0x1004u, F1, 0x1002u, playing << 16, 0x1004u, F1, 0x1002u, ids.Started << 16,
                                0x1004u, F32(p), 0x1002u, ids.Var << 16, 0x1200u, ids.Play << 16, 0x1202u });
        j.SetCode(s, rs, nw);
    }

    /// a race song that ends no longer starts the next one by itself while the plugin drives the music: each song object calls,
    /// at its end, a new InGameMusicEndedScript: MusicType 1 (the option's own "on": menus, no plugin) -> the next song as before;
    /// else playing = 0 and silence until the plugin starts the next song itself (so the banner and the sound change together)
    static int ManagedChain(Jboa j)
    {
        uint nt = ObjIndex(j, "InGameLicensedMusicNextTrackScript"), mt = ObjIndex(j, "MusicType"), playing = ObjIndex(j, "InGameMusicPlayingVariable");
        var code = new List<uint> { 0x1317, mt << 16, F1, 0x1101, 10, 0x1004, 0, 0x1002, playing << 16, 0x1202, 0x1200, nt << 16, 0x1202 };
        uint ended = j.Count;
        j.W.AddRange(new[] { 189u, j.Name("InGameMusicEndedScript"), (uint)code.Count }); j.W.AddRange(code); j.Count++;
        uint bank = j.Name("InGameMusic");
        int hits = 0;
        for (int i = 0; i < j.W.Count - 13; i++)
            if (j.W[i] == 60 && j.W[i + 2] == bank && j.W[i + 12] == nt)
            {
                if (j.W[i + 13] != 0x10000) throw Bad("a race song object");
                j.W[i + 12] = ended; hits++;
            }
        return hits;
    }

    // ---- the game's effects on the sound (finalsubmix.dat, finalperksubmix.dat) ------------------------------------------

    public static readonly string[] EffectModes = { "on", "partial", "off" };
    const float WreckCutoff = 0.02f;   // wrecked: final-mix low-pass at 0.02 x 48 kHz (~1 kHz) on music, AI, world (not the player car)

    /// muffle the mix while the player is wrecked (a curve on a new variable, one more term of PerkFilterCutOff, set by a copy of
    /// RaceFinishedScript that WreckedInput now runs, and back to normal in ResetLevelScript)
    static void WreckMuffle(Jboa j, float cutoff = WreckCutoff)
    {
        uint v = j.Count;
        j.W.AddRange(new[] { 20u, j.Name("WreckMusicVariable"), F1 });
        uint curve = j.Count + 1;
        j.W.AddRange(new[] { 21u, j.Name("WreckMusicCutOff"), v, FF, F1, 2u, 0u, FF, F32(cutoff), F1, FF, F1 });
        j.Count += 2;
        int s = j.Find(42, "PerkFilterCutOff");
        int n = (int)(j.W[s + 2] & 0xFFFF);
        j.W[s + 2] += 1;
        j.W.InsertRange(s + 3 + 2 * n, new[] { curve, 0u });
        s = j.Find(189, "RaceFinishedScript");
        var code = j.W.GetRange(s + 3, (int)j.W[s + 2]);
        if (code[^1] != 0x1202 || j.W[s + 2] >> 16 != 0) throw Bad("RaceFinishedScript");
        code = code.Take(code.Count - 1).Concat(new[] { 0x1004u, 0u, 0x1002u, v << 16, 0x1202u }).ToList();
        uint script = j.Count;
        j.W.AddRange(new[] { 189u, j.Name("WreckedMusicScript"), (uint)code.Count }); j.W.AddRange(code); j.Count++;
        s = j.Find(8, "WreckedInput");
        if (j.W[s + 2] != 132) throw Bad("WreckedInput");
        j.W[s + 2] = script;
        s = j.Find(189, "ResetLevelScript");
        uint ln = j.W[s + 2];
        if (ln >> 16 != 0 || j.W[s + 2 + (int)ln] != 0x1202) throw Bad("ResetLevelScript");
        j.W.InsertRange(s + 2 + (int)ln, new[] { 0x1004u, F1, 0x1002u, v << 16 });
        j.W[s + 2] = ln + 4;
    }

    /// the music no longer ducks when power-ups fire (the MusicMixerPerkDuckVolume term of MusicMixerVolume goes)
    static void NoPerkDuck(Jboa j)
    {
        uint duck = ObjIndex(j, "MusicMixerPerkDuckVolume");
        int s = j.Find(37, "MusicMixerVolume");
        int n = (int)(j.W[s + 2] & 0xFFFF);
        var pairs = Enumerable.Range(0, n).Select(k => (j.W[s + 3 + 2 * k], j.W[s + 4 + 2 * k])).ToList();
        int at = pairs.IndexOf((duck, 0u));
        if (at < 0) throw Bad("MusicMixerVolume");
        pairs.RemoveAt(at);
        j.W[s + 2] -= 1;
        j.W.RemoveRange(s + 3, 2 * n);
        j.W.InsertRange(s + 3, pairs.SelectMany(p => new[] { p.Item1, p.Item2 }));
    }

    static readonly string[] PerkVolumes = { "BargeFireVolume", "BargeLastGaspVolume", "BargeHitVolume", "BoltFireVolume", "BoltHitVolume",
        "BombFireVolume", "BombHitVolume", "NitrousVolume", "RepairHitVolume", "ShockFireVolume", "ShockHitVolume", "ShuntFireVolume", "ShuntHitVolume" };

    /// each power-up's volume dip curve flattened to 1.0
    static void NoPerkVolumes(Jboa j)
    {
        foreach (var name in PerkVolumes)
        {
            int s = j.Find(21, name);
            for (int i = 0; i < j.W[s + 5]; i++) { j.W[s + 7 + 3 * i] = FF; j.W[s + 8 + 3 * i] = F1; }
        }
    }

    static int SetTriggerArgs(Jboa j, string[] objs, uint old, uint nw)
    {
        var want = objs.Select(o => ObjIndex(j, o) << 16).ToHashSet();
        int changed = 0;
        for (int i = 0; i < j.W.Count - 2; i++)
            if (j.W[i] == 0x1000 && want.Contains(j.W[i + 1]) && j.W[i + 2] == old) { j.W[i + 2] = nw; changed++; }
        return changed;
    }

    /// finalperksubmix: the power-up bit crusher, ring mod, flanger and repair low-pass stay bypassed; the high-pass cut-off = 0
    static void NoPerkSubmixEffects(Jboa j)
    {
        if (SetTriggerArgs(j, new[] { "PerkHitBitCrusher", "PerkHitRingMod", "PerkHitFlanger", "PerkSurroundLowPass" }, 0, 1) != 8) throw Bad("finalperksubmix");
        int s = j.Find(147, "PerkSurroundHighPass");
        if (j.W[s + 6] != ObjIndex(j, "HighPassFinal") || j.W[s + 7] != F1) throw Bad("PerkSurroundHighPass");
        j.W[s + 6] = FF; j.W[s + 7] = 0;
    }

    static void SetCurveOutputs(Jboa j, string name, Dictionary<float, float> values)
    {
        int s = j.Find(21, name);
        int n = (int)j.W[s + 5];
        var pending = values.ToDictionary(kv => F32(kv.Key), kv => F32(kv.Value));
        for (int i = 0; i < n; i++)
        {
            int point = s + 6 + 3 * i;
            if (pending.Remove(j.W[point], out uint y))
            {
                if (j.W[point + 1] != FF) throw Bad(name);
                j.W[point + 2] = y;
            }
        }
        if (pending.Count > 0) throw Bad(name);
    }

    static void SoftenShield(Jboa j)
    {
        int s = j.Find(20, "ShieldCutOffVariable");
        j.W[s + 2] = F32(0.4f);
        foreach (var name in new[] { "PerkShieldScript", "PerkShieldMODScript", "CameraChangeShieldResetScript" })
        {
            var (sc, old) = j.Code(name);
            var code = old.ToList(); int changed = 0;
            for (int p = 0; p < code.Count - 1; p++) if (code[p] == 0x1004 && code[p + 1] == F32(0.004f)) { code[p + 1] = F32(0.4f); changed++; }
            if (changed != 1) throw Bad(name);
            j.SetCode(sc, old, code);
        }
    }

    /// all terms of a min / max / product object replaced by one constant
    static void SetTerms(Jboa j, uint typ, string name, float value)
    {
        int s = j.Find(typ, name);
        int n = (int)(j.W[s + 2] & 0xFFFF);
        j.W[s + 2] = (j.W[s + 2] & 0xFFFF0000) | 1;
        j.W.RemoveRange(s + 3, 2 * n);
        j.W.InsertRange(s + 3, new[] { FF, F32(value) });
    }

    static void NoCollisionEffects(Jboa j)
    {
        int s = j.Find(79, "FinalSubMixCarAddedMixer");
        if (j.W[s + 2] != ObjIndex(j, "CollisionVolumeRMSDucking") || j.W[s + 3] != 0) throw Bad("FinalSubMixCarAddedMixer");
        j.W[s + 2] = FF; j.W[s + 3] = F1;
        s = j.Find(147, "CollisionSurroundHighPass");
        if (j.W[s + 6] != 105 || j.W[s + 7] != F1) throw Bad("CollisionSurroundHighPass");
        j.W[s + 6] = FF; j.W[s + 7] = 0;
    }

    /// the effects mode on the two final-mix graphs: on = the game's effects + the wreck muffle; partial = softer power-up and
    /// wreck effects, no collision effects; off = no effect on the sound at all
    public static void Effects(Jboa fs, Jboa fps, string mode)
    {
        if (mode == "on") WreckMuffle(fs);
        else if (mode == "partial")
        {
            SetCurveOutputs(fs, "MusicMixerPerkDuckVolume", new() { [1.0f] = 0.5f });
            SetCurveOutputs(fs, "NitrousLowPass", new() { [0.1f] = 0.25f, [1.5f] = 0.25f });
            SoftenShield(fs);
            NoCollisionEffects(fs);
            SetTerms(fs, 42, "RGBBitCrusherDepthFinal", 32f);
            WreckMuffle(fs, 0.06f);
        }
        else
        {
            NoPerkDuck(fs);
            NoPerkVolumes(fs);
            SetTerms(fs, 42, "PerkFilterCutOff", 1f);
            NoCollisionEffects(fs);
            SetTerms(fs, 42, "RGBBitCrusherDepthFinal", 32f);
            NoPerkSubmixEffects(fps);
        }
    }

    // ---- the next-track sound (ingameui.baf) ----------------------------------------------------------------------------

    const double KeySoundSeconds = 1.7;

    /// the plugin can only play the game's UI sound events: MotorMashCount (a cut mode's sound, played by nothing else) gets the
    /// first 1.7 s of the career defeat jingle (menumusic_ns race_fail_fill), mono 48 kHz, 150 ms fade out, peak -3 dBFS
    public static byte[] KeySound(byte[] ingameui, byte[] menuNs)
    {
        var nb = SoundBank.Read(menuNs);
        var w = nb.Waves.FirstOrDefault(x => x.Name == "race_fail_fill") ?? throw new InvalidDataException("menumusic_ns: no race_fail_fill");
        int ch = w.Channels;
        var mono = new double[w.Samples];
        for (int c = 0; c < ch; c++)
        {
            var one = new SoundBank.Wave { Name = w.Name, Off = w.Off + 33 * c, Size = w.Size - 33 * c, Rate = w.Rate, Samples = w.Samples, Format = 7, Channels = ch };
            var x = nb.Decode(one) ?? throw new InvalidDataException("race_fail_fill: not ADPCM");
            for (int i = 0; i < x.Length; i++) mono[i] += x[i] / ch;
        }
        int keep = Math.Min(mono.Length, (int)(w.Rate * KeySoundSeconds));
        var y = mono.Take(keep).ToArray();
        if (w.Rate != 48000)
        {
            double st = w.Rate / 48000.0; var r = new List<double>();
            for (double t = 0; t < y.Length - 1; t += st) { int i = (int)t; double f = t - i; r.Add(y[i] * (1 - f) + y[i + 1] * f); }
            y = r.ToArray();
        }
        int fade = Math.Min(7200, y.Length);
        for (int i = 0; i < fade; i++) y[y.Length - fade + i] *= fade == 1 ? 0 : 1 - (double)i / (fade - 1);
        double peak = y.Max(Math.Abs);
        var pcm = y.Select(v => peak > 0 ? (float)Math.Round(v / peak * 0.7 * 32767) / 32768f : 0f).ToArray();
        return ReplaceWave(ingameui, "HUD_MotorMashCount", OwnSound.EncodeVag(pcm), 48000, pcm.Length, 1);
    }

    /// an in-memory bank (sounds packed back to back, 'DATA' + size before each) with one codec-7 sound replaced
    public static byte[] ReplaceWave(byte[] b, string name, byte[] data, int rate, int samples, int channels)
    {
        var w = Waves(b);
        for (int i = 0; i + 1 < w.Count; i++) if (w[i].Start + w[i].Size + 8 != w[i + 1].Start) throw new InvalidDataException("not a packed sound bank");
        if (w[^1].Start + w[^1].Size != b.Length) throw new InvalidDataException("not a packed sound bank");
        int k = w.FindIndex(x => x.Name == name);
        if (k < 0 || w[k].Codec != 7) throw new InvalidDataException("sound bank: no ADPCM sound " + name);
        var o = new MemoryStream();
        o.Write(b, 0, w[0].Start - 8);
        var starts = new List<(int, int)>();
        for (int i = 0; i < w.Count; i++)
        {
            var blob = i == k ? data : b.AsSpan(w[i].Start, w[i].Size).ToArray();
            o.Write(Encoding.ASCII.GetBytes("DATA")); o.Write(BitConverter.GetBytes((uint)(blob.Length + 8)));
            starts.Add(((int)o.Length, blob.Length));
            o.Write(blob);
        }
        var r = o.ToArray();
        for (int i = 0; i < w.Count; i++) { B.Put(r, w[i].Entry + 0x2C, (uint)starts[i].Item1); B.Put(r, w[i].Entry + 0x30, (uint)starts[i].Item2); }
        B.Put(r, w[k].Entry + 0x40, (uint)rate); B.Put(r, w[k].Entry + 0x44, (uint)samples); r[w[k].Entry + 0x4B] = (byte)channels;
        return r;
    }

    // ---- banner titles (hud.loc) and the plugin's track list --------------------------------------------------------------

    public const uint TitleHash0 = 0x0B1E1000;

    /// readable title of a game song from its sound name: CamelCase split, BLUR_trackN -> "Blur - Track N"
    public static string OriginalTitle(string wave)
    {
        var m = System.Text.RegularExpressions.Regex.Match(wave, @"^BLUR_track(\d+)$");
        if (m.Success) return "Blur - Track " + m.Groups[1].Value;
        return System.Text.RegularExpressions.Regex.Replace(wave, "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
    }

    /// the banner lines of a song: the title ("artist - title" from the tags, else the file name), then the artist when the title
    /// does not hold it already, then the album when it differs
    public static List<string> TrackLines(string path)
    {
        var tags = Tags.Read(path);
        tags.TryGetValue("title", out var title); tags.TryGetValue("artist", out var artist); tags.TryGetValue("album", out var album);
        title ??= ""; artist ??= ""; album ??= "";
        string head = title.Length > 0 && artist.Length > 0 && !title.Contains(" - ") ? $"{artist} - {title}" : title.Length > 0 ? title : Path.GetFileNameWithoutExtension(path);
        var o = new List<string> { head };
        if (artist.Length > 0 && !head.Contains(artist, StringComparison.OrdinalIgnoreCase)) o.Add(artist);
        if (album.Length > 0 && !album.Equals(title, StringComparison.OrdinalIgnoreCase) && !head.Contains(album, StringComparison.OrdinalIgnoreCase)) o.Add(album);
        return o;
    }

    static uint LineHash(int p, int i) => i == 0 ? TitleHash0 + (uint)p : TitleHash0 + 0x800 + 4 * (uint)p + (uint)i;

    /// the plugin from its template, its "local TRACKS = {}" line filled with { title hash, seconds, info hashes } per position
    public static string PluginLua(List<(List<string> Lines, double Seconds)> tracks)
    {
        using var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("musicctl.lua")!;
        string lua = new StreamReader(s, new UTF8Encoding(false)).ReadToEnd().Replace("\r\n", "\n");
        const string Line = "local TRACKS = {}";
        if (lua.Split(Line).Length != 2) throw new InvalidDataException("musicctl.lua: no 'local TRACKS = {}' line");
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        string list = string.Join(", ", tracks.Select((t, p) => "{ " + string.Join(", ",
            new[] { LineHash(p, 0).ToString(ci), t.Seconds.ToString("0.0", ci) }.Concat(Enumerable.Range(1, Math.Min(t.Lines.Count, 4) - 1).Select(i => LineHash(p, i).ToString(ci)))) + " }"));
        return lua.Replace(Line, "local TRACKS = { " + list + " }");
    }

    // ---- the build ----------------------------------------------------------------------------------------------------------

    public static string BankOut => Path.Combine(Paths.Work, "ingamemusic.baf");
    static string BankKeyOut => BankOut + ".key";
    public static string StreamingPak => Path.Combine(Paths.Game, "cache", "root_streaming.pak");
    public static string StreamingOriginal => Path.Combine(Paths.Base, "root_streaming.pak.original");
    // what the last install put in: next to the maps (Blur Map Builder\), NOT in base\ - base\ holds only the game's originals
    // (the robot's scratch copy links base\ to the real game's: a note kept there was deleted by a robot run, 2026-12-26)
    static string InstalledKey => Path.Combine(Paths.Data, "music_installed.key");
    /// what a build made (root pack files, banner texts, the plugin) and what the last install put in (for a build with the
    /// Music card off, and for CHANGED / NO CHANGE)
    static string OutDir => Path.Combine(Paths.Work, "music_out");
    static string InstalledDir => Path.Combine(Paths.Data, "music_installed");
    static string StateFile => Path.Combine(Paths.Data, "music_installed_state.txt");
    public const string FinalSubmixName = "\\audio\\dat\\finalsubmix.dat", FinalPerkSubmixName = "\\audio\\dat\\finalperksubmix.dat",
        IngameUiName = "\\audio\\ingameui.baf", MenuNsName = "\\audio\\menumusic_ns.baf", HudLoc = "gamedata/xt/loc/hud.loc";
    static readonly string[] RootNames = { ControllerName, FinalSubmixName, FinalPerkSubmixName, IngameUiName };
    static string OutFile(string dir, string name) => Path.Combine(dir, name.TrimStart('\\').Replace('\\', '_'));
    const string TitlesFile = "titles.txt", PluginFile = "musicctl.lua";

    /// the sound-effects mode: on (as the game), partial, off
    public static string EffectsMode(JObj m) => m.Str("effects") is { } e && EffectModes.Contains(e) ? e : "on";

    /// the music settings now: "" = the game's own music
    public static string State()
    {
        var m = Load(); var songs = AllWanted(m);
        return songs.Count == 0 ? "" : Key(songs) + "|" + (Originals(m) ? "with the game's" : "own only") + "|effects " + EffectsMode(m) + "|pack3" + MenuState(m);
    }
    public static bool HasInstalled => File.Exists(StateFile);
    public static bool Changed() { try { return !HasInstalled || File.ReadAllText(StateFile) != State(); } catch (Exception) { return true; } }

    /// the game's own streaming pack (the kept original once there is one)
    static string StreamingSource => File.Exists(StreamingOriginal) ? StreamingOriginal : StreamingPak;

    /// what the race music is made of (songs, order): the bank is made again only when it changes
    public static string Key(List<string> songs) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Version + "|" + Lufs + "|" + string.Join("|", songs.Select(FileKey)))));


    /// step 1 of a build (before the gamedata pack): makes everything the music needs into work\music_out\ - the controller,
    /// the two final-mix graphs and ingameui.baf for the root pack, the banner texts for hud.loc, the plugin - and the bank
    /// (work\ingamemusic.baf) for the install. update = false (the Music card unticked): the last install's files again
    public static void Make(Action<string> log, bool update = true)
    {
        _dir = null; _made = true;
        if (!update)
        {
            if (Directory.Exists(InstalledDir) && File.Exists(OutFile(InstalledDir, ControllerName))) { _dir = InstalledDir; log("race music: not ticked - the music of the last install stays"); }
            return;
        }
        try { if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true); } catch (IOException) { }
        var m = Load();
        foreach (var p in Chosen(m))
            if (LinkOf(m, p) is { } lf && !Directory.Exists(lf)) log($"race music: the folder of the playlist {p} is not there now, its songs are left out: {lf}");
        // the race's songs first, then the ones only the main menu plays (MenuMusic.cs)
        var songs = AllWanted(m);
        int raceSongs = Wanted(m).Count;
        var menuKeys = MenuWanted(m).Select(FileKey).ToHashSet();
        var menuWaves = new List<string>();
        if (songs.Count == 0)
        {
            try { File.Delete(BankOut); File.Delete(BankKeyOut); } catch (IOException) { }
            return;
        }
        if (!File.Exists(StreamingSource)) throw new FileNotFoundException("race music: the game file cache\\root_streaming.pak is missing");
        Jboa j, fs, fps; byte[] ingameui, menuNs;
        using (var root = new Pak(Paths.RootOriginal))
        {
            byte[] Rd(string n) => root.Read(n) ?? throw new FileNotFoundException("race music: no " + n + " in the game's root.pak");
            j = new Jboa(Rd(ControllerName)); fs = new Jboa(Rd(FinalSubmixName)); fps = new Jboa(Rd(FinalPerkSubmixName));
            ingameui = Rd(IngameUiName); menuNs = Rd(MenuNsName);
        }
        var originals = OriginalTracks(j);
        byte[] bank;
        using (var sp = new Pak(StreamingSource))
        {
            var e = sp.Find(BankName) ?? throw new FileNotFoundException("race music: no " + BankName + " in root_streaming.pak");
            bank = e.ZSize == e.Size ? sp.Stored(e).ToArray() : sp.Read(e)!;
        }
        var waves = Waves(bank);
        if (waves.Count != OriginalWaves)
            throw new InvalidDataException($"race music: cache\\root_streaming.pak has {waves.Count} music sounds, the game's own has {OriginalWaves} (another music tool changed it?): put the original game file back first");
        var bankSb = SoundBank.Read(bank.Length > 0x10000 ? bank[..0x10000] : bank);
        var used = new HashSet<string>(waves.Select(w => w.Name.ToLowerInvariant()));
        // the bank key file: line 1 = the key, then the songs that could not be read (left out, so the reuse leaves them out too),
        // then one line per song: its samples (the plugin needs each song's length)
        string key = Key(songs);
        var kf = File.Exists(BankOut) && File.Exists(BankKeyOut) ? File.ReadAllLines(BankKeyOut) : Array.Empty<string>();
        bool reuse = kf.Length > 0 && kf[0] == key;
        var skipped = reuse ? kf.Skip(1).ToHashSet() : new HashSet<string>();
        var add = new List<(string, byte[], int)>();
        var objs = new List<uint>();
        var info = new List<(List<string> Lines, double Seconds)>();
        var songWave = new List<(int Info, string Wave)>();                 // the songs' lengths: from the bank made, below
        if (Originals(m) && raceSongs > 0)
        {
            var names = j.NameList();
            foreach (var o in originals)
            {
                int s = j.Find(60, names[(int)o + 1]);
                string wave = j.NameAt(j.W[s + 3]);
                var w = bankSb.Waves.FirstOrDefault(x => x.Name == wave);
                objs.Add(o);
                info.Add((new List<string> { OriginalTitle(wave) }, w != null && w.Rate > 0 ? (double)w.Samples / w.Rate : 180.0));
            }
        }
        int k = 0, menuOnly = 0;
        foreach (var (song, si) in songs.Select((x, i) => (x, i)))
        {
            if (skipped.Contains(FileKey(song))) { log($"  left out (Windows can't read it): {Path.GetFileName(song)}"); continue; }
            if (!reuse)
            {
                try { var (d, n) = Encoded(song, log); add.Add((WaveName(song, used), d, n)); }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidCastException)
                {
                    log($"  left out (Windows can't read it: {e.Message}): {Path.GetFileName(song)}");
                    skipped.Add(FileKey(song)); continue;
                }
            }
            string name = reuse ? WaveName(song, used) : add[^1].Item1;
            if (menuKeys.Contains(FileKey(song))) menuWaves.Add(name);
            if (si >= raceSongs) { log($"  menu song: {Path.GetFileName(song)}"); menuOnly++; continue; }
            log($"  race song {OriginalSongs + k + 1}: {Path.GetFileName(song)}");
            objs.Add(AddTrack(j, (OriginalSongs + k).ToString("00"), name));
            songWave.Add((info.Count, name));
            info.Add((TrackLines(song), 0));
            k++;
        }
        if (k + menuOnly == 0)
        {
            log("race music: none of the chosen songs can be read - the game's own music stays");
            try { File.Delete(BankOut); File.Delete(BankKeyOut); } catch (IOException) { }
            return;
        }
        if (!reuse)
        {
            var nb = AddWaves(bank, add);
            Directory.CreateDirectory(Paths.Work);
            File.WriteAllBytes(BankOut + ".part", nb); File.Move(BankOut + ".part", BankOut, true);
            File.WriteAllLines(BankKeyOut, new[] { key }.Concat(skipped));
        }
        // the main menu's songs: the picked ones (with "the same songs as the race", the game's own race songs too when they are kept)
        if (menuWaves.Count > 0)
        {
            if (MenuPick(m) == MenuRace && Originals(m))
            {
                var names = j.NameList();
                menuWaves.AddRange(originals.Select(o => j.NameAt(j.W[j.Find(60, names[(int)o + 1]) + 3])));
            }
            MenuSongs(j, menuWaves.OrderBy(_ => Random.Shared.Next()).ToList());
            log($"menu music: {menuWaves.Count} songs, shuffled");
        }
        if (k == 0)
        {
            // only the menu has own songs: the race music, its effects and the plugin stay the game's
            Directory.CreateDirectory(OutDir);
            File.WriteAllBytes(OutFile(OutDir, ControllerName), j.Build());
            _dir = OutDir;
            log("race music: the game's own songs");
            return;
        }
        // each song's length = its samples in the bank that goes into the game (the plugin follows the songs by time)
        var lenOf = new Dictionary<string, int>();
        if (reuse)
        {
            using var bf = File.OpenRead(BankOut);
            var head = new byte[(int)Math.Min(bf.Length, 1 << 20)]; bf.ReadExactly(head);
            foreach (var w in SoundBank.Read(head).Waves) lenOf[w.Name] = w.Samples;
        }
        else foreach (var (n0, _, smp) in add) lenOf[n0] = smp;
        foreach (var (i, wv) in songWave)
        {
            int smp = lenOf.TryGetValue(wv, out int v) ? v : 0;
            if (smp <= 0) throw new InvalidDataException($"race music: no length for the song {wv} (the made music file does not match: delete work\\ingamemusic.baf and build again)");
            info[i] = (info[i].Lines, smp / 48000.0);
        }
        if (info.Any(t => t.Seconds <= 0)) throw new InvalidDataException("race music: a song with no length");
        // the shuffle (a new order at each build), the plugin's start points, the managed song ends
        // (BMB_MUSIC_ORDER = a fixed order, "3,0,2,1": for the tests)
        int[] perm = Environment.GetEnvironmentVariable("BMB_MUSIC_ORDER") is { Length: > 0 } fixedOrder ? fixedOrder.Split(',').Select(int.Parse).ToArray() : Enumerable.Range(0, objs.Count).OrderBy(_ => Random.Shared.Next()).ToArray();
        var (order, ids) = ShuffleLoop(j, objs, perm);
        if (!ShuffleSequence(j, 2 * order.Count).SequenceEqual(order.Concat(order))) throw new InvalidDataException("race music: the check of the shuffle failed");
        PositionStart(j, order.Count, ids);
        ForceStart(j, order.Count, ids);
        if (ManagedChain(j) < order.Count) throw new InvalidDataException("race music: some songs have no known end");
        var tracks = perm.Select(i => info[i]).ToList();
        string mode = EffectsMode(m);
        Effects(fs, fps, mode);
        Directory.CreateDirectory(OutDir);
        File.WriteAllBytes(OutFile(OutDir, ControllerName), j.Build());
        File.WriteAllBytes(OutFile(OutDir, FinalSubmixName), fs.Build());
        File.WriteAllBytes(OutFile(OutDir, FinalPerkSubmixName), fps.Build());
        File.WriteAllBytes(OutFile(OutDir, IngameUiName), KeySound(ingameui, menuNs));
        File.WriteAllLines(Path.Combine(OutDir, TitlesFile), tracks.SelectMany((t, p) => t.Lines.Select((text, i) => $"{LineHash(p, i):X8}\tBLURMUSIC_TRACK_{p}_{i}\t{text.Replace('\t', ' ').Replace('\n', ' ')}")), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(OutDir, PluginFile), PluginLua(tracks), new UTF8Encoding(false));
        _dir = OutDir;
        log($"race music: {objs.Count} songs ({k} yours{(Originals(m) ? $" + the game's {OriginalSongs}" : "")}), shuffled (a new order at each build), game effects on the sound: {mode}");
    }
    static string? _dir;
    static bool _made;
    /// the files of this build (Make ran in this process), else what the last install put in
    static string? Cur => _made ? _dir : File.Exists(OutFile(InstalledDir, ControllerName)) ? InstalledDir : null;

    /// normal Blur's cache\root.pak gets the same music files as REBORN's (the bank and the plugin are shared by both games):
    /// what the last install put in, or nothing (the game's own music)
    public static List<KeyValuePair<string, byte[]>> NormalFiles()
    {
        var o = new List<KeyValuePair<string, byte[]>>();
        if (!File.Exists(InstalledKey) || !File.Exists(OutFile(InstalledDir, ControllerName))) return o;
        foreach (var n in RootNames) if (File.Exists(OutFile(InstalledDir, n))) o.Add(new(n, File.ReadAllBytes(OutFile(InstalledDir, n))));
        return o;
    }

    /// the music's root pack files (controller, final-mix graphs, ingameui.baf with the next-track sound) of this build
    public static List<KeyValuePair<string, byte[]>> RootFiles()
    {
        var o = new List<KeyValuePair<string, byte[]>>();
        if (Cur is not { } d) return o;
        foreach (var n in RootNames) if (File.Exists(OutFile(d, n))) o.Add(new(n, File.ReadAllBytes(OutFile(d, n))));
        return o;
    }

    /// the banner texts for hud.loc (hash, key, text) of this build
    public static List<(uint, string, string)> HudTexts()
    {
        var o = new List<(uint, string, string)>();
        string f = Cur is { } d ? Path.Combine(d, TitlesFile) : "";
        if (!File.Exists(f)) return o;
        foreach (var l in File.ReadAllLines(f, Encoding.UTF8))
        {
            var p = l.Split('\t');
            if (p.Length == 3) o.Add((Convert.ToUInt32(p[0], 16), p[1], p[2]));
        }
        return o;
    }

    /// install step (before the root pack goes in: the controller names the new songs): cache\root_streaming.pak gets the
    /// build's bank, or the game's own again when the build has no own songs (patched only when it changes); the in-game plugin
    /// (next-track key, now-playing banner) goes into amax\plugins\musicctl, or out again
    public static void Install(Action<string> log)
    {
        InstallBank(log);
        InstallPlugin(log);
        Remember();
    }

    // ---- normal Blur's banner song names (opt-in): normal Blur.exe checks the signature of cache\gamedata.pak, so hud.loc can't
    // change inside it. The game reads loose files only for what is in no pack (Blur Music Pack does it the same way), so: the
    // player's ORIGINAL gamedata (base\gamedata.pak.original, never the build's) unpacked into <game>\gamedata\ with only
    // hud.loc given the song titles, and cache\gamedata.pak / .sig renamed *.bmb_off. Blur REBORN reads rebrn\gamedata.pak
    // (in a pack: the loose copy is not used). Off, or no music: the pack back first, then the folder removed.
    public static bool NormalNames(JObj m) => m.Truthy("normal_names");
    public const string OffExt = ".bmb_off";
    static string LooseDir => Path.Combine(Paths.Game, "gamedata");
    static string LooseMark => Path.Combine(LooseDir, "made_by_blur_map_builder.txt");
    static readonly string[] GdExts = { ".pak", ".sig" };
    public static bool NormalNamesNow => File.Exists(LooseMark) && File.Exists(Path.Combine(Paths.Cache, "gamedata.pak" + OffExt));

    /// normal Blur's song names on (wanted, and this build has titles) or off; called at every Build + install
    public static void InstallNormalNames(Action<string> log)
    {
        var titles = HudTexts();
        bool want = NormalNames(Load()) && titles.Count > 0;
        string pak = Path.Combine(Paths.Cache, "gamedata.pak");
        if (!want) { NormalNamesOff(log); return; }
        if (!File.Exists(Paths.GamedataOriginal)) { log("normal Blur song names: skipped (no copy of the game's gamedata.pak)"); return; }
        bool ours = File.Exists(LooseMark);
        if (!ours)
        {
            // someone else's loose gamedata or set-aside pack (Blur Music Pack, another mod): leave it alone
            if (Directory.Exists(LooseDir) || File.Exists(pak + ".off") || Directory.Exists(Path.Combine(Paths.Game, "Blur_Music_backup")))
            { log("normal Blur song names: skipped - another mod already changed normal Blur's gamedata (uninstall it first)"); return; }
            if (!File.Exists(pak)) { log("normal Blur song names: skipped (cache\\gamedata.pak is missing)"); return; }
            string tmp = LooseDir + ".bmb_tmp";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            int n = 0;
            using (var o = new Pak(Paths.GamedataOriginal))
                foreach (var e in o.Files)
                {
                    if (e.Offset == Pak.NoData) continue;
                    string rel = e.Name.TrimStart('\\');
                    if (!rel.StartsWith("gamedata\\", StringComparison.OrdinalIgnoreCase) || rel.Contains("..")) continue;
                    var d = o.Read(e);
                    if (d == null) continue;
                    string f = Path.Combine(tmp, rel["gamedata\\".Length..]);
                    Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                    File.WriteAllBytes(f, d); n++;
                }
            File.WriteAllText(Path.Combine(tmp, Path.GetFileName(LooseMark)), "Normal Blur's own gamedata (from Blur Map Builder\\base\\gamedata.pak.original), unpacked so its race music banner can show your song names.\r\n" +
                "cache\\gamedata.pak and gamedata.sig are renamed *.bmb_off meanwhile. Turn it off in the map builder (Music tab), then Build + install: all back as before.\r\n");
            Directory.Move(tmp, LooseDir);
            foreach (var x in GdExts) { string f = Path.Combine(Paths.Cache, "gamedata" + x); if (File.Exists(f)) File.Move(f, f + OffExt, true); }
            log($"normal Blur: song names in the banner ({n} game files unpacked into gamedata\\, cache\\gamedata.pak set aside as {OffExt})");
        }
        using (var o = new Pak(Paths.GamedataOriginal))
        {
            var hud = o.Read(HudLoc) ?? throw new InvalidDataException("the game's hud.loc was not found");
            File.WriteAllBytes(Path.Combine(LooseDir, "xt", "loc", "hud.loc"), Loc.Write(hud, titles, null));
        }
        if (ours) log("normal Blur: song names in the banner updated");
    }

    /// normal Blur's gamedata as the game had it: the pack back first, then our loose folder removed (only ours, by its mark)
    public static void NormalNamesOff(Action<string> log)
    {
        bool any = false;
        foreach (var x in GdExts)
        {
            string f = Path.Combine(Paths.Cache, "gamedata" + x);
            if (File.Exists(f + OffExt) && File.Exists(LooseMark)) { if (!File.Exists(f)) File.Move(f + OffExt, f); else File.Delete(f + OffExt); any = true; }
        }
        if (File.Exists(LooseMark) && File.Exists(Path.Combine(Paths.Cache, "gamedata.pak"))) { Directory.Delete(LooseDir, true); any = true; }
        if (any) log("normal Blur: its own cache\\gamedata.pak is back (no song names in its banner)");
    }

    static void Remember()
    {
        Directory.CreateDirectory(Paths.Data);
        try { if (Directory.Exists(InstalledDir)) Directory.Delete(InstalledDir, true); } catch (IOException) { }
        if (Cur == OutDir && Directory.Exists(OutDir) && File.Exists(BankOut))
        {
            Directory.CreateDirectory(InstalledDir);
            foreach (var f in Directory.GetFiles(OutDir)) File.Copy(f, Path.Combine(InstalledDir, Path.GetFileName(f)), true);
        }
        foreach (var old in new[] { "music_controller.installed.dat", "music_installed_state.txt", "music_installed.key" })      // older places (now next to the maps) try { File.Delete(Path.Combine(Paths.Base, old)); } catch (IOException) { }
        File.WriteAllText(StateFile, State());
    }

    static string PluginsDir => Path.Combine(Paths.Game, "amax", "plugins");
    const string Require = "require(\"musicctl.musicctl\"),";

    static void InstallPlugin(Action<string> log)
    {
        string lst = Path.Combine(PluginsDir, "plugins.lua"), dir = Path.Combine(PluginsDir, "musicctl"), dst = Path.Combine(dir, "musicctl.lua");
        string? src = Cur == OutDir && File.Exists(BankOut) ? Path.Combine(OutDir, PluginFile) : null;
        if (src != null && File.Exists(src))
        {
            if (!File.Exists(lst)) { log("race music: Amax not found (amax\\plugins\\plugins.lua) - no next-track key and no song banner"); return; }
            Directory.CreateDirectory(dir);
            var d = File.ReadAllBytes(src);
            if (!File.Exists(dst) || !File.ReadAllBytes(dst).AsSpan().SequenceEqual(d)) File.WriteAllBytes(dst, d);
            string s = new UTF8Encoding(false).GetString(File.ReadAllBytes(lst)).TrimStart('\uFEFF');
            if (!s.Contains(Require.TrimEnd(',')))
            {
                int i = s.LastIndexOf('}');
                string head = s[..i].TrimEnd();
                File.SetAttributes(lst, File.GetAttributes(lst) & ~FileAttributes.ReadOnly);
                File.WriteAllBytes(lst, new UTF8Encoding(false).GetBytes(head + (head.EndsWith(",") ? "\n" : ",\n") + "\t" + Require + "\n}\n"));
                log("race music: the next-track key and song banner plugin added to Amax (plugins.lua)");
            }
            log("race music: next track = L3 twice on a controller, or the 9 / 0 key; a banner shows each song");
        }
        else if (File.Exists(dst))
        {
            // no own songs: the plugin goes (its line in plugins.lua, its file and logs)
            if (File.Exists(lst))
            {
                string s = new UTF8Encoding(false).GetString(File.ReadAllBytes(lst));
                string nw = string.Join("\n", s.Replace("\r\n", "\n").Split('\n').Where(l => !l.Contains("musicctl.musicctl")));
                if (nw != s.Replace("\r\n", "\n")) { File.SetAttributes(lst, File.GetAttributes(lst) & ~FileAttributes.ReadOnly); File.WriteAllBytes(lst, new UTF8Encoding(false).GetBytes(nw)); }
            }
            foreach (var f in new[] { dst, Path.Combine(dir, "musicctl.log"), Path.Combine(dir, "musicctl.old.log") }) try { File.Delete(f); } catch (IOException) { }
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch (IOException) { }
            log("race music: the next-track plugin taken out of Amax");
        }
    }

    static void InstallBank(Action<string> log)
    {
        bool want = File.Exists(BankOut) && File.Exists(BankKeyOut);
        string have = File.Exists(InstalledKey) ? File.ReadAllText(InstalledKey) : "";
        if (!want)
        {
            // nothing noted as installed AND the bank the size of the game's own = nothing to undo (a lost note: the size tells)
            if (!File.Exists(StreamingOriginal) || (have.Length == 0 && InPak(StreamingPak) == InPak(StreamingOriginal))) return;
            log("race music: the game's own songs again (cache\\root_streaming.pak back to the original)");
            Replace(StreamingOriginal, StreamingPak);
            if (File.Exists(InstalledKey)) File.Delete(InstalledKey);
            return;
        }
        string key = File.ReadAllLines(BankKeyOut).FirstOrDefault() ?? "";
        if (key == have && File.Exists(StreamingPak) && InPak(StreamingPak) == new FileInfo(BankOut).Length) { log("race music: unchanged, already in the game"); return; }
        if (key == have) log("race music: the game's music file was put back by something else (Steam check?) - putting your songs in again");
        if (!File.Exists(StreamingOriginal))
        {
            // keep the game's own pack first (a real copy, once: a hard link would change with it if anything wrote into it)
            using (var sp = new Pak(StreamingPak))
            {
                var e = sp.Find(BankName);
                if (e == null || Waves(e.ZSize == e.Size ? sp.Stored(e).ToArray() : sp.Read(e)!).Count != OriginalWaves)
                    throw new InvalidDataException("race music: cache\\root_streaming.pak is not the game's original: put it back first");
            }
            Directory.CreateDirectory(Paths.Base);
            File.Copy(StreamingPak, StreamingOriginal + ".part", true);
            File.Move(StreamingOriginal + ".part", StreamingOriginal, true);
            log("race music: kept the game's own cache\\root_streaming.pak (base\\root_streaming.pak.original)");
        }
        log($"race music: putting your songs into cache\\root_streaming.pak ({new FileInfo(BankOut).Length >> 20} MB of music) ...");
        string tmp = StreamingPak + ".bmb_new";
        Pak.ReplaceFiles(StreamingOriginal, tmp, new[] { new KeyValuePair<string, byte[]>(BankName, File.ReadAllBytes(BankOut)) }, true, stored: true);
        File.Move(tmp, StreamingPak, true);
        File.WriteAllText(InstalledKey, key);
    }

    /// the size of the music bank in a streaming pack (-1: none)
    static long InPak(string pak)
    {
        try { using var p = new Pak(pak); return p.Find(BankName) is { } e ? e.Size : -1; }
        catch (Exception e) when (e is IOException or InvalidDataException) { return -1; }
    }

    static void Replace(string src, string dst)
    {
        string tmp = dst + ".bmb_new";
        File.Copy(src, tmp, true);
        File.Move(tmp, dst, true);
    }
}

/// title / artist / album of a song file: ID3v2 (2.3, 2.4) and ID3v1 tags of mp3 files; nothing for other kinds (the file name
/// is the title then)
public static class Tags
{
    public static Dictionary<string, string> Read(string path)
    {
        var o = new Dictionary<string, string>();
        try
        {
            using var f = File.OpenRead(path);
            var h = new byte[10];
            if (f.Read(h, 0, 10) == 10 && h[0] == 'I' && h[1] == 'D' && h[2] == '3' && h[3] is 3 or 4)
            {
                int size = (h[6] & 0x7F) << 21 | (h[7] & 0x7F) << 14 | (h[8] & 0x7F) << 7 | (h[9] & 0x7F);
                var b = new byte[Math.Min(size, 4 << 20)];
                int got = f.Read(b, 0, b.Length);
                int p = 0;
                if ((h[5] & 0x40) != 0 && got >= 4) p = h[3] == 4 ? Syncsafe(b, 0) : (int)(B32(b, 0) + 4);
                while (p + 10 <= got && b[p] != 0)
                {
                    string id = Encoding.ASCII.GetString(b, p, 4);
                    int fs = h[3] == 4 ? Syncsafe(b, p + 4) : (int)B32(b, p + 4);
                    if (fs <= 0 || p + 10 + fs > got) break;
                    string? key = id switch { "TIT2" => "title", "TPE1" => "artist", "TALB" => "album", _ => null };
                    if (key != null && !o.ContainsKey(key)) { string t = Text(b.AsSpan(p + 10, fs)); if (t.Length > 0) o[key] = t; }
                    p += 10 + fs;
                }
            }
            if (o.Count == 0 && f.Length > 128)
            {
                var t = new byte[128];
                f.Seek(-128, SeekOrigin.End); f.ReadExactly(t);
                if (t[0] == 'T' && t[1] == 'A' && t[2] == 'G')
                {
                    string S(int a, int n) => Encoding.Latin1.GetString(t, a, n).Split('\0')[0].Trim();
                    if (S(3, 30) is { Length: > 0 } ti) o["title"] = ti;
                    if (S(33, 30) is { Length: > 0 } ar) o["artist"] = ar;
                    if (S(63, 30) is { Length: > 0 } al) o["album"] = al;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return o;
    }

    static int Syncsafe(byte[] b, int p) => (b[p] & 0x7F) << 21 | (b[p + 1] & 0x7F) << 14 | (b[p + 2] & 0x7F) << 7 | (b[p + 3] & 0x7F);
    static uint B32(byte[] b, int p) => (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]);

    static string Text(ReadOnlySpan<byte> d)
    {
        if (d.Length < 2) return "";
        var body = d[1..];
        string s = d[0] switch
        {
            1 => body.Length >= 2 && body[0] == 0xFE ? Encoding.BigEndianUnicode.GetString(body[2..]) : Encoding.Unicode.GetString(body.Length >= 2 && body[0] == 0xFF ? body[2..] : body),
            2 => Encoding.BigEndianUnicode.GetString(body),
            3 => Encoding.UTF8.GetString(body),
            _ => Encoding.Latin1.GetString(body),
        };
        return s.Split('\0')[0].Trim();
    }
}
