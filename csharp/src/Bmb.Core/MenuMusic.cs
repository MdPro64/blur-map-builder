namespace Bmb.Core;

/// the main menu's music: own songs instead of the game's menu loops. The songs are the ones in the race music's bank (each song
/// is stored once), played by new sound objects of the game's music controller that go through the menu's own volume.
/// music.json "menu": "" = the game's own menu music, "=race" = the race music's songs, else the name of a playlist
public static partial class Music
{
    public const string MenuRace = "=race";
    const float MenuGain = -4f;             // dB: the game's menu loops are about 4 dB quieter than its race songs

    /// the choice as it can be used now ("" when the playlist is gone)
    public static string MenuPick(JObj m) => m.Str("menu") is { Length: > 0 } p && (p == MenuRace || LinkOf(m, p) != null || Directory.Exists(PlaylistDir(p))) ? p : "";

    /// the player's own songs for the menu, each file once
    public static List<string> MenuWanted(JObj m)
    {
        string p = MenuPick(m);
        if (p == "") return new();
        if (p == MenuRace) return Wanted(m);
        var seen = new HashSet<string>();
        return Songs(p).Where(f => seen.Add(FileKey(f))).ToList();
    }

    /// every own song the build puts into the music file: the race's, then the ones only the menu plays
    public static List<string> AllWanted(JObj m)
    {
        var o = Wanted(m); var seen = o.Select(FileKey).ToHashSet();
        foreach (var f in MenuWanted(m)) if (seen.Add(FileKey(f))) o.Add(f);
        return o;
    }

    /// the menu's part of State(): empty with the game's own menu music, so music installed before this existed is not "changed"
    static string MenuState(JObj m)
    {
        var w = MenuWanted(m);
        return w.Count == 0 ? "" : "|race " + Wanted(m).Count + "|menu " + (MenuPick(m) == MenuRace ? MenuRace : Key(w));
    }

