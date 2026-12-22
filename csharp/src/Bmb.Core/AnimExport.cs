// Animated objects of our own maps -> actors the game plays (docs\object_animation.md, "How we export").
// Only pieces the game itself uses in its own cities:
//   path   = DynamicObjActor + SplineMovementComponent (NY subway trains, Long Beach boats: start at once + loop)
//   trigger= TriggerRegion -> ActivateMessage -> MessageScript -> MovementSplineMessage (LA Downtown police cars)
//   keys   = one 2-point path per key pair, a MessageScript sends each with speed = length / time, then waits
//   spin   = SpinnerMovementComponent + MovementSpinUpYAxis from a MessageScript (LA River hazard lights)
// The object's "anim" in world.json:
//   {"mode": "path"|"keys"|"spin", "start": "race"|"trigger", "loop": true,
//    "path": [[x,y,z]...], "closed": false, "speed": 20, "angle": 0,            (path)
//    "keys": [{"t": 0, "x": .., "y": .., "z": .., "angle": 0}...],             (keys: t in seconds, angle = turn in degrees)
//    "rpm": 20,                                                                 (spin)
//    "trigger": {"x": .., "y": .., "z": .., "w": 40, "h": 20, "d": 40}}         (start = trigger: a box the car drives through)
using System.Text;

namespace Bmb.Core;

public static class AnimExport
{
    // types our actor pack (a copy of Mount Haruna's) lacks, and a game city that has each
    static readonly (string City, string[] Types)[] Donors =
    {
        ("usa_ny_dumbo", new[] { "SplineMovementComponent" }),
        ("usa_la_downtown", new[] { "MovementSplineMessage", "MessageScript", "MessageScriptMessageItem", "MessageScriptDelayItem", "DelayedSendMessage", "SendMessage", "ParamActorLevelActor", "ParamFloatVal", "ParamBoolVal", "ActivateMessage", "TriggerRegion" }),
        ("usa_la_river", new[] { "SpinnerMovementComponent", "MovementSpinUpYAxis" }),
        ("usa_amboy", new[] { "AttacherMovementComponent" }),
    };

    /// the tilting mover (X / Z keys) is off: in the first game test (2026-12-20, REBORN) the object did not show at all.
    /// BMB_TILT=1 turns it on for tests. Off: tilt keys are left out in the game, the object moves + turns as before.
    public static bool TiltOn => Environment.GetEnvironmentVariable("BMB_TILT") == "1";

    public static bool Any(IEnumerable<TileSpot> tiles) => tiles.Any(t => t.Anim != null);
    public static bool Any(IEnumerable<TileSpot> tiles, JObj? map) => Any(tiles) || Emitters.Any(map);
    /// what the last build did (Build logs and clears it)
    public static readonly List<string> Notes = new();

    /// our pack + every type the animations need (copied from the game's own city packs)
    public static byte[] WithTypes(byte[] pack, Func<string, byte[]> cityPack, bool tilt = false, bool bank = false)
    {
        foreach (var (city, types) in Donors) pack = KslfBuild.AddTypes(pack, cityPack(city), types);
        // banking keys: the mover of Amboy's planes (only added when a map banks, so other maps stay as they were)
        if (bank)
        {
            var amboy = cityPack("usa_amboy");
            pack = KslfBuild.AddTypes(pack, amboy, new[] { "IntelligentSplineFollowerMovementComponent", "MovementControlData", "SplineCtrl_SetBankAngle_Message", "SplineCtrl_SetSpeed_Message" });
            // Mount Haruna's KnotData lists no field (unused there): it needs Amboy's "distance", or every marker sits at 0 m
            pack = KslfBuild.FillEmptyType(pack, amboy, "KnotData");
            // a pause (two keys at one spot): LA River's boats stop with this marker
            pack = KslfBuild.AddTypes(pack, cityPack("usa_la_river"), new[] { "SplineCtrl_StopAndWait_Message" });
        }
        if (!tilt) return pack;
        // tilting keys (X / Z): the game knows a mover that moves + turns an object to another actor's place and facing,
        // but no city uses it, so no pack has its layout: made here like its plain siblings (experiment, not game-tested yet)
        pack = KslfBuild.AddTypes(pack, cityPack("usa_la_river"), new[] { "TranslatorMovementComponent" });
        pack = KslfBuild.AddLike(pack, "TranslatorMovementComponent", "RotTransMovementComponent");
        pack = KslfBuild.AddLike(pack, "MovementSpinUpYAxis", "MovementMoveAndAlignTo",
            new[] { ("Actor", "ParamActor", 0, 4), ("Time", "ParamFloat", 4, 4), ("MovementType", "EMovementType", 8, 1) });
        return pack;
    }

