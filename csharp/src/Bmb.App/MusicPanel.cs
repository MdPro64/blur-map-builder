using System.Drawing;
using System.Windows.Forms;
using Bmb.Core;

namespace Bmb.App;

/// "Music": your own songs in the race music (Blur REBORN). A playlist = a folder in maps\music\; tick the playlists to use,
/// Build + install puts their songs into the game (Music.cs). Based on Blur Music Pack by Ov3r-MAG1STR4L (with permission).
public sealed class MusicPanel : Panel
{
    readonly MainForm _f;
    readonly FlowLayoutPanel _lists;
    readonly ListBox _songs;
    readonly Label _songsHead, _sum; readonly Button _addBtn; readonly ComboBox _menu; readonly List<string> _menuKeys = new();
    CheckBox _originals = null!, _normalNames = null!;
    readonly List<RadioButton> _fx = new();
    string? _sel;                                  // the playlist whose songs are shown
    readonly List<string> _paths = new();          // the shown songs' files, in the list's order
    int _playing = -1;                             // the list row whose song plays (-1 = none)
    bool _loading;

    public MusicPanel(MainForm f)
    {
        _f = f; BackColor = Theme.Bg; AutoScroll = true; Padding = new Padding(24); Look.DarkScroll(this);
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Dock = DockStyle.Top };
        Controls.Add(col);
        col.Controls.Add(new Label { Text = "MUSIC", AutoSize = true, ForeColor = Theme.Head, Font = new Font("Segoe UI", 14f, FontStyle.Bold) });
        col.Controls.Add(Hint("Your own songs in the race music. A playlist is a folder of songs: tick the playlists you want, then Build + install. " +
                              "The songs play in a shuffled order (each once, then again; a new order at each Build + install), a banner shows the song when it starts, " +
                              "and you can skip to the next song in a race: L3 twice on a controller, or the 9 or 0 key (top row or number pad)."));

