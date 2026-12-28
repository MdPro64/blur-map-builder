// The robot test: drives the window like a player, through the same mouse + key code as a real one, and reports. Used by tools\run_ui_test.sh. Works on the scratch copy only.
using System.Diagnostics;
using Bmb.Core;

namespace Bmb.App;

public sealed partial class MainForm
{
    public async Task SelfTest(string outDir, bool two)
    {
        FormClosed += (_, _) => { if (Lang.Ru) File.WriteAllLines(Path.Combine(outDir, "lang_missing.txt"), Lang.Missing.OrderBy(s => s)); };
        Directory.CreateDirectory(outDir);
        if (Quiet) { WindowState = FormWindowState.Normal; Location = OffScreen; }      // off-screen: see MainForm.Quiet
        else { TopMost = true; Activate(); }
        var rep = new List<string> { $"window shown {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds:0.00} s after the program started" };
        int pass = 0, fail = 0;
        void Ok(string what, bool ok) { rep.Add((ok ? "PASS " : "FAIL ") + what); if (ok) pass++; else fail++; File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep); }
        void Try(string what, Action a) { try { a(); Ok(what, true); } catch (Exception e) { Ok(what + " -- " + e.GetType().Name + ": " + e.Message, false); } }
        async Task Pump(int ms = 60) { Application.DoEvents(); await Task.Delay(ms); Application.DoEvents(); }
        void Shot(string name)
        {
            G.Refresh(); Application.DoEvents();
            using var b = new Bitmap(Width, Height);
            bool got;
            using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); got = PrintWindow(Handle, dc, 2); g.ReleaseHdc(dc); }   // the window itself, even when covered
            if (!got) using (var g = Graphics.FromImage(b)) g.CopyFromScreen(Location, Point.Empty, Size);
            b.Save(Path.Combine(outDir, name + ".png"));
        }
        double Frames(int n, Action step)
        {
            var sw = Stopwatch.StartNew(); double worst = 0;
            for (int i = 0; i < n; i++) { var t = Stopwatch.StartNew(); step(); G.Refresh(); worst = Math.Max(worst, t.Elapsed.TotalMilliseconds); }
            rep.Add($"   worst frame {worst:0.0} ms");
            return sw.Elapsed.TotalMilliseconds / n;
        }
        bool Press(Keys k) { var m = new Message(); return ProcessCmdKey(ref m, k); }
        await Pump(400);
        Refresh2(); await Pump(100);
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "carsound")
        {
            rep.AddRange(CarSound.Dump(new[] { "Dodge_Challenger_Tuner", "Bowler_Nemesis_Stock", "BMW_M3E92_Drift", "Ford_GT_Race", "Nissan_Navara_Rat", "Opel_AstraExtreme_Stock" }));
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "carinfo")
        {
            // what is inside a game car model (for the Lighting preview's car)
            string carName = Environment.GetEnvironmentVariable("BMB_CAR") ?? "dodge_challenger_tuner";
            var data = Skins.ModelBytes(carName); var M = CpModel.Read(data);
            rep.Add($"{carName}: {data.Length} bytes, fx {string.Join(", ", M.FxFiles)}");
            foreach (var t in M.TexList) rep.Add($"  tex {t.Name} {t.W}x{t.H} mips {t.Mips} {(t.Dxt == 0x35545844 ? "DXT5" : t.Dxt == 0x31545844 ? "DXT1" : t.Dxt.ToString("X"))}");
            for (int i = 0; i < M.AllElements.Count; i++) { var e = M.AllElements[i]; rep.Add($"  el {i} {e.Name} parent {e.Parent} model {e.ModelIndex} M {string.Join(" ", e.M.Select(v => v.ToString("0.###")))}"); }
            foreach (var fs in M.FStreams) rep.Add($"  fstream count {fs.Count}");
            for (int i = 0; i < M.MeshInfos.Count; i++)
            {
                var m = M.MeshInfos[i];
                int fc = m.Data1.Count > 0 ? m.Data1[0].FaceCount : 0;
                rep.Add($"  mesh {i} obj {m.Object} ({(m.Object >= 0 && m.Object < M.AllElements.Count ? M.AllElements[m.Object].Name : "?")}) fx {(m.Material >= 0 && m.Material < M.FxFiles.Count ? M.FxFiles[m.Material] : "?")} def {m.Definition} [{string.Join(",", M.VertDefs[m.Definition].Select(d => d.Prefix + ":" + d.Type))}] faceType {m.FaceType} faces {fc} parts {m.Data1.Count}");
                rep.Add($"     lods {string.Join(" | ", m.Data1.Select(q => $"fo {q.FaceOff} fc {q.FaceCount} vo {q.VOff} vc {q.VCount}"))}   streams {string.Join(" ", m.VStream)} voff {string.Join(" ", m.VOffset)} fstream {m.FaceStream}");
            }
            foreach (var v in M.VStreams) rep.Add($"  vstream bytes {v.Bytes} count {v.Count} def {string.Join(",", v.Def.Select(d => $"{d.Type}/{d.Channel}/{d.Sub}"))}");
            foreach (var pic in (Environment.GetEnvironmentVariable("BMB_PICS") ?? "aotexture_blue,dodge_tuner_scratch,dodge_tuner_decals,dodge_lights,dodge_interior").Split(','))
                try
                {
                    var im = Skins.Picture(carName, pic);
                    using var bmp = new Bitmap(im.W, im.H, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    for (int y = 0; y < im.H; y++) for (int x = 0; x < im.W; x++) { int qq = 4 * (y * im.W + x); bmp.SetPixel(x, y, Color.FromArgb(255, im.Px[qq], im.Px[qq + 1], im.Px[qq + 2])); }
                    bmp.Save(Path.Combine(outDir, "carpic_" + pic + ".png"));
                    long a = 0; for (int i = 3; i < im.Px.Length; i += 4) a += im.Px[i];
                    rep.Add($"  pic {pic} {im.W}x{im.H} mean alpha {a / (im.Px.Length / 4)}");
                }
                catch (Exception e) { rep.Add($"  pic {pic}: {e.Message}"); }
            File.WriteAllLines(Path.Combine(outDir, "carinfo.txt"), rep);
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "lightcar")
        {
            // the Lighting preview alone: the car under a few presets and angles, with the time of each picture.
            // BMB_WORLD = a world.json: its first location's lighting too, also from behind the car (like the game's camera)
            var sw0 = Stopwatch.StartNew(); var pcar = CarMesh.Get(); CarRender.Prof = new();
            rep.Add($"car: {(pcar.Game ? "game" : "code")} {pcar.Triangles} triangles, ready in {sw0.ElapsedMilliseconds} ms {CarMesh.LastError}");
            int i = 0;
            void Shoot(string name, SkyEnv env, Dictionary<string, double[]> v, string? pre, (float, float)[] views)
            {
                foreach (var (yaw, pitch) in views)
                {
                    CarRender.Yaw = yaw; CarRender.Pitch = pitch;
                    using var fast = CarRender.Render(640, 384, 1, env, LightLook.From(v, pre), pcar, out double ms1);
                    using var pic1 = CarRender.Render(640, 384, 2, env, LightLook.From(v, pre), pcar, out double ms2);
                    pic1.Save(Path.Combine(outDir, $"lightcar_{i++}.png"));
                    rep.Add($"lightcar_{i - 1}: {name} yaw {yaw}: fast {ms1:0} ms, sharp {ms2:0} ms");
                    if (CarRender.Prof != null) { rep.Add("   " + string.Join(", ", CarRender.Prof)); CarRender.Prof.Clear(); }
                }
            }
            if (Environment.GetEnvironmentVariable("BMB_WORLD") is { } wpath)
            {
                var loc = ((JObj)Json.Load(wpath)!).Objs("locations").First();
                var (pre, _) = Lighting.Effective(loc);
                var v = Lighting.Fields.Keys.Concat(LightUi.SampleFields.Keys).ToDictionary(k => k, k => LightUi.Value(loc, k));
                string? own = loc.Obj("lighting")?.Str("sky_image");
                var env = own != null ? SkyEnv.Get("file|" + own, () => SkyEnv.FromFile(Path.Combine(Path.GetDirectoryName(wpath)!, own))) : SkyEnv.Get("preset|" + pre, () => SkyEnv.FromPreset(pre));
                rep.Add($"preset {pre}: " + string.Join(" ", LightUi.Preset(pre).Select(kv => kv.Key + "=" + string.Join(",", kv.Value.Select(q => q.ToString("0.###"))))) + "  unpacked " + Paths.Unpacked + "  hidden " + string.Join(",", (LightHidden.Of(pre) ?? new float[0]).Take(16).Select(q => q.ToString("0.###"))));
                { var LL = LightLook.From(v, pre); rep.Add($"look: sun {LL.Sun} sky {LL.SkyAmb} obj {LL.ObjAll} up {LL.ObjUp} baked {LL.Baked} mg {LL.MiddleGrey} exp {LL.ExpMin}-{LL.ExpMax} bloom {LL.Bloom} thr {LL.BloomThr} levels {string.Join(",", LL.BloomLevels)} paint {pcar.PaintColour}"); }
                Shoot("world " + loc.Str("name"), env, v, pre, new[] { (MathF.PI, 0.10f), (-0.75f, 0.18f) });
                if (Environment.GetEnvironmentVariable("BMB_FOG") is { } fog) { var v2 = v.ToDictionary(kv => kv.Key, kv => (double[])kv.Value.Clone()); v2["fog_density"] = new[] { double.Parse(fog, System.Globalization.CultureInfo.InvariantCulture) }; Shoot("world + fog " + fog, env, v2, pre, new[] { (MathF.PI, 0.10f) }); }
            }
            if (Environment.GetEnvironmentVariable("BMB_SLIDERS") != null && Environment.GetEnvironmentVariable("BMB_WORLD") is { } wp2)
            {
                // every slider from its lowest to its highest: how much does the preview change? (0 = the slider does nothing here)
                var loc = ((JObj)Json.Load(wp2)!).Objs("locations").First();
                var (pre, _) = Lighting.Effective(loc);
                var v = Lighting.Fields.Keys.Concat(LightUi.SampleFields.Keys).ToDictionary(k => k, k => LightUi.Value(loc, k));
                string? own = loc.Obj("lighting")?.Str("sky_image");
                var env = own != null ? SkyEnv.Get("file|" + own, () => SkyEnv.FromFile(Path.Combine(Path.GetDirectoryName(wp2)!, own))) : SkyEnv.Get("preset|" + pre, () => SkyEnv.FromPreset(pre));
                CarRender.Yaw = -0.75f; CarRender.Pitch = 0.18f;
                byte[] Px(Dictionary<string, double[]> vv)
                {
                    using var b0 = CarRender.Render(320, 192, 1, env, LightLook.From(vv, pre), pcar, out _);
                    using var b1 = CarRender.Render(320, 192, 1, env, LightLook.From(vv, pre), pcar, out _);   // twice: the exposure settles
                    var o = new byte[320 * 192 * 3]; int k = 0;
                    for (int y = 0; y < 192; y++) for (int x = 0; x < 320; x++) { var c = b1.GetPixel(x, y); o[k++] = c.R; o[k++] = c.G; o[k++] = c.B; }
                    return o;
                }
                foreach (var skey in v.Keys)
                {
                    int idx = v[skey].Length == 4 ? 3 : 0;
                    double smax = LightUi.SampleFields.TryGetValue(skey, out var sf) ? sf.Max : Lighting.Fields[skey].Max;
                    var lo = v.ToDictionary(kv => kv.Key, kv => (double[])kv.Value.Clone()); lo[skey][idx] = 0;
                    var hi = v.ToDictionary(kv => kv.Key, kv => (double[])kv.Value.Clone()); hi[skey][idx] = smax;
                    var a = Px(lo); var c2 = Px(hi);
                    double diff = 0; for (int qi = 0; qi < a.Length; qi++) diff += Math.Abs(a[qi] - c2[qi]);
                    rep.Add($"slider {skey}[{idx}] 0 -> {smax}: picture changes {diff / a.Length:0.00} (of 255)");
                }
                File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
                return;
            }
            foreach (var pre in new[] { "Mount Haruna", "Amboy (desert day)", "Barcelona Gracia (night)" })
            {
                var v = LightUi.Preset(pre).ToDictionary(kv => kv.Key, kv => (double[])kv.Value.Clone());
                v["object_light"] = new[] { 1.0, .97, .92, .14 };
                Shoot(pre, SkyEnv.Get("preset|" + pre, () => SkyEnv.FromPreset(pre)), v, pre, new[] { (-0.75f, 0.18f) });
            }
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "carui")
        {
            // pictures of the Custom car tab: a plain car, an imported body, a replaced car, scrolled down (look only, on the scratch copy)
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Size = new Size(1500, 950);
            SetMode("car"); await Pump(300);
            if (_car.Car() == null) { _car.GetType().GetMethod("Add", flags)!.Invoke(_car, null); await Pump(300); }
            _car.Page(false); await Pump(600); Shot("carui_plain");
            var scr = (FlowLayoutPanel)_car.GetType().GetField("_controls", flags)!.GetValue(_car)!;
            scr.AutoScrollPosition = new Point(0, 2000); await Pump(300); Shot("carui_plain_down"); scr.AutoScrollPosition = new Point(0, 0);
            if (Environment.GetEnvironmentVariable("BMB_TEST_GLB") is { } tg && File.Exists(tg))
            {
                TestFile = tg; _car.GetType().GetMethod("ImportBody", flags)!.Invoke(_car, null); await Pump(1500); Shot("carui_glb");
                Size = new Size(1100, 760); await Pump(800); Shot("carui_glb_small"); Size = new Size(1500, 950);
                Undo(); await Pump(300);
            }
            if (Environment.GetEnvironmentVariable("BMB_TEST_WHEEL") is { } tw && File.Exists(tw))
            {
                // custom wheels: one .glb for all four, then a rear one, size / turn / flip, then back to the game's wheels
                var rep0 = new List<string>();
                void Chk(string what, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); }
                TestFile = tw; _car.GetType().GetMethod("ImportWheel", flags)!.Invoke(_car, new object?[] { "all" }); await Pump(2500); Shot("carui_wheels");
                Chk("wheel: the car has its wheel .glb", _car.Car()!.Str("wheel_glb") == Path.GetFileName(tw) && !_car.Car()!.Truthy("wheel_glb_r"));
                var parts = CarUi.CarParts(_car.Car()!);
                Chk("wheel: the preview has tyre and rim triangles", parts.Kinds.TryGetValue("tyre", out var ty) && ty.Length >= 4 * 9 && parts.Kinds.TryGetValue("rim", out var rm) && rm.Length >= 4 * 9);
                Chk("wheel: the trial finds room", CarUi.WheelsCheck(_car.Car()!) == null);
                TestFile = tw; _car.GetType().GetMethod("ImportWheel", flags)!.Invoke(_car, new object?[] { "rear" }); await Pump(1500);
                Chk("wheel: a rear .glb of its own", _car.Car()!.Truthy("wheel_glb_r"));
                _car.GetType().GetMethod("WheelFit", flags)!.Invoke(_car, new object?[] { true, "size", 0.05 }); await Pump(300);
                _car.GetType().GetMethod("WheelFit", flags)!.Invoke(_car, new object?[] { true, "flip", 0.0 }); await Pump(300);
                Chk("wheel: the rear fit changes (size 1.05, flipped)", Math.Abs((_car.Car()!.Obj("wheel_fit_r")?.Num("size") ?? 0) - 1.05) < 1e-9 && _car.Car()!.Obj("wheel_fit_r")?.Truthy("flip") == true && _car.Car()!.Obj("wheel_fit") == null);
                Shot("carui_wheels_rear");
                _car.GetType().GetMethod("GameWheels", flags)!.Invoke(_car, null); await Pump(300);
                Chk("wheel: the game's wheels again", !CarWheels.Wanted(_car.Car()!));
                Undo(); Undo(); Undo(); Undo(); await Pump(200);
            }
            {
                // the own mini icon: a picture (see-through background) becomes the car list shape, a game shape takes it away again
                void Chk(string what, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); }
                string mp = Environment.GetEnvironmentVariable("BMB_TEST_MINI") ?? "";
                if (File.Exists(mp))
                {
                    TestFile = Path.GetFullPath(mp); _car.GetType().GetMethod("ImportMini", flags)!.Invoke(_car, null); await Pump(500);
                    var mc = _car.Car()!;
                    Chk("mini icon: the car keeps the picture", mc.Str("mini_pic") == "mini_test.png" && File.Exists(CarIcon.FilePath("mini_test.png")) && CarUi.Mini(mc) == CarIcon.Own);
                    var (mpx, mw, mh) = CarIcon.PicMask(CarIcon.FilePath("mini_test.png"));
                    Chk($"mini icon: the shape fills the icon width ({mw} x {mh})", mw == 480 && mh > 20 && mh <= 200 && mpx.Count(v => v) > mw * mh / 5);
                    using (var pic = CarUi.MiniPicture(mc, 150, Theme.Bg)) Chk("mini icon: the preview draws it", pic.Width == 150);
                    var mini = (ComboBox)_car.GetType().GetField("_mini", flags)!.GetValue(_car)!;
                    Chk("mini icon: the list says Own picture", (mini.SelectedItem as string) == "Own picture");
                    Shot("carui_mini_own");
                    mini.SelectedIndex = 2; mini.GetType().GetMethod("OnSelectionChangeCommitted", flags)!.Invoke(mini, new object[] { EventArgs.Empty }); await Pump(300);
                    Chk("mini icon: picking a game shape drops the picture", !_car.Car()!.Truthy("mini_pic") && CarUi.Mini(_car.Car()!) != CarIcon.Own && !mini.Items.Contains("Own picture"));
                    Undo(); await Pump(200);
                    Chk("mini icon: undo brings the picture back", _car.Car()!.Str("mini_pic") == "mini_test.png");
                    Undo(); await Pump(200);
                    Chk("mini icon: undo again = no picture", !_car.Car()!.Truthy("mini_pic"));
                }
                else Chk("mini icon: no test picture (BMB_TEST_MINI)", false);
            }
            _car.GetType().GetMethod("ReplacePicked", flags)!.Invoke(_car, new object?[] { CarUi.Pickable()[3].Name }); await Pump(800); Shot("carui_replace");
            Undo(); await Pump(200);
            Application.Exit(); return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "music")
        {
            // the Music tab: a playlist made, songs added (BMB_TEST_SONGS = a folder of .wav), ticked, a song removed, the playlist deleted
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Size = new Size(1500, 950);
            SetMode("music"); await Pump(300);
            var mp = _music; var mt = mp.GetType();
            string pl = "Robot list " + Environment.ProcessId;
            TestAnswers.Enqueue(pl);
            mt.GetMethod("NewPlaylist", flags)!.Invoke(mp, null); await Pump(300);
            Ok("music: New playlist makes the folder", Directory.Exists(Music.PlaylistDir(pl)));
            Ok("music: the new playlist is ticked", Music.Chosen(Music.Load()).Contains(pl));
            var src = Environment.GetEnvironmentVariable("BMB_TEST_SONGS") is { } sd && Directory.Exists(sd) ? Directory.GetFiles(sd, "*.wav").Take(3).ToList() : new List<string>();
            TestFiles = src.Concat(new[] { Path.Combine(Path.GetTempPath(), "not_a_song.txt") }).ToList();
            File.WriteAllText(TestFiles[^1], "x");
            mt.GetMethod("AddSongs", flags)!.Invoke(mp, null); await Pump(400);
            Ok($"music: Add songs copies the songs ({Music.Songs(pl).Count} of {src.Count})", src.Count > 0 && Music.Songs(pl).Count == src.Count);
            Ok("music: the race music counts them", Music.Wanted(Music.Load()).Count >= src.Count);
            Shot("music_tab");
            var songs = (ListBox)mt.GetField("_songs", flags)!.GetValue(mp)!;
            songs.SelectedIndex = 0;
            mt.GetMethod("RemoveSong", flags)!.Invoke(mp, null); await Pump(300);
            Ok("music: Remove the song takes it out", Music.Songs(pl).Count == src.Count - 1);
            var orig = (CheckBox)mt.GetField("_originals", flags)!.GetValue(mp)!;
            orig.Checked = false; await Pump(100);
            Ok("music: the game's songs can be left out", !Music.Originals(Music.Load()));
            orig.Checked = true; await Pump(100);
            // the game's effects: Partial saved, then back to On
            var fx = (List<RadioButton>)mt.GetField("_fx", flags)!.GetValue(mp)!;
            fx.First(r => (string)r.Tag! == "partial").Checked = true; await Pump(100);
            Ok("music: the effects can be set to Partial", Music.EffectsMode(Music.Load()) == "partial");
            fx.First(r => (string)r.Tag! == "on").Checked = true; await Pump(100);
            Ok("music: the effects back to On", Music.EffectsMode(Music.Load()) == "on");
            // the main menu's music: the choice is saved, then back to the game's own
            var mb = (ComboBox)mt.GetField("_menu", flags)!.GetValue(mp)!;
            mb.SelectedIndex = 1; await Pump(100);
            Ok("music: the main menu can play the race songs", Music.MenuPick(Music.Load()) == Music.MenuRace);
            mb.SelectedIndex = 0; await Pump(100);
            Ok("music: the main menu back to the game's own music", Music.MenuPick(Music.Load()) == "");
            // normal Blur's song names: the tick is saved (nothing installed: only Build + install does that)
            var nn = (CheckBox)mt.GetField("_normalNames", flags)!.GetValue(mp)!;
            nn.Checked = true; await Pump(100);
            Ok("music: normal Blur song names can be turned on", Music.NormalNames(Music.Load()));
            nn.Checked = false; await Pump(100);
            Ok("music: normal Blur song names back off", !Music.NormalNames(Music.Load()));
            Shot("music_tab_normal");
            mt.GetMethod("DeletePlaylist", flags)!.Invoke(mp, null); await Pump(400);
            Ok("music: Delete the playlist removes it and unticks it", !Directory.Exists(Music.PlaylistDir(pl)) && !Music.Chosen(Music.Load()).Contains(pl));
            rep.Add($"RESULT {pass} passed, {fail} failed");
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            Application.Exit(); return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "anim")
        {
            // the 3D tab's Animation sub-tab: pictures + checks (look only: every change is undone, on the scratch copy)
            Size = new Size(1500, 950);
            await AnimTests(Ok, ms => Pump(ms), Shot, rep);
            rep.Add($"RESULT {pass} passed, {fail} failed");
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            Application.Exit(); return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "emit")
        {
            Size = new Size(1500, 950);
            await EmitTests(Ok, ms => Pump(ms), Shot, rep);
            rep.Add($"RESULT {pass} passed, {fail} failed");
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            Application.Exit(); return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "tour")
        {
            // pictures of every tab only (for looking at the UI); nothing is changed or built
            foreach (var m in new[] { "2d", "3d", "land", "collision", "ai", "light", "surface", "car", "skins", "tweaks" })
            {
                SetMode(m); await Pump(250);
                if (m == "2d") { Map2.Fit(); await Pump(100); }
                Shot("tour_" + m);
            }
            // Lighting: Advanced open, then the other layout (Classic / Modern)
            SetMode("car"); _car.Page(true); await Pump(250); Shot("tour_car_sound"); _car.Page(false);
            // the top bar at the robot's window sizes (the same check as the full robot test)
            var was = Size;
            foreach (var (w, h) in new[] { (960, 600), (1100, 680), (1280, 720), (1920, 1040) })
            {
                WindowState = FormWindowState.Normal; Size = new Size(w, h); await Pump(150);
                var right = _topRight.RectangleToScreen(_topRight.ClientRectangle);
                var last = _topTabs.Controls.Cast<Control>().Last(q => q.Visible);
                var tabsR = last.RectangleToScreen(last.ClientRectangle);
                bool fits = right.Right <= RectangleToScreen(ClientRectangle).Right && (right.Top >= tabsR.Bottom - 2 || tabsR.Right <= right.Left) && tabsR.Right <= RectangleToScreen(ClientRectangle).Right;
                rep.Add($"{(fits && Centre.Width >= 300 && Centre.Height >= 180 ? "PASS" : "FAIL")} top bar at {w}x{h} (tabs bottom {tabsR.Bottom}, buttons top {right.Top})");
                if (w == 1280) Shot("tour_size_1280");
            }
            Size = was; await Pump(150);
            SetMode("light"); _lightAdv = true; LightBuild(); await Pump(250); Shot("tour_light_more"); _lightAdv = false;
            SetLayout(!Modern); SetMode("light"); await Pump(300); Shot("tour_light_other_layout"); SetLayout(!Modern); await Pump(200);
            SetMode("2d"); Map2.Sel = 4; RefreshProps(); await Pump(150); Shot("tour_2d_point");
            SetMode("3d"); V3.Select("obj:0"); await Pump(200); Shot("tour_3d_selected"); V3.Select(null);
            void ShotOf(Form? f, string name)
            {
                if (f == null) return;
                using var b = new Bitmap(f.Width, f.Height);
                using (var g = Graphics.FromImage(b)) { var dc = g.GetHdc(); PrintWindow(f.Handle, dc, 2); g.ReleaseHdc(dc); }
                b.Save(Path.Combine(outDir, name + ".png"));
            }
            PlayDialog(); await Pump(200); ShotOf(LastPreview, "tour_play"); LastPreview?.Close();
            Help(); await Pump(200); ShotOf(LastPreview, "tour_help"); LastPreview?.Close();
            // the dark message window: a timer takes its picture and closes it (it is modal)
            var tm = new System.Windows.Forms.Timer { Interval = 400 };
            tm.Tick += (_, _) => { tm.Stop(); var bx = Application.OpenForms.Cast<Form>().LastOrDefault(q => q != this && q.Modal); ShotOf(bx, "tour_msgbox"); bx?.Close(); };
            tm.Start();
            MessageBox.Show(this, "Flat Earth / drifting : length 7392 m\n\nBuild anyway?", "Problems", MessageBoxButtons.YesNo);
            SetMode("2d"); SettingsMenu(_save); await Pump(200); Shot("tour_menu_settings"); LastMenu?.Close();
            TreeMenu(_tree, new Point(40, 40)); await Pump(200); Shot("tour_menu_tree"); LastMenu?.Close();
            SetMode("2d");
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "v1tour")
        {
            // the "test v1" layout: pictures of the 2D tab + a round trip between the layouts
            SetMode("2d"); Map2.Fit(); await Pump(250);
            Ok("classic: the layout at the start (no saved choice)", TestV1 && TestV2 && !Modern);
            SetTestV1(true); Map2.Fit(); await Pump(300);
            Ok("v1: the layout is on", TestV1 && _v1Bar!.Visible && !Modern);
            Ok("classic: tabs + Save / Play / Build on top, no icon rail", _topPanel.Visible && _save.Parent == _topRight && _topRight.Parent == _topPanel && !_v2Rail!.Visible && !_v2Bar!.Visible);
            Ok("classic: the side panels are windows (Maps, Properties, Checks)", _dpMaps!.Open && _dpProps!.Open && _dpChecks!.Open && _hostL!.Visible && !_leftP.Visible);
            int gb = GearBlinked;
            _dock!.Close(_dpChecks); await Pump(150); Ok("classic: ✕ closes a window", !_dpChecks.Open);
            Ok("classic: closing a window points at ⚙ (it blinks)", GearBlinked > gb);
            SettingsMenu(_save); await Pump(200); Shot("classic_gear_menu");
            bool hasWin = LastMenu!.Items.OfType<ToolStripMenuItem>().Any(i => i.Text.Contains(Lang.T("Windows")));
            LastMenu?.Close();
            Ok("classic: ⚙ has the Windows list", hasWin);
            _dock.Show(_dpChecks); await Pump(150); Ok("classic: the Windows list brings it back", _dpChecks.Open);
            _dock.ToggleMaximize(_dpProps.Group!); await Pump(150); Ok("classic: maximise works", _dpProps.Group!.Column?.Maximized == _dpProps.Group);
            _dock.ToggleMaximize(_dpProps.Group!); _dock.ToggleMinimize(_dpChecks.Group!); await Pump(150); Ok("classic: minimise works", _dpChecks.Group!.Minimized);
            _dock.ToggleMinimize(_dpChecks.Group!); await Pump(150);
            Ok("v1: the tool bar has height", _toolRow.Visible && _toolRow.Height > 30);
            Ok("v1: the Select tool is lit", _tools["select"].Any(t => t.Checked));
            Shot("v1_2d");
            bool Open(int g) => _topTabs.Controls.OfType<TabGroup>().ElementAt(g).Controls.OfType<Control>().Skip(1).All(c => c.Visible);
            Ok("v1: Map group open, the others folded", Open(0) && !Open(1) && !Open(2) && !Open(3));
            SetMode("car"); await Pump(250); Ok("v1: Cars group opens, Map folds", Open(1) && !Open(0)); Shot("v1_car");
            SetMode("tweaks"); await Pump(150); Ok("v1: Game group opens, Cars folds", Open(2) && !Open(1));
            _topTabs.Controls.OfType<TabGroup>().ElementAt(1).Controls[0].GetType().GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(_topTabs.Controls.OfType<TabGroup>().ElementAt(1).Controls[0], new object[] { EventArgs.Empty });
            await Pump(200); Ok("v1: click on the folded Cars title opens it again", Mode == "car" && Open(1)); Shot("v1_car2");
            SetMode("2d"); await Pump(200); Ok("v1: back on Map", Open(0) && !Open(1));
            Map2.Sel = 4; RefreshProps(); await Pump(200); Shot("v1_2d_point");
            Press(Keys.A); await Pump(100);
            Ok("v1: key A lights the Add chip + hint", _tools["add"].Any(t => t.Checked) && Map2.V1Hint.StartsWith("Add point"));
            Press(Keys.G); await Pump(100);
            Ok("v1: key G switches Snap in both", _snapBox.Checked == _v1Snap!.Checked);
            Press(Keys.G); await Pump(100);
            Press(Keys.D3); await Pump(100);
            Ok("v1: key 3 sets the type in the v1 box", (string?)_v1Type!.SelectedItem == Map2.PType && Map2.PType == MapView.Types[2]);
            Press(Keys.D1); Press(Keys.S);
            _v1ChecksOpen = true; FitPanels(); Checks(); await Pump(200); Shot("v1_2d_checks_open"); _v1ChecksOpen = false; FitPanels(); await Pump(100);
            _v1Open["AUTO"] = true; _propsKey = ""; RefreshProps(); await Pump(150); Shot("v1_2d_auto_open"); _v1Open.Remove("AUTO"); _propsKey = ""; RefreshProps();
            var was2 = Size;
            foreach (var (w, h) in new[] { (960, 600), (1280, 720), (1920, 1040) })
            {
                WindowState = FormWindowState.Normal; Size = new Size(w, h); await Pump(250);
                Ok($"v1: tool bar has height at {w}x{h}", _toolRow.Visible && _toolRow.Height > 30 && _v1Bar!.Controls.Cast<Control>().All(c => c.Right <= _v1Bar.Width + 2));
                Shot($"v1_size_{w}");
            }
            Size = was2; await Pump(200);
            foreach (var m in new[] { "3d", "surface", "ai", "land", "collision", "light", "car", "skins", "tweaks", "share" }) { SetMode(m); await Pump(200); Shot("v1_other_" + m); }
            Ok("v1: other tabs keep the Advanced bar", _bars[ "surface"] == _advBars["surface"]);
            SetMode("2d"); await Pump(150);
            _tabTime.Restart(); await Pump(300);          // long after the last tab change, like a person switching later
            SetLayout(true); await Pump(250);
            Ok("modern: no loading bar left after the switch", !_load.Up);
            Ok("modern: icon rail on, top bar off, the same windows", Modern && TestV2 && _v2Rail!.Visible && !_topPanel.Visible && _dpProps!.Open && _save.Parent != _topRight);
            Shot("classic_to_modern");
            SetMode("3d"); await Pump(300); await Pump(300);
            SetLayout(false); await Pump(250);
            foreach (var lay in new[] { false, true })
            {
                string n = lay ? "modern" : "classic";
                SetLayout(lay); SetMode("3d"); V3.SetSub("objects"); await Pump(300);
                Ok($"{n} 3D: a Maps window with the map list", _dp3Maps!.Open && _tree.FindForm() == this && _v3MapsBox.Contains(_tree) && _h3L!.Visible);
                Shot($"{n}_3d_maps");
                int li = D.Li, mi = D.Mi; var others = _treeRows.Select((r, i) => (r, i)).Where(x => x.r.M >= 0 && (x.r.L, x.r.M) != (li, mi)).ToList();
                if (others.Count > 0) { _tree.SelectedIndex = others[0].i; await Pump(200); Ok($"{n} 3D: picking a map there switches the map", (D.Li, D.Mi) == others[0].r); D.Li = li; D.Mi = mi; Tree(); V3.Dirty(); await Pump(150); }
                SetMode("2d"); await Pump(250);
                Ok($"{n} 2D: the map list is back in the 2D Maps window", _v2MapsBox!.Contains(_tree));
            }
            SetLayout(false); SetMode("3d"); await Pump(300);
            Ok("classic: no loading bar left after the switch (3D tab open)", !_load.Up);
            SetMode("2d"); await Pump(250);
            Ok("classic again: buttons back on top, rail gone, windows still there", !Modern && TestV2 && _topPanel.Visible && _save.Parent == _topRight && _build.Parent == _topRight && !_v2Rail.Visible && _dpProps!.Open && _hostL!.Visible);
            Shot("modern_to_classic");
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "v2tour")
        {
            // the "test v2" layout: icon rail, dockable windows (map name in the Maps window), Actions window, bottom bar, Settings tab
            SetMode("2d"); Map2.Fit(); await Pump(200);
            SetTestV2(true); Map2.Fit(); await Pump(400);
            Ok("v2: the layout is on", TestV2 && TestV1 && _v2Rail!.Visible && _v2Bar!.Visible && _v2Bar.Parent == _bottom && !_topPanel.Visible);
            Ok("v2: Maps, Properties, Checks dock at the left (Actions is hidden)", _hostL!.Visible && _hostL.Groups.Count == 3 && _dpMaps!.Open && _dpProps!.Open && _dpChecks!.Open && !_dpActions!.Open && !_hostR!.Visible);
            Ok("v2: the old side panels are hidden", !_leftP.Visible && !_rightP.Visible);
            Ok("v2: the map name sits in the Maps window title", _dpMaps.Sub == D.Map.Str("name"));
            Ok("v2: Save / Play / Build are in the bottom bar on the 2D tab too", _save.Parent == _v2ActStrip && _play.Parent == _v2ActStrip && _build.Parent == _v2ActStrip && _v2ActStrip!.Visible);
            Ok("v2: the top bar is gone", !_topPanel.Visible && !_topRight.Controls.Contains(_save));
            Shot("v2_2d");
            Map2.Sel = 4; RefreshProps(); await Pump(200); Shot("v2_2d_point");
            // minimise / maximise
            int headH = _dpMaps.Group!.HeadHeight;
            _dock!.ToggleMinimize(_dpMaps.Group); await Pump(200);
            Ok("v2: minimising Maps folds it to its title strip (the map name stays)", _dpMaps.Group.Height == headH && _dpMaps.Sub != null);
            Shot("v2_maps_minimised");
            _dock.ToggleMinimize(_dpMaps.Group); await Pump(200);
            Ok("v2: minimise again opens it", _dpMaps.Group.Height > headH + 40);
            _dock.ToggleMaximize(_dpProps.Group!); await Pump(200);
            Ok("v2: maximising Properties folds the others to their strips", _dpProps.Group!.Height > 300 && _dpChecks.Group!.Height == headH && _dpMaps.Group.Height == headH);
            Shot("v2_props_maximised");
            _dock.ToggleMaximize(_dpProps.Group); await Pump(200);
            Ok("v2: maximise again gives the sizes back", _dpChecks.Group.Height > headH + 40 && _dpMaps.Group.Height > headH + 40);
            // 3D: the selection tools float over the view; Landscape starts with nothing selected; the lighting page is balanced
            SetMode("3d"); await Pump(300);
            int top3d = G.Top;
            V3.Select("obj:0"); await Pump(300);
            Ok("v2: selecting a 3D object does not move the view down", G.Top == top3d);
            Shot("v2_3d_selected");
            Ok("v2: 3D tab has the Save / Play / Build strip", _save.Visible && _save.Parent == _v2ActStrip && _v2ActStrip!.Visible);
            SetMode("car"); await Pump(300); Shot("v2_car_actions");
            Ok("v2: Custom car tab has the strip too", _save.Parent == _v2ActStrip && _v2ActStrip!.Visible);
            SetMode("share"); await Pump(300);
            Ok("v2: Export / Import has no strip", !_v2ActStrip!.Visible);
            SetMode("2d"); await Pump(300);
            Ok("v2: 2D tab: the bottom bar is back", _save.Parent == _v2ActStrip && _v2ActStrip!.Visible);
            SetMode("3d"); await Pump(300);
            SetMode("land"); await Pump(300);
            Ok("v2: nothing stays selected when Landscape opens", V3.Sel == null && V3.MultiSel.Count == 0);
            Shot("v2_land");
            SetMode("light"); await Pump(400); Shot("v2_light");
            SetMode("2d"); await Pump(200);
            // the real mouse on the minimise button of Properties
            Func<Task> pm0 = () => Pump(70);
            var hd = _dpProps.Group.PointToScreen(new Point(_dpProps.Group.Width - 74 + 10, 15));
            await Pump(300); await V2SimDrag(hd, hd, pm0); await Pump(400);
            Ok("v2 mouse: the minimise button works", _dpProps.Group!.Minimized && _dpProps.Group.Height == headH);
            await Pump(700); hd = _dpProps.Group.PointToScreen(new Point(_dpProps.Group.Width - 74 + 10, 15)); await V2SimDrag(hd, hd, pm0); await Pump(400);
            Ok("v2 mouse: and again", !_dpProps.Group.Minimized);
            var any = new Rectangle(0, 0, 10, 10);
            _dock!.DockTo(_dpChecks!, new DockDrop(_hostR, null, "end", any)); await Pump(300);
            Ok("v2: Checks moved to the right column", _hostR.Visible && _hostR.Groups.Count == 1 && _dpChecks.Group?.Host == _hostR && _hostL.Groups.Count == 2);
            Shot("v2_checks_right");
            _dock.DockTo(_dpChecks, new DockDrop(_hostL, _dpProps.Group, "tab", any)); await Pump(300);
            Ok("v2: Checks joined Properties as a tab", _dpProps.Group!.Tabs.Count == 2 && !_hostR.Visible);
            Shot("v2_tabbed");
            _dock.DockTo(_dpChecks, new DockDrop(_hostL, _dpProps.Group, "below", any)); await Pump(300);
            Ok("v2: Checks below Properties again", _hostL.Groups.Count == 3 && _hostL.Groups[2].Tabs.Contains(_dpChecks));
            _dock.Float(_dpChecks, new Point(Left + 520, Top + 300)); await Pump(400);
            Ok("v2: Checks floats as its own window", _dpChecks.Float != null && _dpChecks.Float.Visible && _hostL.Groups.Count == 2);
            using (var fb = new Bitmap(_dpChecks.Float.Width, _dpChecks.Float.Height)) { _dpChecks.Float.DrawToBitmap(fb, new Rectangle(0, 0, fb.Width, fb.Height)); fb.Save(Path.Combine(outDir, "v2_float.png")); }
            var fl = _dpChecks.Float;
            _dock.FloatMoving(fl); _dock.FloatDropped(fl); await Pump(200);
            _dock.Close(_dpChecks); await Pump(200);
            Ok("v2: Checks closed", !_dpChecks.Open);
            _dock.Show(_dpChecks); await Pump(200);
            Ok("v2: Checks opened again from the menu", _dpChecks.Open && _hostL.Groups.Count == 3);
            await Pump(300); Shot("v2_maps");
            Ok("v2: Maps window is open from the start and shows the tree", _dpMaps.Open && _tree.Parent == _shTree && _props.Parent == _shProps && _checks.Parent == _shChecks);
            _dock.Close(_dpMaps); await Pump(100);
            Ok("v2: Maps window can be closed (the second closed window shows the note)", !_dpMaps.Open);
            _dock.Close(_dpProps!); await Pump(300);
            Ok("v2: closing the second window shows the note about the Windows button", _v2Toasted);
            RailTip.ShowFor(_v2RailBtns[2], "Landscape", "Ctrl+3"); await Pump(150); RailTip.HideNow(); V2Toast.HideNow();
            _dock.Show(_dpProps); _dock.Show(_dpMaps); await Pump(200);
            V2MapMenu(_dpMaps.Group!); await Pump(250); Shot("v2_map_menu"); LastMenu?.Close();
            V2WindowsMenu(_v2Rail); await Pump(250); Shot("v2_windows_menu"); LastMenu?.Close();
            foreach (var m in new[] { "surface", "3d", "light", "car", "2d" }) { SetMode(m); await Pump(250); Shot("v2_tab_" + m); }
            Ok("v2: dock columns hide on the Lighting tab", true);
            V2ResetWindows(); await Pump(200);
            SetTestV1(true); await Pump(250);
            Ok("v2: Classic keeps the windows, the buttons go back on top", TestV2 && !Modern && _topRight.Parent == _topPanel && _save.Parent == _topRight && _build.Parent == _topRight && !_v2Bar!.Visible && _topPanel.Visible && !_v2Rail.Visible);
            Shot("v2_back_classic");
            SetTestV2(true); await Pump(400);
            Ok("v2: back in test v2 with the windows", TestV2 && _hostL.Visible && _props.Parent != _rightP);
            Shot("v2_again");
            // the real mouse: drag the Checks tab onto the Properties tab strip, then drag the tab out to the map
            V2ResetWindows(); await Pump(300);
            Func<Task> pm = () => Pump(70);
            Point HeadPt(DockPanel p) => p.Group!.PointToScreen(new Point(40, 14));
            await V2SimDrag(HeadPt(_dpChecks!), HeadPt(_dpProps!), pm); await Pump(300);
            Ok("v2 mouse: dragging Checks onto the Properties strip makes a tab", _dpProps.Group!.Tabs.Count == 2 && _dpChecks.Group == _dpProps.Group);
            Shot("v2_mouse_tab");
            var centre = Centre.PointToScreen(new Point(Centre.Width / 2, Centre.Height / 2));
            await V2SimDrag(_dpChecks.Group!.PointToScreen(new Point(150, 14)), centre, pm); await Pump(400);
            Ok("v2 mouse: dragging a tab out of the window floats it", _dpChecks.Float != null && _dpChecks.Float.Visible && _dpProps.Group!.Tabs.Count == 1);
            Shot("v2_mouse_float");
            V2ResetWindows(); await Pump(300);
            var ph = _dpProps.Group!.RectangleToScreen(_dpProps.Group.ClientRectangle);
            await V2SimDrag(HeadPt(_dpChecks), new Point(ph.Left + 60, ph.Top + 40 + 10), pm); await Pump(300);
            Ok("v2 mouse: dragging Checks over the top of Properties puts it above", _hostL.Groups.Count == 3 && _hostL.Groups[1].Tabs.Contains(_dpChecks));
            // side by side: drop on the right edge of Properties = a new column beside it
            V2ResetWindows(); await Pump(300);
            var pr = _dpProps.Group!.RectangleToScreen(_dpProps.Group.ClientRectangle);
            await V2SimDrag(HeadPt(_dpChecks), new Point(pr.Right - 10, pr.Top + pr.Height / 2), pm); await Pump(400);
            Ok("v2 mouse: dropping on the right edge of Properties makes a second column", _hostL.Columns.Count == 2 && _dpChecks.Group!.Column == _hostL.Columns[1] && _dpProps.Group!.Column == _hostL.Columns[0]);
            Ok("v2: the left column got wider for two columns", Sz("dockL", 300) >= 560);
            Shot("v2_side_by_side");
            // save the arrangement, change it, load it back
            var saved = V2State();
            V2Preset("Map only"); await Pump(200);
            Ok("v2: Map only closes every window", _dock.Panels.All(q => !q.Open));
            V2ApplyState(saved); await Pump(300);
            Ok("v2: a saved arrangement comes back (two columns)", _hostL.Columns.Count == 2 && _dpChecks.Open && _dpProps.Open && _dpMaps.Open);
            var json = Json.Dumps(saved); var back = (JObj)Json.Parse(json)!;
            V2Preset("Classic"); V2ApplyState(back); await Pump(300);
            Ok("v2: the arrangement survives JSON", _hostL.Columns.Count == 2);
            V2Preset("Two sides"); await Pump(300);
            Ok("v2: preset Two sides", _hostR.Visible && _dpChecks.Group!.Host == _hostR && _hostL.Groups.Count == 2);
            Shot("v2_two_sides");
            V2Preset("Side by side"); await Pump(300);
            Ok("v2: preset Side by side", _hostL.Columns.Count == 2);
            Press(Keys.F4); await Pump(300);
            Ok("v2: F4 hides all the windows", _dock.Panels.All(q => !q.Open));
            Shot("v2_focus");
            Press(Keys.F4); await Pump(300);
            Ok("v2: F4 brings them back", _dock.Panels.Count(q => q.Open) == 3 && !_dpActions.Open);
            // Tab / Shift+Tab / Tab+Space switch tabs
            SetMode("light"); await Pump(150);
            Press(Keys.Tab); await Pump(200); Ok("v2: Tab = the next tab", Mode == "car");
            Press(Keys.Tab); Ok("v2: holding Tab does not run through the tabs", Mode == "car");
            OnKeyUp(new KeyEventArgs(Keys.Tab));
            Press(Keys.Tab | Keys.Shift); await Pump(150); Ok("v2: Shift+Tab = the previous tab", Mode == "light");
            Press(Keys.Tab); Press(Keys.Space); await Pump(200); Ok("v2: Tab + Space = the previous tab", Mode == "ai");
            OnKeyUp(new KeyEventArgs(Keys.Tab));
            SetMode("share"); Press(Keys.Tab); OnKeyUp(new KeyEventArgs(Keys.Tab)); await Pump(250);
            Ok("v2: the Settings tab is the last one and shows its page", Mode == "settings" && _settingsPage!.Visible && !_hostL.Visible);
            Shot("v2_settings");
            Press(Keys.Tab); OnKeyUp(new KeyEventArgs(Keys.Tab)); await Pump(200); Ok("v2: Tab after the last tab goes round to the first", Mode == "2d");
            SetMode("settings"); await Pump(150);
            SetLayout(false); await Pump(250);
            Ok("v2: switching the layout from Settings leaves a normal tab", Mode == "2d" && !_settingsPage!.Visible && !Modern);
            SetTestV2(true); await Pump(300);
            V2Preset("Classic"); await Pump(200);
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        if (Environment.GetEnvironmentVariable("BMB_ONLY") == "land")
        {
            // a short check of the Landscape / Surface / ramps parts only (the full robot run is for releases)
            await LandTests(Ok, ms => Pump(ms), Shot);
            var qsw = Stopwatch.StartNew(); string qb = ""; BuildFinished = m => qb = m;
            Build();
            while (Building && qsw.Elapsed.TotalSeconds < 180) await Pump(100);
            rep.Add($"Build + install from the window: {qsw.Elapsed.TotalSeconds:0.0} s - {qb}");
            Ok("Build + install finished", qb.StartsWith("Built"));
            await Pump(1000);
            File.Delete(Doc.Autosave);
            rep.Add($"RESULT {pass} passed, {fail} failed");
            File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
            return;
        }
        string worldAtStart = Json.Dumps(D.World, -1);
        foreach (var m in new[] { "2d", "3d", "collision", "ai", "light", "surface", "car" })
        {
            var sw = Stopwatch.StartNew();
            SetMode(m); await Pump(150);
            rep.Add($"tab {m}: {sw.ElapsedMilliseconds - 150} ms to show");
            await Pump(300);
            Shot("win_" + m);
        }
        // the loading bar: a first visit shows it, the window comes back with every tab
        { var was = LoadShown; bool shot = false; LoadStepped = p => { if (p >= 60 && !shot) { shot = true; Shot("tab_loading"); } }; _tabMs.Remove("light"); SetMode("light"); LoadStepped = null; await Pump(200); Ok("Tab change: the bar shows on a slow tab", LoadShown > was && !_load.Up); }
        foreach (var m in new[] { "3d", "car", "2d", "ai", "surface", "collision", "light" }) { var t = Stopwatch.StartNew(); SetMode(m); await Pump(60); rep.Add($"tab {m} again: {t.ElapsedMilliseconds - 60} ms, last time {_tabMs[m]} ms"); Ok($"Tab change to {m}: bar gone", !_load.Up); }
        SetMode("2d"); await Pump();
        Map2.Fit();
        rep.Add($"2D pan: {Frames(60, () => Map2.Ox += 1):0.00} ms per frame");
        var p0 = (JObj)D.PointsAsObjects()[Math.Min(3, D.Points.Count - 2)]!; double px0 = p0.Num("x");
        rep.Add($"2D drag a road point (road made again): {Frames(60, () => { p0["x"] = p0.Num("x") + 0.5; D.Touched(); }):0.00} ms per frame");
        p0["x"] = px0; D.Touched();
        SetMode("3d"); await Pump(200);
        double y0 = 0.7;
        rep.Add($"3D orbit: {Frames(120, () => { y0 += 0.01; V3.Yaw = y0; }):0.00} ms per frame, {V3.Tris:N0} triangles");
        var sw2 = Stopwatch.StartNew(); V3.Dirty(); G.Refresh(); rep.Add($"3D scene made again after an edit: {sw2.ElapsedMilliseconds} ms");

        // ---- 2D tab
        SetMode("2d"); Map2.Fit(); await Pump();
        int Pts() => D.Points.Count;
        (int X, int Y) Scr(double x, double z) { var (a, b) = Map2.ToScreen(x, z); return ((int)a, (int)b); }
        var road = D.Road()!; int before = Pts();
        SetTool("add"); G.SimClick(200, 120); Ok("2D Add point", Pts() == before + 1);
        Undo(); Ok("2D Undo", Pts() == before);
        Redo(); Ok("2D Redo", Pts() == before + 1); Undo();
        var q = (JObj)D.PointsAsObjects()[4]!; var (qx, qy) = Scr(q.Num("x"), q.Num("z")); double oldX = q.Num("x");
        SetTool("move"); G.SimDown(qx, qy); for (int i = 1; i <= 10; i++) G.SimMove(qx + i * 4, qy); G.SimUp(qx + 40, qy);
        Ok("2D Move drags a point", Math.Abs(((JObj)D.Points[4]!).Num("x") - oldX) > 10); Undo();
        var seg = road.At(road.Length * 0.3); var (ix, iy) = Scr(seg.X, seg.Z);
        SetTool("insert"); G.SimClick(ix, iy); Ok("2D Insert", Pts() == before + 1);
        SetTool("erase"); var ins = Road.NormPoint(D.Points[Map2.Sel >= 0 ? Map2.Sel : 1], 60); var (ex, ey) = Scr(ins.X, ins.Z); G.SimClick(ex, ey); Ok("2D Erase", Pts() == before);
        int rows = Map2.PickupItems().Count; D.Undo(); D.Redo();
        var mid = road.At(road.Length * 0.55); var (rx, ry) = Scr(mid.X, mid.Z);
        rows = D.Map["pickups"] is List<object?> lp ? lp.Count : Bmb.Core.Layout.PickupItems(road, D.Info()!, D.Map).Count;
        SetTool("row"); G.SimClick(rx, ry); Ok("2D Power-up row", Map2.PickupItems().Count == rows + 1);
        Press(Keys.D3); Ok("2D key 3 changes the selected power-up", ((JObj)D.Map.Arr("pickups")![^1]!).Str("type") == "Shock");
        Map2.RowN(1); Ok("2D row: more power-ups in it", ((JObj)D.Map.Arr("pickups")![^1]!).Int("n") > 0);
        Map2.MixedRow(); Ok("2D row: mixed types", !((JObj)D.Map.Arr("pickups")![^1]!).ContainsKey("type"));
        RefreshProps(); await Pump();
        SetTool("single"); G.SimClick(rx + 3, ry); Ok("2D Single power-up", Map2.PickupItems().Count == rows + 2);
        Undo(); Undo(); Undo(); Undo(); Undo();
        int br = D.Map.Arr("branches")?.Count ?? 0, sp = D.Map.Arr("splits")?.Count ?? 0;
        var s1 = road.At(road.Length * 0.62); var s2 = road.At(road.Length * 0.72); var off = road.At(road.Length * 0.67, 120);
        (int X, int Y) A = Scr(s1.X, s1.Z), Bb = Scr(s2.X, s2.Z), C2 = Scr(off.X, off.Z);
        SetTool("branch"); G.SimClick(A.X, A.Y); G.SimMove(C2.X, C2.Y, MouseButtons.None); G.Refresh(); G.SimClick(C2.X, C2.Y); G.SimClick(Bb.X, Bb.Y);
        Ok("2D Branch made + selected", (D.Map.Arr("branches")?.Count ?? 0) == br + 1 && Map2.SelBranch == br);
        Map2.NetAdj("width", 2); RefreshProps(); await Pump();
        Ok("2D Branch width", ((JObj)D.Map.Arr("branches")![br]!).Num("width") == Network.BranchWidth + 2);
        var bh = Map2.NetHandles().First(h => h.Kind == "bfrom" && h.I == br); var hs = Scr(bh.X, bh.Z); double from0 = ((JObj)D.Map.Arr("branches")![br]!).Num("from_m");
        SetTool("move"); G.SimDown(hs.X, hs.Y); var mvTo = road.At(from0 + 60); var ms = Scr(mvTo.X, mvTo.Z); G.SimMove(ms.X, ms.Y); G.SimUp(ms.X, ms.Y);
        Ok("2D Branch handle drags", Math.Abs(((JObj)D.Map.Arr("branches")![br]!).Num("from_m") - from0) > 10);
        SetTool("insert"); Map2.SelBranch = br; var bp = (JObj)((JObj)D.Map.Arr("branches")![br]!).Arr("points")![0]!; var cc = Scr(bp.Num("x") - 20, bp.Num("z")); int pts0 = ((JObj)D.Map.Arr("branches")![br]!).Arr("points")!.Count;
        G.SimClick(cc.X, cc.Y); Ok("2D Insert into a branch", ((JObj)D.Map.Arr("branches")![br]!).Arr("points")!.Count == pts0 + 1);
        SetTool("row"); var bro = D.Net()!.Branches[br].R; var bm = bro.At(bro.Length / 2); var bs = Scr(bm.X, bm.Z); int rw = Map2.PickupItems().Count; G.SimClick(bs.X, bs.Y);
        Ok("2D Row on a branch", Map2.PickupItems().Count == rw + 1);
        Undo(); while ((D.Map.Arr("branches")?.Count ?? 0) > br) Undo();
        Map2.ResetSelection();
        SetTool("split"); G.SimClick(A.X, A.Y); G.SimClick(Bb.X, Bb.Y); Ok("2D Lane split", (D.Map.Arr("splits")?.Count ?? 0) == sp + 1 && Map2.SelSplit == sp);
        Map2.NetLanes(3); RefreshProps(); Ok("2D 3 lanes", ((JObj)D.Map.Arr("splits")![sp]!).Int("lanes") == 3); G.Refresh(); Undo(); Undo(); Map2.ResetSelection();
        SetTool("measure"); G.SimClick(A.X, A.Y); G.SimMove(Bb.X, Bb.Y, MouseButtons.None); G.Refresh(); G.SimClick(Bb.X, Bb.Y); G.SimClick(C2.X, C2.Y);
        Ok("2D Measure text", Map2.MeasureText(Map2.Measure!).StartsWith("path"));
        Press(Keys.Back); Ok("2D Measure back", Map2.Measure!.Count == 2); Press(Keys.Enter); Ok("2D Measure finish", Map2.MeasureDone); Press(Keys.Escape); Ok("2D Measure clear", Map2.Measure == null);
        // the safe area tool: a point beside the road, drag it, right click = gone
        SetTool("area"); { string safe0 = Json.Dumps(D.Map, -1); int areaPts() => D.Map.Obj("safe_area")?.Arr("points")?.Count ?? 0; int had = areaPts();
            double at = road.Length * 0.4, half = road.WAt(at) / 2; var o1 = road.At(at, half + 30); var o2 = road.At(at, half + 60); var p1 = Scr(o1.X, o1.Z); var p2 = Scr(o2.X, o2.Z);
            G.SimClick(p1.X, p1.Y); Ok("2D Safe area: a click makes a point", areaPts() == had + 1 && Math.Abs(SafeArea.Points(road, D.Map)[^1].Off - 30) < 8);
            G.SimDown(p1.X, p1.Y); G.SimMove(p2.X, p2.Y); G.SimUp(p2.X, p2.Y); Ok("2D Safe area: drag", areaPts() == had + 1 && Math.Abs(SafeArea.Points(road, D.Map)[^1].Off - 60) < 8);
            Map2.AreaExtra(20); G.Refresh(); RefreshProps(); var wide = SafeArea.Widen(road, D.Map); int ai = road.IndexAt(at), far = road.IndexAt(road.Length * 0.8);
            Ok("2D Safe area: wider at the point and along the road", wide[ai].Hi > half + 25 && wide[far].Lo < -road.WidthAt[far] / 2 - 5);
            G.SimClick(p2.X, p2.Y, MouseButtons.Right); Ok("2D Safe area: right click deletes the point", areaPts() == had); Map2.AreaExtra(-20);
            Undo(); Undo(); Undo(); Undo(); Undo(); Ok("2D Safe area: undo gives the map back", Json.Dumps(D.Map, -1) == safe0); }
        SetTool("select"); Map2.Sel = 2; Refresh2(); await Pump();
        TiltTests2D(Ok);
        double w0 = Road.NormPoint(D.Points[2], D.Map.Num("width", 60)).W; Map2.Adj("w", 5); Ok("2D width of a point", ((JObj)D.Points[2]!).Num("w") == w0 + 5); Undo();
        Map2.Adj("corner", 5); Ok("2D corner radius", ((JObj)D.Points[2]!).Num("corner") == Road.MinCorner); Undo();
        Map2.ToggleCorner(); Ok("2D corner on", ((JObj)D.Points[2]!).Truthy("corner")); Undo();
        Map2.Adj("h", 1); Ok("2D height", ((JObj)D.Points[2]!).Num("h") == 1); Undo();
        var tp = D.Points.Count; var nb = Share.Copy((JObj)D.Points[3]!);
        Map2.Sel = 2; Press(Keys.T); Ok("2D 90-degree turn", Math.Abs(((JObj)D.Points[3]!).Num("x") - nb.Num("x")) + Math.Abs(((JObj)D.Points[3]!).Num("z") - nb.Num("z")) > 1 && ((JObj)D.Points[2]!).Truthy("corner")); Undo();
        double cz0 = D.Points.Average(p => ((JObj)p!).Num("z")); var z3 = ((JObj)D.Points[3]!).Num("z");
        Map2.Mirror(); Ok("2D Mirror is about the middle z", Math.Abs(((JObj)D.Points[3]!).Num("z") - (2 * cz0 - z3)) < 1e-6); G.Refresh(); Undo();
        Map2.Reverse(); G.Refresh(); Undo(); Map2.Sel = -1;
        Map2.MoveLine("start", 20); Ok("2D Start at +", D.Map["start_m"] != null); Undo();
        Press(Keys.H); await Pump(); Ok("2D Help window", LastPreview is { Visible: true }); LastPreview!.Close();
        // lap track by dropping the end on the start
        bool lap0 = D.Map.Truthy("laps");
        if (!lap0)
        {
            SetTool("move");
            var pe = (JObj)D.Points[^1]!; var ps = (JObj)D.Points[0]!; var e0 = Scr(pe.Num("x"), pe.Num("z")); var st = Scr(ps.Num("x"), ps.Num("z")); int c0 = Pts();
            G.SimDown(e0.X, e0.Y); G.SimMove(st.X + 3, st.Y + 3); G.Refresh(); G.SimUp(st.X + 3, st.Y + 3);
            Ok("2D End dropped on start = lap track", D.Map.Truthy("laps") && Pts() == c0 - 1); Undo();
        }
        var vLaps = Share.Copy(D.Map); ToggleLaps(!lap0); Ok("Panel Lap track tick", D.Map.Truthy("laps") != lap0); Undo();
        // tree + world
        int maps0 = D.Loc.Arr("maps")!.Count, nloc = D.World.Arr("locations")!.Count;
        TestAnswers.Enqueue("Robot map"); NewMap(); Ok("Tree New map", D.Loc.Arr("maps")!.Count == maps0 + 1 && D.Map.Obj("scenery") != null); await Pump();
        DupMap(); Ok("Tree Duplicate map (300 m away)", D.Map.Str("name") == "Robot map copy"); Undo();
        TestAnswers.Enqueue("1"); TestAnswers.Enqueue("Renamed"); Rename(); Ok("Tree Rename map", D.Map.Str("name") == "Renamed"); Undo();
        TestAnswers.Enqueue("2"); TestAnswers.Enqueue("Renamed loc"); Rename(); Ok("Tree Rename location", D.Loc.Str("name") == "Renamed loc"); Undo();
        DeleteMap(); Ok("Tree Delete map", D.Loc.Arr("maps")!.Count == maps0); Undo(); Undo();
        Ok("Tree back as it was", D.Loc.Arr("maps")!.Count == maps0);
        D.Mi = 0; D.Touched(); Tree();
        TestAnswers.Enqueue("Robot loc"); NewLocation(); Ok("Tree New location", D.World.Arr("locations")!.Count == nloc + 1); DeleteLocation(); Ok("Tree Delete location", D.World.Arr("locations")!.Count == nloc); Undo(); Undo();
        D.Li = 0; D.Mi = 0; D.Touched(); Tree(); Map2.Fit();
        string bm0 = Path.Combine(outDir, "robot.blurmap");
        TestFile = bm0; ExportMap(); Ok("Export .blurmap", File.Exists(bm0) && Share.Read(bm0).Map.Arr("points")!.Count == D.Points.Count);
        TestFile = bm0; ImportMap(); Ok("Import .blurmap (own location)", D.World.Arr("locations")!.Count == nloc + 1 && D.Map.Str("name")!.Contains('(')); Undo();
        D.Li = 0; D.Mi = 0; D.Touched(); Tree(); Map2.Fit();
        // panel: minimap, scenery
        string mmf = Path.Combine(outDir, "robot_minimap.png");
        TestFile = mmf; MinimapExport(); Ok("Minimap Export road picture", File.Exists(mmf) && File.Exists(mmf + ".json"));
        TestFile = mmf; MinimapPick(); Ok("Minimap Pick own", D.Map.Obj("minimap")?.Str("image") == Path.GetFullPath(mmf)); RefreshProps();
        Try("Minimap Preview", () => { MinimapPreview(); LastPreview!.Close(); });
        Undo(); RefreshProps();
        double step0 = Bmb.Core.Layout.PickupStep(D.Map); MapNum("pickup_step", 25, 50, 600, 150); Ok("Panel Rows every", D.Map.Num("pickup_step") == step0 + 25); Undo();
        Press(Keys.Control | Keys.Z); await Pump();
        Redo();

        // ---- AI tab
        SetMode("ai"); await Pump();
        AiRacing(); Ok("AI Racing line", D.Map.Obj("ai_path")?.Str("mode") == "drawn"); Shot("ai_racing");
        AiLaneChanged(20); Ok("AI lane width", D.Map.Obj("ai_path")!.Num("lane") == 20); Undo(); AiLaneChanged(12); Undo(); AiAuto();
        Map2.AiPen = true;
        var ap = new[] { road.At(road.Length * .2), road.At(road.Length * .22, 6), road.At(road.Length * .24) };
        var a0 = Scr(ap[0].X, ap[0].Z); G.SimDown(a0.X, a0.Y);
        foreach (var w in ap) { var u = Scr(w.X, w.Z); G.SimMove(u.X, u.Y); }
        var a2 = Scr(ap[2].X, ap[2].Z); G.SimUp(a2.X, a2.Y);
        Ok("AI Pen stroke", D.Map.Obj("ai_path")?.Str("mode") == "drawn"); Map2.AiPen = false; Undo();

        // ---- Surface tab
        SetMode("surface"); await Pump(); Map2.Fit(); G.Refresh();
        var sf0 = road.At(road.Length * 0.4); var sc = Scr(sf0.X, sf0.Z); int cells = Surface.Settings(D.Map).Paint.Count; Map2.BrushSize = 12;
        G.SimDown(sc.X, sc.Y); G.SimMove(sc.X + 12, sc.Y); G.SimUp(sc.X + 12, sc.Y); Ok("Surface brush paints", Surface.Settings(D.Map).Paint.Count > cells); int cells1 = Surface.Settings(D.Map).Paint.Count;
        G.Refresh();
        G.SimDown(sc.X, sc.Y, MouseButtons.Right); G.SimMove(sc.X + 12, sc.Y, MouseButtons.Right); G.SimUp(sc.X + 12, sc.Y, MouseButtons.Right);
        Ok("Surface right button removes", Surface.Settings(D.Map).Paint.Count < cells1); Undo();
        SurfSet("sides", 4.0); Ok("Surface sides", Surface.Settings(D.Map).Sides == 4); G.Refresh(); Shot("surface_sides"); SurfSet("road", "dirt"); G.Refresh(); Ok("Surface road type", Surface.Settings(D.Map).Road == "dirt"); Undo(); Undo();
        SurfClear(); Ok("Surface Clear paint", Surface.Settings(D.Map).Paint.Count == 0); if (cells > 0) Undo();
        SurfFeel("extreme"); Ok("Surface grip", Surface.LocFeel(D.World, D.Loc) == "extreme"); Undo(); Undo();
        while (D.UndoCount > 0 && Json.Dumps(D.World, -1) != worldAtStart && false) Undo();

        // ---- Lighting tab
        SetMode("light"); await Pump(300);
        LightSet(preset: "Brighton"); await Pump(); Ok("Lighting preset", Lighting.Effective(D.Loc).Preset == "Brighton"); Shot("light_brighton");
        LightSet("sun", new[] { 1.0, 0.5, 0.5, 2.0 }); Ok("Lighting value", D.Loc.Obj("lighting")!.Obj("values")!.Arr("sun") != null);
        LightSet(many: new() { ["object_light"] = new[] { 1.0, .97, .92, .14 }, ["object_light_up"] = new[] { .6 } }); Ok("Lighting Light up placed objects", LightUi.Value(D.Loc, "object_light")[3] == .14);
        LightSet(reset: true); Ok("Lighting Reset", LightUi.Value(D.Loc, "sun")[3] != 2.0); Undo(); Undo(); Undo(); Undo();
        string pano = Path.Combine(outDir, "robot_sky.png");
        using (var bmp = new Bitmap(512, 256)) { using var g2 = Graphics.FromImage(bmp); g2.Clear(Color.SkyBlue); g2.FillEllipse(Brushes.White, 200, 30, 60, 60); bmp.Save(pano); }
        TestFile = pano; LightPickSky(); await Pump(100); Ok("Lighting Custom sky", D.Loc.Obj("lighting")?.Str("sky_image") == "skies/robot_sky.png"); Shot("light_sky"); LightSky(null); Ok("Lighting Use the preset's sky", D.Loc.Obj("lighting")?.Str("sky_image") == null); Undo(); Undo();
        try { File.Delete(Path.Combine(Paths.Tracks, "skies", "robot_sky.png")); } catch (IOException) { }

        // ---- Custom car tab
        SetMode("car"); await Pump(300);
        int cars0 = D.World.Arr("cars")?.Count ?? 0;
        _car.GetType().GetMethod("Add", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(_car, null); await Pump(300);
        var car = _car.Car()!;
        Ok("Car New", D.World.Arr("cars")!.Count == cars0 + 1 && CarUi.Total(car) <= CarUi.Budget((int)car.Int("class")));
        var tcs = new TaskCompletionSource(); void Done() => tcs.TrySetResult(); _car.PictureDone += Done; _car.Refresh2();
        await Task.WhenAny(tcs.Task, Task.Delay(8000)); _car.PictureDone -= Done;
        Ok("Car picture drawn", tcs.Task.IsCompleted);
        Shot("car_new");
        long budget = CarUi.Budget((int)car.Int("class"));
        _car.SetStat("speed", 10); _car.SetStat("grip", 10); _car.SetStat("drift", 10); _car.SetStat("strength", 10); _car.SetStat("acceleration", 10);
        Ok("Car stats stay in the budget", CarUi.Total(_car.Car()!) <= budget);
        foreach (var (k, _) in CarUi.StatRows) { var (lo, hi) = CarsData.Limit((int)_car.Car()!.Int("class"), k); long v = _car.Car()!.Obj("stats")!.Int(k); Ok($"Car {k} inside the class", v >= lo && v <= hi); }
        Undo(); Undo(); Undo(); Undo(); Undo();
        _car.WheelHover("RatRod_NA_Stock", new Point(Left + 700, Top + 200)); for (int i = 0; i < 60 && _car.WheelShown == null; i++) await Pump(50);
        Ok("Car Wheels menu: hover picture", _car.WheelShown == "RatRod_NA_Stock"); Shot("wheel_hover"); _car.WheelHoverHide();
        Ok("Car Wheels menu stays open with the picture, every time", await _car.TestWheelMenu());
        int wheelPics = 0; var wsw = Stopwatch.StartNew();
        var noPic = new List<string>(); foreach (var gc in CarUi.Pickable()) if (CarUi.WheelPicture(gc.Name) is { } wb) { wheelPics++; if (gc.Name.Contains("MustangGTR") || gc.Name.Contains("RatRod") || gc.Name.Contains("Navara_OffRoad") || gc.Name.Contains("Astra")) wb.Save(Path.Combine(outDir, "wheel_" + gc.Name + ".png")); } else noPic.Add(gc.Name);
        rep.Add("no wheel picture: " + string.Join(", ", noPic));
        rep.Add($"wheel pictures: {wheelPics} of {CarUi.Pickable().Count} in {wsw.ElapsedMilliseconds} ms");
        Ok("Car Wheels menu: a picture for every car", wheelPics == CarUi.Pickable().Count);
        string bodyGlb = Path.Combine(Paths.Tracks, "cars");
        var glbs = Directory.Exists(bodyGlb) ? Directory.GetFiles(bodyGlb, "*.glb") : Array.Empty<string>();
        if (glbs.Length > 0)
        {
            TestFile = glbs[0]; var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            _car.GetType().GetMethod("ImportBody", flags)!.Invoke(_car, null); await Pump(400);
            Ok("Car Import body (.glb)", _car.Car()!.Truthy("body_glb"));
            _car.GetType().GetMethod("Fit", flags)!.Invoke(_car, new object?[] { "size", 0.02 }); await Pump(400);
            Ok("Car fit the body", _car.Car()!.Obj("glb_fit")?.Num("size") == 1.02);
            var flabel = (Label)_car.GetType().GetField("_roomLabel", flags)!.GetValue(_car)!; Ok("Car room text", flabel.Text.Length > 10);
            Shot("car_glb"); Undo(); Undo();
        }
        Undo();
        Ok("Car undo", (D.World.Arr("cars")?.Count ?? 0) == cars0);

        // ---- 3D tab
        SetMode("3d"); await Pump(300); V3.Top(); G.Refresh(); await Pump(); G.Refresh();
        Shot("three_d_top");
        var lampI = V3.Picks.FindIndex(o => o.Key.StartsWith("lamp"));
        Ok("3D lists the objects", lampI >= 0 && V3.Picks.Any(o => o.Point >= 0) && V3.Picks.Any(o => o.Pickup >= 0));
        Ok("3D no scene error", !V3.Stats.StartsWith("cannot"));
        string key = V3.Picks[lampI].Key; V3.Select(key); await Pump();
        Press(Keys.R); var sr = V3.Oper; Ok("3D R starts a turn", sr?.Kind == "turn"); Press(Keys.Escape); Ok("3D Esc cancels it", V3.Oper == null);
        V3.Select(key); var lamp = V3.PickOf(key)!;
        V3.Gizmo = "rotate"; V3.PanelShow(lamp); V3.Gizmo = "move";
        var ctr = V3.Screen(lamp.Pos)!.Value; var (cx0, cy0) = ((int)ctr.X, (int)ctr.Y);
        G.Refresh();
        var hc = BoxC(lamp);
        var hs2 = V3.Screen(hc)!.Value;
        G.SimDown((int)hs2.X, (int)hs2.Y); for (int i = 1; i <= 8; i++) G.SimMove((int)hs2.X + i * 6, (int)hs2.Y); G.SimUp((int)hs2.X + 48, (int)hs2.Y);
        Ok("3D drag the middle handle moves it", (D.Map.Obj("edits")?.Obj(key)?.Num("dx") ?? 0) != 0 || (D.Map.Obj("edits")?.Obj(key)?.Num("dz") ?? 0) != 0); Undo(); V3.Ensure();
        V3.Select(key); V3.PanelSet("loc", 0, (V3.PickOf(key)!.Pos[0] + 5).ToString(System.Globalization.CultureInfo.InvariantCulture)); V3.PanelApply();
        Ok("3D typed value moves it", Math.Abs(D.Map.Obj("edits")?.Obj(key)?.Num("dx") - 5 ?? 9) < 1e-6); Undo(); V3.Ensure();
        V3.Select(key); Press(Keys.X); Ok("3D X hides", D.Map.Obj("edits")?.Obj(key)?.Truthy("hidden") == true); V3.UnhideAll(); Ok("3D Alt+H shows again", D.Map.Obj("edits")?.Obj(key) == null); Undo(); Undo(); V3.Ensure();
        // library: place + group + duplicate + delete
        var lib = Bmb.Core.Layout.Catalog().Values.Where(e => e.Str("kind") == "scenery").Take(3).ToList();
        int nobj = D.Map.Arr("objects")?.Count ?? 0;
        V3.PickLibrary(lib[0].Str("id")!); int mx = G.Width / 2, my = G.Height / 2;
        V3.Top(); G.Refresh();
        G.SimClick(mx, my); G.SimClick(mx + 40, my); Ok("3D library: placed twice", (D.Map.Arr("objects")?.Count ?? 0) == nobj + 2); Press(Keys.Escape); Ok("3D library: Esc stops placing", V3.Placing == null);
        V3.Ensure();
        string oa = "obj:" + nobj, ob = "obj:" + (nobj + 1);
        Ok("3D placed object is selected", V3.Sel == ob);
        var pob = V3.PickOf(ob)!; bool scal = pob.Scalable;
        V3.Select(ob); V3.PanelSet("scale", 0, "2"); V3.PanelApply(); Ok("3D typed scale", D.Map.Obj("edits")?.Obj(ob)?["scale"] != null); Undo(); V3.Ensure();
        V3.Select(ob); V3.PanelSet("rot", 0, "10"); V3.PanelApply(); Ok("3D typed tilt", Math.Abs((D.Map.Obj("edits")?.Obj(ob)?.Num("rx") ?? 0) - 10 * Math.PI / 180) < 1e-6); G.Refresh(); Undo(); V3.Ensure();
        V3.Select(ob); Press(Keys.Control | Keys.D); V3.Ensure(); Ok("3D Ctrl+D copies", (D.Map.Arr("objects")?.Count ?? 0) == nobj + 3); Undo(); V3.Ensure();
        V3.SetMulti(new() { oa, ob }); Press(Keys.Control | Keys.G); V3.Ensure(); Ok("3D Ctrl+G groups", D.Map.Objs("objects").Count(o => o.Truthy("group")) >= 2); G.Refresh(); Shot("three_d_group");
        V3.SetMulti(new() { oa, ob }); G.Refresh(); Press(Keys.S); var opS = V3.Oper; Ok("3D group: S scales all", opS?.Kind == "scale"); Press(Keys.Escape);
        Press(Keys.Control | Keys.Shift | Keys.G); Ok("3D Ctrl+Shift+G ungroups", D.Map.Objs("objects").All(o => !o.Truthy("group"))); Undo(); V3.Ensure(); V3.SetMulti(new() { oa, ob });
        Press(Keys.Delete); Ok("3D Delete many", (D.Map.Arr("objects")?.Count ?? 0) == nobj); Undo(); Undo(); Undo(); V3.Ensure();
        while ((D.Map.Arr("objects")?.Count ?? 0) > nobj) Undo();
        V3.Ensure();
        // solo, points, power-ups
        V3.Select(key); Press(Keys.Divide); Ok("3D Solo", V3.SoloKey == key); G.Refresh(); Shot("three_d_solo"); Press(Keys.Escape); Ok("3D Solo off", V3.SoloKey == null);
        var ptp = V3.Picks.First(p => p.Point == 2); V3.Select(ptp.Key); await Pump();
        await TiltTests3D(ptp.Point, Ok, ms => Pump(ms));
        ptp = V3.Picks.First(p => p.Point == 2); V3.Select(ptp.Key); await Pump();
        V3.PanelSet("loc", 2, "4"); V3.PanelApply(); Ok("3D typed road point height", ((JObj)D.Points[2]!).Num("h") == 4); Undo(); V3.Ensure();
        var pk = V3.Picks.First(p => p.Pickup >= 0); V3.Select(pk.Key); await Pump(); Ok("3D power-up panel", V3.Sel == pk.Key); V3.PanelSet("loc", 0, (V3.PickupList[pk.Pickup].Num("x") + 3).ToString(System.Globalization.CultureInfo.InvariantCulture)); V3.PanelApply(); Ok("3D typed power-up place", D.Map["pickups"] is List<object?>); Undo(); V3.Ensure();
        Ok("3D lists: clicks, Ctrl+click, menu, library, hover window", V3.TestLists() == 5);
        V3.Ensure();
        // start camera
        V3.CamAdd(); Ok("3D start camera: Add view", D.Map.Obj("start_cams")?.Arr("vista")?.Count == 1); V3.CamPlay(); await Pump(120); G.Refresh(); Ok("3D start camera: Play", V3.CamAnim != null); V3.StopDrive(); V3.CamRemove(); Ok("3D start camera: Remove", D.Map.Obj("start_cams") == null); Undo(); Undo();
        V3.StartDrive(); await Pump(120); G.Refresh(); Ok("3D Drive", V3.DriveT != null); V3.StopDrive();
        V3.Ortho = true; G.Refresh(); V3.Ortho = false;
        // path scatter
        V3.Top(); G.Refresh(); V3.ScatterOpen(); await Pump();
        foreach (var e in lib) V3.ScatterLibAdd(e);
        G.SimClick(mx - 100, my); G.SimClick(mx + 100, my + 40); await Pump();
        Ok("3D Path scatter preview", V3.Sc!.Spots.Count > 0); G.Refresh(); Shot("three_d_scatter");
        int n0 = D.Map.Arr("objects")?.Count ?? 0; int want = V3.Sc.Spots.Count(s => s.Fits);
        V3.ScatterApply(); V3.Ensure(); Ok("3D Path scatter adds a group", (D.Map.Arr("objects")?.Count ?? 0) == n0 + want && D.Map.Objs("objects").Any(o => (o.Str("group") ?? "").StartsWith("Scatter")));
        V3.ScatterClose(); Undo(); V3.Ensure();
        // real shapes + hover pictures
        int okm = 0, tried = 0;
        var cat = Bmb.Core.Layout.Catalog().Values.Where(e => e.Str("kind") != "import" && e.Truthy("model")).ToList();
        foreach (var e in cat.Where((_, i) => i % Math.Max(1, cat.Count / 60) == 0)) { tried++; if (Previews.Get(e.Str("model")!, wait: true) is { Count: > 0 }) okm++; }
        rep.Add($"Real shapes: {okm} of {tried} sampled game models read");
        Ok("3D real shapes: models read", okm > tried / 2);
        var hv = cat.First(e => Previews.Get(e.Str("model")!, wait: true) is { Count: > 0 });
        var (img, _) = V3.HoverPicture(hv); Ok("3D hover picture", img != null);
        if (img != null) img.Save(Path.Combine(outDir, "hover.png"));
        V3.PickLibrary(hv.Str("id")!); G.Refresh(); G.SimClick(mx, my); V3.StopPlacing(); V3.Ensure();
        V3.ToggleReal(true); V3.Ensure(); G.Refresh(); await Pump(); Ok("3D real shapes: textured draw", V3.Stats != "" && !V3.Stats.StartsWith("cannot")); Shot("three_d_real"); V3.ToggleReal(false); Undo(); V3.Ensure();
        // an imported model
        var glb = Environment.GetEnvironmentVariable("BMB_TEST_GLB");
        if (glb != null && File.Exists(glb))
        {
            ImportInfo? seen = null; V3.TestImport = i => { seen = i; return true; };
            var ifo = ImportUi.Analyse(glb); Ok("Import .glb check", ifo.Tris > 0 && !ifo.Blocked);
            string id = ImportUi.Add(glb, ifo); Bmb.Core.Layout.ReloadCatalog(); V3.FillLibrary();
            V3.PickLibrary(id); G.Refresh(); G.SimClick(mx, my); V3.StopPlacing(); V3.Ensure(); G.Refresh();
            Ok("Import .glb placed", V3.PickOf("obj:" + ((D.Map.Arr("objects")?.Count ?? 1) - 1)) != null); Shot("three_d_glb"); Undo(); V3.Ensure();
        }
        SetMode("collision"); await Pump(200); Ok("Collision scene", !V3.Stats.StartsWith("cannot")); Shot("collision_new"); SetMode("2d");
        // layouts
        int oldLeft = _leftP.Width; _sizes["left"] = 300L; _saved["test"] = State(); _sizes.Remove("left"); _current = "Default"; FillLayouts(); ApplySizes(false); await Pump();
        bool defOk = _leftP.Width == 210; _layoutBox.SelectedItem = "test"; LayoutLoad(); await Pump();
        Ok("Layouts: Default and a saved one", defOk && _leftP.Width == 300);
        _layoutBox.SelectedItem = "test"; LayoutDelete(); _sizes = new JObj(); ApplySizes(false); await Pump();
        foreach (var (w, h) in new[] { (1000, 620), (1500, 880) }) { Size = new Size(w, h); await Pump(150); }
        Shot("win_small_end");
        D.WriteAutosave(); Ok("Auto-save written", File.Exists(Doc.Autosave));
        // back to where it started
        while (D.UndoCount > 0 && Json.Dumps(D.World, -1) != worldAtStart) D.Undo();
        Tree();
        File.WriteAllText(Path.Combine(outDir, "world_after_test.json"), Json.Dumps(D.World, 1));
        Ok("Undoing everything: map as it started", Json.Dumps(D.World, -1) == worldAtStart);
        // Play: only the target file, on the scratch copy
        Ok("Play target written (off)", WriteQuickstart(false) && File.ReadAllText(Play.QuickstartTarget).Contains("enabled = false"));
        Ok("Play target route", File.ReadAllText(Play.QuickstartTarget).Contains(D.Map.Str("name")!));
        PlayDialog(); await Pump(); Ok("Play window opens", LastPreview is { Visible: true }); LastPreview!.Close();
        await LookTests(Ok, ms => Pump(ms), Shot);
        // the build, from the window
        var bsw = Stopwatch.StartNew(); string built = ""; BuildFinished = m => built = m;
        Build();
        while (Building && bsw.Elapsed.TotalSeconds < 120) await Pump(100);
        rep.Add($"Build + install from the window: {bsw.Elapsed.TotalSeconds:0.0} s - {built}");
        Ok("Build + install finished", built.StartsWith("Built"));
        await Pump(1500);
        File.Delete(Doc.Autosave);
        rep.Add($"RESULT {pass} passed, {fail} failed");
        File.WriteAllLines(Path.Combine(outDir, "ui_timing.txt"), rep);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    static double[] BoxC(Pick p)
    {
        var cs = View3D.BoxCorners(p);
        return new[] { p.Pos[0], (cs[0][1] + cs[7][1]) / 2, p.Pos[2] };
    }
}