    /// the menu plays these sounds of the race music's bank, one after another, in this order, then again; each start of the
    /// game begins at a random one. The title screen keeps the game's own loop until the player presses start
    public static void MenuSongs(Jboa j, IReadOnlyList<string> waves)
    {
        int n = waves.Count;
        if (n == 0) return;
        uint sel = ObjIndex(j, "MenuMusicSelector"), opening = ObjIndex(j, "MenuOpeningLoop"), playing = ObjIndex(j, "MenuMusicPlayingVariable");
        uint Add(params uint[] w) { j.W.AddRange(w); return j.Count++; }
        uint Script(string name, List<uint> code) { var w = new List<uint> { 189, j.Name(name), (uint)code.Count }; w.AddRange(code); return Add(w.ToArray()); }

        uint index = Add(20, j.Name("MenuSongIndex"), 0), started = Add(20, j.Name("MenuSongStarted"), 0);
        // the songs: like a race song, with the menu's volume (from the game's own menu jingle) and our script at the end
        var song = j.W.GetRange(j.Find(60, "InGameMusic22"), 14);
        uint vol = j.W[j.Find(60, "PressStartFill") + 10];
        if (song[2] != j.Name("InGameMusic") || song[13] != 0x10000 || vol != ObjIndex(j, "MenuMusicVolumeSmoothed")) throw Bad("a song object");
        uint first = j.Count, play = first + (uint)n, ended = play + 1, start = play + 2;
        for (int k = 0; k < n; k++)
        {
            var o = song.ToArray();
            o[1] = j.Name($"MenuSong{k:00}"); o[3] = j.Name(waves[k]); o[9] = F32(MenuGain); o[10] = vol; o[12] = ended;
            Add(o);
        }
        // play: the song at the index, the index one on
        var code = new List<uint>();
        for (int k = 0; k < n; k++) code.AddRange(new[] { 0x1317u, index << 16, F32(k), 0x1101u, (uint)(5 * n + 1 + 8 * k) });
        code.Add(0x1202);
        for (int k = 0; k < n; k++) code.AddRange(new[] { 0x1000u, (first + (uint)k) << 16, 0u, 0x1004u, F32((k + 1) % n), 0x1002u, index << 16, 0x1202u });
        Script("MenuSongPlayScript", code);
        // a song ended by itself: the next one, while the menu's music plays
        Script("MenuSongEndedScript", new() { 0x1317, playing << 16, F1, 0x1101, 6, 0x1202, 0x1200, play << 16, 0x1202 });
        // start: the first time a random place in the order (the game's menu selector draws it), then play
        int m = Math.Min(n, GroupMax);
        int s = j.Find(33, "MenuMusicSelector");
        if (j.W[s + 2] != FF || j.W[s + 3] != 0 || j.W[s + 4] != 4) throw Bad("the menu's selector");
        j.W.RemoveRange(s + 5, 8 * 4);
        j.W[s + 4] = (uint)m;
        j.W.InsertRange(s + 5, Enumerable.Range(0, m).SelectMany(k => new[] { FF, F32(k), FF, F1, FF, 0u, FF, F1 }));
        code = new() { 0x1317, started << 16, F1, 0x1101, 0, 0x1004, F1, 0x1002, started << 16, 0x1000, sel << 16, 0 };
        int body0 = code.Count + 5 * m + 3;
        for (int k = 0; k < m; k++) code.AddRange(new[] { 0x1317u, sel << 16, F32(k), 0x1101u, (uint)(body0 + 7 * k) });
        code[4] = (uint)code.Count;                                   // not the first time (or nothing drawn): just play
        code.AddRange(new[] { 0x1200u, play << 16, 0x1202u });
        for (int k = 0; k < m; k++) code.AddRange(new[] { 0x1004u, F32((long)k * n / m), 0x1002u, index << 16, 0x1200u, play << 16, 0x1202u });
        if (Script("MenuSongStartScript", code) != start) throw Bad("the menu's scripts");

        // the menu's mixer hears them too
        s = j.Find(73, "MusicMixer");
        int count = (int)(j.W[s + 6] >> 16), at = s + 7;
        var entry = Enumerable.Range(0, count).Select(i => j.W.GetRange(at + 17 * i, 17)).FirstOrDefault(e => e[16] == ((19u << 16) | opening)) ?? throw Bad("the menu's mixer");
        j.W[s + 6] = (uint)(count + n) << 16;
        j.W.InsertRange(at + 17 * count, Enumerable.Range(0, n).SelectMany(k => { var e = entry.ToArray(); e[16] = (19u << 16) | (first + (uint)k); return e; }));

        // the title screen no longer gets the game's own first loop ready
        var (ps, pc) = j.Code("PressStartPlayScript");
        int q = Step(pc, 0x1000, opening << 16, 2, "the title script");
        j.SetCode(ps, pc, Cut(pc, q, 3, Array.Empty<uint>()));
        // start pressed: the first song instead of the game's first loop
        var (sy, sc) = j.Code("SyncPointScript");
        q = Step(sc, 0x1000, opening << 16, 0, "the menu's first script");
        j.SetCode(sy, sc, Cut(sc, q, 3, new[] { 0x1200u, start << 16 }));
        // back in the menu after a race: the next song instead of the game's next loop
        var (ms, mc) = j.Code("MenuStartScript");
        q = Step(mc, 0x1000, sel << 16, 0, "the menu script");
        var nw = mc.Take(q).ToList(); nw.AddRange(new[] { 0x1200u, start << 16, 0x1202u });
        foreach (var (p, op) in ScriptOps(nw)) if (op == 0x1101 && nw[p + 1] > q) nw[p + 1] = (uint)(q + 2);
        j.SetCode(ms, mc, nw);
        // the menu's music stops: these too
        var (st, tc) = j.Code("MenuStopScript");
        if (tc[^1] != 0x1202 || ScriptOps(tc).Any(x => x.Op == 0x1101)) throw Bad("the menu's stop script");
        j.SetCode(st, tc, tc.Take(tc.Count - 1).Concat(Enumerable.Range(0, n).SelectMany(k => new[] { 0x1000u, (first + (uint)k) << 16, 1u })).Append(0x1202u).ToList());
    }

    /// the place of the one step `op a b` in a script
    static int Step(List<uint> code, uint op, uint a, uint b, string what)
    {
        var at = ScriptOps(code).Where(q => q.Op == op && code[q.P + 1] == a && code[q.P + 2] == b).Select(q => q.P).ToList();
        return at.Count == 1 ? at[0] : throw Bad(what);
    }

    /// `len` words at `at` replaced, the jumps behind them moved
    static List<uint> Cut(List<uint> code, int at, int len, uint[] by)
    {
        var o = code.Take(at).Concat(by).Concat(code.Skip(at + len)).ToList();
        foreach (var (p, op) in ScriptOps(o)) if (op == 0x1101 && o[p + 1] > at) o[p + 1] = (uint)(o[p + 1] + by.Length - len);
        return o;
    }
}
