// The 3D tab's Auto scenery window: which things the builder places by itself around the road at every build (they show in the 3D view too).
using Bmb.Core;

namespace Bmb.App;

public sealed partial class View3D
{
    Control? _scPanel; readonly Dictionary<string, CheckBox> _scBoxes = new(); bool _scFilling;

    public Control SceneryPanel() => _scPanel ??= BuildScenery();

    Control BuildScenery()
    {
        var page = new Panel { BackColor = Pn, AutoScroll = true, Padding = new Padding(0, 0, 0, 6) };
        var rows = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Pn, Location = new Point(10, 4), Margin = new Padding(0) };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); page.Controls.Add(rows);
        rows.Controls.Add(new Label { Text = "The builder places these by itself at every build", AutoSize = true, ForeColor = ColorTranslator.FromHtml("#8a98a8"), Font = new Font("Segoe UI", 8.5f), Margin = new Padding(2, 2, 0, 4) });
        foreach (var (key, text) in Layout.Scenery)
        {
            string k = key, t = text;
            var c = Theme.Check(text, false, v => { if (!_scFilling) ScSet(k, t, v); });
            c.BackColor = Pn; c.ForeColor = Fg; c.Margin = new Padding(2, 1, 0, 1);
            _scBoxes[k] = c; rows.Controls.Add(c);
        }
        var host = new ScrollHost { Dock = DockStyle.Fill, BackColor = Pn }; host.Take(page);
        void Wide() { int w = Math.Max(140, host.Width - 24); if (rows.MaximumSize.Width == w) return; rows.MinimumSize = new Size(0, 0); rows.MaximumSize = new Size(w, 0); rows.MinimumSize = new Size(w, 0); }
        host.Resize += (_, _) => Wide(); Wide();
        ScRefresh();
        return host;
    }

    /// one tick = one undo step; the 3D view shows the change at once
    void ScSet(string key, string text, bool on)
    {
        D.Snapshot();
        if (D.Map.Obj("scenery") == null) D.Map["scenery"] = new JObj();
        D.Map.Obj("scenery")![key] = on;
        D.Touched(); Dirty(); Edited?.Invoke(); Ensure();
        _f.Say($"{text} {(on ? "ON" : "OFF")} - Build + install to see it in game");
    }

    /// the ticks follow the open map (another map, undo)
    void ScRefresh()
    {
        if (_scPanel == null && _scBoxes.Count == 0) return;
        _scFilling = true;
        try { foreach (var (k, c) in _scBoxes) c.Checked = Layout.SceneryOn(D.Map, k); }
        finally { _scFilling = false; }
    }
}