    public static byte[] CityPack(string city)
    {
        using var P = new Pak(Paths.GamedataOriginal);
        return P.Read($"gamedata/levels/{city}/actorpack.xt") ?? throw new FileNotFoundException(city);
    }

    sealed class Ids { uint salt; int n; public Ids(uint s) { salt = s; } public long Next() => (long)(Pak.Crc32Of(Encoding.ASCII.GetBytes($"anim:{salt:X8}:{n++}")) | 0x80000000); }

    static Dictionary<string, object?> V(double x, double y, double z) => new() { ["vx"] = x, ["vy"] = y, ["vz"] = z };
    static Dictionary<string, object?> Mat(double x, double y, double z, double turn = 0)
    {
        double c = Math.Cos(turn), s = Math.Sin(turn);
        return new() { ["ax"] = V(c, 0, -s), ["ay"] = V(0, 1, 0), ["az"] = V(s, 0, c), ["aw"] = V(x, y, z) };
    }
    static Dictionary<string, object?> P(Dictionary<string, object?>? actor) => new() { ["_type"] = "ParamActorLevelActor", ["Actor"] = actor };
    static Dictionary<string, object?> F(double v) => new() { ["_type"] = "ParamFloatVal", ["Value"] = v };
    static Dictionary<string, object?> Bo(bool v) => new() { ["_type"] = "ParamBoolVal", ["value"] = v ? 1L : 0L };
    static Dictionary<string, object?> Send(Dictionary<string, object?>? actor, Dictionary<string, object?>? msg) => new() { ["Actor"] = P(actor), ["Disable"] = 0L, ["DebugBreak"] = 0L, ["Message"] = msg };

    /// a path actor through world points (Catmull-Rom tangents x 0.6, as the game's own paths; knots relative to the first point)
    static Dictionary<string, object?> Spline(Ids ids, string name, IList<double[]> pts, bool closed)
    {
        var o = pts[0]; int n = pts.Count;
        var knots = new List<object?>();
        for (int i = 0; i < n; i++)
        {
            double[] a = i > 0 ? pts[i - 1] : closed ? pts[n - 1] : pts[i], b = i < n - 1 ? pts[i + 1] : closed ? pts[0] : pts[i];
            double k = (i > 0 && i < n - 1) || closed ? 0.3 : 0.6;   // an end: one-sided difference, same length
            var t = V((b[0] - a[0]) * k, (b[1] - a[1]) * k, (b[2] - a[2]) * k);
            knots.Add(new Dictionary<string, object?> { ["position"] = V(pts[i][0] - o[0], pts[i][1] - o[1], pts[i][2] - o[2]), ["tangentIn"] = t, ["tangentOut"] = t, ["tangentScale"] = 1.0 });
        }
        return new()
        {
            ["_type"] = "SplineActor", ["SerialisableUid"] = ids.Next(), ["Name"] = name, ["IsCommented"] = 0L, ["WorldMatrix"] = Mat(o[0], o[1], o[2]),
            ["SplineData"] = new Dictionary<string, object?> { ["reparamRes"] = 0L, ["closed"] = closed ? 1L : 0L, ["knots"] = knots, ["knotData"] = new List<object?>() },
            ["Attacher"] = new Dictionary<string, object?> { ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = null, ["DopplerSpeed"] = 0.0 },
        };
    }

    static double Len(IList<double[]> p) { double s = 0; for (int i = 1; i < p.Count; i++) s += Math.Sqrt(Math.Pow(p[i][0] - p[i - 1][0], 2) + Math.Pow(p[i][1] - p[i - 1][1], 2) + Math.Pow(p[i][2] - p[i - 1][2], 2)); return s; }

