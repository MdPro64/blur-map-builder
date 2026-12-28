using System.Drawing;
using System.Windows.Forms;
using Bmb.Core;

namespace Bmb.App;

/// Files dropped from Explorer anywhere on the program (what the Share tab imports: .blurmap, .blurcar, .blurskin,
/// .blurpowerups, and 3D models: .glb as a car body, wheels or a map object): a window lists what is in them and what would be replaced; nothing is written before Import is pressed.
public sealed partial class MainForm
{
    sealed class DropItem
    {
        public string Path = "", Kind = "", Title = "", Note = "";
        public bool Warn;                         // something of the player's would be replaced
        public string? Bad;                       // can't be imported: why
        public CheckBox? On; public ComboBox? Mine;
        public int Use; public List<(int Use, string Text)> Uses = new();        // a .glb: what it can become, and the choice
        public bool KeepMine => Mine is { SelectedIndex: 1 };
    }

    static readonly string[] DropExt = { Share.Ext, Packs.CarExt, Packs.SkinExt, Packs.IconExt, ".glb" };
    const int GlbNewCar = 0, GlbBody = 1, GlbWheels = 2, GlbObject = 3;
    static bool CanDrop(IDataObject? d) => d?.GetData(DataFormats.FileDrop) is string[] fs && fs.Any(f => DropExt.Contains(Path.GetExtension(f).ToLowerInvariant()));

    void DropSetup()
    {
        AllowDrop = true;
        DragEnter += (_, e) => e.Effect = !Building && CanDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        DragDrop += (_, e) =>
        {
            if (Building || e.Data?.GetData(DataFormats.FileDrop) is not string[] fs) return;
            BeginInvoke(() => { Activate(); DropImport(fs); });      // after the drop: Explorer waits until it is over
        };
    }

    DropItem DropLook(string path)
    {
        var it = new DropItem { Path = path, Kind = Path.GetExtension(path).ToLowerInvariant(), Title = Path.GetFileName(path) };
        try
        {
            if (it.Kind == Share.Ext)
            {
                var f = Share.Read(path);
                string name = f.Map.Str("name") ?? f.Info.Str("name") ?? "map";
                it.Title = $"Map: {name}";
                it.Note = D.World.Objs("locations").SelectMany(l => l.Objs("maps")).Any(q => q.Str("name") == name)
                    ? "You have a map with this name: this one is added as a copy, yours stays" : "Added as a new map";
            }
            else if (it.Kind == Packs.CarExt)
            {
                var car = Packs.PeekCar(path);
                string name = car.Str("name") ?? "car";
                it.Title = $"Car: {name}";
                it.Note = D.World.Objs("cars").Any(c => c.Str("name") == name) ? "You have a car with this name: this one is added as a copy, yours stays" : "Added as a new car";
            }
            else if (it.Kind == Packs.SkinExt)
            {
                var (car, n, mine) = Packs.PeekSkins(path);
                it.Title = $"Skins: {Skins.Nice(car)}"; it.Warn = mine > 0;
                it.Note = mine > 0 ? $"{n} picture(s). It would REPLACE {mine} of your own pictures on this car" : $"{n} picture(s), nothing of yours is replaced";
            }
            else if (it.Kind == Packs.IconExt)
            {
                var (names, mine) = Packs.PeekIcons(path);
                it.Title = "Power-up icons: " + string.Join(", ", names); it.Warn = mine > 0;
                it.Note = mine > 0 ? $"It would REPLACE your own picture of {mine} power-up(s)" : "Nothing of yours is replaced";
            }
            else if (it.Kind == ".glb") GlbLook(it);
            else it.Bad = "not a file the map builder can import (.blurmap, .blurcar, .blurskin, .blurpowerups, .glb)";
        }
        catch (Exception e) when (e is ImportProblem or IOException or UnauthorizedAccessException or FormatException or InvalidCastException or InvalidDataException) { it.Bad = e.Message; }
        return it;
    }

    /// a 3D model can become several things: the likely one (by its size and the open tab) is picked, the player can change it
    void GlbLook(DropItem it)
    {
        it.Title = $"3D model: {Path.GetFileName(it.Path)}";
        var (parts, lo, hi) = ModelImport.GameSpace(ModelImport.ReadGlb(it.Path));
        double w = hi[0] - lo[0], h = hi[1] - lo[1], l = hi[2] - lo[2];
        it.Note = $"{parts.Sum(p => p.Tri.Length / 3)} triangles, {w:0.0} x {l:0.0} x {h:0.0} m (wide x long x high)";
        double min = Math.Min(w, Math.Min(h, l)), max = Math.Max(w, Math.Max(h, l)), mid = w + h + l - min - max, wide = Math.Min(w, l), len = Math.Max(w, l);
        bool wheel = max < 1.3 && mid > 0.9 * max && min < 0.8 * max, carLike = len is > 2.5 and < 8 && wide is > 1.2 and < 3.2 && h is > 0.7 and < 3.5;
        string? car = _car.Car()?.Str("name");
        it.Uses.Add((GlbNewCar, Lang.T("A new custom car with this body")));
        if (car != null) { it.Uses.Add((GlbBody, Lang.T($"The body of my car “{car}”"))); it.Uses.Add((GlbWheels, Lang.T($"The wheels of my car “{car}” (all four)"))); }
        it.Uses.Add((GlbObject, Lang.T("An object for the map (3D tab)")));
        it.Use = wheel && car != null ? GlbWheels : carLike || (Mode == "car" && !wheel) ? GlbNewCar : GlbObject;
    }