        col.Controls.Add(Head("🎮  In the game"));
        foreach (var (k, what) in new[]
        {
            ("9  or  0", "next song (top row or number pad; on a controller: press the left stick twice)"),
            ("8", "music off / on again (top row or number pad). On again starts the same song from its beginning"),
        })
        {
            var kr = Row();
            kr.Controls.Add(new Label { Text = k, AutoSize = false, Size = new Size(70, 24), TextAlign = ContentAlignment.MiddleCenter, BackColor = Theme.Panel2, ForeColor = Color.White, Font = Theme.Bold, Margin = new Padding(3, 2, 8, 2) });
            kr.Controls.Add(new Label { Text = what, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 6, 0, 0) });
            col.Controls.Add(kr);
        }
        col.Controls.Add(new Label { Text = "No music in the race? In the game open Options > Audio and set “Licensed Soundtrack” to On. When it is Off, the game plays no race music at all.",
                                     AutoSize = true, MaximumSize = new Size(900, 0), ForeColor = Theme.Warn, Margin = new Padding(3, 6, 0, 2) });

        col.Controls.Add(Head("🎵  Playlists"));
        var bar = Row();
        bar.Controls.Add(Theme.Btn("＋ New playlist", NewPlaylist, Theme.Blue));
        bar.Controls.Add(Look.Tip(Theme.Btn("📁 Use my own folder ...", UseFolder, Theme.Blue), "Play the songs of any folder on this PC (its subfolders too) where they are: nothing is copied"));
        bar.Controls.Add(Theme.Btn("📂 Open the music folder", () => OpenFolder(Music.Dir)));
        bar.Controls.Add(Theme.Btn("⟳ Refresh", Refresh2));
        col.Controls.Add(bar);
        _lists = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(0, 4, 0, 4) };
        col.Controls.Add(_lists);
        _originals = Theme.Check("Keep the game's own 23 race songs in the mix", true, v => Change(m => m["originals"] = v));
        col.Controls.Add(_originals);
        col.Controls.Add(Head("🏠  Main menu music"));
        col.Controls.Add(Hint("Your songs in the game's menus and lobbies too. They play one after another, shuffled. The title screen (press start) keeps the game's own music."));
        _menu = Theme.Combo(420); _menu.DropDownStyle = ComboBoxStyle.DropDownList; _menu.Margin = new Padding(3, 4, 3, 4);
        _menu.SelectedIndexChanged += (_, _) => { int i = _menu.SelectedIndex; if (!_loading && i >= 0) Change(m => m["menu"] = _menuKeys[i]); };
        col.Controls.Add(_menu);
        col.Controls.Add(Head("🏁  Normal Blur (Blur.exe)"));
        col.Controls.Add(Hint("Normal Blur plays the same race music. Its banner shows the song names only with this tick:"));
        _normalNames = Theme.Check("Normal Blur: show the song names in its banner too", false, v => Change(m => m["normal_names"] = v));
        _normalNames.Font = Theme.Bold; _normalNames.ForeColor = Theme.Text; _normalNames.Margin = new Padding(3, 4, 3, 2);
        col.Controls.Add(Look.Tip(_normalNames, "Normal Blur checks its game files, so the names can't go into them: the builder unpacks normal Blur's own gamedata into the game folder (gamedata\\) and sets cache\\gamedata.pak aside (renamed .bmb_off), the way Blur Music Pack does it"));
        col.Controls.Add(Hint("   Untick it and Build + install to put normal Blur's own gamedata.pak back exactly. While it is on, normal Blur does not check its game files (only the song names are changed)."));
        col.Controls.Add(Head("🔊  The game's effects on the sound"));
        col.Controls.Add(Hint("Power-ups, crashes, being wrecked and low health change the sound (muffled, quieter, bit-crushed ...)."));
        var fx = Row();
        foreach (var (mode, text) in new[] { ("on", "On (as the game)"), ("partial", "Partial (softer)"), ("off", "Off (no effect)") })
        {
            string md = mode;
            var rb = Theme.Radio(text, null, () => Change(mm => mm["effects"] = md));
            rb.Tag = mode; _fx.Add(rb); fx.Controls.Add(rb);
        }
        col.Controls.Add(fx);
        _sum = new Label { AutoSize = true, ForeColor = Theme.Good, Font = Theme.Bold, Margin = new Padding(0, 8, 0, 4) };
        col.Controls.Add(_sum);

        _songsHead = Head("Songs");
        col.Controls.Add(_songsHead);
        var sbar = Row();
        sbar.Controls.Add(_addBtn = Theme.Btn("＋ Add songs ...", AddSongs, Theme.Blue));
        sbar.Controls.Add(Theme.Btn("✕ Remove the song", RemoveSong));
        sbar.Controls.Add(Theme.Btn("📂 Open this playlist's folder", () => { if (_sel != null) OpenFolder(Music.LinkOf(_sel) ?? Music.PlaylistDir(_sel)); }));
        sbar.Controls.Add(Theme.Btn("✕ Delete the playlist", DeletePlaylist));
        col.Controls.Add(sbar);
        _songs = new ListBox { Width = 640, Height = 240, BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Ui, IntegralHeight = false, SelectionMode = SelectionMode.MultiExtended,
                               DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 24 };
        _songs.DrawItem += DrawSong;
        _songs.MouseDown += (_, e) => { int i = _songs.IndexFromPoint(e.Location); if (i >= 0 && e.X >= _songs.ClientSize.Width - PlayW) TogglePlay(i); };
        Look.Tip(_songs, "Play this song (click again to stop)");
        VisibleChanged += (_, _) => { if (!Visible) StopSong(); };
        HandleDestroyed += (_, _) => StopSong();
        col.Controls.Add(_songs);
        col.Controls.Add(Hint("Drag songs from Explorer onto the list, or ＋ Add songs. Songs: .mp3, .m4a, .wma, .wav, .flac (whatever Windows can play). Each song is made as loud as the game's own and changed into the game's sound format " +
                              "once, at the first Build + install after you add it (a few seconds per song); later builds reuse it."));

        col.Controls.Add(Head("ℹ  Good to know"));
        col.Controls.Add(Hint("• The songs go into the game's music file (cache\\root_streaming.pak). The first time, the builder keeps a copy of the game's own file " +
                              "(Blur Map Builder\\base\\root_streaming.pak.original), so untick every playlist, set the main menu music back to the game's own and Build + install to get the game's music back exactly."));
        col.Controls.Add(Hint("• Online, other players hear their own music: the songs are only on your PC."));
        col.Controls.Add(Hint("• The next-track key and the banner are a small Amax plugin (amax\\plugins\\musicctl), put in by Build + install and taken out again when no playlist is ticked."));
        col.Controls.Add(Hint("• Made from Blur Music Pack by Ov3r-MAG1STR4L (github.com/Ov3r-MAG1STR4L/blur-music-pack), used with the author's permission. Thank you!"));
        // songs dropped from Explorer onto the list go into the shown playlist
        _songs.AllowDrop = true;
        _songs.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _songs.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] fs) { if (_sel == null) NewPlaylist(); Add(fs); } };
    }

    // ---- listen to a song: the ▶ at the right end of its row (Windows' own player, MCI: whatever Windows can play)
    const int PlayW = 34;
    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int mciSendString(string command, System.Text.StringBuilder? ret, int retLen, IntPtr hwnd);

    void DrawSong(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Theme.Blue : Theme.Field)) e.Graphics.FillRectangle(bg, e.Bounds);
        var text = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - PlayW - 8, e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, _songs.Items[e.Index].ToString(), _songs.Font, text, Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        var btn = new Rectangle(e.Bounds.Right - PlayW, e.Bounds.Y + 2, PlayW - 4, e.Bounds.Height - 4);
        bool on = e.Index == _playing;
        using (var b = new SolidBrush(on ? Theme.Orange : ColorTranslator.FromHtml("#2a3a52"))) e.Graphics.FillRectangle(b, btn);
        TextRenderer.DrawText(e.Graphics, on ? "■" : "▶", _songs.Font, btn, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    void TogglePlay(int i)
    {
        bool same = i == _playing;
        StopSong();
        if (same || i >= _paths.Count) return;
        string file = _paths[i].Replace("\"", "");
        int err = mciSendString($"open \"{file}\" type mpegvideo alias bmbsong", null, 0, IntPtr.Zero);
        if (err == 0) err = mciSendString("play bmbsong", null, 0, IntPtr.Zero);
        if (err != 0) { mciSendString("close bmbsong", null, 0, IntPtr.Zero); _f.Say("Windows cannot play this song here (the game will still get it if Build + install can read it)", Theme.Warn); return; }
        _playing = i; _songs.Invalidate();
    }

    void StopSong()
    {
        if (_playing < 0) return;
        mciSendString("close bmbsong", null, 0, IntPtr.Zero);
        _playing = -1; _songs.Invalidate();
    }

    static Label Head(string t) => new() { Text = t, AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Margin = new Padding(0, 22, 0, 2) };
    static Label Hint(string t) => new() { Text = t, AutoSize = true, MaximumSize = new Size(900, 0), ForeColor = ColorTranslator.FromHtml("#9aa8b8"), Margin = new Padding(0, 2, 0, 4) };
    static Label Where(string t, Color c) => new() { Text = t, AutoSize = true, ForeColor = c, Font = Theme.Small, Margin = new Padding(0, 6, 0, 2) };
    static FlowLayoutPanel Row() => new() { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(0, 2, 0, 2) };

    void Change(Action<JObj> fn)
    {
        if (_loading) return;
        var m = Music.Load(); fn(m); Music.Save(m);
        ShowSum();
        _f.Say("Saved. Build + install to put the music into Blur REBORN", Theme.Good);
    }

    void OpenFolder(string d)
    {
        try { Directory.CreateDirectory(d); System.Diagnostics.Process.Start("explorer.exe", "\"" + d + "\""); }
        catch (Exception e) { _f.Say("Could not open the folder: " + e.Message, Theme.Bad); }
    }

    public void Refresh2()
    {
        _loading = true;
        var m = Music.Load();
        var chosen = Music.Chosen(m);
        _lists.SuspendLayout();
        foreach (Control c in _lists.Controls.Cast<Control>().ToList()) c.Dispose();
        var lists = Music.Playlists();
        if (_sel == null || !lists.Contains(_sel)) _sel = lists.FirstOrDefault();
        if (lists.Count == 0)
            _lists.Controls.Add(Hint("No playlist yet: press ＋ New playlist, or make folders of songs in the music folder."));
        foreach (var name in lists)
        {
            var songs = Music.Songs(name);
            long bytes = songs.Sum(s => new FileInfo(s).Length);
            var row = new Panel { Width = 640, Height = 34, BackColor = name == _sel ? Theme.GlassHi : Theme.Panel2, Margin = new Padding(0, 2, 0, 2), Cursor = Cursors.Hand, Tag = name };
            var cb = new CheckBox { Checked = chosen.Contains(name), AutoSize = true, Location = new Point(8, 8), BackColor = Color.Transparent, ForeColor = Theme.Text };
            string nm = name;
            cb.CheckedChanged += (_, _) => Change(mm =>
            {
                var l = Music.Chosen(mm);
                if (cb.Checked) { if (!l.Contains(nm)) l.Add(nm); } else l.Remove(nm);
                mm["playlists"] = l.Cast<object?>().ToList();
            });
            var lb = new Label { Text = name, AutoSize = true, Location = new Point(32, 8), ForeColor = Color.White, Font = Theme.Bold, BackColor = Color.Transparent };
            string? link = Music.LinkOf(name);
            if (link != null) Look.Tip(lb, link);
            var info = new Label { Text = link != null && !Directory.Exists(link) ? "folder not found" : (link != null ? "📁  " : "") + $"{songs.Count} song{(songs.Count == 1 ? "" : "s")}  ·  {bytes / 1048576.0:0} MB", AutoSize = true, Location = new Point(360, 9), ForeColor = ColorTranslator.FromHtml("#9aa8b8"), BackColor = Color.Transparent };
            void Pick(object? _, EventArgs __) { _sel = nm; Refresh2(); }
            row.Click += Pick; lb.Click += Pick; info.Click += Pick;
            row.Controls.Add(cb); row.Controls.Add(lb); row.Controls.Add(info);
            _lists.Controls.Add(row);
        }
        _lists.ResumeLayout();
        _originals.Checked = Music.Originals(m);
        _menu.Items.Clear(); _menuKeys.Clear();
        void MenuItem(string key, string text) { _menuKeys.Add(key); _menu.Items.Add(Lang.T(text)); }
        MenuItem("", "The game's own menu music"); MenuItem(Music.MenuRace, "The same songs as the race music");
        foreach (var name in lists) MenuItem(name, $"Playlist “{name}”");
        _menu.SelectedIndex = Math.Max(0, _menuKeys.IndexOf(Music.MenuPick(m)));
        _normalNames.Checked = Music.NormalNames(m);
        foreach (var rb in _fx) rb.Checked = (string)rb.Tag! == Music.EffectsMode(m);
        StopSong();
        _songs.Items.Clear(); _paths.Clear();
        _addBtn.Visible = _sel == null || Music.LinkOf(_sel) == null;       // a folder of the player's own: songs are put into that folder itself
        _songsHead.Text = _sel == null ? "Songs" : $"Songs in “{_sel}”";
        if (_sel != null) foreach (var s in Music.Songs(_sel)) { _songs.Items.Add(Path.GetFileName(s)); _paths.Add(s); }
        if (_sel != null && Music.LinkOf(_sel) is { } lk) _songsHead.Text += "  ·  " + lk;
        _loading = false;
        ShowSum();
    }

    void ShowSum()
    {
        var m = Music.Load();
        // (the build leaves out songs that are there twice by their content; here the name and the size are enough, so big folders stay quick)
        var own = Music.Chosen(m).SelectMany(Music.Songs).DistinctBy(f => (Path.GetFileName(f).ToLowerInvariant(), new FileInfo(f).Length)).ToList();
        bool orig = Music.Originals(m);
        string pick = Music.MenuPick(m);
        int all = pick is "" or Music.MenuRace ? own.Count : own.Concat(Music.Songs(pick)).DistinctBy(f => (Path.GetFileName(f).ToLowerInvariant(), new FileInfo(f).Length)).Count();
        const string TooMany = ". That may be too many: the game's music file has room for about 180 songs";
        if (own.Count == 0) { _sum.Text = "The race music: the game's own 23 songs (no playlist ticked)" + (all > Music.FolderMax ? TooMany : ""); _sum.ForeColor = all > Music.FolderMax ? Theme.Warn : ColorTranslator.FromHtml("#9aa8b8"); return; }
        int n = own.Count + (orig ? Music.OriginalSongs : 0);
        _sum.Text = $"The race music after Build + install: {n} songs ({own.Count} yours{(orig ? " + the game's 23" : "")}), shuffled";
        _sum.ForeColor = Theme.Good;
        if (all > Music.FolderMax) { _sum.Text += TooMany; _sum.ForeColor = Theme.Warn; }
    }

    /// a playlist that plays a folder where it is
    void UseFolder()
    {
        string? dir = _f.PickFolder("Choose the folder with your songs");
        if (dir == null) return;
        if (Path.GetFullPath(dir).StartsWith(Path.GetFullPath(Music.Dir), StringComparison.OrdinalIgnoreCase)) { _f.Say("The songs in the builder's own music folder are playlists already", Theme.Warn); return; }
        var found = Music.SongsIn(dir, Music.FolderMax + 1);
        if (found.Count == 0) { _f.Say("No songs in that folder (.mp3, .m4a, .wma, .wav, .flac)", Theme.Warn); return; }
        if (found.Count > Music.FolderMax) { _f.Msg("Use my own folder", $"There are more than {Music.FolderMax} songs in that folder and its subfolders. The game has no room for that many: choose a smaller folder."); return; }
        var taken = Music.Playlists().ToHashSet(StringComparer.OrdinalIgnoreCase);
        string bas = new DirectoryInfo(dir).Name.Trim('\\', ':', ' '); if (bas.Length == 0) bas = "My folder";
        string name = bas; for (int k = 2; taken.Contains(name); k++) name = $"{bas} ({k})";
        var m = Music.Load(); Music.Link(m, name, dir);
        var l = Music.Chosen(m); l.Add(name); m["playlists"] = l.Cast<object?>().ToList(); Music.Save(m);
        _sel = name; Refresh2();
        _f.Say($"Playlist “{name}” plays the {found.Count} song(s) of that folder (ticked). Build + install to hear them", Theme.Good);
    }

    /// songs can't be put into a folder of the player's own from here
    bool Linked()
    {
        if (_sel == null || Music.LinkOf(_sel) == null) return false;
        _f.Say("This playlist plays your own folder: put the songs into that folder, then press ⟳ Refresh", Theme.Warn); return true;
    }

    void NewPlaylist()
    {
        string? n = _f.Ask("New playlist", "Name of the playlist:", "My songs");
        if (string.IsNullOrWhiteSpace(n)) return;
        n = new string(n.Trim().Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim('.', ' ');
        if (n.Length == 0) { _f.Say("That name can't be a folder name", Theme.Bad); return; }
        string d = Music.PlaylistDir(n);
        if (Directory.Exists(d)) { _f.Say($"There is a playlist “{n}” already", Theme.Warn); _sel = n; Refresh2(); return; }
        Directory.CreateDirectory(d);
        _sel = n;
        var m = Music.Load(); var l = Music.Chosen(m); l.Add(n); m["playlists"] = l.Cast<object?>().ToList(); Music.Save(m);
        Refresh2();
        _f.Say($"Playlist “{n}” made (ticked). Now ＋ Add songs ...", Theme.Good);
    }

    void AddSongs()
    {
        if (_sel == null) { NewPlaylist(); if (_sel == null) return; }
        if (Linked()) return;
        var files = _f.PickFiles($"Songs for the playlist “{_sel}”", "Songs|" + string.Join(";", Music.Ext.Select(e => "*" + e)) + "|All files|*.*");
        if (files == null || files.Length == 0) return;
        Add(files);
    }

    public void Add(IEnumerable<string> files)
    {
        if (_sel == null || Linked()) return;
        string d = Music.PlaylistDir(_sel);
        Directory.CreateDirectory(d);
        int n = 0; var bad = new List<string>();
        foreach (var src in files)
        {
            if (!Music.Ext.Contains(Path.GetExtension(src).ToLowerInvariant())) { bad.Add(Path.GetFileName(src)); continue; }
            string dst = Path.Combine(d, Path.GetFileName(src));
            if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) continue;
            for (int k = 2; File.Exists(dst); k++) dst = Path.Combine(d, Path.GetFileNameWithoutExtension(src) + $" ({k})" + Path.GetExtension(src));
            try
            {
                Mp3.ReadAll(src, 1);                       // Windows can read it? (one second is enough to know)
                File.Copy(src, dst); n++;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { bad.Add(Path.GetFileName(src)); }
        }
        Refresh2();
        string msg = $"{n} song{(n == 1 ? "" : "s")} added to “{_sel}”" + (bad.Count > 0 ? $"; can't use: {string.Join(", ", bad.Take(3))}{(bad.Count > 3 ? " ..." : "")}" : "") + ". Build + install to hear them";
        _f.Say(msg, bad.Count > 0 ? Theme.Warn : Theme.Good);
    }

    void RemoveSong()
    {
        if (_sel == null || _songs.SelectedItems.Count == 0) { _f.Say("Click a song in the list first", Theme.Warn); return; }
        if (Music.LinkOf(_sel) != null)
        {
            var files = _songs.SelectedIndices.Cast<int>().Select(i => _paths[i]).ToList();
            var m = Music.Load(); Music.LeaveOut(m, _sel, files); Music.Save(m);
            Refresh2();
            _f.Say($"{files.Count} song(s) taken out of the playlist. The files stay in your folder", Theme.Good);
            return;
        }
        var names = _songs.SelectedItems.Cast<string>().ToList();
        foreach (var nm in names) ToBin(Path.Combine(Music.PlaylistDir(_sel), nm));
        Refresh2();
        _f.Say($"{names.Count} song{(names.Count == 1 ? "" : "s")} moved to the Recycle Bin", Theme.Good);
    }

    void DeletePlaylist()
    {
        if (_sel == null) return;
        if (Music.LinkOf(_sel) != null)
        {
            string nm = _sel; var mm = Music.Load(); Music.Unlink(mm, nm); Music.Save(mm);
            _sel = null; Refresh2();
            _f.Say($"Playlist “{nm}” removed. Your folder and its songs are untouched", Theme.Good);
            return;
        }
        if (_f.Msg("Delete the playlist", $"Move the playlist “{_sel}” and its {Music.Songs(_sel).Count} song(s) to the Recycle Bin?", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        string d = Music.PlaylistDir(_sel), gone = _sel;
        try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(d, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { _f.Say("Could not delete it: " + e.Message, Theme.Bad); return; }
        var m = Music.Load(); var l = (m.Arr("playlists") ?? new()).OfType<string>().Where(x => x != gone).ToList(); m["playlists"] = l.Cast<object?>().ToList(); Music.Save(m);
        _sel = null;
        Refresh2();
        _f.Say($"Playlist “{gone}” moved to the Recycle Bin. Build + install to take its songs out of the game", Theme.Good);
    }

    static void ToBin(string path)
    {
        try { if (File.Exists(path)) Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException) { }
    }
}
