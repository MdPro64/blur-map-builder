// The Settings tab of test v2: the layout of the whole window, the window arrangement, the language, updates, the keys.
using System.Drawing.Drawing2D;
using Bmb.Core;

namespace Bmb.App;

/// a choice card: a title, a short line under it, orange outline when it is the one in use
public sealed class V2LayoutCard : Control
{
    public string Title = "", Desc = "";
    public bool Selected;
    bool _hot;
    public V2LayoutCard(string title, string desc, Action click)
    {
        Title = title; Desc = desc; Size = new Size(210, 92); Margin = new Padding(0, 0, 12, 12); Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Click += (_, _) => click();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? Theme.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Look.RoundPath(new RectangleF(1, 1, Width - 2.5f, Height - 2.5f), 12))
        {
            using var b = new SolidBrush(_hot ? Theme.GlassHi : Theme.Panel2); g.FillPath(b, p);
            using var pen = new Pen(Selected ? Theme.Orange : Theme.Glass, Selected ? 2.5f : 1f); g.DrawPath(pen, p);
        }
        TextRenderer.DrawText(g, Lang.T(Title), new Font("Segoe UI Semibold", 11.5f), new Rectangle(14, 10, Width - 40, 24), Selected ? Theme.Orange : Color.White, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Lang.T(Desc), Theme.Ui, new Rectangle(14, 38, Width - 28, Height - 44), Color.FromArgb(160, 182, 208), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        if (Selected) TextRenderer.DrawText(g, "✔", Theme.Bold, new Rectangle(Width - 30, 8, 22, 22), Theme.Orange, TextFormatFlags.NoPadding);
    }
    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
}

public sealed partial class MainForm
{
    Panel? _settingsPage;
    readonly List<(string Key, V2LayoutCard Card)> _setCards = new();
    Button? _setEn, _setRu;

    Panel V2BuildSettings()
    {
        var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, AutoScroll = true, Padding = new Padding(30, 24, 30, 24), Visible = false };
        var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Dock = DockStyle.Top };
        page.Controls.Add(col);
        Label Head(string t) => new() { Text = t, AutoSize = true, UseMnemonic = false, ForeColor = Theme.Head, Font = new Font("Segoe UI Semibold", 12.5f), Margin = new Padding(0, 22, 0, 4) };
        Label Hint(string t) => new() { Text = t, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(820, 0), ForeColor = Color.FromArgb(160, 182, 208), Font = Theme.Ui, Margin = new Padding(0, 0, 0, 8) };
        FlowLayoutPanel Row() => new() { AutoSize = true, WrapContents = true, BackColor = Theme.Bg, MaximumSize = new Size(900, 0), Margin = new Padding(0) };

        col.Controls.Add(new Label { Text = "SETTINGS", AutoSize = true, ForeColor = Theme.Head, Font = new Font("Segoe UI", 14f, FontStyle.Bold) });

        col.Controls.Add(Head(Lang.Ru ? "Вид окна" : "Layout"));
        col.Controls.Add(Hint("How the whole window looks. Your maps are not touched. Pick one, it is kept for the next start."));
        var cards = Row();
        foreach (var (key, name, desc, act) in new (string, string, string, Action)[]
        {
            ("simple", "Simple", "Round icons at the left and only the main tools", () => SetSimple(true)),
            ("advanced", Lang.Ru ? "Полный" : "Advanced", "Every option on one screen, the classic look", () => SetSimple(false)),
            ("v1", "Test v1", "New 2D tab: key chips, folding cards, hint strip", () => SetTestV1(true)),
            ("v2", "Test v2", "Icon rail and windows you can drag, dock, minimise", () => SetTestV2(true)),
        })
        {
            var c = new V2LayoutCard(name, desc, act); _setCards.Add((key, c)); cards.Controls.Add(c);
        }
        col.Controls.Add(cards);

        col.Controls.Add(Head("Windows"));
        col.Controls.Add(Hint("In test v2 the panels (Maps, Properties, Checks) are windows. Drag a title to move it, drop it on another window to join it, ✕ closes it."));
        var wr = Row();
        foreach (var n in V2Presets) { string nn = n; wr.Controls.Add(Theme.Btn(nn, () => { V2Preset(nn); Say($"Windows: {Lang.T(nn)}"); })); }
        wr.Controls.Add(Theme.Btn("Save this arrangement as...", V2SaveNamed));
        wr.Controls.Add(Theme.Btn("Reset windows", V2ResetWindows));
        wr.Controls.Add(Theme.Btn("Hide or show all windows   (F4)", V2ToggleFocus));
        col.Controls.Add(wr);

        col.Controls.Add(Head("Language"));
        var lr = Row();
        _setEn = Theme.Btn("English", () => { _langBox.SelectedIndex = 0; LanguageChanged(); });
        _setRu = Theme.Btn("Русский", () => { _langBox.SelectedIndex = 1; LanguageChanged(); });
        lr.Controls.Add(_setEn); lr.Controls.Add(_setRu);
        col.Controls.Add(lr);
        col.Controls.Add(Hint("The program restarts to change the language."));

        col.Controls.Add(Head("Updates"));
        var ur = Row();
        ur.Controls.Add(Theme.Btn("⟳  Check for updates", () => CheckUpdates(false)));
        ur.Controls.Add(Theme.Btn("⚙  Where updates come from...", UpdateSource));
        col.Controls.Add(ur);
        col.Controls.Add(Hint($"Blur Map Builder {Paths.Version}"));

        col.Controls.Add(Head(Lang.Ru ? "Клавиши" : "Keys"));
        foreach (var t in new[]
        {
            "Tab = the next tab     Shift + Tab, or Tab + Space = the previous tab",
            "Ctrl + 1 ... Ctrl + 9 = open a tab     F1 = help for this tab",
            "F4 = hide or show all windows (the map gets all the room)",
            "Ctrl + S = save     Ctrl + B = build     Ctrl + Z / Ctrl + Y = undo / redo",
        })
            col.Controls.Add(new Label { Text = t, AutoSize = true, UseMnemonic = false, ForeColor = Theme.Text, Font = Theme.Ui, Margin = new Padding(0, 2, 0, 2) });
        Look.DarkScroll(page);
        return page;
    }

    void V2SettingsRefresh()
    {
        string cur = Simple ? "simple" : TestV2 ? "v2" : TestV1 ? "v1" : "advanced";
        foreach (var (k, c) in _setCards) { c.Selected = k == cur; c.Invalidate(); }
    }
}