    bool GlbImport(DropItem it)
    {
        SetMode(it.Use == GlbObject ? "3d" : "car");
        Say($"Reading the 3D model {Path.GetFileName(it.Path)}: a big one takes some seconds"); Update(); Cursor.Current = Cursors.WaitCursor;
        return it.Use == GlbObject ? V3.ImportModel(it.Path) : it.Use == GlbWheels ? _car.ImportWheel("all", it.Path) : _car.ImportBody(it.Path, it.Use == GlbNewCar);
    }

    public void DropImport(string[] files)
    {
        var items = files.Distinct(StringComparer.OrdinalIgnoreCase).Take(30).Select(DropLook).ToList();
        if (items.Count == 0) return;
        using var f = new Form { Text = "Import", BackColor = Theme.Panel, ForeColor = Theme.Text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent,
                                 FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, Padding = new Padding(16) };
        Look.Dress(f);
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Panel, Location = new Point(16, 12) };
        f.Controls.Add(col);
        col.Controls.Add(new Label { Text = "Import this into the map builder?", AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 8) });
        var list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, AutoSize = true, MaximumSize = new Size(640, 440), BackColor = Theme.Panel };
        Look.DarkScroll(list);
        foreach (var it in items)
        {
            it.On = Theme.Check(it.Title, it.Bad == null, _ => { }); it.On.Font = Theme.Bold; it.On.MaximumSize = new Size(600, 0); if (it.Bad != null) { it.On.AutoCheck = false; it.On.TabStop = false; it.On.ForeColor = ColorTranslator.FromHtml("#9aa8b8"); }
            list.Controls.Add(it.On);
            list.Controls.Add(new Label { Text = it.Bad != null ? Lang.T("Can't import: " + Lang.T(it.Bad)) : it.Note, AutoSize = true, MaximumSize = new Size(590, 0), Margin = new Padding(24, 0, 3, 4),
                                          ForeColor = it.Bad != null ? Theme.Bad : it.Warn ? Theme.Warn : ColorTranslator.FromHtml("#9aa8b8") });
            if (it.Bad == null && it.Uses.Count > 0)
            {
                var use = Theme.Combo(430); use.Margin = new Padding(24, 0, 3, 8);
                use.Items.AddRange(it.Uses.Select(u => (object)u.Text).ToArray()); use.SelectedIndex = it.Uses.FindIndex(u => u.Use == it.Use);
                use.SelectedIndexChanged += (_, _) => it.Use = it.Uses[use.SelectedIndex].Use;
                list.Controls.Add(use);
            }
            if (it.Warn)
            {
                it.Mine = Theme.Combo(330); it.Mine.Margin = new Padding(24, 0, 3, 8);
                it.Mine.Items.AddRange(new object[] { Lang.T("Replace mine"), Lang.T("Keep mine, add only what I don't have") }); it.Mine.SelectedIndex = 1;
                list.Controls.Add(it.Mine);
            }
        }
        col.Controls.Add(list);
        var row = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Panel, Margin = new Padding(0, 12, 0, 0) };
        var yes = Theme.Btn("⇩ Import", () => { }, Theme.Orange); yes.DialogResult = DialogResult.OK; yes.Enabled = items.Any(i => i.Bad == null);
        var no = Theme.Btn("Don't import", () => { }); no.DialogResult = DialogResult.Cancel;
        row.Controls.Add(yes); row.Controls.Add(no); col.Controls.Add(row);
        f.AcceptButton = yes; f.CancelButton = no;
        if (DropShown != null) DropShown(f);                    // the robot test looks at the window, then goes on as if Import was pressed
        else if (f.ShowDialog(this) != DialogResult.OK) { Say("Nothing imported"); return; }
        var said = new List<string>(); int done = 0;
        foreach (var it in items.Where(i => i.Bad == null && i.On!.Checked))
        {
            bool ok = it.Kind == ".glb" ? GlbImport(it) : it.Kind == Share.Ext ? ImportMap(it.Path) : it.Kind == Packs.CarExt ? _share.ImportCar(it.Path)
                : it.Kind == Packs.SkinExt ? _share.ImportSkins(it.Path, it.KeepMine) : _share.ImportIcons(it.Path, it.KeepMine);
            if (ok) done++; else said.Add(it.Title);
        }
        if (items.Count > 1 || done == 0)
            Say(said.Count > 0 ? $"Imported {done}, not imported: {string.Join(", ", said)}" : $"Imported {done} file(s). Build + install to have them in the game", said.Count > 0 ? Theme.Warn : Theme.Good);
        SetMode(Mode);
    }
    public Action<Form>? DropShown;
}