    /// restart = start again at the end (only for scripts that start with the race: every script the game's own cities start
    /// from a trigger box has RestartWhenFinished = 0, and a triggered keyframe loop with it did not start in the game test)
    static Dictionary<string, object?> Script(Ids ids, string name, bool startRunning, bool restart, bool oneShot, List<object?> seq) => new()
    {
        ["_type"] = "MessageScript", ["SerialisableUid"] = ids.Next(), ["Name"] = name, ["IsCommented"] = 0L,
        ["ScriptComponent"] = new Dictionary<string, object?>
        {
            ["SerialisableUid"] = ids.Next(), ["StartRunning"] = startRunning ? 1L : 0L, ["StartDisabled"] = 0L,
            ["RestartWhenFinished"] = restart ? 1L : 0L, ["OneShot"] = oneShot ? 1L : 0L, ["Sequence"] = seq,
        },
    };
    static Dictionary<string, object?> SendItem(params Dictionary<string, object?>[] sends) => new()
    {
        ["_type"] = "MessageScriptMessageItem", ["Disable"] = 0L,
        ["Messages"] = sends.Select(s => (object?)new Dictionary<string, object?> { ["Message"] = s, ["Delay"] = 0.0 }).ToList(),
    };
    static Dictionary<string, object?> Wait(double sec) => new() { ["_type"] = "MessageScriptDelayItem", ["Disable"] = 0L, ["DelayTime"] = F(sec) };
    static Dictionary<string, object?> MoveMsg(Dictionary<string, object?> spline, double speed, double angle, bool loop) => new()
    {
        ["_type"] = "MovementSplineMessage", ["SplineActor"] = P(spline), ["MoveSpeed"] = F(speed), ["RotationAngle"] = F(angle), ["Loop"] = Bo(loop), ["MovementType"] = 0L,
    };

    static Dictionary<string, object?> Trigger(Ids ids, string name, JObj t, Dictionary<string, object?> script) => new()
    {
        ["_type"] = "TriggerRegion", ["SerialisableUid"] = ids.Next(), ["Name"] = name, ["IsCommented"] = 0L,
        // the game puts the box's CENTRE at WorldMatrix + half the size (its position is the box's low corner); the
        // editor's x, y, z is the centre, so the corner is the centre minus half the size
        ["WorldMatrix"] = Mat(t.Num("x") - t.Num("w", 40) / 2, t.Num("y") - t.Num("h", 20) / 2, t.Num("z") - t.Num("d", 40) / 2),
        ["Box"] = new Dictionary<string, object?> { ["Orientation"] = Mat(0, 0, 0), ["Size"] = V(t.Num("w", 40), t.Num("h", 20), t.Num("d", 40)) },
        ["Type"] = 0L, ["RefNumber"] = 0L, ["DestroyWhenTriggered"] = 0L, ["PlayerControlled"] = 1L, ["AiControlled"] = 0L, ["MinLap"] = 0L, ["MaxLap"] = 0L,
        ["OnTriggered"] = Send(script, new() { ["_type"] = "ActivateMessage" }), ["OnExited"] = Send(null, null),
        ["VehicleMessage"] = null, ["VehicleMessageOnExit"] = null,
    };

    /// the game's path mover leads with the object's back (game test 2026-11-19: a van drove backwards), the editor shows the
    /// front leading: half a turn more than the editor's turn (degrees)
    public static double GameAngle(double editorDeg, bool import = false) { double v = (editorDeg + (import ? 0 : 180)) % 360; return v > 180 ? v - 360 : v <= -180 ? v + 360 : v; }

    static List<double[]> Pts(JObj a, string key) => (a.Arr(key) ?? new()).Select(p => ((List<object?>)p!).Select(v => Convert.ToDouble(v)).ToArray()).ToList();

