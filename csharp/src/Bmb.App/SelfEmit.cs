// The robot test of the 3D tab's Sounds and Particles sub-tabs (BMB_ONLY=emit): places a sound and effects, picks and drags one with the
// mouse, attaches one to a moving object, checks the build gets them, then undoes everything. Scratch copy only.
using Bmb.Core;

namespace Bmb.App;

public sealed partial class MainForm
{
    async Task EmitTests(Action<string, bool> Ok, Func<int, Task> Pump, Action<string> Shot, List<string> rep)
    {
        SetMode("3d"); await Pump(500);
        int undo = 0;
        var objs = D.Map.Arr("objects") ?? new();
        var key = Enumerable.Range(0, objs.Count).Select(i => "obj:" + i).FirstOrDefault(k => V3.AnimNo(k) == null && V3.PickOf(k) != null);
        Ok("an object that can move", key != null);
        if (key == null) return;
        var r0 = (double[])V3.PickOf(key)!.Pos.Clone();
        V3.AnimStartTest(key, "keys"); undo++; V3.PlayT = 4; V3.AnimTimeMoved();
        V3.Select(key); V3.AnimKeyHere(); undo++;                  // a second key at 4 s (same place), then raised 25 m with the key arrow
        V3.AnimNudgeHeight(key, 4, 25); undo++;
        V3.PlayT = 0; V3.AnimTimeMoved();

        // an anchor (key point) is picked with a click, and the object goes to its time
        V3.SetSub("anim"); await Pump(300);
        V3.Target = (double[])r0.Clone(); V3.Dist = 300; V3.Pitch = 0.6; await Pump(150);
        G.Refresh(); await Pump(100);
        Shot("emit_a0_anim_view");
        var kd = V3.KeyDotScreen(key, 1);
        Ok("anchor: the key point has a place on the screen", kd != null);
        if (kd != null)
        {
            G.SimDown(kd.Value.X, kd.Value.Y); await Pump(50); G.SimUp(kd.Value.X, kd.Value.Y); await Pump(150);
            Ok($"anchor: a click picks it (time {V3.PlayT:0.0})", V3.Timeline.SelKeys.Count == 1 && Math.Abs(V3.PlayT - 4) < 0.05);
            // the move handles now stand at that key (the arrow up / down is the blue one): drag it up and the key follows
            var oh = V3.AnimKeyY(key, 4);
            Ok($"anchor: the key is 25 m up ({oh:0.#})", Math.Abs(oh - (V3.AnimKeyY(key, 0) + 25)) < 0.01);
            Shot("emit_a_anchor_picked");
        }
        V3.PlayT = 0; V3.AnimTimeMoved();
        V3.Select(key); await Pump(100);
        V3.SetSub("sound"); await Pump(300);
        Ok("Sounds sub-tab: shows", V3.SoundTab && V3.EmitTab);
        Ok("Sounds: what was picked in Objects / Animation is not picked any more", V3.Sel == null);
        V3.Target = (double[])r0.Clone(); V3.Dist = 300; V3.Pitch = 0.6; await Pump(150);
        Shot("emit_0_sounds_empty");
        var col = V3.AnimColBounds();
        Ok($"Sounds: the right column fits ({col.Left}..{col.Right} of {V3.CentreWidth})", col.Right <= V3.CentreWidth && col.Width >= 200);

        V3.EmitAddTest(new[] { r0[0] + 20, r0[1] + 2, r0[2] }, null); undo++; await Pump(150);
        Ok("a sound is added", V3.EmCountOf("sound") == 1);
        Shot("emit_1_one_sound");
        // pick it with a click and drag it with the mouse
        var s0 = V3.EmScreenOf("sound", 0);
        Ok("the sphere has a place on the screen", s0 != null);
        if (s0 != null)
        {
            var (sx, sy) = s0.Value;
            G.SimDown(sx, sy); await Pump(50);
            Ok("a click on the sphere picks it", V3.EmSel == 0);
            G.SimMove(sx + 30, sy + 10); G.SimMove(sx + 60, sy + 20); G.SimUp(sx + 60, sy + 20); undo++; await Pump(150);
            var e = V3.EmGet("sound", 0)!;
            // (the click can land on any of its arrows, depending on the shape of the view: any axis counts)
            Ok($"dragging moves it ({e.Num("x"):0.#}, {e.Num("y"):0.#}, {e.Num("z"):0.#})", Math.Abs(e.Num("x") - (r0[0] + 20)) > 1 || Math.Abs(e.Num("y") - (r0[1] + 2)) > 1 || Math.Abs(e.Num("z") - r0[2]) > 1);
        }
        Shot("emit_2_dragged");
        V3.EmFieldTest("id", "bell"); undo++; await Pump(100);
        Ok("the kind can be changed", V3.EmGet("sound", 0)!.Str("id") == "bell");
        {
            // hear it: the bank of the sound is found and one of its recordings plays, then stops
            V3.EmSelect(0); await Pump(100);
            bool haveSt = File.Exists(Path.Combine(Paths.Game, "cache", "root_streaming.pak"));
            if (!haveSt) rep.Add("hear: the scratch game has no root_streaming.pak, so the sound checks are skipped (try: bmbcli ambwav)");
            var ai = AmbSound.Of("bell");
            if (!haveSt) { Ok("hear: without the game's streaming pack the panel says so", V3.SndBtn == null); goto heard; }
            Ok($"hear: the bell's bank is found ({ai?.Bank}, {ai?.Waves.Count} sounds)", ai != null && ai.Waves.Count > 0);
            var wav = AmbSound.Wav("bell", 0);
            Ok($"hear: a recording decodes ({wav?.Length} bytes)", wav != null && wav.Length > 1000);
            Ok("hear: the panel has the Hear it button", V3.SndBtn != null);
            V3.SndToggle(); await Pump(150);
            Ok("hear: it plays", V3.SndPlaying);
            Shot("emit_2b_hear");
            V3.SndToggle(); await Pump(100);
            Ok("hear: it stops", !V3.SndPlaying);
            heard:;
        }
        {
            // an own sound whose file is gone does not break the export: the game's sound entry stays
            V3.EmFieldTest("own", "missing_file.wav"); undo++; await Pump(100);
            var oe = V3.EmGet("sound", 0)!;
            Ok("own sound: a missing file leaves the game's sound entry", EmitterSound.ProxyUid(oe, 123) == 123 && EmitterSound.OwnPath(oe) == null);
            Shot("emit_2c_own_panel");
            V3.EmFieldTest("own", null); undo++; await Pump(100);
        }
        V3.EmFieldTest("link", key); undo++; await Pump(100);
        V3.PlayT = 3; V3.AnimTimeMoved(); await Pump(150);
        Shot("emit_3_sound_linked_3s");
        Ok("a sound can follow a moving object", V3.EmGet("sound", 0)!.Str("link") == key);
        {
            var se = V3.EmGet("sound", 0)!;
            Ok("a linked sound is measured from its object (lx / ly / lz)", se.ContainsKey("lx") && se.ContainsKey("ly") && se.ContainsKey("lz"));
            // at the time 0 it is where it was before it was linked; the object has turned 90 degrees at 3 s, so the sound has gone round with it
            V3.PlayT = 0; V3.AnimTimeMoved(); await Pump(100);          // the object stands at its first spot at 0 s (its first key)
            var p0 = V3.EmPosOf("sound", 0)!;
            Ok($"linked sound at rest keeps its world place ({p0[0]:0.#}, {p0[2]:0.#} vs {se.Num("x"):0.#}, {se.Num("z"):0.#})", Math.Abs(p0[0] - se.Num("x")) < 0.1 && Math.Abs(p0[2] - se.Num("z")) < 0.1);
            // the handles: drag the red arrow
            V3.EmSelect(0); await Pump(100);
            var hs = V3.EmHandleScreen("x");
            Ok("the picked sound has move handles", hs != null);
            if (hs != null)
            {
                var before = V3.EmPosOf("sound", 0)!;
                G.SimDown(hs.Value.X, hs.Value.Y); G.SimMove(hs.Value.X + 25, hs.Value.Y); G.SimMove(hs.Value.X + 60, hs.Value.Y); G.SimUp(hs.Value.X + 60, hs.Value.Y); undo++; await Pump(150);
                var after = V3.EmPosOf("sound", 0)!;
                Ok($"dragging an arrow moves it ({before[0]:0.#},{before[2]:0.#} -> {after[0]:0.#},{after[2]:0.#})", Math.Abs(after[0] - before[0]) + Math.Abs(after[2] - before[2]) > 0.5);
                Shot("emit_3b_handles");
            }
            V3.PlayT = 0; V3.AnimTimeMoved(); await Pump(100);
        }

        V3.SetSub("fx"); await Pump(300);
        Ok("Particles sub-tab: shows", V3.FxTab);
        V3.PlayT = 0; V3.AnimTimeMoved();
        V3.EmitAddTest(new[] { r0[0] - 20, r0[1] + 0.5, r0[2] + 10 }, null); undo++; await Pump(100);
        V3.EmitAddTest(new[] { r0[0], r0[1] + 0.5, r0[2] - 20 }, key); undo++; await Pump(100);
        Ok("two effects are added", V3.EmCountOf("fx") == 2);
        V3.EmFieldTest("start", "trigger"); undo++;
        Shot("emit_4_effects");
        V3.EmSelect(0); await Pump(100);
        Shot("emit_5_effect_panel");
        V3.EmFieldTest("rot", 90.0); undo++; await Pump(100);
        Ok("an effect can be turned", Math.Abs(V3.EmGet("fx", 0)!.Num("rot") - 90) < 0.01);
        V3.FxPlayTest(); await Pump(600);
        Ok("the effect preview plays", V3.FxPlaying);
        Shot("emit_5b_effects_playing");
        V3.FxPlayTest(); await Pump(100);
        Ok("the effect preview stops", !V3.FxPlaying);

        // the export makes game actors for them
        try
        {
            var w = Share.Copy(D.World);
            var m = w.Objs("locations").ElementAt(D.Li).Objs("maps").ElementAt(D.Mi);
            Ok("export: the map has its sound and effects", Emitters.List(m, "sound").Count == 1 && Emitters.List(m, "fx").Count == 2 && Emitters.Uids(m).Count() == 3);
            var tiles = Bmb.Core.Layout.PlacedSpots(m).Tiles;
            Ok("export: the animated object has its tile", tiles.Any(t => t.Key == key && t.Sp.Anim != null));
        }
        catch (Exception e) { Ok("export: " + e.Message, false); }

        V3.EmitDeleteTest(); undo++; await Pump(100);
        V3.SetSub("objects"); await Pump(200);
        Ok("back in Objects: the library shows", V3.Sub == "objects");
        for (int i = 0; i < undo; i++) Undo();
        await Pump(200);
        Ok("undo: no sounds or effects left", V3.EmCountOf("sound") == 0 && V3.EmCountOf("fx") == 0 && V3.AnimatedKeys().Count == 0);
        rep.Add($"undo steps: {undo}");
    }
}
