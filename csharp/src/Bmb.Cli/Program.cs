// Test / compare tool. Each command prints JSON or hashes that tools\compare_*.py checks against the Python program.
using System.Diagnostics;
using System.Security.Cryptography;
using Bmb.Core;

static string Sha(ReadOnlySpan<byte> d) => Convert.ToHexString(SHA1.HashData(d)).ToLowerInvariant();

string cmd = args.Length > 0 ? args[0] : "";
var sw = Stopwatch.StartNew();
switch (cmd)
{
    case "pak-list":        // pak-list FILE: name, size, crc, sha1 of the unpacked data, one per line
    {
        using var p = new Pak(args[1]);
        var files = p.Files.Where(f => f.Offset != Pak.NoData).ToArray();
        var lines = new string[files.Length];
        Parallel.For(0, files.Length, i =>
        {
            var e = files[i];
            lines[i] = $"{e.Name}\t{e.Size}\t{e.Crc:X8}\t{Sha(p.Read(e))}";
        });
        File.WriteAllLines(args[2], lines);
        Console.Error.WriteLine($"{files.Length} files, {sw.ElapsedMilliseconds} ms");
        break;
    }
    case "kslf-dump":       // kslf-dump FILE OUT: every object as JSON
    {
        var k = new Kslf(File.ReadAllBytes(args[1]));
        var o = new List<object?>();
        foreach (var ob in k.Objects)
        {
            var row = new JObj { ["type"] = ob.Blocks[0].Name, ["value"] = ToJ(k.Top(ob)) };
            o.Add(row);
        }
        File.WriteAllText(args[2], Json.Dumps(o, 0));
        Console.Error.WriteLine($"{o.Count} objects, {sw.ElapsedMilliseconds} ms");
        break;
    }
    case "model-parse":     // model-parse PAK OUT: layout of every model
    {
        using var p = new Pak(args[1]);
        var files = p.Files.Where(f => f.Name.EndsWith(".model", StringComparison.OrdinalIgnoreCase) && f.Offset != Pak.NoData).ToArray();
        var lines = new string[files.Length];
        Parallel.For(0, files.Length, i =>
        {
            try
            {
                var M = CpModel.Parse(p.Read(files[i]));
                lines[i] = files[i].Name + "\t" + Json.Dumps(new JObj
                {
                    ["vstart"] = (long)M.VStart, ["vcount"] = (long)M.VCount, ["stride"] = (long)M.Stride, ["fstart"] = (long)M.FStart, ["fcount"] = (long)M.FCount,
                    ["elements"] = M.Elements.Select(e => (object?)new List<object?> { (long)e.Type, (long)e.Channel, (long)e.Off }).ToList(),
                    ["meshes"] = M.Meshes.Select(e => (object?)new List<object?> { (long)e.FaceOff, (long)e.FaceCount, (long)e.Type }).ToList(),
                    ["bbox"] = M.BBox.Select(x => (object?)x).ToList(),
                }, -1);
            }
            catch (Exception ex) { lines[i] = files[i].Name + "\tERR " + ex.GetType().Name; }
        });
        File.WriteAllLines(args[2], lines);
        Console.Error.WriteLine($"{files.Length} models, {sw.ElapsedMilliseconds} ms");
        break;
    }
    case "json-roundtrip":  // json-roundtrip IN OUT
        File.WriteAllText(args[2], Json.Dumps(Json.Load(args[1]), 1));
        break;
    case "random":          // random SEED: 20 numbers
    {
        var r = new PyRandom(long.Parse(args[1]));
        for (int i = 0; i < 10; i++) Console.WriteLine(Json.FloatRepr(r.Random()));
        for (int i = 0; i < 10; i++) Console.WriteLine(r.RandInt(-40, 1000));
        break;
    }
    case "dxt":             // dxt WIDTH HEIGHT SEED: hash of an encoded noise picture
    {
        int w = int.Parse(args[1]), h = int.Parse(args[2]);
        var px = CpModel.Noise(w, h, 100, 60, int.Parse(args[3]));
        var enc = Dxt.Dxt1Encode(px, w, h);
        Console.WriteLine(Sha(enc) + " " + Sha(Dxt.Dxt1Decode(enc, w, h)) + " " + Sha(CpModel.EncodeMips(px, w, h, 3)));
        break;
    }
    case "phys":            // phys FILE: mesh counts, then a flat build's hash
    {
        var d = File.ReadAllBytes(args[1]);
        var m = Physics.ReadMesh(d);
        Console.WriteLine($"{m.Version} {m.NVerts} {m.Nodes.Count} {m.TrisRaw.Count} {m.Groups.Count} {m.StreamPos}");
        var o = Physics.BuildFlat(d, 1.0, -500, 500, -400, 400,
            new[] { new double[] { 0, 10, 1, 4, 0, 20 }, new double[] { 30, 44, 1, 4, 30, 33 } },
            new[] { Physics.TurnedBox(5, 6, 1, 3, 4, 2, 0.7), Physics.WallStrip(new[] { (0.0, 0.0), (5.0, 1.0), (9.0, 4.0) }, _ => 1.0, _ => 3.5, new[] { (0.0, 1.0), (0.2, 0.98), (0.5, 0.86) }) },
            new[] { Physics.DeckStrip(new[] { new double[] { 0, 2, 0 }, new double[] { 5, 3, 0 } }, new[] { new double[] { 0, 2, 4 }, new double[] { 5, 3, 4 } }) },
            new[] { (Physics.DeckStrip(new[] { new double[] { 8, 2, 0 }, new double[] { 9, 3, 0 } }, new[] { new double[] { 8, 2, 4 }, new double[] { 9, 3, 4 } }), 4) });
        Console.WriteLine(Sha(o) + " " + o.Length);
        break;
    }
    case "carexport":       // carexport GAME OUTDIR CAR...: each game car's model as OUTDIR\CAR.glb (look only)
    {
        Paths.Init(args[1]); Directory.CreateDirectory(args[2]);
        foreach (var car in args.Skip(3))
        {
            string f = Path.Combine(args[2], car + ".glb");
            File.WriteAllBytes(f, CarExport.Glb(car, Console.WriteLine));
            var pic = Previews.Render(Previews.Imported(f), 640);
            if (pic != null) using (var bm = Previews.ToBitmap(pic)) bm.Save(Path.ChangeExtension(f, ".png"));
        }
        break;
    }
    case "carelements":     // carelements GAME CAR: each mesh of a game car: its element, parent, shader, faces (look only)
    {
        Paths.Init(args[1]);
        var md = CpModel.Read(Skins.ModelBytes(args[2]));
        for (int i = 0; i < md.AllElements.Count; i++) { var e = md.AllElements[i]; Console.WriteLine($"el {i}: {e.Name} parent {e.Parent} t {e.M[9]:0.##} {e.M[10]:0.##} {e.M[11]:0.##}"); }
        foreach (var m in md.MeshInfos) Console.WriteLine($"mesh el {m.Object} fx {(m.Material >= 0 && m.Material < md.FxFiles.Count ? md.FxFiles[m.Material] : "?")} faces {string.Join(" ", m.Data1.Select(q => q.FaceCount))}");
        break;
    }
    case "logotest":        // logotest GAME WORLD.json OUTDIR: the custom cars made in memory: each one's maker record + its logo picture read back as PNG (look only)
    {
        Paths.Init(args[1]); Directory.CreateDirectory(args[3]);
        var files = new Dictionary<string, byte[]>();
        var wld = (JObj)Json.Load(args[2])!;
        CarBuild.AddCars(files, wld, Console.WriteLine);
        foreach (var l in CarLogo.Dump(files["gamedata/xt/amax.bin"], new[] { "BMB_", "BMW_M3E92_Drift" })) Console.WriteLine(l);
        using var R = new Pak(Paths.RootOriginal);
        var fe = CarBuild.MenuPictures(R.Read("\\ui\\data\\ui_frontend.bpr")!, wld);
        var b = Bpr.Parse(fe);
        foreach (var r in b.Recs.Where(r => b.NameOf(r).StartsWith("man_bmb_") || b.NameOf(r) == "man_bmw"))
        {
            var rgba = Previews.Dxt5Decode(b.Data.Span.Slice(r[2], r[9] * r[10]), r[9], r[10]);
            using var bm = new System.Drawing.Bitmap(r[9], r[10]);
            for (int y = 0; y < r[10]; y++) for (int x = 0; x < r[9]; x++) { int a = 4 * (y * r[9] + x); bm.SetPixel(x, y, System.Drawing.Color.FromArgb(rgba[a + 3], rgba[a], rgba[a + 1], rgba[a + 2])); }
            bm.Save(Path.Combine(args[3], b.NameOf(r) + ".png"));
            Console.WriteLine($"{b.NameOf(r)}: {r[9]}x{r[10]} format {r[7]} mips {r[8]} bytes {r[5]}");
        }
        Console.WriteLine($"frontend pack {fe.Length} bytes, reads back: {Bpr.Parse(fe).Recs.Count} pictures");
        break;
    }
    case "soundtest":       // soundtest GAME WORLD.json CAR...: the custom cars made in memory + the sound fields of them and of the given game cars
    {
        Paths.Init(args[1]);
        var files = new Dictionary<string, byte[]>();
        CarBuild.AddCars(files, (JObj)Json.Load(args[2])!, Console.WriteLine);
        foreach (var l in CarSound.Dump(new[] { "BMB_*" }.Concat(args.Skip(3)), files["gamedata/xt/amax.bin"])) Console.WriteLine(l);
        break;
    }
    case "pak-names":       // pak-names FILE: every file name + size (no unpacking)
    {
        using var pk = new Pak(args[1]);
        foreach (var e in pk.Files) Console.WriteLine($"{e.Name}	{e.Size}	{(e.Offset == Pak.NoData ? "nodata" : "")}");
        break;
    }
    case "ambwav":          // ambwav GAME ID OUT.wav [N]: one recording of a placeable sound as a WAV (look only)
    {
        Paths.Init(args[1]);
        var inf = AmbSound.Of(args[2]);
        Console.WriteLine(inf == null ? "no bank" : $"{inf.Bank}: " + string.Join(", ", inf.Waves.Select(w => $"{w.Name} {w.Seconds:0.0}s")));
        var wv = AmbSound.Wav(args[2], args.Length > 4 ? int.Parse(args[4]) : 0);
        if (wv != null) { File.WriteAllBytes(args[3], wv); Console.WriteLine($"{wv.Length} bytes -> {args[3]}"); }
        break;
    }
    case "ambown":          // ambown GAME ID SOUND.wav OUTDIR [once]: the own-sound copy of a placed sound made in memory + checked (look only; writes only into OUTDIR)
    {
        string od = args[4];
        Paths.Init(args[1], Path.Combine(od, "maps"));
        string own = OwnSound.Import(args[3]);
        var snd = new JObj { ["id"] = args[2], ["own"] = own, ["x"] = 0.0, ["y"] = 0.0, ["z"] = 0.0 };
        if (args.Length > 5) snd["own_once"] = true;
        var map = new JObj { ["sounds"] = new List<object?> { snd } };
        var wld = new JObj { ["locations"] = new List<object?> { new JObj { ["maps"] = new List<object?> { map } } } };
        EmitterSound.Prepare(wld, Console.WriteLine);
        Console.WriteLine($"proxy {Emitters.Sound(args[2])!.Uid:X8} -> {EmitterSound.ProxyUid(snd, Emitters.Sound(args[2])!.Uid):X8}");
        var fl = new Dictionary<string, byte[]>();
        EmitterSound.AddTables(fl, Console.WriteLine);
        using var rpk = new Pak(Paths.RootOriginal);
        Console.WriteLine("aliases: " + string.Join(" ", EmitterSound.Aliases().Select(a => a.Key)));
        Directory.CreateDirectory(od);
        foreach (var kv in EmitterSound.Files(rpk, new List<KeyValuePair<string, byte[]>>(), Console.WriteLine))
        {
            Console.WriteLine($"file {kv.Key} {kv.Value.Length} bytes");
            File.WriteAllBytes(Path.Combine(od, kv.Key.TrimStart('\\').Replace('\\', '_')), kv.Value);
            if (kv.Key.EndsWith(".baf") && kv.Key.StartsWith("\\z"))
            {
                var nb = SoundBank.Read(kv.Value);
                foreach (var w in nb.Waves) { var x = nb.Decode(w); Console.WriteLine($"   {w.Name} {w.Samples} samples fmt {w.Format} ch {w.Channels} decoded {(x == null ? "null" : x.Length + " rms " + Math.Sqrt(x.Select(v => (double)v * v).Average()).ToString("0.000"))}"); }
            }
            if (kv.Key.EndsWith(".wbl")) Console.WriteLine("   wbl tail: " + System.Text.Encoding.Latin1.GetString(kv.Value).TrimEnd().Split('\n').Last().Trim());
        }
        foreach (var n in new[] { "audio.bin", "audioentities.bin" }) { File.WriteAllBytes(Path.Combine(od, n), fl["gamedata/xt/" + n]); Console.WriteLine($"{n} {fl["gamedata/xt/" + n].Length} bytes"); }
        var k2 = new Kslf(fl["gamedata/xt/audio.bin"]);
        uint np = EmitterSound.ProxyUid(snd, 0);
        Console.WriteLine($"new proxy found in audio.bin: object {k2.ObjOf(np)}");
        break;
    }
    case "ambcmp":          // ambcmp ENTITIES.bin AUDIO.bin NAME1 NAME2: the entity of two names written out (look only)
    {
        var ke = new Kslf(File.ReadAllBytes(args[1]));
        foreach (var nm in new[] { args[3], args[4] })
            foreach (var o in ke.Objects)
                if (o.Blocks[0].Name == "AudioEntityDef" && ke.Top(o).TryGetValue("name", out var nn) && nn as string == nm) Console.WriteLine(nm + ": " + Json.Dumps(ke.Top(o), 1));
        break;
    }
    case "ambprobe":        // ambprobe GAME: each placeable sound (Sounds sub-tab): entity, its .dat files, the banks + sounds they name (look only)
    {
        Paths.Init(args[1]);
        using var rp = new Pak(Paths.RootOriginal);
        foreach (var l in CarSoundPreview.AmbProbe(rp)) Console.WriteLine(l);
        break;
    }
    case "bankwaves":       // bankwaves GAME CAR...: each car's engine sound bank: every sound's name, format, length (look only)
    {
        Paths.Init(args[1]);
        using var rp = new Pak(Paths.RootOriginal);
        if (args[2] == "ALL")
        {
            // every engine bank's sound names, with the numbers taken out, and how many banks have each
            var seen = new Dictionary<string, SortedSet<string>>();
            foreach (var bk in CarSoundPreview.Engines().Values.Distinct().Select(e => CarSoundPreview.BankOf(e, rp)).Distinct().Append("Car_Common"))
            {
                var d = rp.Read(@"\audio\" + bk.ToLowerInvariant() + ".baf");
                if (d == null) { Console.WriteLine($"{bk}: no bank file"); continue; }
                foreach (var w in SoundBank.Read(d).Waves)
                {
                    string k = System.Text.RegularExpressions.Regex.Replace(w.Name, @"^[^_]+_", "*_");
                    k = System.Text.RegularExpressions.Regex.Replace(k, @"\d+", "#");
                    if (bk == "Car_Common") k = "COMMON " + w.Name;
                    if (!seen.TryGetValue(k, out var set)) seen[k] = set = new();
                    set.Add(bk);
                }
            }
            foreach (var (k, v) in seen.OrderBy(q => q.Key)) Console.WriteLine($"{k,-45} {v.Count,3} banks  e.g. {v.First()}");
            break;
        }
        foreach (var car in args.Skip(2))
        {
            var plan = OwnSound.MakePlan(car, 0, rp);
            var bank = SoundBank.Read(rp.Read(@"\audio\" + plan.Bank.ToLowerInvariant() + ".baf")!);
            Console.WriteLine($"{car}: engine {plan.Engine}, bank {plan.Bank}, {bank.Waves.Count} sounds; dats {string.Join(" ", plan.Dats.Select(d => d.OldFile))}");
            foreach (var w in bank.Waves) Console.WriteLine($"   {w.Name,-40} fmt {w.Format} ch {w.Channels} {w.Samples / (double)Math.Max(1, w.Rate):0.00} s");
        }
        break;
    }
    case "netidtest":       // netidtest GAME WORLD.json: the custom cars made in memory: each one's number (net_id) and uid (look only)
    {
        Paths.Init(args[1]);
        var w = (JObj)Json.Load(args[2])!;
        foreach (var c in w.Objs("cars")) Console.WriteLine($"{c.Str("name")}: net_id {(c.ContainsKey("net_id") ? c.Int("net_id").ToString() : "-")} -> slot {CarNetId.Of(c)} = {CarNetId.First + 4 * (uint)CarNetId.Of(c):X8}");
        var files = new Dictionary<string, byte[]>();
        CarBuild.AddCars(files, w, _ => { });
        foreach (var l in CarNetId.Dump(files["gamedata/xt/amax.bin"])) Console.WriteLine("   built " + l);
        break;
    }
    case "exhausttest":     // exhausttest GAME WORLD.json: the custom cars made in memory: each one's flame points (look only)
    {
        Paths.Init(args[1]);
        var files = new Dictionary<string, byte[]>();
        CarBuild.AddCars(files, (JObj)Json.Load(args[2])!, l => { if (l.Contains("exhaust")) Console.WriteLine(l); });
        foreach (var l in CarExhaust.Dump(files["gamedata/xt/amax.bin"], new[] { "BMB_", "BMW_M3E92_Drift" })) Console.WriteLine(l);
        break;
    }
    case "flamelook":       // flamelook GAME OUT.png BASECAR [GLB]: the Custom car preview of a car with its flame spots drawn on (look only)
    {
        Paths.Init(args[1]);
        var car = new JObj { ["base"] = args[3], ["class"] = 1L, ["paint"] = new List<object?> { "#2050a0", "#202020" } };
        if (args.Length > 4) car["body_glb"] = args[4];
        var parts = CarUi.CarParts(car); var info = new CarUi.ViewInfo();
        using var bm = CarUi.Picture(parts, new byte[] { 32, 80, 160 }, 700, 2.5, true, -0.25, info);
        using var g = System.Drawing.Graphics.FromImage(bm);
        foreach (var q in CarExhaust.Game(args[3])) { var (x, y) = CarUi.Project(info, q[0], q[1], q[2]); g.FillEllipse(System.Drawing.Brushes.OrangeRed, x - 6, y - 6, 12, 12); }
        bm.Save(args[2]);
        break;
    }
    case "usedsounds":      // usedsounds GAME CAR...: every sound each car can play, by sound field / .dat / bank (look only)
    {
        Paths.Init(args[1]);
        using var rp = new Pak(Paths.RootOriginal);
        foreach (var car in args.Skip(2)) { Console.WriteLine("== " + car); foreach (var l in OwnSound.UsedSounds(car, rp)) Console.WriteLine(l); }
        break;
    }
    case "gamesound":       // gamesound GAME CAR OUTDIR: the game's own sound of every kind for this car's engine, as OUTDIR\KIND.wav (look only)
    {
        Paths.Init(args[1]); Directory.CreateDirectory(args[3]);
        using var rp = new Pak(Paths.RootOriginal);
        foreach (var k in OwnSound.Kinds)
        {
            var w = OwnSound.GameSound(args[2], k.Key, rp);
            Console.WriteLine($"{k.Key}: {(w == null ? "none" : w.Length + " bytes")}");
            if (w != null) File.WriteAllBytes(Path.Combine(args[3], k.Key + ".wav"), w);
        }
        break;
    }
    case "mp3wav":          // mp3wav IN OUT.wav: a sound file (.mp3 ...) read the way an import reads it, written as the .wav it becomes (look only)
    {
        var x = OwnSound.ReadWav(args[1]);
        File.WriteAllBytes(args[2], OwnSound.Wav16(x));
        Console.WriteLine($"{x.Length} samples at 48 kHz = {x.Length / 48000.0:0.00} s, peak {x.Max(Math.Abs):0.000}");
        break;
    }
    case "packtest":        // packtest GAME SRCMAPS SRCDATA DSTMAPS DSTDATA OUTDIR: car / skins / map exported from SRC, imported into DST (test only)
    {
        Paths.Init(args[1], args[2]); Paths.Data = args[3];
        var wld = (JObj)Json.Load(Paths.WorldFile)!;
        string outd = args[6]; Directory.CreateDirectory(outd);
        // a car with an imported body + own sounds + a logo
        var car = (JObj)wld.Arr("cars")!.First(c => ((JObj)c!).Truthy("body_glb"))!;
        car["logo"] = "test_logo.png"; car["sound_own"] = "eng.wav"; car["sound_own_file"] = "eng.wav"; car["sounds"] = new JObj { ["gear"] = "gear.wav", ["tyre_skid"] = "skid.wav" };
        Console.WriteLine($"car: {car.Str("name")}, body {car.Str("body_glb")}");
        var (n, miss) = Packs.ExportCar(car, Path.Combine(outd, "car.blurcar"));
        Console.WriteLine($"car exported: {n} files, missing [{string.Join(", ", miss)}]");
        // skins of the first car that has some
        string skCar = Skins.All().First(kv => kv.Value is JObj j && j.Count > 0).Key;
        Console.WriteLine($"skins exported: {Packs.ExportSkins(skCar, Path.Combine(outd, "skins.blurskin"))} of {skCar}");
        // the map with an imported model + the location's sky
        var loc = wld.Objs("locations").First(); var map = loc.Objs("maps").First(m => m.Objs("objects").Any(o => (o.Str("id") ?? "").StartsWith("import:")));
        var st = new JObj { ["lighting"] = loc.Obj("lighting") != null ? Share.Copy(loc.Obj("lighting")!) : null };
        Console.WriteLine($"map: {map.Str("name")}, sky {loc.Obj("lighting")?.Str("sky_image")}, pictures {Share.Export(map, loc.Str("name")!, Path.Combine(outd, "map.blurmap"), st)}");
        // ---- into the other folders, twice (the second time: the same files are used again, nothing doubled)
        Paths.Init(args[1], args[4]); Paths.Data = args[5];
        for (int round = 1; round <= 2; round++)
        {
            Console.WriteLine($"== import round {round}");
            var c2 = Packs.ImportCar(Path.Combine(outd, "car.blurcar"));
            Console.WriteLine($"car: body {c2.Str("body_glb")}, own {c2.Str("sound_own")}, logo {c2.Str("logo")}, sounds {Json.Dumps(c2["sounds"], -1)}");
            var (sc, sn) = Packs.ImportSkins(Path.Combine(outd, "skins.blurskin"));
            Console.WriteLine($"skins: {sn} of {sc}; on now: {Json.Dumps(Skins.OnNow().GetValueOrDefault(sc), -1)}");
            var f = Share.Read(Path.Combine(outd, "map.blurmap"));
            var st2 = f.Info.Obj("settings") ?? new JObj();
            int added = f.PlaceExtras(st2);
            Console.WriteLine($"map: {added} model(s) added; files in package: {string.Join(", ", f.Files.Keys)}; objects: {string.Join(", ", f.Map.Objs("objects").Select(o => o.Str("id")).Where(i => i!.StartsWith("import:")).Distinct())}; sky -> {st2.Obj("lighting")?.Str("sky_image")}");
        }
        foreach (var d in new[] { "cars", "cars/sounds", "cars/logos", "imports", "skies" })
        {
            string dir = Path.Combine(args[4], d.Replace('/', '\\'));
            Console.WriteLine($"{d}: {(Directory.Exists(dir) ? string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)) : "-")}");
        }
        break;
    }
    case "kindtest":        // kindtest GAME ENGINECAR SOUND.wav [ENGINE]: every sound kind from SOUND.wav: which sounds of each bank copy changed (look only)
    {
        Paths.Init(args[1]);
        using var rp = new Pak(Paths.RootOriginal);
        var x = OwnSound.ReadWav(args[3]);
        var snd = new OwnSound.Sounds { Engine = args.Length > 4 ? x : null };
        foreach (var k in OwnSound.Kinds) snd.Extra[k.Key] = x;
        var plans = OwnSound.MakePlans(args[2], 0, rp, true); plans.AddRange(OwnSound.MakeWheelPlans(args[2], 0, rp));
        var plan = plans[0];
        foreach (var pl in plans) Console.WriteLine($"plan {pl.Target}{(pl.Ai ? " AI" : "")}: entity {pl.Engine}, bank {pl.Bank} -> {pl.NewBank}, dats {string.Join(" ", pl.Dats.Select(d => d.OldFile + "->" + d.NewFile))}");
        foreach (var (n, d) in plans.SelectMany(pl => OwnSound.RootFiles(pl, rp, snd)).GroupBy(q => q.Key).Select(g => g.First()))
        {
            if (!n.EndsWith(".baf")) { Console.WriteLine($"{n}: {d.Length} bytes{(B.Latin1.GetString(d).Contains(plan.NewCommon) ? ", names " + plan.NewCommon : "")}"); continue; }
            var nb = SoundBank.Read(d);
            var gname = n.Contains(plan.NewCommon.ToLowerInvariant()) ? OwnSound.CommonBank : plans.First(pl => n.Contains(pl.NewBank.ToLowerInvariant())).Bank;
            var gb = SoundBank.Read(rp.Read(@"\audio\" + gname.ToLowerInvariant() + ".baf")!);
            var changed = nb.Waves.Zip(gb.Waves).Where(q => !d.AsSpan(q.First.Off, q.First.Size).SequenceEqual(rp.Read(@"\audio\" + gname.ToLowerInvariant() + ".baf")!.AsSpan(q.Second.Off, q.Second.Size))).Select(q => $"{q.First.Name} ({q.Second.Samples}->{q.First.Samples})").ToList();
            Console.WriteLine($"{n} (bank '{nb.Name}', {nb.Waves.Count} sounds): changed {changed.Count}: {string.Join(", ", changed)}");
        }
        var list = B.Latin1.GetString(rp.Read(OwnSound.BankList)!);
        foreach (var pl in plans) list = OwnSound.AddToBankList(list, pl, snd.Common);
        foreach (var l in list.Split(';').Select(q => q.Trim()).Where(q => q.StartsWith("zb"))) Console.WriteLine("bank list: " + l);
        break;
    }
    case "owntest":         // owntest GAME ENGINECAR SOUND.wav RPM OUTDIR: the own-sound copy made in memory + checked (look only)
    {
        Paths.Init(args[1]);
        using var rp = new Pak(Paths.RootOriginal);
        // 1. the encoder: a game loop through encode + decode
        var gb = SoundBank.Read(rp.Read(@"\audio\dodge_v10.baf")!);
        var w0 = gb.Waves.First(w => w.Name == "Viper_Engine_3108"); var x = gb.Decode(w0)!;
        var enc = OwnSound.EncodeVag(x);
        var tb = new SoundBank { Data = enc }; var y = tb.Decode(new SoundBank.Wave { Format = 7, Off = 0, Size = enc.Length, Samples = x.Length })!;
        double se = 0, sx = 0; for (int i = 0; i < x.Length; i++) { se += (x[i] - y[i]) * (x[i] - y[i]); sx += x[i] * x[i]; }
        Console.WriteLine($"encoder: {enc.Length} bytes (game {w0.Size}), signal/noise {10 * Math.Log10(sx / Math.Max(se, 1e-12)):0.0} dB");
        // 2. the plan + root files
        var own = OwnSound.ReadWav(args[3]); double rpm = double.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
        var plan = OwnSound.MakePlan(args[2], 0, rp);
        Console.WriteLine($"engine {plan.Engine}, bank {plan.Bank} -> {plan.NewBank}, proxy {plan.OldProxy:X8} -> {plan.NewProxy:X8}, entity -> {plan.NewDef:X8}");
        foreach (var dq in plan.Dats) Console.WriteLine($"   {dq.OldFile} ({dq.OldObj:X8}) -> {dq.NewFile} ({dq.NewObj:X8})");
        foreach (var (n, d) in OwnSound.RootFiles(plan, rp, own, rpm))
        {
            Console.WriteLine($"   root file {n}: {d.Length} bytes");
            if (n.EndsWith(".baf")) { var nb = SoundBank.Read(d); Console.WriteLine($"      bank '{nb.Name}', {nb.Waves.Count} sounds"); File.WriteAllBytes(Path.Combine(args[5], "own_rev.wav"), CarSoundPreview.RevWav(nb)); File.WriteAllBytes(Path.Combine(args[5], "own_bank.baf"), d); }
        }
        // 3. the gamedata entries
        string xt = Path.Combine(Paths.Unpacked, "xt");
        var (au, en) = OwnSound.AddEntries(plan, File.ReadAllBytes(Path.Combine(xt, "audio.bin")), File.ReadAllBytes(Path.Combine(xt, "audioentities.bin")));
        var ka = new Kslf(au); var ke = new Kslf(en);
        Console.WriteLine($"audio.bin {au.Length} bytes: proxy {ka.Objects.Count} objects; new proxy -> {Json.Dumps(ka.Top(ka.Objects[ka.ObjOf(plan.NewProxy)]), -1)}");
        foreach (var dq in plan.Dats) Console.WriteLine($"   new object {dq.NewObj:X8}: {Json.Dumps(ka.Top(ka.Objects[ka.ObjOf(dq.NewObj)]), -1)}");
        var nd = ke.Top(ke.Objects[ke.ObjOf(plan.NewDef)]);
        Console.WriteLine($"entity copy: name {nd["name"]}, objects {string.Join(" ", OwnSound.AudioObjects(nd).Distinct().Select(u => u.ToString("X8")))}");
        var od = ke.Objects.Select(o => o.Blocks[0].Name == "AudioEntityDef" ? ke.Top(o) : null).First(t => t != null && t["name"] as string == plan.Engine)!;
        Console.WriteLine($"entity game: name {od["name"]}, objects {string.Join(" ", OwnSound.AudioObjects(od).Distinct().Select(u => u.ToString("X8")))}");
        break;
    }
    case "revwav":          // revwav GAME OUTDIR CAR...: each car's engine name + its rev preview as OUTDIR\CAR.wav (look only)
    {
        Paths.Init(args[1]);
        var eng = CarSoundPreview.Engines();
        if (args.Length == 3 && args[2] == "all") { using var rp = new Pak(Paths.RootOriginal); foreach (var e in eng.Values.Distinct().OrderBy(q => q)) Console.WriteLine($"{e} -> {CarSoundPreview.BankOf(e, rp)} {(rp.Find(@"\audio\" + CarSoundPreview.BankOf(e, rp).ToLowerInvariant() + ".baf") != null ? "ok" : "MISSING")}"); break; }
        Console.WriteLine($"{eng.Count} cars with an engine sound, {eng.Values.Distinct().Count()} engines");
        foreach (var car in args.Skip(3)) { var w = CarSoundPreview.RevWav(car); File.WriteAllBytes(Path.Combine(args[2], car + ".wav"), w); Console.WriteLine($"{car}: {eng[car]}, {w.Length / 96000.0:0.0} s"); }
        break;
    }
    case "wheelof":         // wheelof GAMEDATA.pak CAR...: each car's wheel model file in a built pack (look only)
    {
        using var gp = new Pak(args[1]);
        var am = gp.Read(@"\gamedata\xt\amax.bin")!;
        foreach (var c in args.Skip(2)) Console.WriteLine($"{c}: wheels {CarBuild.WheelFileIn(am, c)}");
        break;
    }
    case "wheelpic":        // wheelpic GAME OUTDIR CAR...: each game car's wheel as a picture (look only)
    {
        Paths.Init(args[1]);
        foreach (var c in args.Skip(3)) CarUi.WheelPicture(c, 360)?.Save(Path.Combine(args[2], "wheel_" + c + ".png"));
        break;
    }
    case "glbmodel":        // glbmodel GAME BODY.glb OUT.model: an imported body written into the container model, with the build's log (look only)
    {
        Paths.Init(args[1]);
        using var R = new Pak(Paths.RootOriginal);
        File.WriteAllBytes(args[3], CarGlb.GlbModel(R, new JObj { ["base"] = CarGlb.Container, ["class"] = 1L }, args[2], Console.WriteLine));
        break;
    }
    case "glbroom":         // glbroom GAME: how much room each game car's model has for an imported body (look only)
    {
        Paths.Init(args[1]);
        foreach (var gc in CarUi.Pickable().OrderBy(g => g.Class))
        {
            try { var (v, i) = CarUi.Room(gc.Name); Console.WriteLine($"{"ABCD"[gc.Class]} {gc.Name,-40} points {v,6}  indices {i,6}  ~triangles {Math.Min(v / 1.1, i / 2.3):0}"); }
            catch (Exception e) { Console.WriteLine($"{gc.Name}: {e.Message}"); }
        }
        break;
    }
    case "sounddump":       // sounddump GAME GAMEDATA.pak CAR...: the sound fields of cars in a built pack's amax.bin (look only)
    {
        Paths.Init(args[1]);
        using var gp = new Pak(args[2]);
        foreach (var l in CarSound.Dump(args.Skip(3), gp.Read(@"\gamedata\xt\amax.bin")!)) Console.WriteLine(l);
        break;
    }
    case "menusongs":       // menusongs IN_CONTROLLER.dat OUT.dat WAVE...: own songs in the main menu, only the controller file (test only)
    {
        var j = new Music.Jboa(File.ReadAllBytes(args[1])); Music.MenuSongs(j, args.Skip(3).ToList()); File.WriteAllBytes(args[2], j.Build());
        break;
    }
    case "music-install":   // music-install GAME MAPS WORK: only the race music's install step (the test of Music.Install on a copy)
    {
        Paths.Init(args[1], args[2], args[3]);
        Music.Install(s => Console.WriteLine($"{sw.Elapsed.TotalSeconds,7:0.00}  {s}"));
        break;
    }
    case "playtarget":      // playtarget GAME MAPS MAP on|off: the map a custom LAN race opens on (what the Play window writes)
    {
        Paths.Init(args[1], args[2]);
        var w0 = World.Load();
        foreach (var l in w0.Objs("locations")) foreach (var m in l.Objs("maps")) if (m.Str("name") == args[3]) Console.WriteLine(Play.WriteQuickstart(w0, l, m, args[4] == "on") ?? "written: " + args[3]);
        break;
    }
    case "install":         // install GAME [MAPS WORK]: what the app's Build + install does (cars get their number first, as when the app loads the world)
    {
        Paths.Init(args[1], args.Length > 3 ? args[2] : null, args.Length > 3 ? args[3] : null);
        var w0 = World.Load();
        if (CarNetId.PinAll(w0)) { World.Save(w0); Console.WriteLine("cars got their own number (world saved)"); }
        var opt = new BuildOptions { Log = s => Console.WriteLine($"{sw.Elapsed.TotalSeconds,7:0.00}  {s}") };
        Build.Run(opt);
        Music.Install(opt.Log);
        Directory.CreateDirectory(Paths.PackDir);
        foreach (var (src, name) in new[] { (Paths.GamedataOut, "gamedata.pak"), (Paths.RootOut, "root.pak"), (Paths.BootOut, "gamedata_boot.pak") })
        {
            string dst = Path.Combine(Paths.PackDir, name);
            if (!File.Exists(src)) continue;
            File.Copy(src, dst + ".new", true); File.Move(dst + ".new", dst, true);
        }
        Build.InstallBootPak(Console.WriteLine);
        if (opt.Built != null) Installed.Remember(opt.Built, opt);
        Setup.RefreshPlugin();
        Skins.InstallNormal(Console.WriteLine);
        Console.WriteLine($"installed into {Paths.PackDir} in {sw.Elapsed.TotalSeconds:0.00} s");
        break;
    }
    case "carsto":          // carsto FROMGAME TOGAME OUTDIR: every custom car of FROM exported as .blurcar into OUTDIR, and TO's cars replaced by them imported (a second player)
    {
        Paths.Init(args[1]);
        var w1 = World.Load();
        if (CarNetId.PinAll(w1)) World.Save(w1);
        Directory.CreateDirectory(args[3]);
        var files = new List<string>();
        foreach (var c in w1.Objs("cars"))
        {
            string f = Path.Combine(args[3], Packs.Plain(c.Str("name") ?? "car") + Packs.CarExt);
            var (n, miss) = Packs.ExportCar(c, f);
            Console.WriteLine($"exported {c.Str("name")} (net_id {c.Int("net_id")}): {n} file(s){(miss.Count > 0 ? ", missing " + string.Join(", ", miss) : "")}");
            files.Add(f);
        }
        Paths.Init(args[2]);
        var w2 = World.Load();
        var cars = new List<object?>(); w2["cars"] = cars;
        foreach (var f in files)
        {
            var car = Packs.ImportCar(f);
            CarNetId.Unique(car, cars.OfType<JObj>());
            cars.Add(car);
            Console.WriteLine($"imported {car.Str("name")} into {Paths.Game}: net_id {car.Int("net_id")}");
        }
        World.Save(w2);
        break;
    }
    case "build":           // build GAME MAPS WORK LEVELS [dry] [nocars] [noroot]
    {
        Paths.Init(args[1], args[2], args[3], Path.Combine(args[3], "rebrn"), args[4]);
        // -maps / -cars / -skins: that part is not updated (the last install's copy goes in); remember: keep what was built as installed
        var opt = new BuildOptions { Dry = args.Contains("dry"), NoCars = args.Contains("nocars"), NoRoot = args.Contains("noroot"), Log = s => Console.WriteLine($"{sw.Elapsed.TotalSeconds,7:0.00}  {s}"),
            Maps = !args.Contains("-maps"), Cars = !args.Contains("-cars"), Skins = !args.Contains("-skins") };
        Build.Run(opt);
        if (args.Contains("remember") && opt.Built != null) { Installed.Remember(opt.Built, opt); Console.WriteLine("remembered as installed"); }
        Console.WriteLine($"done in {sw.Elapsed.TotalSeconds:0.00} s");
        break;
    }
    case "terrainprep":     // terrainprep GAME IN_WORLD.json OUT_WORLD.json: every map gets 3 jump ramps, auto hills and a bump patch (test only)
    {
        Paths.Init(args[1]);
        var w = (JObj)Json.Load(args[2])!;
        foreach (var loc in w.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                var road = Road.ForMap(m); var net = Network.Get(m, road);
                var objs = m.Arr("objects") ?? new List<object?>(); m["objects"] = objs;
                foreach (var (f, id) in new[] { (0.3, "ramp:jump"), (0.55, "ramp:kicker"), (0.8, "ramp:table") })
                {
                    int i = (int)(road.Count * f);
                    objs.Add(new JObj { ["id"] = id, ["x"] = road.Centre[i].X, ["z"] = road.Centre[i].Z, ["h"] = road.Height[i], ["turn"] = road.Heading[i] });
                }
                for (int i = (int)(road.Count * 0.45); i < (int)(road.Count * 0.5); i++) Terrain.BumpBrush(m, road.Centre[i].X, road.Centre[i].Z, road.WidthAt[i] / 2, false);
                int n = Terrain.Auto(m, net, new Terrain.AutoSet());
                var t = Terrain.Make(m, Network.Get(m, road), Terrain.Budget(m, road, Network.Get(m, road)));
                Console.WriteLine($"{m.Str("name")}: {n} hill points; budget {Terrain.Budget(m, road, net)}; ramps {t.Ramps}, bumps {t.Bumps} ({t.BumpStep} m), hills {t.Hills} ({t.HillStep} m); max verts {t.Chunks.Max(c => c.Verts.Count)}, max strip {t.Chunks.Max(c => c.Strip.Count)}; decks {t.Decks.Count}, walls {t.Walls.Count}");
            }
        Json.Save(w, args[3]);
        break;
    }
    case "aicheck":         // aicheck GAME WORLD.json: random obstacles on every map, does the AI path stay clear of them?
    {
        Paths.Init(args[1]);
        var w = (JObj)Json.Load(args[2])!;
        string[] ids = { "movable:60E6B507", "movable:E03C95F7", "breakable:5DA4430E", "breakable:42D32111", "breakable:A099EA98" };
        foreach (var loc in w.Objs("locations"))
            foreach (var m0 in loc.Objs("maps"))
                for (int pass = 0; pass < 4; pass++)
                {
                    var m = (JObj)Json.Parse(Json.Dumps(m0, -1))!;
                    var road = Road.ForMap(m); var (si, fi) = GenAid.RaceLines(road, m);
                    var info = new AidInfo { StartIndex = si, FinishIndex = fi, Closed = road.Closed };
                    var rnd = new Random(7);
                    if (pass > 0)
                    {
                        var objs = m.Arr("objects") ?? new List<object?>(); m["objects"] = objs;
                        for (int k = 0; k < (pass == 1 ? 20 : 60); k++)
                        {
                            double s = 60 + rnd.NextDouble() * (road.Length - 120); var (x, z, a) = road.At(s, (rnd.NextDouble() - .5) * road.WAt(s));
                            objs.Add(new JObj { ["id"] = ids[k % ids.Length], ["x"] = x, ["z"] = z, ["h"] = road.HAt(s), ["turn"] = rnd.NextDouble() * 6.28 });
                        }
                        if (pass == 3) m["ai_path"] = new JObj { ["mode"] = "drawn", ["lane"] = 12.0, ["points"] = Layout.RacingLine(road, 12.0) };
                    }
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var ob = Layout.Obstacles(road, info, m); var c = Layout.AiCorridor(road, info, m, ob); watch.Stop();
                    double min = c.Min(q => q.Hi - q.Lo), step = 0, seam = Math.Abs(c[0].Lo + c[0].Hi - c[^1].Lo - c[^1].Hi) / 2; int hit = 0, soft = 0, at = 0;
                    var hits = new HashSet<string>();
                    for (int i = 0; i < road.Count; i++)
                    {
                        double mid = (c[i].Lo + c[i].Hi) / 2;
                        if (i > 0) { double d = Math.Abs(mid - (c[i - 1].Lo + c[i - 1].Hi) / 2) / Math.Max(road.Dist[i] - road.Dist[i - 1], .1); if (d > step) { step = d; at = i; } }
                        foreach (var o in ob)
                        {
                            for (int q = 0; q <= 8; q++)
                            {
                                var (x, z, _) = road.At(road.Dist[i], c[i].Lo + (c[i].Hi - c[i].Lo) * q / 8);
                                bool inn = true; int sg = 0;
                                for (int k = 0; k < o.Poly.Count; k++) { var a = o.Poly[k]; var b = o.Poly[(k + 1) % o.Poly.Count]; double cr = (b.X - a.X) * (z - a.Z) - (b.Z - a.Z) * (x - a.X); int g = Math.Sign(cr); if (g != 0) { if (sg == 0) sg = g; else if (sg != g) inn = false; } }
                                if (inn && Math.Abs(o.Y0 - Fe.GroundY - road.Height[i]) < 2) { if (o.Hard) hit++; else soft++; hits.Add(o.Key); }
                            }
                        }
                    }
                    Console.WriteLine($"{m.Str("name"),-22} pass {pass} {(road.Closed ? "lap " : "line")} {road.Length,6:0} m w {road.Width:0}: {ob.Count(o => o.Hard)} hard {ob.Count(o => !o.Hard)} soft; corridor in hard {hit}, in soft {soft} ({hits.Count} things); narrowest {min:0.0}, steepest {step:0.00} at {at}, seam {seam:0.00}; {watch.ElapsedMilliseconds} ms");
                }
        break;
    }
    case "roomtest":        // roomtest GAME OUTDIR: actor lists longer than Mount Haruna's: written, read back and compared
    {
        Paths.Init(args[1]);
        MapSpec Spec(int nt, int nl) => new()
        {
            StartLine = new[] { 0.0, 200, 0 }, FinishLine = new[] { 0.0, 200, 500 }, Width = 60, TileDefUid = Fe.TileDefUid, ListUids = new() { 0xFFFFFFA0, 0xFFFFFFA1, 0xFFFFFFA2, 0xFFFFFFA3, 0xFFFFFFA4, 0xFFFFFFA5, 0xFFFFFFA6 },
            Tiles = Enumerable.Range(0, nt).Select(i => new TileSpot { X = i, Y = 200, Z = 1, Uid = Fe.BlockDefUid, Scale = new[] { 1.0, 1.0, 1.0 } }).ToList(),
            Lamps = Enumerable.Range(0, nl).Select(i => new LampSpot { X = i, Y = 200, Z = 2, Uid = Fe.Rs("lamp") }).ToList(),
        };
        foreach (var (nt, nl) in new[] { (144, 356), (145, 357), (288, 712) })
        {
            var (d, _) = GenActorPack.BuildLocation(new() { Spec(nt, nl) });
            File.WriteAllBytes(Path.Combine(args[2], $"actorpack_{nt}.xt"), d);
            var k = new Kslf(d); var all = new HashSet<long>(); int dup = 0;
            for (int i = 0; i < k.Objects.Count; i++)
            {
                if (!k.Objects[i].Blocks.Any(b => b.Name is "DynamicObjActor" or "PhysicalObjectActor")) continue;
                var top = KslfBuild.ReadTree(k, i);
                var acts = ((List<object?>)top["LevelActors"]!).Cast<Dictionary<string, object?>>().ToList();
                foreach (var g in acts.GroupBy(a => (string)a["_type"]!))
                {
                    var xs = g.Select(a => Convert.ToDouble(((Dictionary<string, object?>)((Dictionary<string, object?>)a["WorldMatrix"]!)["aw"]!)["vx"])).ToList();
                    foreach (var a in g) if (!all.Add(Convert.ToInt64(a["SerialisableUid"]))) dup++;
                    Console.WriteLine($"  {nt}/{nl}: object {i} {g.Key} x{g.Count()}, x from {xs.Min():0} to {xs.Max():0}, {xs.Distinct().Count()} places");
                }
                if (nt == 144) File.WriteAllText(Path.Combine(args[2], $"actor_{i}.json"), Json.Dumps(ToJson(acts[0]), 1));
            }
            Console.WriteLine($"{nt}/{nl}: {d.Length:N0} bytes, {dup} double ids");
        }
        object? ToJson(object? v) => v switch { Dictionary<string, object?> q => ToObj(q), List<object?> l => l.Select(ToJson).ToList(), _ => v };
        JObj ToObj(Dictionary<string, object?> q) { var j = new JObj(); foreach (var (a, b) in q) j[a] = ToJson(b); return j; }
        break;
    }
    case "obstauto":        // obstauto GAME IN.json OUT.json SPOTS [room]: automatic obstacles on every map (room = "More room" on + filled up)
    {
        Paths.Init(args[1]);
        var w = (JObj)Json.Load(args[2])!; bool room = args.Contains("room");
        foreach (var loc in w.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                var road = Road.ForMap(m); var (si, fi) = GenAid.RaceLines(road, m);
                var info = new AidInfo { StartIndex = si, FinishIndex = fi, Closed = road.Closed };
                if (room) m["more_room"] = true;
                foreach (string shape in new[] { "one", "group", "slalom", "gate", "mix" })
                {
                    var opt = new ObstacleOpt { Spots = int.Parse(args[4]), Shape = shape, Kinds = Layout.ObstacleKinds.Select(k => k.Key).ToList(), Seed = 3 };
                    var sp = Layout.AutoObstacles(road, info, m, opt);
                    Console.WriteLine($"{m.Str("name")} {shape}: {sp.Count} things ({sp.Count(s => s.Solid)} solid)");
                    if (shape != "mix") continue;
                    var objs = m.Arr("objects") ?? new List<object?>(); m["objects"] = objs; var ed = m.Obj("edits") ?? new JObj(); m["edits"] = ed;
                    foreach (var s in sp) { objs.Add(new JObj { ["id"] = s.Id, ["x"] = s.X, ["z"] = s.Z, ["h"] = s.H, ["turn"] = s.Turn, ["obs"] = "auto" }); if (s.Solid) ed["obj:" + (objs.Count - 1)] = new JObj { ["solid"] = true }; }
                    if (room) for (int i = 0; i < 160; i++) { var (x, z, a) = road.At(i * road.Length / 160, road.WAt(0) / 2 + 25); objs.Add(new JObj { ["id"] = "scenery:C382DB5A", ["x"] = x, ["z"] = z, ["h"] = 0.0, ["turn"] = a }); }
                    var ob = Layout.Obstacles(road, info, m); var c = Layout.AiCorridor(road, info, m, ob);
                    var (ts, _) = Layout.TileSpotsK(road, info, m); var (ls, _) = Layout.LampSpotsK(road, info, m);
                    Console.WriteLine($"   the AI sees {ob.Count(o => o.Hard)} hard, {ob.Count(o => !o.Hard)} soft; narrowest way {c.Min(q => q.Hi - q.Lo):0.0} m; lists: {ts.Count} big, {ls.Count} breakable, {Layout.TileFree} free");
                }
            }
        Json.Save(w, args[3]);
        break;
    }
    case "roomcost":        // roomcost GAME WORLD.json: what "More room" changes on each map (look only)
    {
        Paths.Init(args[1]);
        var w = (JObj)Json.Load(args[2])!;
        foreach (var loc in w.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
                foreach (bool on in new[] { false, true })
                {
                    if (on) { m["more_room"] = true; m["more_ground"] = true; } else { m.Remove("more_room"); m.Remove("more_ground"); }
                    ModelImport.Prepare(w); JoinModels.Prepare(w, s => { if (on) Console.WriteLine("   " + s); });
                    var road = Road.ForMap(m); var net = Network.Get(m, road); var (si, fi) = GenAid.RaceLines(road, m);
                    var info = new AidInfo { StartIndex = si, FinishIndex = fi, Closed = road.Closed };
                    var (ts, tk) = Layout.TileSpotsK(road, info, m); var (ls, _) = Layout.LampSpotsK(road, info, m);
                    var t = Terrain.Make(m, net, Terrain.Budget(m, road, net));
                    Console.WriteLine($"{m.Str("name"),-18} {(on ? "MORE" : "safe")}: {ts.Count} big objects ({tk.Count(k => k.StartsWith("obj:"))} yours), {ls.Count} breakable; hills {t.Hills} models at {t.HillStep:0} m, {t.Chunks.Sum(c => (long)c.Strip.Count):N0} triangles, {t.Decks.Sum(d => (long)d.Item1.Faces.Count):N0} collision triangles");
                }
        break;
    }
    case "obstclear":       // obstclear GAME WORLD.json: what stays on the road after the Obstacles window's Delete all (look only)
    {
        Paths.Init(args[1]);
        foreach (var loc in ((JObj)Json.Load(args[2])!).Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                List<Obstacle> Now() { var road = Road.ForMap(m); var (si, fi) = GenAid.RaceLines(road, m); return Layout.Obstacles(road, new AidInfo { StartIndex = si, FinishIndex = fi, Closed = road.Closed }, m); }
                string Say(List<Obstacle> l) => l.Count + " (" + string.Join(", ", l.GroupBy(o => o.Key.Split(':')[0]).Select(g => $"{g.Key} {g.Count()}")) + ")";
                var a = Now(); var gone = a.Where(o => o.Key.StartsWith("obj:")).Select(o => int.Parse(o.Key[4..])).ToHashSet();
                var keep = m.Objs("objects").Where((o, i) => !gone.Contains(i) && o.Str("obs") == null).Select(o => (object?)o).ToList();
                m["objects"] = keep; m["obstacles"] = false; m.Remove("edits");
                Console.WriteLine($"{m.Str("name")}: {Say(a)} -> {Say(Now())}, {keep.Count} other objects kept");
            }
        break;
    }
    case "joincheck":       // joincheck GAME WORLD.json: are the joined models' points exactly where each object's own were?
    {
        Paths.Init(args[1]);
        var w = (JObj)Json.Load(args[2])!; var pcs = new Dictionary<string, List<Piece3>>();
        foreach (var loc in w.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                m["more_room"] = true; ModelImport.Baked = new();
                var road = Road.ForMap(m); var (si, fi) = GenAid.RaceLines(road, m);
                var (ts, tk) = Layout.TileSpotsK(road, new AidInfo { StartIndex = si, FinishIndex = fi, Closed = road.Closed }, m);
                var (gone, js) = JoinModels.Plan(m, true); var have = new HashSet<(long, long, long)>(); long miss = 0, all = 0;
                foreach (var j in js) foreach (var v in j.Verts) for (int q = 0; q < 8; q++) have.Add(((long)Math.Floor((v[0] + j.X) * 50 + (q & 1) - .5), (long)Math.Floor((v[1] + Fe.GroundY) * 50 + (q >> 1 & 1) - .5), (long)Math.Floor((v[2] + j.Z) * 50 + (q >> 2) - .5)));
                var objs = m.Objs("objects").ToList(); var done = new HashSet<int>();
                for (int i = 0; i < ts.Count; i++)
                {
                    if (!tk[i].StartsWith("obj:")) continue;
                    int n = int.Parse(tk[i][4..]);
                    if (!gone.Contains(n) || !done.Add(n)) continue;
                    string file = Layout.Catalog()[objs[n].Str("id")!].Str("model")!;
                    if (!pcs.TryGetValue(file, out var ps)) pcs[file] = ps = ModelImport.Pieces(ModelImport.GameSpace(ModelImport.ReadGlb(Path.Combine(ModelImport.Folder, file))).Parts);
                    var t = ts[i]; var A = Layout.ActorAxes3(t.Turn, t.Rx, t.Pitch + t.Rz);
                    foreach (var p in ps) foreach (var v in p.Verts)
                    {
                        double P(int q) => v[0] * t.Scale[0] * A[0][q] + v[1] * t.Scale[1] * A[1][q] + v[2] * t.Scale[2] * A[2][q];
                        all++; if (!have.Contains(((long)Math.Floor((P(0) + t.X) * 50), (long)Math.Floor((P(1) + t.Y) * 50), (long)Math.Floor((P(2) + t.Z) * 50)))) miss++;
                    }
                }
                Console.WriteLine($"{m.Str("name")}: {done.Count} of {gone.Count} joined objects checked, {all} points, {miss} not in place; biggest joined model {js.Max(j => j.Verts.Count)} points {js.Max(j => j.Strip.Count)} indices");
            }
        break;
    }
    case "wheels":          // wheels GAME: every game car's wheels on every body car an imported body uses
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        int bad = 0, n = 0, less = 0;
        var why = new Dictionary<string, int>(); CarGlb.Why = w => why[w] = why.GetValueOrDefault(w) + 1;
        foreach (var bas in CarGlb.GlbBody.Distinct())
        {
            var orig = CarModel.ModelBytes(root, CarModel.ModelPath(bas));
            foreach (var c in CarsData.Cars().Where(c => c.Pick && c.Name != bas))
            {
                var d = (byte[])orig.Clone(); string msg = "";
                int k = CarGlb.SwapWheels(d, orig, root, c.Name, s => msg += s + " | ");
                n++; if (msg.Contains("less detailed")) less++;
                if (k < 4) bad++;
                CpModel.Read(d);
            }
        }
        foreach (var (w, q) in why.OrderByDescending(q => q.Value).Take(24)) Console.WriteLine($"{q,5} {w}");
        Console.WriteLine($"{n} pairs, {less} use a less detailed tyre, {bad} not complete");
        break;
    }
    case "wheelsum":        // wheelsum GAME: one hash over every game car's wheels on each body car (proves a change leaves the old output the same)
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        var sha = System.Security.Cryptography.SHA256.Create();
        var all = new List<byte>();
        foreach (var bas in CarGlb.GlbBody.Distinct())
        {
            var orig = CarModel.ModelBytes(root, CarModel.ModelPath(bas));
            foreach (var c in CarsData.Cars().Where(c => c.Pick && c.Name != bas))
            {
                var d = (byte[])orig.Clone(); string msg = "";
                int k = CarGlb.SwapWheels(d, orig, root, c.Name, s => msg += s + " | ");
                all.AddRange(sha.ComputeHash(d)); all.AddRange(System.Text.Encoding.UTF8.GetBytes(msg + k));
            }
        }
        Console.WriteLine(Convert.ToHexString(sha.ComputeHash(all.ToArray())));
        break;
    }
    case "wheelinfo":       // wheelinfo GAME CAR: tyre / alloyrim rows of a car model per corner: room, stream layout, local centre
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        Console.WriteLine(CarGlb.WheelInfo(CarModel.ModelBytes(root, CarModel.ModelPath(args[2]))));
        break;
    }
    case "mkwheel":         // mkwheel OUT.glb [SEGMENTS] [NAMED]: a test wheel (tyre torus + dished rim disc, axle = glTF z); NAMED = 1: materials called tyre / alloy, else one material
    {
        int seg = args.Length > 3 ? int.Parse(args[3]) : 32; bool named = args.Length <= 4 || args[4] == "1";
        var P1 = new List<float>(); var N1 = new List<float>(); var I1 = new List<ushort>();
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < 8; j++)
            {
                double a1 = 2 * Math.PI * i / seg, b1 = 2 * Math.PI * j / 8, rr = 0.32 + 0.08 * Math.Cos(b1);
                P1.AddRange(new[] { (float)(rr * Math.Cos(a1)), (float)(rr * Math.Sin(a1)), (float)(0.08 * Math.Sin(b1)) });
                N1.AddRange(new[] { (float)(Math.Cos(b1) * Math.Cos(a1)), (float)(Math.Cos(b1) * Math.Sin(a1)), (float)Math.Sin(b1) });
            }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < 8; j++)
            {
                int a2 = i * 8 + j, b2 = i * 8 + (j + 1) % 8, c2 = (i + 1) % seg * 8 + j, d2 = (i + 1) % seg * 8 + (j + 1) % 8;
                I1.AddRange(new[] { (ushort)a2, (ushort)c2, (ushort)b2, (ushort)b2, (ushort)c2, (ushort)d2 });
            }
        var P2 = new List<float>(); var N2 = new List<float>(); var I2 = new List<ushort>();
        P2.AddRange(new[] { 0f, 0f, 0.07f }); N2.AddRange(new[] { 0f, 0f, 1f });
        for (int i = 0; i < seg; i++) { double a1 = 2 * Math.PI * i / seg; P2.AddRange(new[] { (float)(0.26 * Math.Cos(a1)), (float)(0.26 * Math.Sin(a1)), 0f }); N2.AddRange(new[] { (float)(0.5 * Math.Cos(a1)), (float)(0.5 * Math.Sin(a1)), 0.8f }); }
        for (int i = 0; i < seg; i++) I2.AddRange(new[] { (ushort)0, (ushort)(1 + i), (ushort)(1 + (i + 1) % seg) });
        var bin = new List<byte>(); var views = new List<object>(); var accs = new List<object>();
        int Add(byte[] data, int target, string type, int comp, int count, double[]? mn = null, double[]? mx = null)
        {
            while (bin.Count % 4 != 0) bin.Add(0);
            views.Add(new Dictionary<string, object> { ["buffer"] = 0, ["byteOffset"] = bin.Count, ["byteLength"] = data.Length, ["target"] = target });
            bin.AddRange(data);
            var acc = new Dictionary<string, object> { ["bufferView"] = views.Count - 1, ["componentType"] = comp, ["count"] = count, ["type"] = type };
            if (mn != null) { acc["min"] = mn; acc["max"] = mx!; }
            accs.Add(acc); return accs.Count - 1;
        }
        byte[] Bf(List<float> l) { var o = new byte[l.Count * 4]; Buffer.BlockCopy(l.ToArray(), 0, o, 0, o.Length); return o; }
        byte[] Bu(List<ushort> l) { var o = new byte[l.Count * 2]; Buffer.BlockCopy(l.ToArray(), 0, o, 0, o.Length); return o; }
        double[] Lo(List<float> l) => new[] { (double)Enumerable.Range(0, l.Count / 3).Min(i => l[3 * i]), Enumerable.Range(0, l.Count / 3).Min(i => (double)l[3 * i + 1]), Enumerable.Range(0, l.Count / 3).Min(i => (double)l[3 * i + 2]) };
        double[] Hi(List<float> l) => new[] { (double)Enumerable.Range(0, l.Count / 3).Max(i => l[3 * i]), Enumerable.Range(0, l.Count / 3).Max(i => (double)l[3 * i + 1]), Enumerable.Range(0, l.Count / 3).Max(i => (double)l[3 * i + 2]) };
        int p1 = Add(Bf(P1), 34962, "VEC3", 5126, P1.Count / 3, Lo(P1), Hi(P1)), n1 = Add(Bf(N1), 34962, "VEC3", 5126, N1.Count / 3), i1 = Add(Bu(I1), 34963, "SCALAR", 5123, I1.Count);
        int p2 = Add(Bf(P2), 34962, "VEC3", 5126, P2.Count / 3, Lo(P2), Hi(P2)), n2 = Add(Bf(N2), 34962, "VEC3", 5126, N2.Count / 3), i2 = Add(Bu(I2), 34963, "SCALAR", 5123, I2.Count);
        while (bin.Count % 4 != 0) bin.Add(0);
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["asset"] = new Dictionary<string, object> { ["version"] = "2.0" },
            ["scene"] = 0, ["scenes"] = new[] { new Dictionary<string, object> { ["nodes"] = new[] { 0 } } },
            ["nodes"] = new[] { new Dictionary<string, object> { ["mesh"] = 0 } },
            ["meshes"] = new[] { new Dictionary<string, object> { ["primitives"] = new object[] {
                new Dictionary<string, object> { ["attributes"] = new Dictionary<string, object> { ["POSITION"] = p1, ["NORMAL"] = n1 }, ["indices"] = i1, ["material"] = 0 },
                new Dictionary<string, object> { ["attributes"] = new Dictionary<string, object> { ["POSITION"] = p2, ["NORMAL"] = n2 }, ["indices"] = i2, ["material"] = named ? 1 : 0 } } } },
            ["materials"] = new object[] {
                new Dictionary<string, object> { ["name"] = named ? "Tyre_rubber" : "wheel", ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorFactor"] = new[] { 0.05, 0.05, 0.05, 1.0 } } },
                new Dictionary<string, object> { ["name"] = "Rim_alloy", ["pbrMetallicRoughness"] = new Dictionary<string, object> { ["baseColorFactor"] = new[] { 0.7, 0.7, 0.75, 1.0 } } } },
            ["accessors"] = accs, ["bufferViews"] = views, ["buffers"] = new[] { new Dictionary<string, object> { ["byteLength"] = bin.Count } },
        });
        var jb = System.Text.Encoding.UTF8.GetBytes(json); var jl = jb.ToList(); while (jl.Count % 4 != 0) jl.Add((byte)' ');
        using var fs = File.Create(args[2]); using var w = new BinaryWriter(fs);
        w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + jl.Count + 8 + bin.Count));
        w.Write((uint)jl.Count); w.Write(0x4E4F534Au); w.Write(jl.ToArray());
        w.Write((uint)bin.Count); w.Write(0x004E4942u); w.Write(bin.ToArray());
        Console.WriteLine($"wrote {args[2]}: {I1.Count / 3} tyre + {I2.Count / 3} rim triangles");
        break;
    }
    case "facerooms":       // facerooms GAME: every game car's wheel face file: materials, pictures, points / index room, box, detail levels (look only)
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        foreach (var c in CarsData.Cars().Where(c => c.Pick))
        {
            string f; byte[] fd; try { f = CarBuild.FaceFile(c.Name); fd = CarModel.ModelBytes(root, f); } catch (Exception e) { Console.WriteLine($"{c.Name}: {e.Message}"); continue; }
            var M = CpModel.Read(fd); var (rows, _) = CarGlb.RoomsOf(M);
            Console.WriteLine($"{c.Name}: {f}  pictures {string.Join(", ", M.TexList.Select(t => $"{t.Name} {t.W}x{t.H} m{t.Mips} {t.Dxt:X}"))}");
            foreach (var r in rows)
            {
                string def = r.S >= 0 ? string.Join(" ", M.VStreams[r.S].Def.Select(q => $"{q.Type}/{q.Channel}/{q.Sub}")) : "-";
                Console.WriteLine($"   {r.El,-22} {M.FxFiles[r.M.Material],-24} ft {r.M.FaceType} v {string.Join("/", r.M.Data1.Select(q => q.VCount))} f {string.Join("/", r.M.Data1.Select(q => q.FaceCount))} s{r.S} [{def}]");
            }
            foreach (var e in M.AllElements) Console.WriteLine($"      el {e.Name} box {string.Join(" ", e.Box.Select(x => x.ToString("0.###")))} at {string.Join(" ", e.M.Skip(9).Select(x => x.ToString("0.###")))}");
        }
        break;
    }
    case "bodypic":         // bodypic BODY.glb OUT.png: the one picture an imported body gets in the game, and its triangles' average colour (look only)
    {
        var b = CarModel.ReadGlbBody(args[1], Console.WriteLine); var im = b.Image!;
        using var bm = new System.Drawing.Bitmap(im.W, im.H);
        for (int y = 0; y < im.H; y++) for (int x = 0; x < im.W; x++) { int o = 3 * (y * im.W + x); bm.SetPixel(x, y, System.Drawing.Color.FromArgb(im.Px[o], im.Px[o + 1], im.Px[o + 2])); }
        bm.Save(args[2]);
        using (var bw = new BinaryWriter(File.Create(args[2] + ".tri"))) { bw.Write(b.Kind.Length); foreach (var v in b.Tri) bw.Write(v); foreach (var v in b.Uv) bw.Write(v); foreach (var k in b.Kind) bw.Write(k); }
        for (int t = 0; t < b.Kind.Length; t++)
        {
            if (b.Kind[t] != 2) continue;
            int x = Math.Clamp((int)(b.Uv[6 * t] * im.W), 1, im.W - 2), y = Math.Clamp((int)(b.Uv[6 * t + 1] * im.H), 1, im.H - 2), o = 3 * (y * im.W + x);
            Console.WriteLine($"badge triangle {t} at {b.Tri[9 * t]:0.00} {b.Tri[9 * t + 1]:0.00} {b.Tri[9 * t + 2]:0.00}: corner colour {im.Px[o]} {im.Px[o + 1]} {im.Px[o + 2]}");
        }
        break;
    }
    case "wheelface":       // wheelface GAME MAPS WHEEL.glb OUTDIR BASE WHEELCAR [SIZE [FLIP]]: a custom wheel's face file, read back (WHEEL.glb is in MAPS\\cars; look only)
    {
        Paths.Init(args[1], args[2], Path.Combine(args[4], "work")); Directory.CreateDirectory(args[4]);
        var car = CarUi.NewCar(1); car["base"] = args[5]; car["wheels"] = args[6]; car["wheel_glb"] = args[3];
        var wf0 = new JObj(); if (args.Length > 7) wf0["size"] = double.Parse(args[7], System.Globalization.CultureInfo.InvariantCulture); if (args.Length > 8) wf0["flip"] = args[8] == "1"; car["wheel_fit"] = wf0;
        var tm = System.Diagnostics.Stopwatch.StartNew(); var p = WheelFaces.For(car, Console.WriteLine);
        if (p == null) { Console.WriteLine($"no face plan ({tm.ElapsedMilliseconds} ms); check: {CarUi.WheelsCheck(car) ?? "the old way fits"}"); break; }
        Console.WriteLine($"{tm.ElapsedMilliseconds} ms  scale {p.ScaleF:0.0000} {p.ScaleR:0.0000} depth {p.DepthF:0.0000} {p.DepthR:0.0000}  tyre left in the car model: {p.Rest.Front.TyreTris}");
        void Dump(byte[] f, string tag)
        {
            foreach (var (el, pic, near, far) in WheelFaces.Read(f))
            {
                double lo = 9, hi = -9, rad = 0, agree = 0; int n = near.Length / 24;
                for (int t = 0; t < n; t++)
                {
                    float X(int k, int q) => near[24 * t + 8 * k + q];
                    double ux = X(1, 0) - X(0, 0), uy = X(1, 1) - X(0, 1), uz = X(1, 2) - X(0, 2), vx = X(2, 0) - X(0, 0), vy = X(2, 1) - X(0, 1), vz = X(2, 2) - X(0, 2);
                    if ((uy * vz - uz * vy) * X(0, 3) + (uz * vx - ux * vz) * X(0, 4) + (ux * vy - uy * vx) * X(0, 5) > 0) agree++;
                    for (int k = 0; k < 3; k++) { lo = Math.Min(lo, X(k, 0)); hi = Math.Max(hi, X(k, 0)); rad = Math.Max(rad, Math.Sqrt(X(k, 1) * X(k, 1) + X(k, 2) * X(k, 2))); }
                }
                Console.WriteLine($"  {tag} {el,-16} picture {pic}: {n} triangles (far {far}), x {lo:0.000}..{hi:0.000} radius {rad:0.000}, winding agrees with the direction {(n > 0 ? 100 * agree / n : 0):0}%");
            }
        }
        using (var root = new Pak(Paths.RootOriginal)) Dump(CarModel.ModelBytes(root, CarBuild.FaceFile("Ford_Bronco_OffRoad")), "game");
        Dump(p.Face, "ours"); File.WriteAllBytes(Path.Combine(args[4], "face.model"), p.Face);
        var tri = WheelFaces.Read(p.Face).Where(q => q.Pic).First().Near; var by = new byte[tri.Length * 4]; Buffer.BlockCopy(tri, 0, by, 0, by.Length); File.WriteAllBytes(Path.Combine(args[4], "tris.bin"), by);
        foreach (var n in new[] { "alloy", "bronco_spin" })
        {
            var l = Skins.Levels(p.Face, n).OrderByDescending(q => q.W).First();
            Console.WriteLine($"  picture {n}: {string.Join(" ", Skins.Levels(p.Face, n).Select(q => q.W + "x" + q.H + " " + q.Fmt))}");
            byte[] rgb; if (l.Fmt == "DXT1") rgb = Dxt.Dxt1Decode(p.Face.AsSpan(l.At, l.W * l.H / 2), l.W, l.H); else { var q = Previews.Dxt5Decode(p.Face.AsSpan(l.At, l.W * l.H), l.W, l.H); rgb = Enumerable.Range(0, l.W * l.H).SelectMany(i => new[] { q[4 * i], q[4 * i + 1], q[4 * i + 2] }).ToArray(); }
            File.WriteAllBytes(Path.Combine(args[4], n + ".rgb"), rgb);
        }
        break;
    }
    case "wheelrec":        // wheelrec GAMEDATA.pak ROOT.pak CAR...: the wheel numbers of cars in a built pack, and the size of the wheel in its wheel file (look only)
    {
        using var gd = new Pak(args[1]); using var rt = new Pak(args[2]);
        var am = gd.Read(gd.Files.First(f => f.Name.EndsWith("xt\\amax.bin", StringComparison.OrdinalIgnoreCase)).Name)!;
        foreach (var c in args.Skip(3))
        {
            string rec = CarBuild.WheelRecord(am, c); Console.WriteLine(rec);
            var face = rt.Read("\\models\\vehicles\\wheels\\" + rec[(rec.LastIndexOf(' ') + 1)..].ToLowerInvariant() + ".model"); if (face == null) { Console.WriteLine("   NO wheel file"); continue; }
            foreach (var (el, pic, near, _) in WheelFaces.Read(face)) { double r = 0; for (int i = 0; i < near.Length; i += 8) r = Math.Max(r, Math.Sqrt(near[i + 1] * near[i + 1] + near[i + 2] * near[i + 2])); Console.WriteLine($"   {el} picture {pic} triangles {near.Length / 24} radius {r:0.000}"); }
        }
        break;
    }
    case "faceside":        // faceside GAME: per game car the face's outer side: area of triangles facing +x / -x within the outermost half (seen from each side), scale + depth (look only)
    {
        Paths.Init(args[1]); using var root = new Pak(Paths.RootOriginal);
        foreach (var c in CarsData.Cars().Where(c => c.Pick))
        {
            try
            {
                var (t, depth) = CarBuild.WheelFace(root, c.Name); double plus = 0, minus = 0, lo = 9, hi = -9, r = 0;
                for (int i = 0; i + 8 < t.Length; i += 9)
                {
                    double ux = t[i + 3] - t[i], uy = t[i + 4] - t[i + 1], uz = t[i + 5] - t[i + 2], vx = t[i + 6] - t[i], vy = t[i + 7] - t[i + 1], vz = t[i + 8] - t[i + 2], nx = uy * vz - uz * vy;
                    if (nx > 0) plus += nx; else minus -= nx;
                    for (int k = 0; k < 3; k++) { lo = Math.Min(lo, t[i + 3 * k]); hi = Math.Max(hi, t[i + 3 * k]); r = Math.Max(r, Math.Sqrt(t[i + 3 * k + 1] * t[i + 3 * k + 1] + t[i + 3 * k + 2] * t[i + 3 * k + 2])); }
                }
                Console.WriteLine($"{c.Name,-38} area +x {plus:0.000} -x {minus:0.000}  x {lo:0.000}..{hi:0.000} radius {r:0.000} depth {depth:0.000}");
            }
            catch (Exception e) { Console.WriteLine($"{c.Name}: {e.Message}"); }
        }
        break;
    }
    case "facesave":        // facesave GAME OUTDIR CAR...: a game car's own wheel face file into OUTDIR (look only)
    {
        Paths.Init(args[1]); using var root = new Pak(Paths.RootOriginal);
        foreach (var car in args.Skip(3)) File.WriteAllBytes(Path.Combine(args[2], "face_" + car + ".model"), CarModel.ModelBytes(root, CarBuild.FaceFile(car)));
        break;
    }
    case "wheeltest":       // wheeltest GAME GLB OUTDIR [BASE_CAR] [WHEEL_CAR] [REAR_GLB]: a custom car with the wheel .glb, built the way the build does; prints each corner's tyre / rim
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        string outDir = args[3]; Directory.CreateDirectory(outDir);
        string bas = args.Length > 4 ? args[4] : CarsData.ClassCars(1)[0].Name;
        var car = CarUi.NewCar(1); car["base"] = bas;
        if (args.Length > 5 && args[5] != "-") car["wheels"] = args[5];
        Directory.CreateDirectory(Path.Combine(Paths.Tracks, "cars"));
        File.Copy(args[2], CarWheels.PathOf(Path.GetFileName(args[2])), true); car["wheel_glb"] = Path.GetFileName(args[2]);
        if (args.Length > 6) { File.Copy(args[6], CarWheels.PathOf(Path.GetFileName(args[6])), true); car["wheel_glb_r"] = Path.GetFileName(args[6]); }
        if (Environment.GetEnvironmentVariable("BMB_REPLACE") is { Length: > 0 } rp) car["replace"] = rp;
        var wld = new JObj { ["cars"] = new List<object?> { car } };
        var msgs = new List<string>(); CarGlb.Why = w => msgs.Add("why: " + w);
        foreach (var kv in CarBuild.ModelFiles(wld, root, msgs.Add))
        {
            string f = Path.Combine(outDir, Path.GetFileName(kv.Key.Replace('\\', '/')));
            File.WriteAllBytes(f, kv.Value);
            Console.WriteLine($"{kv.Key}  {kv.Value.Length} bytes  (sha {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(kv.Value))[..12]})");
            if (!kv.Key.Contains("wheels")) Console.Write(CarGlb.WheelInfo(kv.Value));
            else
            {
                var M = CpModel.Read(kv.Value); int live = 0;
                foreach (var m in M.MeshInfos) { if (m.FaceStream < 0 || m.FaceStream >= M.FStreams.Count) continue; var fs2 = M.FStreams[m.FaceStream]; var d1 = m.Data1[0]; for (int i = 0; i + 2 < d1.FaceCount; i++) { int a = B.U16(kv.Value, fs2.Start + 2 * (d1.FaceOff + i)), b = B.U16(kv.Value, fs2.Start + 2 * (d1.FaceOff + i + 1)), c = B.U16(kv.Value, fs2.Start + 2 * (d1.FaceOff + i + 2)); if (a != b && b != c && a != c) live++; } }
                Console.WriteLine($"   rim face file: {live} live triangles (0 = blank)");
            }
        }
        foreach (var m in msgs) Console.WriteLine(m);
        var parts = CarUi.CarParts(car);
        foreach (var (k, v) in parts.Kinds) if (k is "tyre" or "rim") Console.WriteLine($"preview {k}: {v.Length / 9} triangles");
        break;
    }
    case "skins":           // skins GAME OUTDIR [CAR PIC SKIN.png]: the skinnable cars; with a car: its picture, UV map, and the skin written + read back
    {
        Paths.Init(args[1]);
        var cars = Skins.Cars(Console.WriteLine);
        Console.WriteLine($"{cars.Count} skinnable cars ({sw.Elapsed.TotalSeconds:0.0} s)");
        foreach (var c in cars) Console.WriteLine($"{c.Car}	{c.Body}	{string.Join(",", c.Pictures.Take(6))}");
        if (args.Length > 4)
        {
            string car = args[3], pic = args[4], dir = args[2];
            Directory.CreateDirectory(dir);
            var t = System.Diagnostics.Stopwatch.StartNew();
            Skins.Picture(car, pic).Save(Path.Combine(dir, car + "_" + pic + ".png"));
            Skins.UvMap(car, pic).Save(Path.Combine(dir, car + "_" + pic + "_uv.png"));
            Console.WriteLine($"picture + UV map {t.ElapsedMilliseconds} ms");
            var skin = Rgba.Load(args[5]);
            var model = Skins.ModelBytes(car);
            var lv = Skins.Levels(model, pic);
            t.Restart();
            foreach (var l in lv)
            {
                var enc = Skins.Encode(skin.Resize(l.W, l.H), l.Fmt, l.Mips, l.Size);
                Console.WriteLine($"  {l.W} x {l.H} {l.Fmt} mips {l.Mips}: {enc.Length} bytes, stored {l.Size} {(enc.Length == l.Size ? "OK" : "DIFFERENT")}");
            }
            Console.WriteLine($"encoded in {t.ElapsedMilliseconds} ms");
            Skins.Set(car, pic, args[5]);
            var put = Skins.Apply(model, car, new[] { pic }, Console.WriteLine);
            File.WriteAllBytes(Path.Combine(dir, car + ".skinned.model"), put);
            int changed = 0; for (int i = 0; i < put.Length; i++) if (put[i] != model[i]) changed++;
            Console.WriteLine($"same length {put.Length == model.Length}, {changed} bytes changed, only inside the picture: {lv.Sum(l => l.Size)} bytes of picture data");
            var back = Skins.Levels(put, pic).OrderByDescending(q => q.W).First();
            var dec = Previews.Dxt5Decode(put.AsSpan(back.At, back.W * back.H), back.W, back.H);
            var want = skin.Resize(back.W, back.H).Px; double err = 0; for (int i = 0; i < dec.Length; i++) err += Math.Abs(dec[i] - want[i]);
            Console.WriteLine($"read back 1024: mean error {err / dec.Length:0.00} of 255");
            CpModel.Read(put); Console.WriteLine("the skinned model still reads as a model");
        }
        break;
    }
    case "carlook":         // carlook GAME [CLASS]: every game car of a class: its model, its shaders and its pictures (look only)
    {
        Paths.Init(args[1]);
        var skinnable = Skins.Cars().Select(c => c.Car).ToHashSet();
        using var P = new Pak(Paths.RootOriginal);
        var models = P.Files.Select(f => f.Name).Where(n => n.StartsWith("\\models\\vehicles\\") && n.EndsWith(".model") && n.Count(c => c == '\\') == 3).Select(n => n[17..^6]).ToHashSet();
        foreach (var g in CarsData.Cars().Where(c => args.Length < 3 || CarUi.Classes[Math.Clamp(c.Class, 0, 3)].ToString() == args[2]))
        {
            string car = g.Name.ToLowerInvariant();
            Console.WriteLine($"== {g.Name} class {CarUi.Classes[Math.Clamp(g.Class, 0, 3)]} model {(models.Contains(car) ? "yes" : "NO")} skinnable {skinnable.Contains(car)}");
            if (!models.Contains(car)) continue;
            var data = P.Read(Skins.ModelPath(car))!;
            var M = CpModel.Read(data);
            Console.WriteLine("   fx: " + string.Join(", ", M.FxFiles));
            var names = System.Text.RegularExpressions.Regex.Matches(B.Latin1.GetString(data), "([A-Za-z0-9_]{3,})RA\\x01").Select(m => m.Groups[1].Value).Distinct();
            foreach (var n in names) { var lv = Skins.Levels(data, n); if (lv.Count > 0) Console.WriteLine($"   pic {n}: {string.Join(" ", lv.Select(l => $"{l.W}x{l.H} {l.Fmt}"))}"); }
            foreach (var mesh in M.MeshInfos) if (mesh.Material >= 0 && mesh.Material < M.FxFiles.Count && M.FxFiles[mesh.Material].Contains("paint", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine($"   paint mesh uses {M.FxFiles[mesh.Material]}"); break; }
        }
        break;
    }
    case "carsave":         // carsave GAME OUTDIR CAR...: the game's own model of each car into OUTDIR (look only)
    {
        Paths.Init(args[1]); Directory.CreateDirectory(args[2]);
        foreach (var car in args.Skip(3)) File.WriteAllBytes(Path.Combine(args[2], car + ".model"), Skins.ModelBytes(car));
        break;
    }
    case "cartwin":         // cartwin GAME CAR_A CAR_B: do two cars share the same body (vertex + face data)? (look only)
    {
        Paths.Init(args[1]);
        var da = Skins.ModelBytes(args[2]); var db = Skins.ModelBytes(args[3]);
        var A = CpModel.Read(da); var Bm = CpModel.Read(db);
        string H(byte[] d, int at, int n) => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(d.AsSpan(at, n)))[..10];
        Console.WriteLine($"vstreams {A.VStreams.Count} / {Bm.VStreams.Count}, fstreams {A.FStreams.Count} / {Bm.FStreams.Count}, meshes {A.MeshInfos.Count} / {Bm.MeshInfos.Count}");
        for (int i = 0; i < Math.Max(A.VStreams.Count, Bm.VStreams.Count); i++)
        {
            string x = i < A.VStreams.Count ? $"{A.VStreams[i].Count}x{A.VStreams[i].Bytes} {H(da, A.VStreams[i].Start, A.VStreams[i].Count * A.VStreams[i].Bytes)}" : "-";
            string y = i < Bm.VStreams.Count ? $"{Bm.VStreams[i].Count}x{Bm.VStreams[i].Bytes} {H(db, Bm.VStreams[i].Start, Bm.VStreams[i].Count * Bm.VStreams[i].Bytes)}" : "-";
            Console.WriteLine($"  v{i}: {x}   |   {y}");
        }
        for (int i = 0; i < Math.Max(A.FStreams.Count, Bm.FStreams.Count); i++)
        {
            string x = i < A.FStreams.Count ? $"{A.FStreams[i].Count} {H(da, A.FStreams[i].Start, A.FStreams[i].Count * 2)}" : "-";
            string y = i < Bm.FStreams.Count ? $"{Bm.FStreams[i].Count} {H(db, Bm.FStreams[i].Start, Bm.FStreams[i].Count * 2)}" : "-";
            Console.WriteLine($"  f{i}: {x}   |   {y}");
        }
        var pa = A.MeshInfos.Select(m => A.FxFiles[m.Material]).ToList(); var pb = Bm.MeshInfos.Select(m => Bm.FxFiles[m.Material]).ToList();
        int diff = 0; for (int i = 0; i < Math.Min(pa.Count, pb.Count); i++) if (pa[i] != pb[i]) { if (diff++ < 12) Console.WriteLine($"  mesh {i}: {pa[i]} -> {pb[i]}"); }
        Console.WriteLine($"{diff} meshes with another shader");
        break;
    }
    case "uvlook":          // uvlook GAME OUTDIR CAR PIC: the car's picture and its body's UV map drawn on it (look only)
    {
        Paths.Init(args[1]); Directory.CreateDirectory(args[2]);
        var pic = Skins.Picture(args[3], args[4]);
        pic.Save(Path.Combine(args[2], args[3] + "_" + args[4] + ".png"));
        Skins.UvMap(args[3], args[4], 1024, 1024, pic).Save(Path.Combine(args[2], args[3] + "_" + args[4] + "_uv.png"));
        break;
    }
    case "twins":           // twins GAME: every game car without a body picture, and a skinnable car with the same body shape (look only)
    {
        Paths.Init(args[1]);
        var sk = Skins.Cars();
        string Shape(string car) { var M = CpModel.Read(Skins.ModelBytes(car)); return string.Join(",", M.VStreams.Select(v => v.Count)) + "/" + M.MeshInfos.Count; }
        var shapes = sk.ToDictionary(c => c.Car, c => { try { return Shape(c.Car); } catch (Exception) { return ""; } });
        foreach (var g in CarsData.Cars().Where(c => c.Pick).OrderBy(c => c.Class))
        {
            string car = g.Name.ToLowerInvariant();
            if (shapes.ContainsKey(car)) continue;
            string me; try { me = Shape(car); } catch (Exception) { continue; }
            int Close(string o) { var x = me.Split('/')[0].Split(','); var y = o.Split('/')[0].Split(','); if (x.Length != y.Length) return 99999; return x.Zip(y).Sum(q => Math.Abs(int.Parse(q.First) - int.Parse(q.Second))); }
            var best = shapes.Where(q => q.Value != "").OrderBy(q => Close(q.Value)).First();
            Console.WriteLine($"{CarUi.Classes[Math.Clamp(g.Class, 0, 3)]}  {car,-36} {(Close(best.Value) < 50 ? "twin " + best.Key : "no twin")}");
        }
        break;
    }
    case "twintest":        // twintest GAME OUTPAK PLAIN TWIN PIC SKIN.png: a copy of rebrn root.pak where PLAIN wears TWIN's body with SKIN in PIC (the game is not changed)
    {
        Paths.Init(args[1]);
        string plain = args[3], twin = args[4], pic = args[5];
        var model = Skins.ModelBytes(twin); var o = (byte[])model.Clone();
        var img = Rgba.Load(args[6]);
        foreach (var l in Skins.Levels(model, pic)) { var enc = Skins.Encode(img.Resize(l.W, l.H), l.Fmt, l.Mips, l.Size); if (enc.Length == l.Size) enc.CopyTo(o, l.At); else Console.WriteLine($"size {l.W} skipped"); }
        CpModel.Read(o);
        Skins.UvMap(twin, pic, 1024, 1024, img).Save(Path.ChangeExtension(args[2], ".uv.png"));
        string pack = Path.Combine(Paths.PackDir, "root.pak");
        Pak.ReplaceFiles(pack, args[2], new List<KeyValuePair<string, byte[]>> { new(Skins.ModelPath(plain), o) });
        using var P = new Pak(args[2]);
        Console.WriteLine($"{plain}: {P.Read(Skins.ModelPath(plain))!.Length} bytes in the test pack (was {Skins.ModelBytes(plain).Length}), same as written: {P.Read(Skins.ModelPath(plain))!.AsSpan().SequenceEqual(o)}");
        break;
    }
    case "pakcopyfile":     // pakcopyfile SRC DST FROMPAK NAME: a copy of SRC (as DST) with NAME taken from FROMPAK
    {
        byte[] f; using (var F = new Pak(args[3])) f = F.Read(args[4])!;
        Pak.ReplaceFiles(args[1], args[2], new List<KeyValuePair<string, byte[]>> { new(args[4], f) });
        using var P = new Pak(args[2]);
        Console.WriteLine($"{args[4]}: {P.Read(args[4])!.Length} bytes, same as FROMPAK: {P.Read(args[4])!.AsSpan().SequenceEqual(f)}");
        break;
    }
    case "vdefs":           // vdefs GAME CAR: vertex streams, definitions, and what each paint mesh uses (look only)
    {
        Paths.Init(args[1]);
        var M = CpModel.Read(Skins.ModelBytes(args[2]));
        for (int i = 0; i < M.VStreams.Count; i++) Console.WriteLine($"v{i} {M.VStreams[i].Count}x{M.VStreams[i].Bytes}: " + string.Join(" ", M.VStreams[i].Def.Select(d => $"t{d.Type}c{d.Channel}s{d.Sub}")));
        for (int i = 0; i < M.VertDefs.Count; i++) Console.WriteLine($"def{i}: " + string.Join(" ", M.VertDefs[i].Select(d => $"{d.Prefix}:{d.Type}")));
        foreach (var g in M.MeshInfos.Select((m, k) => (m, k)).GroupBy(q => (M.FxFiles[q.m.Material], q.m.Definition))) Console.WriteLine($"{g.Key.Item1} def{g.Key.Definition}: {g.Count()} meshes");
        break;
    }
    case "skinfile":        // skinfile IN.model PIC SKIN.png OUT.model: the skin written over every stored size of PIC (look / test only)
    {
        var model = File.ReadAllBytes(args[1]); var o = (byte[])model.Clone(); var img = Rgba.Load(args[3]);
        foreach (var l in Skins.Levels(model, args[2])) { var enc = Skins.Encode(img.Resize(l.W, l.H), l.Fmt, l.Mips, l.Size); if (enc.Length == l.Size) { enc.CopyTo(o, l.At); Console.WriteLine($"  {l.W} x {l.H} {l.Fmt} written"); } else Console.WriteLine($"  {l.W} skipped"); }
        var M = CpModel.Read(o);
        Console.WriteLine($"reads as a model: {M.MeshInfos.Count} meshes, fx: {string.Join(", ", M.FxFiles.Where(f => f.Contains("Paint", StringComparison.OrdinalIgnoreCase)))}");
        File.WriteAllBytes(args[4], o);
        break;
    }
    case "kslf-uids":       // kslf-uids FILE [TYPE]: each object's uid and type (look only)
    {
        var A = new Kslf(File.ReadAllBytes(args[1]));
        foreach (var (u, _, oi) in A.Refs)
            if (oi != 0xFFFF && (args.Length < 3 || A.Types[A.Objects[oi].Blocks[0].Type].Name == args[2]))
                Console.WriteLine($"{oi}\t{u:X8}\t{A.Types[A.Objects[oi].Blocks[0].Type].Name}");
        break;
    }
    case "amaxrec":         // amaxrec AMAX.bin UID...: the records with these uids as JSON (look only)
    {
        var A = new Kslf(File.ReadAllBytes(args[1]));
        foreach (var (u, _, oi) in A.Refs)
            if (oi != 0xFFFF && args.Skip(2).Any(a => a.Equals(u.ToString("X8"), StringComparison.OrdinalIgnoreCase)))
                Console.WriteLine($"{u:X8} {A.Types[A.Objects[oi].Blocks[0].Type].Name}: {Json.Dumps(ToJ(A.Top(A.Objects[oi])), 0)}");
        break;
    }
    case "pakput":          // pakput SRC DST NAME FILE: a copy of the pack SRC (as DST) with NAME replaced by FILE
    {
        var f = File.ReadAllBytes(args[4]);
        Pak.ReplaceFiles(args[1], args[2], new List<KeyValuePair<string, byte[]>> { new(args[3], f) });
        using var P = new Pak(args[2]);
        Console.WriteLine($"{args[3]}: {P.Read(args[3])!.Length} bytes, same as FILE: {P.Read(args[3])!.AsSpan().SequenceEqual(f)}");
        break;
    }
    case "streams":         // streams FILE.model: where the vertex / face data and pictures start (look only)
    {
        var d = File.ReadAllBytes(args[1]); var M = CpModel.Read(d);
        foreach (var v in M.VStreams) Console.WriteLine($"offs {string.Join(",", v.Def.Zip(v.Offs).Select(q => $"t{q.First.Type}c{q.First.Channel}s{q.First.Sub}@{q.Second}"))}"); foreach (var v in M.VStreams) Console.WriteLine($"v start {v.Start} (mod16 {v.Start % 16}, mod2048 {v.Start % 2048}) len {v.Length}");
        foreach (var f in M.FStreams) Console.WriteLine($"f start {f.Start} (mod16 {f.Start % 16}, mod2048 {f.Start % 2048}) len {f.Length}");
        foreach (var t in M.TexList) Console.WriteLine($"t {t.Name} off {t.Off} (mod16 {t.Off % 16})");
        break;
    }
    case "plaincheck":      // plaincheck GAME [CAR OUT.model]: every game car with a plain body: does it get a picture slot? (look only)
    {
        Paths.Init(args[1]);
        if (args.Length > 3) { File.WriteAllBytes(args[3], PlainSkin.AddSlot(Skins.ModelBytes(args[2]))!); break; }
        using var P = new Pak(Paths.RootOriginal);
        var names = P.Files.Select(f => f.Name).Where(n => n.StartsWith(@"\models\vehicles\") && n.EndsWith(".model") && n.Count(c => c == '\\') == 3).Select(n => n[17..^6]).OrderBy(n => n).ToList();
        int ok = 0, plain = 0;
        foreach (var car in names)
        {
            var d = P.Read(Skins.ModelPath(car))!;
            bool isPlain = CpModel.Read(d).FxFiles.Any(f => f.StartsWith("veh_paint_a", StringComparison.OrdinalIgnoreCase));
            if (!isPlain) continue;
            plain++;
            string? pic = PlainSkin.ScratchPicture(d);
            byte[]? r = null; string err = "";
            try { r = PlainSkin.AddSlot(d); } catch (Exception e) { err = e.Message; }
            if (r != null && pic != null) ok++;
            Console.WriteLine($"{(r != null && pic != null ? "OK  " : "NO  ")}{car,-40} picture {pic ?? "-"} {(r == null ? "no slot " + err + PlainSkin.Why : $"+{r.Length - d.Length} bytes")}");
        }
        Console.WriteLine($"{ok} of {plain} plain-paint models get a picture slot");
        break;
    }
    case "uvall":           // uvall GAME OUTDIR: every listed car's body picture with its UV lines, small (look only)
    {
        Paths.Init(args[1]); Directory.CreateDirectory(args[2]);
        foreach (var c in Skins.Cars())
        {
            try { Skins.UvMap(c.Car, c.Body, 512, 512, Skins.Picture(c.Car, c.Body)).Save(Path.Combine(args[2], (c.Plain ? "plain_" : "") + c.Car + ".png")); }
            catch (Exception e) { Console.WriteLine($"{c.Car}: {e.Message}"); }
        }
        Console.WriteLine($"{Skins.Cars().Count} cars drawn");
        break;
    }
    case "uvdebug":         // uvdebug GAME CAR: each paint mesh: vertex block, layout, UV channels and their ranges (look only)
    {
        Paths.Init(args[1]);
        var d = Skins.ModelBytes(args[2]); var M = CpModel.Read(d);
        for (int i = 0; i < M.MeshInfos.Count; i++)
        {
            var m = M.MeshInfos[i];
            if (m.Material < 0 || m.Material >= M.FxFiles.Count || !M.FxFiles[m.Material].Contains("paint", StringComparison.OrdinalIgnoreCase)) continue;
            var vs = m.VStream.Count > 0 && m.VStream[0] < M.VStreams.Count ? M.VStreams[m.VStream[0]] : null;
            var types = M.VertDefs[m.Definition].Where(q => q.Prefix == 0).Select(q => q.Type).ToList();
            string ranges = "";
            if (vs != null)
            {
                int off = 0;
                foreach (var (t, ch, sub) in vs.Def)
                {
                    if (ch == 5 && t == 9)
                    {
                        float lo = 9, hi = -9; int vb = m.VOffset[0] / vs.Bytes;
                        for (int v = vb; v < Math.Min(vs.Count, vb + m.Data1[0].VCount); v++) { float u = (float)BitConverter.UInt16BitsToHalf(B.U16(d, vs.Start + v * vs.Bytes + off)); lo = Math.Min(lo, u); hi = Math.Max(hi, u); }
                        ranges += $" c5s{sub}[{lo:0.00}..{hi:0.00}]";
                    }
                    off += t == 6 ? 12 : t == 9 ? 8 : 4;
                }
            }
            var fs0 = M.FStreams[m.FaceStream]; var (fo0, fc0, dv0, dc0) = m.Data1[0];
            int imin = int.MaxValue, imax = -1; for (int q = 0; q < fc0; q++) { int ix = B.U16(d, fs0.Start + 2 * (fo0 + q)); imin = Math.Min(imin, ix); imax = Math.Max(imax, ix); }
            Console.Write($"ft {m.FaceType} fs {m.FaceStream} fo {fo0} fc {fc0} idx {imin}..{imax} data1v {dv0}+{dc0} lods {m.Data1.Count}  ");
            Console.WriteLine($"mesh {i} {M.FxFiles[m.Material]} def{m.Definition} [{string.Join(",", types)}] block {(m.VStream.Count > 0 ? m.VStream[0] : -1)} [{(vs == null ? "-" : string.Join(",", vs.Def.Select(q => $"t{q.Type}c{q.Channel}s{q.Sub}")))}] voff {m.VOffset[0]} vcount {m.Data1[0].VCount}{ranges}");
        }
        break;
    }
    case "uvparts":         // uvparts GAME CAR OUT.png: each painted piece in its own colour + a list (look only)
    {
        Paths.Init(args[1]);
        var d = Skins.ModelBytes(args[2]); var M = CpModel.Read(d);
        Skins.UnoverlapLog = Console.WriteLine;
        var parts = Skins.BodyMeshes(d, M, args.Length > 4 ? args[4] == "plain" : Skins.IsPlain(args[2]));
        int W = 1024;
        using var bmp = new System.Drawing.Bitmap(W, W); using var g = System.Drawing.Graphics.FromImage(bmp);
        g.Clear(System.Drawing.Color.Black);
        var cols = new[] { "#ff4040", "#40ff40", "#4080ff", "#ffff40", "#ff40ff", "#40ffff", "#ff9040", "#a0a0ff", "#ffffff", "#90ff90", "#ff9090", "#c080ff" };
        for (int i = 0; i < parts.Count; i++)
        {
            var m = parts[i];
            using var pen = new System.Drawing.Pen(System.Drawing.ColorTranslator.FromHtml(cols[i % cols.Length]));
            float U(int v, int k) => k == 0 ? m.Uv(d, v).U : m.Uv(d, v).V;
            float u0 = 9, u1 = -9, v0 = 9, v1 = -9;
            foreach (var (a, b, c) in m.Tris)
            {
                g.DrawPolygon(pen, new[] { new System.Drawing.PointF(U(a, 0) * W, U(a, 1) * W), new System.Drawing.PointF(U(b, 0) * W, U(b, 1) * W), new System.Drawing.PointF(U(c, 0) * W, U(c, 1) * W) });
                foreach (int v in new[] { a, b, c }) { u0 = Math.Min(u0, U(v, 0)); u1 = Math.Max(u1, U(v, 0)); v0 = Math.Min(v0, U(v, 1)); v1 = Math.Max(v1, U(v, 1)); }
            }
            Console.WriteLine($"part {i} {cols[i % cols.Length]}: {m.Tris.Count} triangles, moved x{m.S:0.00} +{m.Ou:0.00},{m.Ov:0.00}, pair {m.Pair}, block start {m.Vs.Start} base {m.VBase}, u {u0:0.00}..{u1:0.00} v {v0:0.00}..{v1:0.00}");
        }
        bmp.Save(args[3]);
        for (int i = 0; i < parts.Count; i++) for (int j = i + 1; j < parts.Count; j++)
        {
            var ki = parts[i].Verts.Select(v => ((long)parts[i].Vs.Start << 24) + parts[i].VBase + v).ToHashSet();
            int n = parts[j].Verts.Count(v => ki.Contains(((long)parts[j].Vs.Start << 24) + parts[j].VBase + v));
            if (n > 0) Console.WriteLine($"parts {i} and {j} share {n} points (of {parts[i].Verts.Length} / {parts[j].Verts.Length})");
        }
        break;
    }
    case "uvmask":          // uvmask GAME CAR OUT.png: the UV mask the Car skins tab exports (look only)
    {
        Paths.Init(args[1]); var c = Skins.Cars().First(q => q.Car == args[2]);
        Skins.UvMap(c.Car, c.Body, mask: true).Save(args[3]);
        break;
    }
    case "texscan":         // texscan PAK OUTDIR REGEX: every picture of every model in PAK whose name matches REGEX, as small PNGs + a list (look only)
    {
        using var P = new Pak(args[1]); Directory.CreateDirectory(args[2]);
        var rx = new System.Text.RegularExpressions.Regex(args[3], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var lines = new List<string>(); var seen = new HashSet<string>();
        foreach (var e in P.Files.Where(f => f.Offset != Pak.NoData && f.Name.EndsWith(".model", StringComparison.OrdinalIgnoreCase)))
        {
            byte[]? d; ModelInfo mi;
            try { d = P.Read(e); if (d == null) continue; mi = CpModel.Read(d); } catch (Exception) { continue; }
            foreach (var t in mi.TexList)
            {
                if (!rx.IsMatch(t.Name)) continue;
                lines.Add($"{t.Name}	{t.W}x{t.H}	{(t.Dxt == 0x31545844 ? "DXT1" : t.Dxt == 0x35545844 ? "DXT5" : t.Dxt.ToString("X"))}	{e.Name}");
                if (!seen.Add(t.Name.ToLowerInvariant())) continue;
                var pic = Previews.ReadTexture(d, t, 128);
                if (pic == null) continue;
                Previews.SavePng(pic, Path.Combine(args[2], t.Name + ".png"));
            }
        }
        File.WriteAllLines(Path.Combine(args[2], "list.txt"), lines);
        Console.Error.WriteLine($"{lines.Count} pictures ({seen.Count} names), {sw.ElapsedMilliseconds} ms");
        break;
    }
    case "texmodels":       // texmodels PAK OUTDIR FILEREGEX: the first picture of each model whose file name matches, one PNG per model + its picture id (look only)
    {
        using var P = new Pak(args[1]); Directory.CreateDirectory(args[2]);
        var rx = new System.Text.RegularExpressions.Regex(args[3], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var e in P.Files.Where(f => f.Offset != Pak.NoData && rx.IsMatch(f.Name)))
        {
            var d = P.Read(e); if (d == null) continue;
            ModelInfo mi; try { mi = CpModel.Read(d); } catch (Exception) { continue; }
            var nm = Path.GetFileNameWithoutExtension(e.Name);
            var parts = new List<string>();
            foreach (var t in mi.TexList)
            {
                var pic = Previews.ReadTexture(d, t, 64); if (pic == null) continue;
                Previews.SavePng(pic, Path.Combine(args[2], nm + "_" + t.Name + ".png"));
                long r = 0, g = 0, b2 = 0; int n = pic.W * pic.H;
                for (int i = 0; i < n; i++) { r += pic.Px[i * 3]; g += pic.Px[i * 3 + 1]; b2 += pic.Px[i * 3 + 2]; }
                parts.Add($"{t.Name}={r / n},{g / n},{b2 / n}");
            }
            Console.WriteLine($"{nm}	{string.Join("  ", parts)}");
        }
        break;
    }
    case "boxes":           // boxes PAK NAME: a model's boxes and the numbers around them (look only)
    {
        using var P = new Pak(args[1]); var d = P.Read(args[2])!; var mi = CpModel.Read(d);
        string F(IEnumerable<float> v) => string.Join(" ", v.Select(x => x.ToString("0.###")));
        for (int i = 0; i < mi.ModelBoxes.Count; i++) Console.WriteLine($"model {i} @{mi.ModelRawAt[i]}: pre [{F(mi.ModelRaw[i])}] box [{string.Join(" ", mi.ModelBoxes[i].Select(x => x.ToString("0.###")))}] post [{F(mi.ModelRaw2[i])}]");
        foreach (var e in mi.AllElements) Console.WriteLine($"element {e.Name} parent {e.Parent} box [{string.Join(" ", e.Box.Select(x => x.ToString("0.###")))}] m [{F(e.M.Select(x => (float)x))}]");
        break;
    }
    case "mpconfig":        // mpconfig GAME: the multiplayer config's AI fields (look only)
    {
        Paths.Init(args[1]);
        foreach (var l in GameTweaks.Dump(File.ReadAllBytes(Path.Combine(Paths.Unpacked, "xt", "multiplayer.bin")))) Console.WriteLine(l);
        break;
    }
    case "heldicons":       // heldicons BPR PICTURE.png OUTDIR: ui_common.bpr's held icon sheets, and with PICTURE on every power-up (look only)
    {
        var bpr = File.ReadAllBytes(args[1]);
        Directory.CreateDirectory(Path.Combine(args[3], "game")); Directory.CreateDirectory(Path.Combine(args[3], "mine"));
        HeldIcons.Dump(bpr, Path.Combine(args[3], "game"));
        bool wh = args.Length > 4 && args[4] == "whole";
        var made = HeldIcons.Make(bpr, _ => wh ? null : args[2], _ => wh ? args[2] : null, Console.WriteLine)!;
        Console.WriteLine($"made {made.Length} bytes (was {bpr.Length})");
        HeldIcons.Dump(made, Path.Combine(args[3], "mine"));
        break;
    }
    case "iconpacktest":    // iconpacktest FROMGAME TOGAME OUT.blurpowerups: the power-up icons of FROM exported, then imported into TO (test only)
    {
        Paths.Init(args[1]);
        Console.WriteLine($"exported {Packs.ExportIcons(args[3])} power-up(s)");
        Paths.Init(args[2]);
        Console.WriteLine("imported: " + string.Join(", ", Packs.ImportIcons(args[3])));
        foreach (var (k, _) in PowerupIcons.Kinds) Console.WriteLine($"   {k}: {Path.GetFileName(PowerupIcons.AnyOf(k)) ?? "-"} {PowerupIcons.Warning(k)}");
        break;
    }
    case "setup":         // setup GAME: the map builder's first-start setup (only what is missing / out of date)
    {
        Paths.Init(args[1]);
        Console.WriteLine($"needed: {Setup.Needed()}");
        Setup.RunAll(Console.WriteLine, (k, n, l) => Console.WriteLine($"[{k}/{n}] {l}"));
        break;
    }
    case "caruids":       // caruids GAME: every game car: uid, class (0 = A), multiplayer pick, name (look only)
    {
        Paths.Init(args[1]);
        var kd = File.ReadAllBytes(Path.Combine(Paths.Unpacked, "xt", "amax.bin")); var kk = new Kslf(kd);
        var mpk = new Kslf(File.ReadAllBytes(Path.Combine(Paths.Unpacked, "xt", "multiplayer.bin")));
        var cfg = mpk.Objects.First(o => mpk.Types[o.Blocks[0].Type].Name == "MultiplayerConfig");
        int voff = mpk.Types[cfg.Blocks[0].Type].Fields.First(f => f.Name == "vehicles").Offset;
        int vat = cfg.Blocks[0].Offset + voff, vblk = B.U16(mpk.Data, vat), vfirst = B.U16(mpk.Data, vat + 2), vcnt = (int)B.U32(mpk.Data, vat + 4);
        var picks = new HashSet<uint>();
        for (int j = 0; j < vcnt; j++) picks.Add(mpk.Refs[B.U32(mpk.Data, cfg.Blocks[vblk].Offset + 4 * (vfirst + j))].Uid);
        foreach (var (u, t, oi) in kk.Refs)
        {
            if (kk.Types[t].Name != "AmaxVehicle") continue;
            var o = kk.Objects[oi]; var bb = o.Blocks[0];
            var f = kk.AllFields(bb.Type).GroupBy(q => q.Name).ToDictionary(g => g.Key, g => g.Last());
            Console.WriteLine($"{u:X8}	{B.I32(kd, bb.Offset + f["class"].Offset)}	{(picks.Contains(u) ? "mp" : "--")}	{B.Sz(o.Pool, (int)B.U32(kd, bb.Offset + f["Name"].Offset))}");
        }
        break;
    }
    case "aimods":        // aimods GAME on|off: only the AI-mods patch of Blur REBORN.exe (what Build + install does with the tweak)
    {
        Paths.Init(args[1]);
        Console.WriteLine(GameTweaks.SetAiMods(args[2] == "on") ?? "nothing to change");
        break;
    }
    case "harderai":        // harderai IN.csv OUT.csv: the multiplayer Hard AI file made harder (look only)
    {
        File.WriteAllText(args[2], GameTweaks.HarderAi(File.ReadAllText(args[1])));
        break;
    }
    case "hudicons":        // hudicons IPF PICTURE.png OUTDIR: perk_icons.ipf read + written back (same bytes?), the shunt icon from PICTURE, both drawn (look only)
    {
        var ipf = File.ReadAllBytes(args[1]);
        Console.WriteLine($"round trip same bytes: {HudIcons.RoundTrip(ipf)}");
        Directory.CreateDirectory(args[3]);
        HudIcons.Draw(ipf, "perk_shunt", Path.Combine(args[3], "shunt_game.png"));
        var made = HudIcons.Make(ipf, k => k == "shunt" ? args[2] : null, Console.WriteLine)!;
        Console.WriteLine($"made {made.Length} bytes (was {ipf.Length}); reads back: {HudIcons.RoundTrip(made)}");
        HudIcons.Draw(made, "perk_shunt", Path.Combine(args[3], "shunt_mine.png"));
        HudIcons.Draw(made, "perk_shunt_x2", Path.Combine(args[3], "shunt_x2_mine.png"));
        HudIcons.Draw(made, "perk_barge", Path.Combine(args[3], "barge_untouched.png"));
        break;
    }
    case "modelinfo":       // modelinfo PAK NAME: a model's streams, meshes, materials and textures (look only)
    {
        using var pk = new Pak(args[1]);
        var md = CpModel.Read(pk.Read(args[2]) ?? throw new FileNotFoundException(args[2]));
        Console.WriteLine($"fx: {string.Join(", ", md.FxFiles)}");
        Console.WriteLine($"textures: {string.Join(", ", md.TexList.Select(t => $"{t.Name} {t.W}x{t.H} dxt{t.Dxt:X}"))}");
        Console.WriteLine($"elements: {string.Join(", ", md.AllElements.Select(e => $"{e.Name} (parent {e.Parent}, m {string.Join(" ", e.M.Select(x => x.ToString("0.###")))})"))}");
        foreach (var v in md.VStreams) Console.WriteLine($"vstream: {v.Count} x {v.Bytes} bytes, def {string.Join(" ", v.Def.Select(q => $"{q.Type}/{q.Channel}/{q.Sub}"))}");
        foreach (var m in md.MeshInfos) Console.WriteLine($"mesh: material {m.Material}, def {m.Definition}, faces {string.Join(" ", m.Data1.Select(q => $"{q.FaceCount}@{q.FaceOff} v{q.VCount}@{q.VOff}"))}, vstreams {string.Join(",", m.VStream)}");
        Console.WriteLine($"bbox {string.Join(" ", md.BBox.Select(x => x.ToString("0.###")))}");
        var raw = pk.Read(args[2])!;
        Console.WriteLine($"length {raw.Length}; sections: {string.Join("  ", md.SecAt.Select(s => $"@{s}[{B.U32(raw, s)} {B.U32(raw, s + 4)} {B.U32(raw, s + 8)} {B.U32(raw, s + 12)}]"))}");
        break;
    }
    case "roadicons":       // roadicons PAK OUTDIR KIND...: each road pickup's icon pictures as PNG + their sizes (look only)
    {
        using var pk = new Pak(args[1]);
        Directory.CreateDirectory(args[2]);
        foreach (var k in args.Skip(3))
        {
            var md = pk.Read(RoadIcons.ModelOf(k)) ?? throw new FileNotFoundException(k);
            foreach (var l in RoadIcons.Dump(md, k)) Console.WriteLine(l);
            RoadIcons.Decode(md, RoadIcons.Pic(k)).Save(Path.Combine(args[2], k + ".png"));
            RoadIcons.Decode(md, RoadIcons.PicInverse(k)).Save(Path.Combine(args[2], k + "_inverse.png"));
            if (args[2].Length > 0 && File.Exists(Path.Combine(args[2], "test.png")))
            {
                var made = RoadIcons.Make(md, k, Path.Combine(args[2], "test.png"), Console.WriteLine)!;
                Console.WriteLine($"   made {made.Length} bytes (same: {made.Length == md.Length})");
                RoadIcons.Decode(made, RoadIcons.Pic(k)).Save(Path.Combine(args[2], k + "_mine.png"));
                RoadIcons.Decode(made, RoadIcons.PicInverse(k)).Save(Path.Combine(args[2], k + "_inverse_mine.png"));
            }
        }
        break;
    }
    case "bprnames":        // bprnames PAK BPR: every picture name in a UI bundle with its record fields (look only)
    {
        using var pk = new Pak(args[1]);
        var bp = Bpr.Parse(pk.Read(args[2]) ?? throw new FileNotFoundException(args[2]));
        foreach (var r in bp.Recs) Console.WriteLine($"{bp.NameOf(r)}	{string.Join(",", r)}");
        break;
    }
    case "pakget":          // pakget PAK NAME OUT: one file out of a pack (look only)
    {
        using var P = new Pak(args[1]); File.WriteAllBytes(args[3], P.Read(args[2])!);
        break;
    }
    case "fxcount":         // fxcount FILE.model: how many meshes use each shader (look only)
    {
        var M = CpModel.Read(File.ReadAllBytes(args[1]));
        foreach (var g in M.MeshInfos.GroupBy(m => m.Material).OrderBy(g => g.Key)) Console.WriteLine($"{g.Key} {M.FxFiles[g.Key]}: {g.Count()} meshes");
        break;
    }
    case "plaintest":       // plaintest GAME SRCPAK OUTPAK SKIN.png CAR...: a copy of SRCPAK where each plain car has its slot + SKIN (test only)
    {
        Paths.Init(args[1]);
        var img = Rgba.Load(args[4]).OnColour(200, 200, 200);
        var files = new List<KeyValuePair<string, byte[]>>();
        foreach (var car in args.Skip(5))
        {
            var orig = Skins.ModelBytes(car);
            var m = PlainSkin.AddSlot(orig, Skins.IsDecal(car)) ?? throw new Exception(car + ": no slot " + PlainSkin.Why);
            string pic = PlainSkin.ScratchPicture(orig)!;
            int done = 0;
            foreach (var l in Skins.Levels(m, pic)) { var enc = Skins.Encode(img.Resize(l.W, l.H), l.Fmt, l.Mips, l.Size); if (enc.Length == l.Size) { enc.CopyTo(m, l.At); done++; } }
            CpModel.Read(m);
            files.Add(new(Skins.ModelPath(car), m));
            Console.WriteLine($"{car}: +{m.Length - orig.Length} bytes, skin in {pic} ({done} sizes)");
        }
        Pak.ReplaceFiles(args[2], args[3], files);
        Console.WriteLine($"test pack: {args[3]}");
        break;
    }
    case "levels":          // levels FILE.model PIC: every stored size of a picture (look only)
    {
        var d = File.ReadAllBytes(args[1]);
        foreach (var l in Skins.Levels(d, args[2])) Console.WriteLine($"{l.W} x {l.H} {l.Fmt} mips {l.Mips} at {l.At} size {l.Size} ends {l.At + l.Size}");
        var M = CpModel.Read(d);
        foreach (var t in M.TexList) Console.WriteLine($"  tex {t.Name} off {t.Off} len {t.Len}");
        break;
    }
    case "plainlist":       // plainlist GAME: the plain-paint cars of the Car skins tab: model, class, game name (look only)
    {
        Paths.Init(args[1]);
        var games = CarsData.Cars().ToDictionary(c => c.Name.ToLowerInvariant(), c => c);
        foreach (var c in Skins.Cars().Where(q => q.Plain))
        {
            games.TryGetValue(c.Car, out var g);
            Console.WriteLine($"{c.Car}	{(g == null ? "-" : CarUi.Classes[Math.Clamp(g.Class, 0, 3)].ToString())}	{(g?.Pick == true ? "player" : "other")}	{(c.Decal ? "decal" : "")}");
        }
        break;
    }
    case "uvcheck":         // uvcheck GAME CAR: the body UVs after the picture slot: broken numbers, and how far they go (look only)
    {
        Paths.Init(args[1]);
        var o = Skins.ModelBytes(args[2]); var d = PlainSkin.AddSlot(o, Skins.IsDecal(args[2]))!;
        var parts = Skins.BodyMeshes(o, CpModel.Read(o), plain: true);
        int bad = 0, outside = 0, all = 0, moved = parts.Count(m => m.S != 1 || m.Ou != 0 || m.Ov != 0);
        foreach (var m in parts)
            foreach (int v in m.Verts)
            {
                int at = m.Vs.Start + (m.VBase + v) * m.Vs.Bytes + m.UvAt;
                // the converted file has other offsets after the edits: read the same vertex in the original after applying the change
                float u = (float)m.Uv(o, v).U, q = (float)m.Uv(o, v).V; all++;
                if (float.IsNaN(u) || float.IsInfinity(u) || float.IsNaN(q) || float.IsInfinity(q)) bad++;
                else if (u < -0.01f || u > 1.01f || q < -0.01f || q > 1.01f) outside++;
            }
        Console.WriteLine($"{args[2]}: {parts.Count} pieces ({moved} moved), {all} points, broken {bad}, outside the picture {outside}");
        break;
    }
    case "skininstall":     // skininstall GAME: Build skins (every skin that is on) into the game's rebrn root.pak, as the tab's button does
    {
        Paths.Init(args[1]);
        if (Play.GameRunning()) { Console.WriteLine("Blur is running: close it first"); break; }
        var (on, back) = Skins.Install(Console.WriteLine);
        Console.WriteLine($"done: {on} car(s) with a skin, {back} back to the game's picture, {sw.Elapsed.TotalSeconds:0.0} s");
        break;
    }
    case "skincheck":       // skincheck PACK ORIGINAL CAR...: is each car's model in PACK changed from ORIGINAL (same length)?
    {
        using var P = new Pak(args[1]); using var O = new Pak(args[2]);
        foreach (var car in args.Skip(3)) { var a = P.Read(Skins.ModelPath(car))!; var o = O.Read(Skins.ModelPath(car))!; Console.WriteLine($"{car}: {(a.AsSpan().SequenceEqual(o) ? "the game's own" : a.Length == o.Length ? "SKINNED (same length)" : "CHANGED LENGTH")}"); }
        break;
    }
    case "bake":            // bake GAME: Bake 3D pictures (BMB_PREVIEW = where they go)
    {
        Paths.Init(args[1]);
        var models = Layout.Catalog().Values.Where(e => e.Str("kind") != "import" && e.Truthy("model")).Select(e => e.Str("model")!).ToList();
        var (done, failed, total) = Previews.Bake(models, (_, _, _) => { }, () => false);
        Console.WriteLine($"baked {done} of {total} models, {failed} without a picture, {sw.Elapsed.TotalSeconds:0.0} s");
        break;
    }
    case "surface":         // surface GAME MAPS OUT: the C# surface pieces as JSON (compare with tools\debug_surface.py)
    {
        Paths.Init(args[1], args[2]);
        var w = World.AssignIds(World.Load());
        var m = w.Objs("locations").First().Objs("maps").First();
        var r = Road.ForMap(m); var net = Network.Get(m, r);
        var sp = Surface.PhysicsPatches(m, net);
        Console.WriteLine($"{sp.Count} {sp.Sum(p => p.P.Corners.Count)} {sp.Sum(p => p.P.Faces.Count)}");
        File.WriteAllText(args[3], Json.Dumps(sp.Select(p => (object?)new JObj { ["mat"] = (long)p.Mat, ["c"] = p.P.Corners.Select(c => (object?)c.Select(v => (object?)Math.Round(v, 6)).ToList()).ToList(), ["f"] = (long)p.P.Faces.Count }).ToList(), -1));
        var o = Surface.OverlayChunks(m, net);
        Console.WriteLine(string.Join(" ", o.Select(c => $"{c.Key} {c.Verts.Count} {c.Strip.Count} {c.Anchor[0]} {c.Anchor[2]}")));
        File.WriteAllText(args[3] + ".ov", Json.Dumps(o.Select(c => (object?)c.Verts.Select(v => (object?)v.Select(x => (object?)x).ToList()).ToList()).ToList(), -1));
        break;
    }
    case "landkeys":        // landkeys GAME MAPS: every map with hills: its textures (quads per key) and slope spread (look only)
    {
        Paths.Init(args[1], args[2]);
        var w = World.AssignIds(World.Load());
        foreach (var loc in w.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                if (Terrain.Heights(m).Count == 0) continue;
                var r = Road.ForMap(m); var net = Network.Get(m, r);
                var sm = Terrain.Sample(m, net, 8);
                var t = Terrain.Make(m, net, Terrain.Budget(m, r, net));
                Console.WriteLine($"{loc.Str("name")} / {m.Str("name")}: ground={Terrain.Ground(m)} auto={Terrain.AutoTex(m)} paint={Terrain.LandPaint(m).Count} highest={Terrain.Heights(m).Values.Max():0} m");
                Console.WriteLine("  8 m keys: " + string.Join(", ", sm.Keys.GroupBy(k => k.Value).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
                Console.WriteLine($"  build: {t.Hills} hill models on {t.HillStep} m, keys {string.Join(",", t.HillKeys)}");
                var slopes = sm.Keys.Keys.Select(q => { double h00 = sm.H(q.Item1, q.Item2), h10 = sm.H(q.Item1 + 1, q.Item2), h01 = sm.H(q.Item1, q.Item2 + 1); double gx = (h10 - h00) / 8, gz = (h01 - h00) / 8; return Math.Atan(Math.Sqrt(gx * gx + gz * gz)) * 180 / Math.PI; }).OrderBy(v => v).ToList();
                if (slopes.Count > 0) Console.WriteLine($"  slope deg: median {slopes[slopes.Count / 2]:0}, 90% {slopes[(int)(slopes.Count * 0.9)]:0}, max {slopes[^1]:0}");
            }
        break;
    }
    case "kslf-types":      // kslf-types FILE [REGEX]: every type of the file's schema: size, bases, fields (look only)
    {
        var k = new Kslf(File.ReadAllBytes(args[1]));
        var rx = args.Length > 2 ? new System.Text.RegularExpressions.Regex(args[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase) : null;
        for (int t = 0; t < k.Types.Count; t++)
        {
            var ty = k.Types[t];
            if (rx != null && !rx.IsMatch(ty.Name)) continue;
            Console.WriteLine($"{ty.Name}  size={ty.Size} kind={ty.Kind} unk={ty.Unk:X4}" + (ty.Bases.Count > 0 ? "  : " + string.Join(", ", ty.Bases.Select(b => b.Base >= 0 && b.Base < k.Types.Count ? k.Types[b.Base].Name : "#" + b.Base)) : ""));
            foreach (var f in ty.Fields) Console.WriteLine($"    +{f.Offset} {f.Name}: {(f.Type >= 0 && f.Type < k.Types.Count ? k.Types[f.Type].Name : "#" + f.Type)} flags={f.Flags:X}");
        }
        break;
    }
    case "kslf-copytest":   // kslf-copytest DONOR OBJ TARGET OUT: object OBJ of DONOR copied into TARGET (types merged), read back + compared (test only)
    {
        var donor = File.ReadAllBytes(args[1]); var target = File.ReadAllBytes(args[3]);
        var D = new Kslf(donor); int oi = int.Parse(args[2]);
        var tree = KslfBuild.ReadTree(D, oi);
        var typeNames = new HashSet<string>();
        var seenT = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Types(object? v) { if (v is Dictionary<string, object?> d) { if (!seenT.Add(d)) return; if (d.GetValueOrDefault("_type") is string t) typeNames.Add(t); foreach (var x in d.Values) Types(x); } else if (v is System.Collections.IList l) foreach (var x in l) Types(x); }
        Types(tree);
        // the block types of the donor object too (array element types)
        foreach (var b in D.Objects[oi].Blocks) typeNames.Add(b.Name);
        var T0 = new Kslf(target);
        var merged = KslfBuild.AddTypes(target, donor, typeNames);
        var T1 = new Kslf(merged);
        Console.WriteLine($"types {T0.Types.Count} -> {T1.Types.Count}");
        // the target's own objects must read the same after the merge
        int same = 0;
        for (int i = 0; i < T0.Objects.Count; i++) if (Json.Dumps(ToJ(T0.Top(T0.Objects[i])), 0) == Json.Dumps(ToJ(T1.Top(T1.Objects[i])), 0)) same++;
        Console.WriteLine($"target objects unchanged: {same} / {T0.Objects.Count}");
        uint newUid = 0xF0A00001;
        var outB = KslfBuild.AddObject(merged, tree, newUid);
        var O = new Kslf(outB);
        int ni = O.ObjOf(newUid);
        string Flat(Dictionary<string, object?> t)
        {
            var ids = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            object? F(object? v) => v switch
            {
                Dictionary<string, object?> d when ids.TryGetValue(d, out int id) => $"<shared {id}>",
                Dictionary<string, object?> d => ((Func<object?>)(() => { ids[d] = ids.Count; var o = new JObj(); foreach (var kv in d) o[kv.Key] = F(kv.Value); return o; }))(),
                System.Collections.IList l => l.Cast<object?>().Select(F).ToList(),
                _ => v,
            };
            return Json.Dumps(F(t), 0);
        }
        string a = Flat(tree), b2 = Flat(KslfBuild.ReadTree(O, ni));
        Console.WriteLine($"copied object reads back the same: {a == b2} ({a.Length} chars)");
        var src = D.Objects[oi]; var dst = O.Objects[ni];
        Console.WriteLine($"data bytes: donor {src.DSize}, copy {dst.DSize}, identical: {D.Data.AsSpan(src.Data, src.DSize).SequenceEqual(O.Data.AsSpan(dst.Data, dst.DSize))}");
        for (int i = 0; i < T0.Objects.Count; i++) if (Json.Dumps(ToJ(T0.Top(T0.Objects[i])), 0) != Json.Dumps(ToJ(O.Top(O.Objects[i < ni ? i : i + 1])), 0)) { Console.WriteLine($"  target object {i} changed after the copy"); }
        File.WriteAllBytes(args[4], outB);
        if (a != b2) { File.WriteAllText(args[4] + ".a.json", a); File.WriteAllText(args[4] + ".b.json", b2); }
        break;
    }
    case "kslf-tree":       // kslf-tree FILE OBJ OUT.json: one object, full depth; an object met again is written as "<shared N>" (look only)
    {
        var k = new Kslf(File.ReadAllBytes(args[1]));
        var tree = KslfBuild.ReadTree(k, int.Parse(args[2]));
        var ids = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        object? F(object? v)
        {
            if (v is Dictionary<string, object?> d)
            {
                if (ids.TryGetValue(d, out int id)) return $"<shared {id}: {d.GetValueOrDefault("_type")} {d.GetValueOrDefault("Name")}>";
                ids[d] = ids.Count; var o = new JObj { ["#"] = (long)ids[d] }; foreach (var kv in d) o[kv.Key] = F(kv.Value); return o;
            }
            if (v is System.Collections.IList l) return l.Cast<object?>().Select(F).ToList();
            return v;
        }
        File.WriteAllText(args[3], Json.Dumps(F(tree), 1));
        break;
    }
    case "bigtex":          // bigtex PAK MINSIZE: models whose every picture is at least MINSIZE, with their shader (look only)
    {
        using var P = new Pak(args[1]); int min = int.Parse(args[2]);
        foreach (var e in P.Files.Where(f => f.Offset != Pak.NoData && f.Name.EndsWith(".model", StringComparison.OrdinalIgnoreCase)))
        {
            byte[]? d; ModelInfo mi;
            try { d = P.Read(e); if (d == null) continue; mi = CpModel.Read(d); } catch (Exception) { continue; }
            if (mi.TexList.Count == 0 || mi.MeshInfos.Count != 1 || mi.FxFiles.Count != 1) continue;
            var diff = mi.TexList.FirstOrDefault(t => t.Name.EndsWith("_diff", StringComparison.OrdinalIgnoreCase));
            if (diff == null || diff.W < min || diff.H < min) continue;
            Console.WriteLine($"{e.Name}\t{mi.FxFiles[0]}\t{string.Join(", ", mi.TexList.Select(t => $"{t.Name} {t.W}x{t.H} m{t.Mips} {(t.Dxt == 0x31545844 ? "DXT1" : t.Dxt == 0x35545844 ? "DXT5" : t.Dxt.ToString("X"))}"))}\t{d.Length}");
        }
        break;
    }
    case "lightcheck":      // lightcheck GAME LOCNAME [POINTS]: per road model, how far its light spots are from the nearest level light point (game: none past 10 m), old vs new (look only)
    {
        Paths.Init(args[1]);
        var w = World.AssignIds(World.Load());
        var loc = w.Objs("locations").First(l => l.Str("name") == args[2]);
        int n = args.Length > 3 ? int.Parse(args[3]) : 1132;
        var roads = loc.Objs("maps").Select(Road.ForMap).ToList();
        var must = loc.Objs("maps").SelectMany(mm => RoadMesh.LightSpots(mm, Road.ForMap(mm), Fe.GroundY)).ToList();
        double H(double v) => (double)(Half)v;
        foreach (var (name, pts) in new[] { ("old", LevelLight.RoadPoints(roads, n, Fe.GroundY)), ("new", LevelLight.RoadPoints(roads, n, Fe.GroundY, must)) })
        {
            var hp = pts.Select(p => new[] { H(p[0]), H(p[1]), H(p[2]) }).ToList();
            var far = must.Select(q => hp.Min(p => Math.Sqrt((p[0] - q[0]) * (p[0] - q[0]) + (p[1] - q[1]) * (p[1] - q[1]) + (p[2] - q[2]) * (p[2] - q[2])))).ToList();
            Console.WriteLine($"{name}: {pts.Count} points; road-model spots {must.Count}: past 10 m = {far.Count(d => d > 10)}, worst {far.Max():0.0} m");
        }
        break;
    }
    case "roadmesh":        // roadmesh GAME MAPNAME OUT.json: every road chunk's vertices (world x y z, nx ny nz, u v) and strip (look only)
    {
        Paths.Init(args[1]);
        var w = World.AssignIds(World.Load());
        var m = w.Objs("locations").SelectMany(l => l.Objs("maps")).First(x => x.Str("name") == args[2]);
        var main = Road.ForMap(m); var o = new List<object?>();
        foreach (var nc in RoadMesh.NetworkChunks(m, main))
            foreach (var c in nc.Cs)
                o.Add(new JObj { ["kind"] = nc.Kind, ["v"] = c.Verts.Select(v => (object?)new List<object?> { v[0] + c.Anchor[0], v[1], v[2] + c.Anchor[2], v[3], v[4], v[5], v[6], v[7] }).ToList(), ["s"] = c.Strip.Select(i => (object?)(long)i).ToList() });
        File.WriteAllText(args[3], Json.Dumps(o, -1));
        var pv = Fe.RoadProfile(main.Width); int nb0 = Fe.Bank.Length;
        Console.WriteLine($"{o.Count} chunks, road width {main.Width}; asphalt v {pv[nb0 - 1].V.ToString(System.Globalization.CultureInfo.InvariantCulture)} {pv[nb0].V.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        break;
    }
    case "glbmats":         // glbmats FILE.glb: what each material of a .glb holds, and what the importer does not read (look only)
    {
        foreach (var l in ModelImport.MaterialReport(args[1])) Console.WriteLine(l);
        break;
    }
    case "meshtex":         // meshtex GAME CAR|FILE.model: per mesh the 8 numbers after its record (picture slots?) + the model's picture list (look only)
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        var data = args[2].EndsWith(".model", StringComparison.OrdinalIgnoreCase) ? File.ReadAllBytes(args[2]) : CarModel.ModelBytes(root, CarModel.ModelPath(args[2]));
        var M = CpModel.Read(data);
        for (int i = 0; i < M.TexList.Count; i++) Console.WriteLine($"pic {i}: {M.TexList[i].Name} {M.TexList[i].W}x{M.TexList[i].H} dxt {M.TexList[i].Dxt:X}");
        var (meshes, _) = CarGlb.RoomsOf(M);
        foreach (var r in meshes)
        {
            int at = r.M.MaterialAt; var nums = new List<string>();
            for (int o = 20; o < 76; o += 4) nums.Add(B.U32(data, at + o).ToString("X"));
            Console.WriteLine($"{r.El,-26} {M.FxFiles[r.M.Material],-26} v{r.M.Data1[0].VCount,5}  {string.Join(" ", nums)}");
        }
        // the 4 lighting bytes (ambient occlusion + spherical-harmonic terms) of every vertex: mean + range per mesh
        foreach (var r in meshes.Where(q => q.S >= 0 && M.VStreams[q.S].Def.Any(d => d.Type == 11 && d.Channel == 9)))
        {
            var vs = M.VStreams[r.S]; int stride = vs.Bytes, vb = r.M.VOffset[0] / stride + r.M.Data1[0].VOff, cnt = r.M.Data1[0].VCount;
            var sum = new double[4]; var lo = new int[] { 255, 255, 255, 255 }; var hi = new int[4];
            for (int k = 0; k < cnt; k++) { int a2 = vs.Start + stride * (vb + k) + stride - 4; for (int q = 0; q < 4; q++) { int v = data[a2 + q]; sum[q] += v; lo[q] = Math.Min(lo[q], v); hi[q] = Math.Max(hi[q], v); } }
            Console.WriteLine($"LIGHTBYTES {r.El,-26} {M.FxFiles[r.M.Material],-24} v{cnt,5} mean {sum[0] / cnt:0} {sum[1] / cnt:0} {sum[2] / cnt:0} {sum[3] / cnt:0}  first byte {lo[0]}..{hi[0]}");
        }
        // each shader entry's list of meshes (the renderer draws a material's meshes from this list)
        for (int i = 0; i < M.ShaderMeshes.Count; i++)
        {
            var (at, cnt) = M.ShaderMeshes[i];
            if (at < 0 || cnt == 0) continue;
            var l = Enumerable.Range(0, cnt).Select(k => (int)B.U16(data, at + 2 * k)).ToList();
            Console.WriteLine($"MESHLIST {i,2} {(i < M.FxFiles.Count ? M.FxFiles[i] : "?"),-26} n {cnt,3}: {string.Join(" ", l.Take(24))}");
        }
        // each material's raw bytes (to find its settings: reflectivity, colour)
        for (int i = 0; i < M.ShaderBlocks.Count && i < 60; i++)
        {
            var (a0, b0) = M.ShaderBlocks[i];
            if (b0 - a0 > 700) continue;
            Console.WriteLine($"MAT {i,2} {(i < M.FxFiles.Count ? M.FxFiles[i] : "?"),-26} {b0 - a0} bytes: {Convert.ToHexString(data, a0, b0 - a0)}");
        }
        // the glass meshes: the box their points cover in uv (0..1)
        foreach (var r in meshes.Where(q => q.S >= 0 && M.FxFiles[q.M.Material].Contains("glass", StringComparison.OrdinalIgnoreCase)))
        {
            var vs = M.VStreams[r.S]; int stride = vs.Bytes, vb = r.M.VOffset[0] / stride + r.M.Data1[0].VOff, at0 = 0, uvAt = -1;
            foreach (var (t, ch, _) in vs.Def) { if (t == 9 && ch == 5 && uvAt < 0) uvAt = at0; at0 += t == 6 ? 12 : t == 9 ? 8 : 4; }
            double u0 = 9, v0 = 9, u1 = -9, v1 = -9, a0 = 9, b0 = 9, a1 = -9, b1 = -9;
            for (int k = 0; k < r.M.Data1[0].VCount; k++)
            {
                int a2 = vs.Start + stride * (vb + k);
                double u = (double)BitConverter.ToHalf(data, a2 + uvAt), v = (double)BitConverter.ToHalf(data, a2 + uvAt + 2), z = (double)BitConverter.ToHalf(data, a2 + uvAt + 4), w = (double)BitConverter.ToHalf(data, a2 + uvAt + 6);
                u0 = Math.Min(u0, u); u1 = Math.Max(u1, u); v0 = Math.Min(v0, v); v1 = Math.Max(v1, v); a0 = Math.Min(a0, z); a1 = Math.Max(a1, z); b0 = Math.Min(b0, w); b1 = Math.Max(b1, w);
            }
            Console.WriteLine($"GLASS {r.El,-28} {M.FxFiles[r.M.Material],-22} v{r.M.Data1[0].VCount,4} uv xy u {u0:0.00}..{u1:0.00} v {v0:0.00}..{v1:0.00} | zw u {a0:0.00}..{a1:0.00} v {b0:0.00}..{b1:0.00}");
        }
        // the small alpha / neon meshes: where their points look in their picture
        foreach (var r in meshes.Where(q => q.S >= 0 && (M.FxFiles[q.M.Material].Contains("alpha", StringComparison.OrdinalIgnoreCase) || M.FxFiles[q.M.Material].Contains("neon", StringComparison.OrdinalIgnoreCase))))
        {
            var vs = M.VStreams[r.S]; int stride = vs.Bytes, vb = r.M.VOffset[0] / stride + r.M.Data1[0].VOff, at0 = 0, uvAt = -1;
            foreach (var (t, ch, _) in vs.Def) { if (t == 9 && ch == 5 && uvAt < 0) uvAt = at0; at0 += t == 6 ? 12 : t == 9 ? 8 : 4; }
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < Math.Min(8, r.M.Data1[0].VCount); k++)
            {
                int a2 = vs.Start + stride * (vb + k);
                sb.Append($" ({(double)BitConverter.ToHalf(data, a2):0.00},{(double)BitConverter.ToHalf(data, a2 + 2):0.00},{(double)BitConverter.ToHalf(data, a2 + 4):0.00} uv {(double)BitConverter.ToHalf(data, a2 + uvAt):0.000},{(double)BitConverter.ToHalf(data, a2 + uvAt + 2):0.000})");
            }
            Console.WriteLine($"ALPHA/NEON {r.El} {M.FxFiles[r.M.Material]}:{sb}");
        }
        break;
    }
    case "carpic":          // carpic GAME MAPS CARNAME OUT.png: a custom car as the Custom car tab's preview draws it (look only)
    {
        Paths.Init(args[1], args[2]);
        var w = World.Load();
        var car = w.Objs("cars").First(c => c.Str("name") == args[3]);
        var parts = CarUi.CarParts(car);
        Console.WriteLine($"kinds: {string.Join(", ", parts.Kinds.Select(kv => $"{kv.Key} {kv.Value.Length / 9}"))}");
        foreach (var (nm, yaw) in new[] { ("side", 1.3), ("front", 0.6) })
        {
            using var bm = CarUi.Picture(parts, new byte[] { 30, 155, 255 }, 640, yaw, true, -0.25);
            bm.Save(args[4].Replace(".png", "_" + nm + ".png"));
        }
        break;
    }
    case "carmeshes":       // carmeshes GAME CAR: each mesh of a car model: element, kind, shader, vertex layout, room (look only)
    {
        Paths.Init(args[1]);
        using var root = new Pak(Paths.RootOriginal);
        var data = args[2].EndsWith(".model", StringComparison.OrdinalIgnoreCase) ? File.ReadAllBytes(args[2]) : CarModel.ModelBytes(root, CarModel.ModelPath(args[2]));
        var M = CpModel.Read(data);
        var (meshes, rooms) = CarGlb.RoomsOf(M);
        foreach (var r in meshes)
        {
            string lay = r.S >= 0 ? string.Join(" ", M.VStreams[r.S].Def.Select(q => $"{q.Type}/{q.Channel}/{q.Sub}")) : "?";
            Console.WriteLine($"{r.El,-34} {CarModel.Kind(r.El),-6} fx {M.FxFiles[r.M.Material],-28} v {r.M.Data1[0].VCount,5} f {r.M.Data1[0].FaceCount,5} lods {r.M.Data1.Count} stream {r.S} [{lay}]{(rooms.Any(q => q.M == r.M) ? "  ROOM" : "")}  at {(r.M.VOffset.Count > 0 ? r.M.VOffset[0] : -1)}+{r.M.Data1[0].VOff} faces {r.M.FaceStream}:{r.M.Data1[0].FaceOff} def {r.M.Definition} type {r.M.FaceType}");
        }
        // the windscreen vs the stream-3 trim parts: vertex declaration, and the first points' uv + last 4 bytes
        foreach (var r in meshes.Where(r => r.S == 3 && (r.El.StartsWith("e_window") || r.El is "e_exterior" or "e_interior")).OrderBy(r => r.El.StartsWith("e_window") ? 0 : 1).Take(4))
        {
            var vs = M.VStreams[r.S]; int stride = vs.Bytes, vb = r.M.VOffset[0] / stride + r.M.Data1[0].VOff;
            var def = string.Join(" ", M.VertDefs[r.M.Definition].Select(d => $"{d.Item1}:{d.Item2}"));
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < Math.Min(3, r.M.Data1[0].VCount); k++)
            {
                int a = vs.Start + stride * (vb + k);
                sb.Append($" [uv {(float)BitConverter.ToHalf(data, a + 12):0.###} {(float)BitConverter.ToHalf(data, a + 14):0.###} {(float)BitConverter.ToHalf(data, a + 16):0.###} {(float)BitConverter.ToHalf(data, a + 18):0.###} | {B.U32(data, a + stride - 4):X8}]");
            }
            Console.WriteLine($"{r.El,-16} mat {r.M.Material} def {r.M.Definition} ({def}) stride {stride}:{sb}");
        }
        foreach (var (mi, sh, pn, at) in M.ShaderParams.Where(q => args.Length > 3 || q.Shader.Contains("lass", StringComparison.OrdinalIgnoreCase)))
            Console.WriteLine($"material {mi} {sh}: {pn} [{B.U32(data, at):X8} {B.U32(data, at + 4):X8}] = {B.F32(data, at)} {B.F32(data, at + 4)}");
        foreach (var e in M.AllElements.Where(e => CarModel.Kind(e.Name) is "glass" || e.Name.ToLowerInvariant().Contains("cover") || e.Name.ToLowerInvariant() is "e_exterior" or "e_interior"))
            Console.WriteLine($"element {e.Name,-30} model {e.ModelIndex} parent {e.Parent,3} move {e.M[9]:0.###} {e.M[10]:0.###} {e.M[11]:0.###}  box {string.Join(" ", e.Box.Select(x => x.ToString("0.##")))}");
        break;
    }
    case "filtertest":      // filtertest FAKEGAME: the texture filter fix on / off in a fake game folder (test only)
    {
        Paths.Init(args[1]);
        Directory.CreateDirectory(Path.Combine(args[1], "amax", "dlls"));
        string dll = Path.Combine(args[1], "amax", "dlls", "aniso_fix.dll"), ini = Path.Combine(args[1], "amax", "dlls", "aniso_fix", "aniso_fix.ini");
        string Ini() => File.Exists(ini) ? System.Text.RegularExpressions.Regex.Match(File.ReadAllText(ini), @"Anisotropy=\d+").Value : "no ini";
        foreach (bool? on in new bool?[] { null, false, true, true })
        {
            var t = GameTweaks.Load(); if (on == null) t.Remove("sharp_far"); else t["sharp_far"] = on.Value; GameTweaks.Save(t);
            var r = Setup.RefreshFilter();
            Console.WriteLine($"setting {(on == null ? "default" : on.Value ? "on" : "off")}: {r ?? "-"}; dll {(File.Exists(dll) ? new FileInfo(dll).Length + " bytes" : "none")}; {Ini()}");
        }
        break;
    }
    case "roadnormals":     // roadnormals GAME MAPNAME: per road chunk, the asphalt's vertex normals vs its real slope (look only)
    {
        Paths.Init(args[1]);
        var w = World.AssignIds(World.Load());
        var m = w.Objs("locations").SelectMany(l => l.Objs("maps")).First(x => x.Str("name") == args[2]);
        var main = Road.ForMap(m);
        foreach (var nc in RoadMesh.NetworkChunks(m, main))
        {
            if (nc.Kind == "divider") continue;
            int P = 2 * Fe.Bank.Length, mid = P / 2 - 1;
            foreach (var c in nc.Cs)
            {
                int N = c.Verts.Count / P; double worst = 1, minY = 1, tiltMax = 0;
                for (int j = 0; j + 1 < N; j++)
                    foreach (int p in new[] { mid, mid + 1 })
                    {
                        var a = c.Verts[p * N + j]; var b = c.Verts[p * N + j + 1]; var o = c.Verts[(p == mid ? mid + 1 : mid) * N + j];
                        double[] lng = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, acr = { o[0] - a[0], o[1] - a[1], o[2] - a[2] };
                        double nx = lng[1] * acr[2] - lng[2] * acr[1], ny = lng[2] * acr[0] - lng[0] * acr[2], nz = lng[0] * acr[1] - lng[1] * acr[0];
                        double ln = Math.Sqrt(nx * nx + ny * ny + nz * nz); if (ln < 1e-9) continue;
                        nx /= ln; ny /= ln; nz /= ln; if (ny < 0) { nx = -nx; ny = -ny; nz = -nz; }
                        double dot = nx * a[3] + ny * a[4] + nz * a[5];
                        worst = Math.Min(worst, dot); minY = Math.Min(minY, a[4]); tiltMax = Math.Max(tiltMax, Math.Acos(Math.Min(1, ny)) * 180 / Math.PI);
                    }
                Console.WriteLine($"{nc.Kind,-6} w{nc.Width,4:0} chunk {c.First,4}-{c.Last,-4} slope across up to {tiltMax,5:0.0} deg  vertex normal Y min {minY:0.000}  agree with slope (dot) min {worst:0.000}");
            }
        }
        break;
    }
    case "roadpic":         // roadpic GAME OUTDIR [WIDTH]: the road picture (plain + varied asphalt) and its material as PNGs (look only)
    {
        // roadpic GAME OUTDIR WIDTH PICTURE: also "own" = that picture as the road (copied into OUTDIR\maps\road_pictures)
        Paths.Init(args[1], Path.Combine(args[2], "maps"));
        double wd = args.Length > 3 ? double.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 30;
        var plain = new JObj(); var varied = new JObj { ["surface"] = new JObj { ["variety"] = true } };
        var cases = new List<(string, JObj, int)> { ("plain", plain, 0), ("varied0", varied, 0), ("varied1", varied, 1),
            ("varied100", new JObj { ["surface"] = new JObj { ["variety"] = true, ["variety_amt"] = 100.0 } }, 0), ("varied20", new JObj { ["surface"] = new JObj { ["variety"] = true, ["variety_amt"] = 20.0 } }, 0), ("varied300", new JObj { ["surface"] = new JObj { ["variety"] = true, ["variety_amt"] = 300.0 } }, 0) };
        if (args.Length > 4)
        {
            string nm0 = Packs.Place(Surface.RoadPicFolder, Path.GetFileName(args[4]), File.ReadAllBytes(args[4]));
            cases.Add(("own", new JObj { ["surface"] = new JObj { ["road_pic"] = nm0 } }, 0));
            cases.Add(("own_nolines", new JObj { ["surface"] = new JObj { ["road_pic"] = nm0, ["lines"] = false, ["road_pic_m"] = 7.0 } }, 0));
        }
        foreach (var (nm, mm, v) in cases)
        {
            int W = RoadMesh.DiffW, H = RoadMesh.DiffH;
            var t0 = System.Diagnostics.Stopwatch.StartNew();
            var (d, mt) = Surface.RoadTexture(W, H, wd, mm, v);
            Console.WriteLine($"{nm}: {W}x{H} in {t0.ElapsedMilliseconds} ms");
            Previews.SavePng(new Pic(W, H, d).ResizeLanczos(256, 512), Path.Combine(args[2], $"road_{nm}.png"));
            // a 512 x 512 piece at full size around the middle line (about 7 m x 9-15 m)
            var crop = new byte[512 * 512 * 3];
            for (int y = 0; y < 512; y++) Buffer.BlockCopy(d, 3 * ((H / 2 - 256 + y) * W), crop, 3 * y * 512, 512 * 3);
            Previews.SavePng(new Pic(512, 512, crop), Path.Combine(args[2], $"road_{nm}_full.png"));
            if (nm == "plain") Previews.SavePng(new Pic(W / 2, H / 2, Surface.RoadTexture(W / 2, H / 2, wd, mm, v).Mat).ResizeLanczos(256, 512), Path.Combine(args[2], "road_mat.png"));
        }
        {
            // far down the road: the 5th small copy (1/32), normal vs keeping the lines, stretched back to 256 x 512
            var (pd, _, pp) = Surface.RoadTextureP(RoadMesh.DiffW, RoadMesh.DiffH, wd, plain, 0);
            foreach (var (nm, k) in new[] { ("mip5_normal", (bool[]?)null), ("mip5_keep", pp) })
            {
                var (mp, mw2, mh2) = CpModel.MipPreview(pd, k, RoadMesh.DiffW, RoadMesh.DiffH, 5);
                Previews.SavePng(new Pic(mw2, mh2, mp).ResizeLanczos(256, 512), Path.Combine(args[2], $"road_{nm}.png"));
            }
        }
        var tg = GameTex.Get("tarmacplain02_diff", 512);
        if (tg != null) { double s = 0; for (int i = 0; i < tg.Px.Length; i++) s += tg.Px[i]; Console.WriteLine($"tarmacplain02 mean {s / tg.Px.Length:0.0}"); }
        break;
    }
    case "safearea":        // safearea GAME MAPS: every map's safe area at several sizes: folded edges (must be 0), widths, time (look only)
    {
        Paths.Init(args[1], args[2]);
        static JObj P(double x, double z, double c = 0) { var o = new JObj { ["x"] = x, ["z"] = z }; if (c > 0) o["corner"] = c; return o; }
        var maps = World.Load().Objs("locations").SelectMany(l => l.Objs("maps")).ToList();
        maps.Add(new JObj { ["name"] = "(hairpins)", ["width"] = 40.0, ["points"] = new List<object?> { P(0, 0), P(600, 0, 30), P(600, 90, 30), P(0, 90, 30), P(0, 180, 30), P(600, 180, 30), P(600, 600) } });
        maps.Add(new JObj { ["name"] = "(crossing)", ["width"] = 40.0, ["points"] = new List<object?> { P(0, 0), P(800, 0), P(800, 400), P(400, 400), P(400, -500) } });
        foreach (var m in maps)
        {
            var r = Road.ForMap(m); if (r == null) continue;
            int Folds(List<(double X, double Z)> e) { int c = 0; for (int i = 0; i + 1 < r.Count; i++) { var (fx, fz) = r.Forward(i); if ((e[i + 1].X - e[i].X) * fx + (e[i + 1].Z - e[i].Z) * fz < -0.05) c++; } return c; }
            var line = $"{m.Str("name"),-24} {r.Count,5} pts:";
            foreach (double ex in new[] { 0.0, 10, 40, 150, -1 })
            {
                var c = (JObj)Json.Parse(Json.Dumps(m, -1))!; if (ex >= 0) c["safe_area"] = new JObj { ["extra"] = ex };
                else { var l = new List<object?>(); for (double s = 60; s < r.Length; s += 170) { var q = r.At(s, (l.Count % 2 == 0 ? 1 : -1) * (r.WAt(s) / 2 + 15 + 25 * (l.Count % 5))); l.Add(P(q.X, q.Z)); } c["safe_area"] = new JObj { ["points"] = l }; }
                var net = Network.Get(c, r); var t0 = System.Diagnostics.Stopwatch.StartNew();
                var band = SafeArea.Widen(r, c, net.LogicBand(net.AltRoutes(Fe.GroundY))); long ms = t0.ElapsedMilliseconds;
                var (el, er) = SafeArea.Outline(r, c, net.LogicBand(net.AltRoutes(Fe.GroundY)));
                double less = Enumerable.Range(0, r.Count).Max(i => Math.Max(band[i].Lo + r.WidthAt[i] / 2, r.WidthAt[i] / 2 - band[i].Hi));
                var w = band.Select(q => q.Hi - q.Lo).OrderBy(q => q).ToList();
                line += $"  [{(ex < 0 ? "points" : ex.ToString("0"))}: w {w[0]:0}/{w[w.Count / 2]:0}/{w[^1]:0} folds {Folds(el) + Folds(er)}{(less > 0.01 ? " NARROWER THAN THE ROAD" : "")} {ms} ms]";
            }
            Console.WriteLine(line);
        }
        break;
    }
    case "roadline":        // roadline GAME MAPS OUT.json: every map's road centre every 10 m (s, x, z, heading, width) (look only)
    {
        Paths.Init(args[1], args[2]);
        var w = World.Load(); var o = new JObj();
        foreach (var loc in w.Objs("locations"))
            foreach (var m in loc.Objs("maps"))
            {
                var r = Road.ForMap(m); var pts = new List<object?>();
                for (double s = 0; s < r.Length; s += 10) { var (x, z, a) = r.At(s); pts.Add(new List<object?> { Math.Round(s, 1), Math.Round(x, 2), Math.Round(z, 2), Math.Round(a, 4), Math.Round(r.WAt(s), 1) }); }
                o[m.Str("name")!] = new JObj { ["closed"] = r.Closed, ["length"] = Math.Round(r.Length, 1), ["points"] = pts };
            }
        File.WriteAllText(args[3], Json.Dumps(o, 0));
        break;
    }
    case "kslf-blocks":     // kslf-blocks FILE NAME|INDEX: one object's blocks (type, count, kind, size) and the names of its actors (look only)
    {
        var k = new Kslf(File.ReadAllBytes(args[1]));
        int oi = int.TryParse(args[2], out int n) ? n : k.Objects.FindIndex(o => k.Name(o) == args[2]);
        var o = k.Objects[oi];
        Console.WriteLine($"object {oi} id={o.Id} data={o.DSize} pool={o.PoolSize} name={k.Name(o)}");
        for (int i = 0; i < o.Blocks.Count; i++) { var b = o.Blocks[i]; Console.WriteLine($"  [{i}] {b.Name} x{b.Count} kind={b.Kind} size={b.Size} at=+{b.Offset - o.Data}"); }
        break;
    }
    case "orig-maps":       // orig-maps GAME: the game's own cities + routes, their actor lists, .aid and level folder (look only)
    {
        Paths.Init(args[1]);
        var cities = OrigMap.Cities(File.ReadAllBytes(Path.Combine(Paths.Unpacked, "xt", "amax.bin")));
        using var P = new Pak(File.Exists(Paths.GamedataOriginal) ? Paths.GamedataOriginal : Path.Combine(Paths.Cache, "gamedata.pak"));
        foreach (var c in cities)
        {
            var ap = P.Find(OrigMap.ActorPackName(c.Folder));
            string lv = Path.Combine(Path.Combine(args[1], "levels"), c.Folder);
            long lvSize = Directory.Exists(lv) ? Directory.GetFiles(lv).Sum(f => new FileInfo(f).Length) : -1;
            Console.WriteLine($"{c.Name}  folder={c.Folder}  uid={c.Uid:X8}{(c.DevOnly ? "  DEV" : "")}  actorpack={(ap == null ? "-" : ap.Size.ToString())}  level={(lvSize < 0 ? "-" : (lvSize >> 20) + " MB")}  lists={c.Lists.Count}/{c.MpLists.Count}");
            foreach (var r in c.Routes)
            {
                var ai = P.Find(OrigMap.AidName(c.Folder, r.Name));
                Console.WriteLine($"    {r.Name}  #{r.Number}  uid={r.Uid:X8}  aid={(ai == null ? "-" : ai.Size.ToString())}  lists={r.Lists.Count}/{r.MpLists.Count}");
            }
        }
        break;
    }
    case "orig-map":        // orig-map GAME FOLDER OUTDIR: one game city: every placed object (by list + type), each route's lines, OUTDIR\FOLDER.json + FOLDER.png (look only)
    {
        Paths.Init(args[1]);
        string folder = args[2].ToLowerInvariant(), outDir = args[3];
        Directory.CreateDirectory(outDir);
        var amax = File.ReadAllBytes(Path.Combine(Paths.Unpacked, "xt", "amax.bin"));
        var city = OrigMap.Cities(amax).First(c => c.Folder == folder);
        var defs = OrigMap.Defs(amax);
        using var P = new Pak(File.Exists(Paths.GamedataOriginal) ? Paths.GamedataOriginal : Path.Combine(Paths.Cache, "gamedata.pak"));
        var lists = OrigMap.Actors(P.Read(OrigMap.ActorPackName(folder))!, defs);
        string Who(uint u)
        {
            var w = new List<string>();
            if (city.Lists.Contains(u)) w.Add("city"); if (city.MpLists.Contains(u)) w.Add("city-mp");
            foreach (var r in city.Routes) { if (r.Lists.Contains(u)) w.Add($"r{r.Number}"); if (r.MpLists.Contains(u)) w.Add($"r{r.Number}-mp"); }
            return w.Count == 0 ? "(unused)" : string.Join(",", w);
        }
        int total = 0;
        foreach (var L in lists)
        {
            total += L.Actors.Count;
            Console.WriteLine($"list {L.Uid:X8} {L.Name ?? ""}  [{Who(L.Uid)}]  {L.Actors.Count} actors: " + string.Join(", ", L.Actors.GroupBy(a => a.Type).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
        }
        var withModel = lists.SelectMany(l => l.Actors).Where(a => a.Model != null).ToList();
        Console.WriteLine($"{total} placed actors, {withModel.Count} with a model ({withModel.Select(a => a.Model!.ToLowerInvariant()).Distinct().Count()} different models)");
        var lines = new JObj();
        foreach (var r in city.Routes)
        {
            var aid = P.Read(OrigMap.AidName(folder, r.Name));
            if (aid == null) continue;
            var ls = OrigMap.Lines(aid);
            Console.WriteLine($"{r.Name}: " + string.Join(", ", ls.Select(l => $"{l.Name} {l.Points.Count}")));
            lines[r.Name] = ls.Select(l => (object?)new JObj { ["name"] = l.Name, ["flags"] = (long)l.Flags, ["points"] = l.Points.Select(p => (object?)p.Select(v => (object?)Math.Round((double)v, 2)).ToList()).ToList() }).ToList();
        }
        var j = new JObj
        {
            ["city"] = city.Name, ["folder"] = folder, ["routes"] = city.Routes.Select(r => (object?)new JObj { ["name"] = r.Name, ["number"] = (long)r.Number, ["lists"] = r.Lists.Select(u => (object?)u.ToString("X8")).ToList(), ["mp_lists"] = r.MpLists.Select(u => (object?)u.ToString("X8")).ToList() }).ToList(),
            ["lists"] = lists.Select(L => (object?)new JObj
            {
                ["uid"] = L.Uid.ToString("X8"), ["used_by"] = Who(L.Uid),
                ["actors"] = L.Actors.Select(a => (object?)new JObj { ["type"] = a.Type, ["name"] = a.Name, ["def"] = a.DefUid?.ToString("X8"), ["model"] = a.Model, ["pickup"] = a.Pickup, ["at"] = (long)a.MatrixAt, ["m"] = a.Matrix.Select(v => (object?)Math.Round((double)v, 4)).ToList() }).ToList(),
            }).ToList(),
            ["lines"] = lines,
        };
        File.WriteAllText(Path.Combine(outDir, folder + ".json"), Json.Dumps(j, 0));
        // top view: route lines (one colour per route) + objects (dots: grey = with a model, orange = pick-ups, green = start grid)
        var allPts = lines.Values.Cast<List<object?>>().SelectMany(l => l.Cast<JObj>()).SelectMany(l => ((List<object?>)l["points"]!).Cast<List<object?>>()).Select(p => ((double)p[0]!, (double)p[2]!))
            .Concat(lists.SelectMany(l => l.Actors).Where(a => Math.Abs(a.X) < 2e4 && Math.Abs(a.Z) < 2e4).Select(a => (a.X, a.Z))).ToList();
        double x0 = allPts.Min(p => p.Item1), x1 = allPts.Max(p => p.Item1), z0 = allPts.Min(p => p.Item2), z1 = allPts.Max(p => p.Item2);
        int W = 1400; double sc = (W - 40) / Math.Max(x1 - x0, z1 - z0); int H = (int)((z1 - z0) * sc) + 40;
        using var bm = new System.Drawing.Bitmap(W, H);
        using (var g = System.Drawing.Graphics.FromImage(bm))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.Clear(System.Drawing.Color.FromArgb(24, 26, 30));
            System.Drawing.PointF Pt(double x, double z) => new((float)(20 + (x - x0) * sc), (float)(20 + (z1 - z) * sc));
            foreach (var a in lists.SelectMany(l => l.Actors))
            {
                var c = a.Type is "PickupPosition" or "FanDemandPosition" ? System.Drawing.Color.Orange : a.Type == "StartPosition" ? System.Drawing.Color.Lime : a.Model != null ? System.Drawing.Color.FromArgb(150, 150, 160) : System.Drawing.Color.FromArgb(70, 90, 120);
                var p = Pt(a.X, a.Z); using var br = new System.Drawing.SolidBrush(c); g.FillRectangle(br, p.X - 1.5f, p.Y - 1.5f, 3, 3);
            }
            var cols = new[] { System.Drawing.Color.Red, System.Drawing.Color.Cyan, System.Drawing.Color.Yellow, System.Drawing.Color.Magenta, System.Drawing.Color.White, System.Drawing.Color.DeepSkyBlue, System.Drawing.Color.Pink };
            int ci = 0;
            foreach (var kv in lines)
            {
                var col = cols[ci++ % cols.Length];
                using var pen = new System.Drawing.Pen(col, 2.5f); using var thin = new System.Drawing.Pen(System.Drawing.Color.FromArgb(110, col), 1);
                foreach (JObj l in (List<object?>)kv.Value!)
                {
                    string ln = (string)l["name"]!;
                    if (ln.Equals("Logic", StringComparison.OrdinalIgnoreCase)) continue;
                    var pts = ((List<object?>)l["points"]!).Cast<List<object?>>().Select(p => Pt((double)p[0]!, (double)p[2]!)).ToArray();
                    if (pts.Length > 1) g.DrawLines(ln.StartsWith("Main", StringComparison.OrdinalIgnoreCase) ? pen : thin, pts);
                }
                foreach (JObj l in (List<object?>)kv.Value!)
                {
                    if (!((string)l["name"]!).StartsWith("Main", StringComparison.OrdinalIgnoreCase)) continue;
                    var pts = ((List<object?>)l["points"]!).Cast<List<object?>>().Select(p => Pt((double)p[0]!, (double)p[2]!)).ToArray();
                    if (pts.Length > 1) g.DrawLines(pen, pts);
                }
            }
        }
        bm.Save(Path.Combine(outDir, folder + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        break;
    }
    default:
        Console.WriteLine("commands: build pak-list kslf-dump model-parse json-roundtrip random dxt phys");
        break;
}

static object? ToJ(object? v) => v switch
{
    Dictionary<string, object?> d => Conv(d),
    List<object?> l => l.Select(ToJ).ToList(),
    _ => v,
};
static JObj Conv(Dictionary<string, object?> d) { var o = new JObj(); foreach (var kv in d) o[kv.Key] = ToJ(kv.Value); return o; }
