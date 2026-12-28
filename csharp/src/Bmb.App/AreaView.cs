using System.Drawing;
using System.Windows.Forms;
using Bmb.Core;

namespace Bmb.App;

/// 2D tab: the safe area = how far a car can leave the road before the game puts it back (Bmb.Core.SafeArea)
public sealed partial class MapView
{
    static readonly Rgba AreaEdge = Rgba.Hex("#b48cff"), AreaFill = new(0.55f, 0.42f, 1f, 0.13f), AreaDark = Rgba.Hex("#2a2048");
    public int SelArea = -1;
    (Road R, string Key, List<(double X, double Z)> L, List<(double X, double Z)> Rr)? _area;

    List<object?>? AreaPts => D.Map.Obj("safe_area")?.Arr("points");
    JObj AreaObj() { if (D.Map.Obj("safe_area") is not { } a) D.Map["safe_area"] = a = new JObj(); return a; }
    void AreaTidy()
    {
        if (D.Map.Obj("safe_area") is not { } a) return;
        if (a.Arr("points") is { Count: 0 }) a.Remove("points");
        if (a.ContainsKey("extra") && a.Num("extra") <= 0) a.Remove("extra");
        if (a.Count == 0) D.Map.Remove("safe_area");
    }

    void AreaDraw(Batch t, Road r, Network net)
    {
        if (Mode != "2d" || (Tool != "area" && !SafeArea.On(D.Map))) return;
        string key = Json.Dumps(D.Map.Obj("safe_area") ?? new JObj(), -1) + "|" + Json.Dumps(D.Map.Arr("branches") ?? new List<object?>(), -1);
        if (_area == null || !ReferenceEquals(_area.Value.R, r) || _area.Value.Key != key)
        {
            var (l, rr) = SafeArea.Outline(r, D.Map, net.LogicBand(null));
            _area = (r, key, l, rr);
        }
        var (_, _, L, R) = _area.Value;
        int n = L.Count;
        for (int i = 0; i < (r.Closed ? n : n - 1); i++)
        {
            int j = (i + 1) % n;
            var a = ToScreen(L[i].X, L[i].Z); var b = ToScreen(L[j].X, L[j].Z); var c = ToScreen(R[j].X, R[j].Z); var d = ToScreen(R[i].X, R[i].Z);
            t.Tri(a.X, a.Y, b.X, b.Y, c.X, c.Y, AreaFill); t.Tri(a.X, a.Y, c.X, c.Y, d.X, d.Y, AreaFill);
        }
    }

    void AreaEdges()
    {
        if (Mode != "2d" || _area == null || (Tool != "area" && !SafeArea.On(D.Map))) return;
        var (r, _, L, R) = _area.Value; int n = L.Count; bool on = Tool == "area";
        foreach (var e in new[] { L, R })
            for (int i = 0; i < (r.Closed ? n : n - 1); i++) { var a = ToScreen(e[i].X, e[i].Z); var b = ToScreen(e[(i + 1) % n].X, e[(i + 1) % n].Z); _top.Thick(a.X, a.Y, b.X, b.Y, on ? 2 : 1, AreaEdge); }
        if (!on && Tool != "erase") return;
        int k = 0;
        foreach (var p in AreaPts?.OfType<JObj>() ?? Enumerable.Empty<JObj>())
        {
            var (x, y) = ToScreen(p.Num("x"), p.Num("z"));
            _top.Disc(x, y, 8, AreaDark); _top.Disc(x, y, 6, AreaEdge);
            if (k++ == SelArea) _top.Ring(x, y, 12, 2, White);
        }
    }

    int HitArea(int sx, int sy)
    {
        int best = -1, k = 0; double bd = 160;
        foreach (var p in AreaPts?.OfType<JObj>() ?? Enumerable.Empty<JObj>())
        {
            var (x, y) = ToScreen(p.Num("x"), p.Num("z")); double d = (x - sx) * (x - sx) + (y - sy) * (y - sy);
            if (d < bd) { bd = d; best = k; }
            k++;
        }
        return best;
    }

    void AreaClick(MouseEventArgs e)
    {
        var r = D.Road(); if (r == null) return;
        int h = HitArea(e.X, e.Y);
        if (h < 0)
        {
            var (x, z) = ToWorld(e.X, e.Y); var (s, lat) = r.Project(x, z);
            if (Math.Abs(lat) > r.WAt(s) / 2 + SafeArea.MaxExtra + 30) { SelArea = -1; PanStart(e); Chosen(); return; }
            D.Snapshot();
            var a = AreaObj(); if (a.Arr("points") == null) a["points"] = new List<object?>();
            a.Arr("points")!.Add(new JObj { ["x"] = Py.RoundN(x, 1), ["z"] = Py.RoundN(z, 1) });
            SelArea = a.Arr("points")!.Count - 1;
        }
        else { D.Snapshot(); SelArea = h; }
        _drag = ("area", SelArea, 0);
        Sel = SelPick = -1; NetClearSel(); D.Touched(); AreaSay(); Chosen();
    }

    void AreaDrag(MouseEventArgs e, int i)
    {
        if (AreaPts is not { } l || i >= l.Count || l[i] is not JObj p) return;
        var (x, z) = ToWorld(e.X, e.Y); p["x"] = Py.RoundN(x, 1); p["z"] = Py.RoundN(z, 1);
        AreaSay(); Light();
    }

    void AreaSay()
    {
        var r = D.Road(); if (r == null || AreaPts is not { } l || SelArea < 0 || SelArea >= l.Count) return;
        Tell($"Here a car can go {SafeArea.Points(r, D.Map)[SelArea].Off:0} m beside the road", C("#b48cff"));
    }

    public bool AreaDelete()
    {
        if (AreaPts is not { } l || SelArea < 0 || SelArea >= l.Count) return false;
        D.Snapshot(); l.RemoveAt(SelArea); SelArea = -1; AreaTidy(); Commit();
        Tell("Safe area point deleted");
        return true;
    }

    public void AreaClear() { D.Snapshot(); D.Map.Remove("safe_area"); SelArea = -1; Commit(); Tell("Safe area: back to the road itself"); }

    public void AreaExtra(double d)
    {
        double v = Math.Clamp(SafeArea.Extra(D.Map) + d, 0, SafeArea.MaxExtra);
        D.Snapshot(); AreaObj()["extra"] = v; AreaTidy(); Commit();
    }
}