    /// the tiles list object `obj` of `pack` with the animations of `tiles` (the k-th DynamicObjActor = tiles[k])
    public static byte[] Apply(byte[] pack, int obj, IList<TileSpot> tiles, uint salt, Action<string>? log = null, JObj? map = null)
    {
        var K = new Kslf(pack);
        var top = KslfBuild.ReadTree(K, obj, out var byBlock);
        var o = K.Objects[obj];
        int blk = o.Blocks.FindIndex(b => b.Name == "DynamicObjActor" && b.Kind == 0);
        var actorsList = (List<object?>)top["LevelActors"]!;
        var ids = new Ids(salt);
        int count = blk < 0 ? 0 : o.Blocks[blk].Count;
        var parents = new Dictionary<string, Dictionary<string, object?>>();     // object key -> the actor that moves (sounds / effects attach to it)
        for (int k = 0; k < Math.Min(count, tiles.Count); k++)
        {
            var an = tiles[k].Anim;
            if (an == null || !byBlock.TryGetValue((blk, k), out var actor)) continue;
            string mode = an.Str("mode") ?? "path", nm = $"anim{k}";
            var wm = (Dictionary<string, object?>)((Dictionary<string, object?>)actor["WorldMatrix"]!)["aw"]!;
            log?.Invoke($"animation: tile {k} at ({tiles[k].X:0}, {tiles[k].Z:0}), actor {actor.GetValueOrDefault("Name")} at ({Convert.ToDouble(wm["vx"]):0}, {Convert.ToDouble(wm["vz"]):0})");
            // our tiles are copies of Mount Haruna's flashing cones (EnableRespawn 1, AnimStartTimer 0.3): such an object
            // ignores a trigger's move message until a car hits it (game test 2026-11-19). Every mover of the game's
            // own cities (47 in 7 cities, the trigger-started LA police cars too) has 0 / 0.0.
            actor["EnableRespawn"] = 0L; actor["AnimStartTimer"] = 0.0;
            bool trig = an.Str("start") == "trigger" && an.Obj("trigger") != null, loop = an.Truthy("loop");
            Dictionary<string, object?>? script = null;
            if (mode == "spin")
            {
                double rpm = an.Num("rpm", 20);
                actor["MovementComponent"] = new Dictionary<string, object?> { ["_type"] = "SpinnerMovementComponent", ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = null, ["InitialRpm"] = trig ? 0.0 : rpm };
                script = Script(ids, nm + "_script", !trig, false, true, new() { SendItem(Send(actor, new() { ["_type"] = "MovementSpinUpYAxis", ["RPM"] = F(rpm), ["Time"] = F(0.5), ["MovementType"] = 0L })) });
                log?.Invoke($"animation: object {k} spins {rpm:0} rpm" + (trig ? " (trigger)" : ""));
            }
            else if (mode == "keys" && AnimEval.Banks(an) && !TiltOn)
            {
                script = Bank(ids, nm, actor, tiles[k], an, trig, loop, actorsList, log, k);
            }
            else if (mode == "keys" && AnimEval.Tilts(an) && TiltOn)
            {
                // keys that tilt (X / Z): the path mover can only turn around the up axis, so this object gets the
                // move + turn mover instead. A marker actor stands at the object's pose every quarter second (the same
                // pose as the preview); a script sends "move and align to the next marker in this time" one after another
                var t = tiles[k]; double deg = Math.PI / 180;
                double dur = AnimEval.Duration(an);
                int n = Math.Clamp((int)Math.Ceiling(dur / 0.25), 1, 120);
                double step = dur / n;
                var seq = new List<object?>();
                for (int j = 0; j <= n; j++)
                {
                    double tj = j * step;
                    var (p, turn) = AnimEval.Pose(an, tj, new[] { t.X, t.Y, t.Z }, t.Turn);
                    var (rx, rz) = AnimEval.TiltAt(an, tj);
                    var ax = Layout.ActorAxes3(turn, t.Rx + rx * deg, t.Pitch + t.Rz + rz * deg);
                    var mk = Spline(ids, $"{nm}_pose{j}", new List<double[]> { p, new[] { p[0], p[1] + 0.05, p[2] } }, false);
                    mk["WorldMatrix"] = new Dictionary<string, object?> { ["ax"] = V(ax[0][0], ax[0][1], ax[0][2]), ["ay"] = V(ax[1][0], ax[1][1], ax[1][2]), ["az"] = V(ax[2][0], ax[2][1], ax[2][2]), ["aw"] = V(p[0], p[1], p[2]) };
                    actorsList.Add(mk);
                    double dt = j == 0 ? 0.05 : step;    // the first: go to the start pose at once
                    seq.Add(SendItem(Send(actor, new() { ["_type"] = "MovementMoveAndAlignTo", ["Actor"] = P(mk), ["Time"] = F(dt), ["MovementType"] = 0L })));
                    seq.Add(Wait(dt));
                }
                actor["MovementComponent"] = new Dictionary<string, object?> { ["_type"] = "RotTransMovementComponent", ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = null };
                if (trig && loop)
                {
                    script = Script(ids, nm + "_script", false, false, false, seq);
                    var again = Script(ids, nm + "_again", false, false, false, new() { Wait(0.1), SendItem(Send(script, new() { ["_type"] = "ActivateMessage" })) });
                    seq.Add(SendItem(Send(again, new() { ["_type"] = "ActivateMessage" })));
                    actorsList.Add(again);
                }
                else script = Script(ids, nm + "_script", !trig, loop && !trig, !(loop && !trig), seq);
                log?.Invoke($"animation: object {k} keyframes with tilt ({n + 1} poses, {dur:0.#} s, move + turn mover - experiment)" + (loop ? ", loops" : "") + (trig ? ", trigger" : ""));
            }
            else if (mode == "keys")
            {
                if (AnimEval.Tilts(an)) log?.Invoke($"animation: object {k} has tilt keys (X / Z) the game cannot play here (bank = Z tilt needs 2+ position keys): left out, it moves + turns as before");
                var keys = AnimEval.ExportKeys(an);
                var rkeys = AnimEval.RKeys(an);
                if (keys.Count < 2 && rkeys.Count > 0)
                {
                    // turn keys only (no moving): the object "moves" 5 cm along the way it faces, so the turn is played
                    double x0 = keys.Count == 1 ? keys[0].Num("x") : Convert.ToDouble(wm["vx"]), y0 = keys.Count == 1 ? keys[0].Num("y") : Convert.ToDouble(wm["vy"]), z0 = keys.Count == 1 ? keys[0].Num("z") : Convert.ToDouble(wm["vz"]);
                    double tt0 = keys.Count == 1 ? keys[0].Num("t") : 0, tt1 = Math.Max(rkeys[^1].Num("t"), tt0 + 0.1), ft = tiles[k].Turn;
                    keys = new List<JObj>
                    {
                        new() { ["t"] = tt0, ["x"] = x0, ["y"] = y0, ["z"] = z0 },
                        new() { ["t"] = tt1, ["x"] = x0 + 0.05 * Math.Sin(ft), ["y"] = y0, ["z"] = z0 + 0.05 * Math.Cos(ft) },
                    };
                }
                if (keys.Count < 2) continue;
                bool imp = ModelImport.IsImportUid(tiles[k].Uid);
                double GA(double deg) => GameAngle(deg, imp);
                var pts = keys.Select(q => new[] { q.Num("x"), q.Num("y"), q.Num("z") }).ToList();
                var seq = new List<object?>(); Dictionary<string, object?>? first = null; double firstSpeed = 0, firstAngle = 0;
                for (int i = 0; i + 1 < keys.Count; i++)
                {
                    double t0 = keys[i].Num("t"), t1 = keys[i + 1].Num("t"), dt = Math.Max(0.05, t1 - t0);
                    // a turn that changes inside this piece: many short pieces, each with the turn at its middle (the game
                    // sets the turn once per piece)
                    bool smooth = rkeys.Count > 0 && (Math.Abs(AnimEval.AngleAt(an, t1) - AnimEval.AngleAt(an, t0)) > 0.01 || rkeys.Any(r => r.Num("t") > t0 + 0.01 && r.Num("t") < t1 - 0.01));
                    if (smooth)
                    {
                        int n = Math.Clamp((int)Math.Ceiling(dt / 0.2), 2, 30);
                        var dense = AnimEval.KeyPiece(pts, i, 48); double total = AnimEval.Length(dense);
                        for (int j = 0; j < n; j++)
                        {
                            var (pa, ta) = AnimEval.AlongV(dense, total * j / n); var (pb, tb) = AnimEval.AlongV(dense, total * (j + 1) / n);
                            double chord = Math.Max(0.01, Math.Sqrt(Math.Pow(pb[0] - pa[0], 2) + Math.Pow(pb[1] - pa[1], 2) + Math.Pow(pb[2] - pa[2], 2)));
                            var sp = Spline(ids, $"{nm}_seg{i}_{j}", new List<double[]> { pa, pb }, false);
                            var kn = (List<object?>)((Dictionary<string, object?>)sp["SplineData"]!)["knots"]!;
                            for (int e = 0; e < 2; e++)
                            {
                                var d = e == 0 ? ta : tb;
                                var t = V(d[0] * chord * 0.6, d[1] * chord * 0.6, d[2] * chord * 0.6);
                                var kd = (Dictionary<string, object?>)kn[e]!; kd["tangentIn"] = t; kd["tangentOut"] = t;
                            }
                            actorsList.Add(sp);
                            double sdt = dt / n, sspeed = Math.Max(0.01, total / n / sdt), ang = GA(AnimEval.AngleAt(an, t0 + dt * (j + 0.5) / n));
                            if (first == null) { first = sp; firstSpeed = sspeed; firstAngle = ang; }
                            seq.Add(SendItem(Send(actor, MoveMsg(sp, sspeed, ang, false))));
                            seq.Add(Wait(sdt));
                        }
                        continue;
                    }
                    // the segment with its neighbours' directions, so the joins stay smooth
                    var seg = new List<double[]> { pts[i], pts[i + 1] };
                    var sp1 = Spline(ids, $"{nm}_seg{i}", seg, false);
                    var kn1 = (List<object?>)((Dictionary<string, object?>)sp1["SplineData"]!)["knots"]!;
                    for (int e = 0; e < 2; e++)
                    {
                        int j = i + e;
                        double[] a = pts[Math.Max(j - 1, 0)], b = pts[Math.Min(j + 1, pts.Count - 1)];
                        double kk = j > 0 && j < pts.Count - 1 ? 0.3 : 0.6;
                        var t = V((b[0] - a[0]) * kk, (b[1] - a[1]) * kk, (b[2] - a[2]) * kk);
                        var kd = (Dictionary<string, object?>)kn1[e]!; kd["tangentIn"] = t; kd["tangentOut"] = t;
                    }
                    actorsList.Add(sp1);
                    double speed = Math.Max(0.01, Len(seg) / dt), ang1 = GA(rkeys.Count > 0 ? AnimEval.AngleAt(an, t0) : keys[i].Num("angle"));
                    if (first == null) { first = sp1; firstSpeed = speed; firstAngle = ang1; }
                    seq.Add(SendItem(Send(actor, MoveMsg(sp1, speed, ang1, false))));
                    seq.Add(Wait(dt));
                }
                actor["MovementComponent"] = new Dictionary<string, object?>
                {
                    ["_type"] = "SplineMovementComponent", ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = null, ["Spline"] = first,
                    ["MoveSpeed"] = firstSpeed, ["RotationAngle"] = firstAngle, ["Loop"] = 0L, ["StartImmediately"] = 0L, ["StartFromNearestPoint"] = 0L,
                };
                if (trig && loop)
                {
                    // started by a trigger and looping: two plain scripts start each other (script A = the keys, then
                    // it starts B; B waits a moment, then starts A again), like the game's own triggered scripts
                    script = Script(ids, nm + "_script", false, false, false, seq);
                    var again = Script(ids, nm + "_again", false, false, false, new() { Wait(0.1), SendItem(Send(script, new() { ["_type"] = "ActivateMessage" })) });
                    seq.Add(SendItem(Send(again, new() { ["_type"] = "ActivateMessage" })));
                    actorsList.Add(again);
                }
                else script = Script(ids, nm + "_script", !trig, loop && !trig, !(loop && !trig), seq);
                log?.Invoke($"animation: object {k} keyframes ({keys.Count} keys, {keys[^1].Num("t") - keys[0].Num("t"):0.#} s)" + (loop ? ", loops" : "") + (trig ? ", trigger" : ""));
            }
            else
            {
                var pts = Pts(an, "path");
                if (pts.Count < 2) continue;
                bool closed = an.Truthy("closed");
                var sp = Spline(ids, nm + "_path", pts, closed);
                actorsList.Add(sp);
                double speed = an.Num("speed", 20), angle = GameAngle(an.Num("angle"), ModelImport.IsImportUid(tiles[k].Uid));
                actor["MovementComponent"] = new Dictionary<string, object?>
                {
                    ["_type"] = "SplineMovementComponent", ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = null, ["Spline"] = sp,
                    ["MoveSpeed"] = speed, ["RotationAngle"] = angle, ["Loop"] = loop ? 1L : 0L, ["StartImmediately"] = trig ? 0L : 1L, ["StartFromNearestPoint"] = trig ? 0L : 1L,
                };
                if (trig) script = Script(ids, nm + "_script", false, false, true, new() { SendItem(Send(actor, MoveMsg(sp, speed, angle, loop))) });
                log?.Invoke($"animation: object {k} on a path ({pts.Count} points, {Len(pts):0} m, {speed:0} m/s)" + (loop ? ", loops" : "") + (trig ? ", trigger" : ""));
            }
            if (tiles[k].Key is { } pk && actor.GetValueOrDefault("MovementComponent") != null) parents.TryAdd(pk, actor);
            if (script != null)
            {
                actorsList.Add(script);
                if (trig) actorsList.Add(Trigger(ids, nm + "_trigger", an.Obj("trigger")!, script));
            }
        }
        if (Emitters.Any(map)) AddEmitters(map!, parents, ids, actorsList, log);
        return KslfBuild.ReplaceObject(pack, obj, top);
    }

    /// keys that bank (Z tilt), the way Amboy's planes fly: IntelligentSplineFollowerMovementComponent on one path through
    /// the position keys. The path's knot data holds markers at distances along it: SplineCtrl_SetSpeed_Message (so each
    /// piece takes its key time) and SplineCtrl_SetBankAngle_Message (the bank, every quarter second). The game faces the
    /// object along the path (climbs tilt the nose) and smooths each bank change; turn (Y) and X tilt keys are not used.
    /// Returns the script a trigger box starts (null = started with the race, nothing to start)
    static Dictionary<string, object?>? Bank(Ids ids, string nm, Dictionary<string, object?> actor, TileSpot tile, JObj an, bool trig, bool loop, List<object?> actorsList, Action<string>? log, int k)
    {
        var keys = AnimEval.Keys(an);
        var pts = keys.Select(q => new[] { q.Num("x"), q.Num("y"), q.Num("z") }).ToList();
        var ts = keys.Select(q => q.Num("t")).ToList();
        // the arc length of each piece (the game's path has the same knots + tangents as AnimEval's curve)
        var curve = AnimEval.Curve(pts, false);
        var cum = new List<double> { 0 };
        for (int i = 0; i + 1 < pts.Count; i++) cum.Add(cum[i] + AnimEval.Length(curve.GetRange(i * 16, 17)));
        double Dist(double t)
        {
            if (t <= ts[0]) return 0;
            for (int i = 0; i + 1 < ts.Count; i++)
                if (t <= ts[i + 1]) return cum[i] + (cum[i + 1] - cum[i]) * (ts[i + 1] - ts[i] < 1e-6 ? 1 : (t - ts[i]) / (ts[i + 1] - ts[i]));
            return cum[^1];
        }
        double Speed(int i) => Math.Max(0.1, (cum[i + 1] - cum[i]) / Math.Max(0.05, ts[i + 1] - ts[i]));
        // the editor's Z tilt -> the game's bank angle (degrees)
        double BankAt(double t) => Math.Round(AnimEval.TiltAt(an, t).Rz, 1);
        static Dictionary<string, object?> SpeedMsg(double v) => new() { ["_type"] = "SplineCtrl_SetSpeed_Message", ["Speed"] = v, ["ReturnSpeed"] = 0.0 };
        static Dictionary<string, object?> BankMsg(double a) => new() { ["_type"] = "SplineCtrl_SetBankAngle_Message", ["Angle"] = a, ["ReturnAngle"] = 0.0 };
        static Dictionary<string, object?> WaitMsg(double s) => new() { ["_type"] = "SplineCtrl_StopAndWait_Message", ["WaitTime"] = s };
        var marks = new List<(double D, Dictionary<string, object?> Msg)>();
        // each piece's speed where it starts (the first again on each loop); a piece with no length = a pause there
        bool Hold(int i) => cum[i + 1] - cum[i] < 0.05;
        int holds = 0;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            double at = i == 0 ? 0.001 : cum[i] + 0.01;
            if (Hold(i)) { marks.Add((at + 0.001, WaitMsg(Math.Max(0.05, ts[i + 1] - ts[i])))); holds++; }
            else marks.Add((at, SpeedMsg(Speed(i))));
        }
        marks.Add((0.001, BankMsg(BankAt(ts[0]))));
        double last = BankAt(ts[0]);
        for (double t = ts[0] + 0.25; t < ts[^1] + 1e-6; t += 0.25)
        {
            double b = BankAt(t);
            if (Math.Abs(b - last) < 0.5) continue;
            marks.Add((Dist(t), BankMsg(b))); last = b;
        }
        if (Math.Abs(BankAt(ts[^1]) - last) >= 0.05) marks.Add((Math.Max(0, cum[^1] - 0.01), BankMsg(BankAt(ts[^1]))));
        var sp = Spline(ids, nm + "_bankpath", pts, false);
        ((Dictionary<string, object?>)sp["SplineData"]!)["knotData"] = marks.OrderBy(m => m.D).Select(m => (object?)new Dictionary<string, object?>
        {
            ["_type"] = "MovementControlData", ["distance"] = Math.Round(m.D, 3), ["Direction"] = 0L, ["ControlMessages"] = new List<object?> { m.Msg }, ["EventMessages"] = new List<object?>(),
        }).ToList();
        actorsList.Add(sp);
        int first = Enumerable.Range(0, pts.Count - 1).FirstOrDefault(i => !Hold(i));
        double v0 = Speed(first);
        actor["MovementComponent"] = new Dictionary<string, object?>
        {
            ["_type"] = "IntelligentSplineFollowerMovementComponent", ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = null, ["Spline"] = sp,
            ["MovementType"] = loop ? 1L : 0L, ["StartSpeed"] = trig ? 0.0 : v0, ["MaxSpeed"] = trig ? 0.0 : v0, ["Acceleration"] = 1000.0,
            ["SlowDownAtSplineEnds"] = 0.0, ["WaitAtSplineEnds"] = 0.0, ["StartBankAngle"] = BankAt(ts[0]), ["StartFromNearestPoint"] = 0L,
            ["PullingActor"] = null, ["UsePivot"] = 0L, ["OriginToPivotDistForPuller"] = 0.0, ["OriginToPivotDistForThis"] = 0.0,
            // the path mover leads with the back of a game object (see GameAngle): flipped, the front leads
            ["RotationDamping"] = 0.1, ["AlignToGround"] = 0L, ["FlipModelOrientation"] = ModelImport.IsImportUid(tile.Uid) ? 0L : 1L,
        };
        int nb = marks.Count(m => (string)m.Msg["_type"]! == "SplineCtrl_SetBankAngle_Message");
        log?.Invoke($"animation: object {k} keyframes with bank ({pts.Count} keys, {nb} bank markers{(holds > 0 ? $", {holds} pause(s)" : "")}, {ts[^1] - ts[0]:0.#} s, banking path mover like Amboy's planes; turn (Y) / X tilt keys not used)" + (loop ? ", loops" : "") + (trig ? ", trigger" : ""));
        // a trigger box starts it by giving it its first speed
        return trig ? Script(ids, nm + "_script", false, false, true, new() { SendItem(Send(actor, SpeedMsg(v0))) }) : null;
    }

    static Dictionary<string, object?> Uref(uint uid, string type) => new() { ["uid"] = uid.ToString("X8"), ["type"] = type };

    /// sounds (AudioActor) and effects (EffectGenerator) of the map: fixed, or attached to the actor of a moving object
    static void AddEmitters(JObj map, Dictionary<string, Dictionary<string, object?>> parents, Ids ids, List<object?> actorsList, Action<string>? log)
    {
        Dictionary<string, object?>? Attach(JObj e)
        {
            string? link = e.Str("link");
            if (link == null) return null;
            if (!parents.TryGetValue(link, out var parent)) { log?.Invoke($"emitter {e.Str("id")}: its object {link} does not move in the game, so it stays where it is"); return null; }
            return new()
            {
                ["_type"] = "AttacherMovementComponent", ["SerialisableUid"] = ids.Next(), ["ParentActorCreate"] = parent,
            };
        }
        int n = 0;
        foreach (var e in Emitters.List(map, "sound"))
        {
            if (Emitters.Sound(e.Str("id")) is not { } it) continue;
            actorsList.Add(new Dictionary<string, object?>
            {
                ["_type"] = "AudioActor", ["SerialisableUid"] = ids.Next(), ["Name"] = $"bmb_sound{n}", ["IsCommented"] = 0L,
                ["WorldMatrix"] = Mat(e.Num("x"), e.Num("y"), e.Num("z")),
                ["AudioComponent"] = new Dictionary<string, object?> { ["SerialisableUid"] = ids.Next(), ["AudioEntity"] = Uref(EmitterSound.ProxyUid(e, it.Uid), "AudioEntityProxy") },
                ["MovementComponent"] = Attach(e),
            });
            log?.Invoke($"sound {it.Name} at ({e.Num("x"):0}, {e.Num("z"):0})" + (e.Str("link") != null ? $", on {e.Str("link")}" : ""));
            n++;
        }
        n = 0;
        foreach (var e in Emitters.List(map, "fx"))
        {
            if (Emitters.FxItem(e.Str("id")) is not { } it) continue;
            bool trig = e.Str("start") == "trigger" && e.Obj("trigger") != null;
            var fx = new Dictionary<string, object?>
            {
                ["_type"] = "EffectGenerator", ["SerialisableUid"] = ids.Next(), ["Name"] = $"bmb_fx{n}", ["IsCommented"] = 0L,
                // the turn: a linked one has it worked out from its object's first spot ("wrot"), else its own
                ["WorldMatrix"] = Mat(e.Num("x"), e.Num("y"), e.Num("z"), (e.Str("link") != null && e.ContainsKey("wrot") ? e.Num("wrot") : e.Num("rot")) * Math.PI / 180),
                ["Alignment"] = 0L, ["Deactivate"] = trig ? 1L : 0L, ["SpecialEffect"] = Uref(it.Uid, "SpecialFX"),
                ["StartTime"] = 0.0, ["T1LoopStart"] = 0.0, ["T2LoopEnd"] = it.T2, ["LoopType"] = 2L,
                ["MovementComponent"] = Attach(e),
            };
            actorsList.Add(fx);
            if (trig) actorsList.Add(Trigger(ids, $"bmb_fx{n}_trigger", e.Obj("trigger")!, fx));
            log?.Invoke($"effect {it.Name} at ({e.Num("x"):0}, {e.Num("z"):0})" + (trig ? ", starts by a trigger box" : "") + (e.Str("link") != null ? $", on {e.Str("link")}" : ""));
            n++;
        }
    }
}
