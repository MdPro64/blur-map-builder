# Blur Map Builder in C#: status

**In short:** I compared every tab with the Python program and ported what was missing. The C# version now has all
7 tabs, Play, first-start setup, the object library and the import windows. The list of small differences is below.
The build is about **7 times faster** and the 2D map runs at 60 pictures a second.

**Not tried in the game yet, and no person has used it yet.** All tests ran with a robot mouse on a copy of your maps.
Blur was never started. The Python program stays your real program. `map_builder` and your game folders were not
changed, and nothing was committed or uploaded.

## Try this first

1. Make a backup copy of your maps folder: `J:\blur - user 1\Blur Map Builder\maps`.
2. Start the program with this command in PowerShell (you don't have to copy anything):

```powershell
& "E:\blur - bak\map_builder_csharp\publish\Blur Map Builder.exe" --game "J:\blur - user 1"
```

3. Click through the tabs. Drag a road point in 2D. In 3D, click an object and drag its handles.
4. Press **Build + install**. It takes about 10 seconds.
   This replaces `rebrn\gamedata.pak`, `rebrn\root.pak` and the map's level files, the same as the Python program.
5. Press **Play (F5)** and drive your map. Look at these things (they are drawn differently, see below):
   the START / FINISH arch, the sky, the minimap, the menu picture, the small car icons.
6. To go back: open the Python program and press Build + install.

The C# window keeps its own auto-save the same way as Python, and asks before closing if you changed something.

## What was added in this round, tab by tab

- **Animated objects (2026-11-19, dev, not released):** 3D tab -> **Animation** sub-tab: your placed objects can follow a
  path, move by keyframes (position + turn, like After Effects), spin, start with the race or by a trigger box; the start
  camera moved there too. Built from movers the game uses in its own cities (docs\object_animation.md); tested in Blur
  REBORN on user 1 (path loop, keyframes, trigger, spin all move). Size and tilt cannot change in the game (greyed).

- **Top bar:** Play (F5), Check for updates, the update source button.
- **Left panel:** Delete location, Import / Export `.blurmap`. New map, Duplicate and Rename now work as in Python.
- **2D map:** 90-degree turns (T / Y), lap track by dropping the end on the start, drag branch and split ends, insert
  into a branch, rows on a branch, 3 lanes, measure with up to 50 points, keys 1-8, chevrons, tight-turn marks,
  height / width / corner radius, Start at / Finish at, mirror and reverse as in Python.
- **Checks:** overlap with other maps, total maps, start at a branch, branch balance, surface summary.
- **Right panel:** point, power-up, branch and split panels, lap track, minimap (auto, export, own picture, preview).
- **3D:** Move / Rotate / Scale handles, typed values, tilts, scaling, groups, Ctrl+D, Solo, road points, start camera
  (add, remove, play), Drive, flat view, real shapes, hover pictures, Bake, Path scatter, .glb import window, object list
  with search and groups, library sorted by kind / place / category, red problem beacons.
- **Collision:** see-through walls, white ticks, ground grid.
- **AI path:** lane width, state text, branch / split tools on the bar, the routes through branches.
- **Lighting:** a full page: sliders, colour pickers, preview, sky pictures, custom sky, Light up placed objects, reset.
- **Surface:** brush buttons, sides, side type, Clear paint, smooth painted shapes.
- **Custom car:** everything: new / copy / delete, class, body, icons, paint, wheels, stats with the chart, .glb body with
  fit, the car in 3D.
- **Tab changes:** the window stays still with a small loading bar, and the new tab appears whole. Tabs that open fast show no bar.
- **Other:** first-start setup, start-up picture, help window, layouts as in Python, crash reports.

## Top tabs in two groups + custom car sound (2026-11-15, nothing committed, sound not tried in game)

- **Top bar:** the tabs sit in two rounded groups, MAP (2D map ... Lighting) and CARS (Custom car, Car skins) (`TabGroup` in
  Look.cs). The bar's height now follows the groups' real height (the robot's size check failed by 2 px before; the tour
  now runs that check too: all 4 sizes pass).
- **Custom car: Body / Sound tabs** at the top (name, class, stats and the 3D view stay for both). Sound tab: "Engine sound
  of" any game car (or the body car's), 🎲 Random, ↺ Body car's sound. Saved as `car["sound"]` (the Python program ignores it).
- **Build:** the AmaxVehicle record of a custom car gets the 13 sound fields of the chosen car, byte for byte
  (`CarSound.Fields`: vehicleAudioEntity + AI / PS3 / boss versions, dry / wet wheel sounds, AudioRPMLimit, AudioGarageID,
  AudioForcedInduction, AudioEngineType, AudioExhaustType). No sound picked = the build is the same as before.
  Checked with `bmbcli soundtest GAME WORLD.json CAR...` (the cars made in memory: their sound fields = the chosen car's).
  **Not heard in game yet.**
- **Sound tab, second round:** no stats on it any more; the list shows each car with its engine ("Dodge Challenger Tuner (Dodge V8)");
  **▶ Listen** plays a short rev of the chosen engine (every rev step of its bank, engine + exhaust, cross-faded, then off the gas).
  `bmbcli revwav GAME OUTDIR CAR...` writes those as WAV; `bmbcli revwav GAME all` = every engine -> its bank (all 33 found).
- **How the game's car sounds work (found for custom sounds, next step):** car record `vehicleAudioEntity` -> AudioEntityProxy
  (audio.bin) -> AudioEntityDef (audioentities.bin, e.g. "Dodge_V10", parts Engine / Exhaust / Controller) -> AudioObjects
  (audio.bin, filename = `\audio\dat\dodge_v10_engine.dat` in root.pak) -> the .dat names its bank and sounds ("Dodge_V10",
  "Viper_Engine_792" ...) -> `\audio\dodge_v10.baf`. Bank = 'BANK' header (name at +18, wave count at +12), one 'WAVE' header per
  sound (name +12, data start +44, length +48, rate +64, samples +68), then the data. Car sounds: format 7 = 4-bit ADPCM, VAG
  style, 33-byte blocks (filter/scale byte + 64 samples), 48 kHz mono (`SoundBank.Decode`). An engine bank: engine loops at
  6-8 rev steps + off the gas, exhaust the same, induction, turbo spool / air / blow-off. Tyre / drift sounds are one shared
  entity for all cars (Wheel_dry, wheel_dry.baf). Own sounds need: a VAG encoder, a copy of the bank with a new name, copies of
  the .dat files naming it, new AudioObjects + a copy of the entity + a new proxy, and the car pointing at it.

- **Own engine sound (built 2026-11-15, NOT heard in game yet):** Sound tab > MY OWN ENGINE SOUND: Use my own sound, Import .wav
  (copied to `maps\cars\sounds\`; PCM 8/16/24/32 bit or float, any rate, mixed to mono 48 kHz), Recorded at (rpm), Listen.
  Saved as `car["sound_own"]` (file, empty = off), `sound_own_file` (kept when turned off), `sound_rpm`.
  The build (`OwnSound.cs`, `CarBuild.SoundFiles` / `SoundAliases` / AddCars): for custom car i on the engine of its sound car
  (else body car): a copy of that engine's bank named `zb<i>` + the rest of its name (same length), its engine + exhaust loops
  (+ off the gas) = the player's sound pitched to each rev step (rev / recorded rev), looped without a click, as loud as the game
  sound it replaces, encoded to the game's 4-bit ADPCM (encoder: 45 dB on a game loop); copies of the .dat files that name the
  bank (their own name + the bank name swapped, same length); in audio.bin new AudioObjects (uids BA500000 + 16 i + k) for those
  .dat files and a new AudioEntityProxy (+9) pointing at a copy of the entity (audioentities.bin, +8, references moved to the new
  objects); the car's vehicleAudioEntity -> the new proxy. Root pack: the new names are aliases of the game files, then filled.
  `bmbcli owntest GAME ENGINECAR SOUND.wav RPM OUTDIR` checks it all in memory; a dry build on the scratch copy made the files.
  **First in-game test (2026-11-15): still the game sound.** Cause: Blur REBORN mounts cache\gamedata_boot.pak while it starts
  and reads the sound tables (audio.bin, audioentities.bin) from it then (the car records are read later, from rebrn\gamedata.pak).
  **Fix:** two more Blur REBORN.exe patches (0xA66660 "GAME:\cache\gamedata_boot.pak", 0xA668BC "cache/gamedata_boot.pak" ->
  rebrn\, same length); setup links rebrn\gamedata_boot.pak to the game's own; the build writes work\gamedata_boot_track.pak =
  the game's boot pack + the two sound tables when a car has its own sound (else an unchanged copy), installed into rebrn\.
  The game's cache\ is not changed. The map builder remakes Blur REBORN.exe on its next start (setup runs once more).
  **Second in-game test: game-car engine swap works, own sound still not heard.** Installed data was right (the car -> BA500009).
  Missing piece: `\audio\datbanklists.wbl` (root pack, read once at start) lists the banks each .dat needs ("Toyota_i6_engine.dat,
  Toyota_i6.baf,Car_Common.baf,;"); the copies were not in it, so their bank never loaded. The build now writes that file with a
  line per .dat copy (the game line, its bank swapped for the copy's).
  Still unknown until heard: whether two banks may hold sounds with the same names.
  **Third in-game test: still the game car's sound.** Two faults in the bank copy: (1) the Exhaust sounds are stereo (byte +75 of
  the wave header = 2; the 33-byte ADPCM blocks take turns left, right ...) and the copy wrote mono data into them; (2) the
  Induction layer (also one sound per rpm step, as loud as the engine) was kept, so the game car still came through.
  **Fix:** Engine + Exhaust + Induction steps are replaced; stereo waves get each block twice (same sound both sides); the copy's
  bank is now exactly as long as the game's. `SoundBank.Decode` reads the left side of stereo waves. The car's
  aiVehicleAudioEntity also points at the copy (in case the game uses that one for the player). Turbo / supercharger extras stay.
  **Fourth in-game test: no engine sound at all.** Reading: the game plays the full entity only for the focus car (vehicle 0 in a
  one-screen race); every other car, likely the player in the LAN quick race too, plays aiVehicleAudioEntity. The AI player code
  can't drive the full entity, so the car went quiet. **Fix:** `OwnSound.MakePlans` makes a second copy from the AI entity
  ("VW_flat4_AI" -> "zb0flat4_AI": its .dats, its bank with the own sound, uids +10..+15 of the car's 16); the car's
  aiVehicleAudioEntity points at that one. The AI banks are 36 kHz: the loop's speed now uses each wave's own rate.
  Dry build checked (both copies, wbl lines, sizes). **Fifth in-game test (2026-11-15): WORKS - the siren is heard on the custom car.**
  (The BMB_SOUND_PROXY_TEST switch is removed.) The app exe still has the switch until its next build (it does nothing unless set).

## Community wishes, round 2 (2026-11-16, after 2.5.0; NOT released, NOT committed, NOT tried in game)

- **Delete a car = its files go too.** Custom car > Delete also sends the car's imported body (.glb), own sound (.wav) and
  logo picture to the Recycle Bin, unless another car still uses the same file. (Undo brings the car back, not the files.)
- **Own sound keeps the rest.** Checked: only the engine, exhaust and intake loops are the player's sound; turbo,
  supercharger, blow-off, gear and the other sounds stay the game engine's (OwnSound.cs head comment fixed).
- **Floating brake lights fixed** (imported bodies). Two faults: (1) `CarModel.Kind` sorted "e_BrakeLight_*" as a wheel part
  ("brake"), so the brake light shapes were never hidden; now "brakelight" = light. (2) Each light's box is in the model
  twice: the element list (before the vertex data) and a part list at the end, rounded a little differently; the game puts
  the light trails at the centre of the second one. Both copies now go under the ground (the second matched within 1 mm).
  Bowler container: 15 lights, 30 boxes, 8874 points (was 12 boxes, 8699 points). `bmbcli glbmodel GAME BODY.glb OUT.model`.
- **Own logo** (Body page > Logo > Import logo): picture copied to `maps\cars\logos\`, `car["logo"]`. Build: a copy of the
  maker record (AmaxManufacturer, uid CA4F0000 + i, name `<car>_logo`, of the replaced car when replacing) whose UiTexture
  = `man_bmb_<i>`; the car's `Manufacturer` points at it; the picture goes into ui_frontend.bpr like the game logos (256x128
  + 128x64, DXT5, format 5, 2 mips; `Bpr.SetPicture` overload). Maker name stays. `bmbcli logotest GAME WORLD.json OUTDIR`
  checks records + reads the picture back. Not yet seen in game: whether a second record with the same maker name shows up
  twice in a maker list.
- **Own other sounds** (Sound tab > MY OWN OTHER SOUNDS, `car["sounds"][kind]` = .wav in `maps\cars\sounds\`): supercharger
  whine (`_sc_N`, loops, pitched by N / middle N), turbo spool (`_turbo_spool`, `_Induction_boost`), turbo air (`_turbo_air`,
  `_ext_air`), turbo blow-off (`_turbo_bov*`, plays once), gear shift (`Transmission_race_gear_up/down`), backfire pops
  (`pop_NN`, `bang_*`). The last two are in the shared bank Car_Common: the car then gets its own copy `zb<i>_Common`, its
  engine/exhaust .dat copies name it, and its bank-list lines too. Loops keep the game sound's length, once-sounds the
  player's; each as loud as the game's. `OwnSound.Kinds` / `Sounds` / `MakeBank(game, name, sounds, common)`.
  **Bug found + fixed:** the rev-step names also come as `_eng_`, `_ext_`, `_extA_`, `_ind_` (BMW_V8, CCXR_V8, LR_V8 ...):
  those exhaust / intake loops were never replaced, so e.g. the M3's exhaust stayed the game's. Checked: `bmbcli kindtest`
  (BMW_V8: all 28 sounds changed + 14 in the shared copy; Focus RS / Audi TT: spool, air, blow-off). `bmbcli bankwaves GAME ALL`
  lists every bank's sound names.
- **AI mods (Game tweaks switch `ai_mods`, 2026-11-17, not released, not tested in game):** `GameTweaks.SetAiMods` writes 2 byte
  patches into the existing Blur REBORN.exe at Build + install (off = original bytes back; anything else there = left alone):
  file 0x7F9502 the AI's call to OfflineValues -> new code in the int3 gap at 0x9F2F20 (VA 0xDF3B20) that, in custom races
  with Mods on, calls FillOutLevelStateCar with a loadout. Round 2 (the player's shop rules; round 1 showed nothing in game):
  slot 1 = Drifter for AI 0-1, Front Runner for the rest; slot 2 = Splash Damage / Decoy Drop / Shielding Efficiency; slot 3
  = Silent Running / Mastermine / ECM, from fixed random tables (same on every PC). The gap patch is now 224 bytes; round 1
  bytes are upgraded in place. Two counters in unused .tls memory (VA 0x1259F00 AI set up, 0x1259F04 AI given mods) are
  read with `scratch/aimods_counters.ps1` while the game runs; CLI `aimods GAME on|off` patches only the exe.
  Round 3 (the Drifter AI never slid: AI drive with extra grip forces, `g_AiCorneringBoost` 2.25 at VA 0x1134A7C and
  `g_AiTorqueHack` at 0x1134A44, used in the AI steering-forces helper 0x4BDBA0): the setup code also sets the Drifter
  cars' bits (VA 0x1259F08); the helper's only call (0x4C2B7A, in the AI driving step, car number = its argument) goes
  to drift code in the zero tail of .text (VA 0xE52880): fast + hard steering -> handbrake tap, then until the corner
  ends 3x turn force and 0.35x grip help. Settings at VA 0x1259F20 change live: `aimods_counters.ps1 -Set ...`.
  Untested in game; tuning expected.
  Research + addresses: `scratch/ai_mods_research.md`. Every player needs the same setting. Backups: `Blur REBORN
  (before ai mods).exe` in both test copies.
- **Released 2.6.1 (2026-11-17):** Russian fix, Game tweaks tab (more AI, harder AI, AI use mods = Front Runner + 2
  random mods), lasting car numbers online, REBORN normal-start fix. Power-up icons ON HOLD (`PowerupIcons.OnHold`: the
  section is hidden and no picture is built; they did not work in game). Full robot: English 252/252; Russian 251/252, the
  one fail (Auto bumps) is leftover test data: the saved scratch map keeps the last run's bumps + seed, so a second run in
  any language makes the same bumps (English failed the same way on its second run).
- **Power-up icons, round 4 (2026-11-17, dev only, OnHold = false here; 2.6.1 shipped with them on hold):** user 1 test
  with numbers 1-8: the power-up options MENU shows them (perk_icons.ipf in root.pak works), the ROAD did not: the race
  reads the pickup models from cacheoot.pak (loaded first). Fix: Blur REBORN reads rebrn/boot.pak (new ExePatch at
  0xAB23F4; setup backs up cacheoot.pak as baseoot.pak.original and links rebrnoot.pak to it); the build writes
  workoot_track.pak with the own pickup models (`Build.BuildBootPak` / `InstallBootPak`), road icons are no longer put in
  root. Normal Blur (icons_normal): cacheoot.pak = original + models, put back when off (`Skins.InstallNormalBoot`,
  installed.json normal_boot). Bolt's road pickup is the game's "xp" pickup (xppickup.model, icon_xp_01). The new
  ExePatch makes setup rerun once: MakeReborn rewrites Blur REBORN.exe from Blur.exe (AI mods come back at the next build).
- **Power-up icons, round 5 (2026-11-17, dev):** the road needs the pickup models in BOTH boot.pak and root.pak (the race
  reads Barge/Mine/Nitro/Repair from boot, Shunt/Shock/Shield/Bolt from root). The road card's middle is rebuilt from its
  sides (old symbol's glow gone). The HELD icons (behind the car) are not perk_icons.ipf: they are `perk_sheet` (DXT1 card)
  + `perk_sheet_inverted` (DXT5 symbol) in \ui\data\ui_common.bpr, 128x1024, 96 px per cell (mine, barge, shunt, shock,
  nitro, bolt 1, bolt 3, shield, repair, bolt 2) + `perk_sheet_support` (bolt 4/3/2/1, star): `HeldIcons.cs`.
- **Power-up icons, round 6 (2026-11-17, dev):** user: held icons work. Added: (1) WHOLE icon per power-up (`<key>.whole.png`,
  cut from the middle to 4:3 = 256x192, never stretched): its brightness fills the road card (`RoadIcons.MakeWhole`) and the
  held card (`HeldIcons.DrawWhole`; not-selected = same, alpha 130); the game still tints it; the menu (vector ipf) uses the
  picture's shape. (2) Bolt (2 left) / (1 left) kinds `bolt2` / `bolt1`, held only (road + menu use the Bolt of 3).
  (3) The held NOT-SELECTED look like the game's: perk_sheet_inverted = white, alpha = a glowing card with the symbol cut out
  dark (alpha 100, black) + brighter glow round it; SELECTED (perk_sheet) = white symbol with soft light round it.
- **Updater restart crash (2.6.0 -> 2.6.1, fixed after 2.6.1, not released):** after Update now, 2.6.0 showed a crash
  report (FileNotFound System.Diagnostics.Process in MainForm.Restart) and again on close. The update itself was fine (new
  exe in place, old one .old). Cause: a single-file exe reads its parts from its own file when first used; the swap had
  already replaced the file. Fix: `Updates.Install` uses Process / ProcessStartInfo before the swap, and the restart is
  wrapped in try/catch (also around the call: the missing part fails while Restart is compiled). Only updates FROM 2.6.1
  on get the fix; 2.6.0 users: press OK and start the map builder again.
- **Drifter AI ON HOLD (2026-11-17, user):** every AI gets Front Runner in slot 1 for now (setup code compares the AI
  number with 0 instead of 2, so the Drifter bits, drift driving, speed keeper and drift-car swap never run). The drift
  parts stay in the exe for later: drift code VA 0xE52880, speed keeper 0xDF6790 (forward push setting 0x1259F38),
  drift-car swap 0xDEEE60 + table 0xDF3F58 (A Mustang GT-R, B Challenger Tuner, C Shelby GT500, D ACS1 Coupe).
- **Russian bug, ALSO IN 2.6.0 (fixed 2026-11-17):** one ru.txt entry ("Could not import this file:
{}") was written
  over 3 lines, so its English became "{}" and matched every text: the whole window showed "Не удалось импортировать
  файл:". The entry is removed (line 138 has it right) and Lang.Use now skips any entry whose English is only "{}".
- **Icons "back to normal" (2026-11-17):** checked: user 2's packs have the player's icons (perk_icons.ipf 418728 bytes vs
  551894 original); the player's shunt picture is an arrow almost like the game's own. User 1 has no pictures set.
- **Held icons, round 3:** still empty in game after round 2 - the quads turned the wrong way: the game draws only
  triangles turning like its own (cross product > 0 in u, v); fixed in `HudIcons.Quad`, checked on the installed file.
- **Game tweaks, round 2 (2026-11-17, not released):** user tested: Hard AI + 19 AI work. Held icons were empty (also in the
  race settings' power-up options): the 3 floats at the shape header + 4 are NOT a colour (a black picture made the icon
  vanish) - now one shape, header untouched, from `PowerupIcons.Silhouette` (see-through left out; a picture with light and
  clearly darker parts: only the light parts, dark = holes; one shade = all filled). Road icons: card = dark silhouette,
  inverse = white silhouette (the game tints them). "Also in normal Blur" (tweaks.json `icons_normal`): `Skins.InstallNormal`
  now builds normal Blur's cache root.pak = original + skins (if on) + icons (if on), and runs after every Build + install.
  Build + install has a 4th card "Game tweaks" (Installed: work\installed\tweaks = tweaks.json + powerups\; not ticked =
  `GameTweaks.From` = that copy) and a tag per card (REBORN ONLY / REBORN + NORMAL BLUR IF ON). AI with mods (e.g. Drifter
  for 1-2 AI): NOT possible from data - network AI get `mUpgrades.OfflineValues()` in the game code; needs a code patch.
- **Done after 2.6.0 (not released yet): GAME TWEAKS tab** (group GAME between CARS and SHARE; Blur REBORN only, settings in
  `<data>\tweaks.json`, pictures in `<data>\powerups\`). `GameTweaks.cs`: "More AI" sets multiplayer.bin MultiplayerConfig
  `max_ai_per_console` 4 -> 19 (the network custom race AI count = min(free places, the race's Add AI, players x that));
  quickstart.lua adds 19 to the custom race "Add AI" list (2..18) when target.lua has `ai_max = 19`. "Harder AI" rewrites
  `gamedata\events\multiplayer_hard.csv` (per section 9 rows: to, distance, max track speed, min track speed, on, group,
  skill template, power-up template, blank): max speed 1.0, min 0.65, skill template 70 (= bossbattlet5_hard's). Icons:
  `HudIcons.cs` = held icons (`\ui\data\ipf\perk_icons.ipf`, vector: per power-up a group of a frame + symbol shapes, colour
  = 3 floats at header+4; the picture becomes <= 6 colour shapes of blocks, 72 grid; `_x2` = one white shape);
  `RoadIcons.cs` = road pickups (`\models\perks\pickups\<kind>pickup.model`: pictures icon_<kind>_01 + _inverse, 256 DXT1 9
  mips, data right after "DXT1" 0 3; the card keeps its glow, the old symbol is filled). No bolt road model exists. Test
  commands: mpconfig, harderai, hudicons, roadicons, bprnames, modelinfo. NOT tested in game yet: the 19th AI entry, skill
  template 70 in multiplayer, the tint of coloured icons, and whether root.pak beats boot.pak for the road pickups (they are in
  both; if not, REBORN needs its own boot.pak: "cache/boot.pak" is at 0xAB23F4 in the exe).
- **Done after 2.6.0 (not released yet): Play / Build only see Blur running from their OWN game folder** (`Play.GameRunning`
  checks the process path), so a second game copy on the same PC (J:lur - user 2) can run beside it. New test commands:
  `bmbcli install GAME` (= Build + install, cars pinned first) and `bmbcli carsto FROMGAME TOGAME OUTDIR` (FROM's cars
  exported as .blurcar and imported into TO, replacing TO's cars: a second player). Two-player test setup on one PC:
  J:lur - user 2 = a copy of user 1; its Blur REBORN.exe has the game's Windows-wide lock / event names changed (BlurMutex,
  MutexThreadPause, EventSignalQuit, StatusDirtyEvent, LayerStatusDirtyEvent, StartLoading, FinishedLoading, BaseDevice,
  DvcMutex, MemTrack, TimingMgr, ViewMutex: last letter -> 2), else the 2nd copy quits, loads forever, or freezes at race start; the original is kept as "Blur REBORN (original).exe". Both copies share the Blur save in AppData (backup: J:lur save backup).
- **Done after 2.6.0 (not released yet): a lasting number per custom car (online).** Online, Blur sends only each
  player's car uid (and paint uid); a uid the other game does not have shows as "Downloadable Content". Before, a custom
  car's uid was 0xCA400000 + 4 * its place in the list, so different players' cars clashed. Now each car has `net_id`
  (CarNetId.cs): new on New / Copy, kept by .blurcar export / import (an import that clashes with a car you have gets a
  new one), and cars from before get a random one the first time the app loads them (world saved at once; not from the
  name: every player's "My car" would clash). A .blurcar from 2.6.0 has no net_id: re-export it with the new version. Uids = 0xCA400000 + 4 * net_id
  (car, physics, paint, wheels); a clash with a game uid or an earlier car moves to the next free slot. Sound / logo uids
  stay per list place (local only). Checked with `bmbcli netidtest GAME WORLD.json`. Players must Build + install cars once.
- **Fixed after 2.6.0 (not released yet):** a normal start of Blur REBORN went to the custom LAN lobby by itself when the map
  builder was closed before the game (amax\plugins\quickstart	arget.lua stayed `enabled = true`). Now the target goes back to
  off 3 minutes after the game is seen, when the game closes, or when the map builder closes; the Map Tester does the same.
- **Done after 2.6.0 (not released yet):** the import-body warning no longer uses a fixed 10,000 triangles. It shows only
  when `CarUi.Fits` says the body does not fit the Bowler container, and gives the real numbers (points needed / room, about
  14,600 triangles). `CarUi.GlbMaxTris` is now worked out from the container's room (also used by the "Export a game car" hint).
- **Build + install: what to install** (2026-11-16): a window ticks Maps / Custom cars / Car skins (the changed ones pre-ticked).
  An unticked part goes in exactly as the last install had it: `Installed.cs` keeps copies in `work\installed\` (maps.json =
  the locations, cars.json, skins\ = skins.json + the pictures that are on), written after every good install (and by Build
  skins). Only skins ticked = the quick `Skins.Install`. `bmbcli build ... -maps|-cars|-skins remember` tested: unticked
  part = the old one. No speed gain beyond skins-only (a full build is ~10 s).
- **Export / Import tab** (SHARE group, `SharePanel.cs`, `Packs.cs`): .blurmap now also carries the map's imported models
  (`imports/`, a free slot on import) and the location's sky picture (`sky/`); .blurcar = car.json + body / sounds / logo
  files; .blurskin = skins.json (picture names kept: they are the game's slots, e.g. `..._scratch#DXT5`) + pictures. Import
  puts files in our folders under plain names; a different file of the same name gets _2. `bmbcli packtest` round-trips all
  three (twice: no doubles). Flame pipes: a replacer at most as many as the replaced car, a new car 2 (`CarExhaust.Max`).
- **Every driving sound** (after an in-game test: own gear sound fell back to the game's above ~100): the gear sounds play from
  the SHARED `Car_common_road.dat` (names Car_Common), which was not copied. Now, when a car changes a shared-bank kind, every
  .dat of its entity naming Car_Common is copied too (`MakePlans(..., common)`). More kinds: gearbox whine
  (`Transmission_straight/helix`), gear crunch (`gears_crunch_N`, `Grinding_loop_N`), damage hiss/fire (`steam_loop`,
  `car_fire02L`), and tyres: rolling (`*_Road`), skid (`Asphalt_Lateral_N`), brakes (`Asphalt_Brakes*`), wheelspin
  (`Asphalt_Spin`). Tyre kinds copy the tyre entity (Wheel_dry / Wheel_dry_AI, uids BA580000 + 16 i, bank `zb<i>el_dry`) and
  point the car's dryWheelAudioEntity / aiDryWheelAudioEntity at it (`MakeWheelPlans`). Not changeable per car (shared
  entities, not driving): collisions, bumps, puddles, rumble strips, off-road surfaces. `bmbcli usedsounds GAME CAR` lists
  every sound a car can play by .dat and bank. NOT heard in game yet.
- **Exhaust flames** (Body page > Exhaust flames: + Pipe, − Pipe, Game spots; fire dots in the 3D preview to drag; a mirrored
  twin moves with it): the AmaxVehicle record's `exhaustEmitters` = points in the car model's space (= the preview's space,
  checked with `bmbcli flamelook`). `car["exhaust"]` = [[x,y,z],...]; the build (`CarExhaust.Write`) overwrites the copied
  record's list, growing it with new items when there are more pipes (copies of the last one). Works for replaced cars too.
  `bmbcli exhausttest GAME WORLD.json`. Not seen in game yet.
- **Export a game car** (Body page > Export a game car (.glb), a menu by class): `CarExport.Glb` = every part at the finest
  detail, grouped (body with its picture, plain paint in the picture's main colour, glass, lights, tyres, rims, brakes,
  trim), axes as the body import reads them. ~30,000 triangles; checked by a round trip through the body import and a
  render. `bmbcli carexport GAME OUTDIR CAR...`.

## Community wishes (2026-11-15, after 2.4.0; NOT released, NOT tried in game)

- **Road side walls switch:** map panel "Road side walls (solid road edges)", map key `road_walls` (default on). Off: no edge walls
  in the collision (lane-split dividers stay) and none drawn in 2D (`Layout.RoadWalls`, `Network.WallRuns`).
- **Custom walls:** 2D Wall tool (W, group WALLS): click points, Enter / right click = done, Backspace / Esc; Erase tool deletes one.
  3D: library button "Draw a wall" (click on the ground or your own models, so the wall follows their height) + "Remove the last
  wall"; walls show as orange fences in 3D and in Collision. Map key `walls`: [{"points": [[x,z] or [x,y,z]], "h": 6}].
  Collision: `Layout.CustomWallPieces` = a strip facing each way (both sides solid), points every 8 m, from 1.5 m under the
  point to its height; invisible in game. Dry build checked: road walls off -> the collision file 364 KB -> 58 KB, walls in it.
- **Car replacer:** Custom car > Body: "Replace a game car (see your car online too)", car key `replace` = a game car's name.
  The build edits that game car's record in place: wheels (model + scales), the sound fields / own sound, DriverOffset for .glb
  bodies; its name, handling, stats, class and paints stay (fair online). Its own model file \modelsehicles\<car>.model gets this
  car's body (base model, wheel swap or .glb). Not added as a new car. Dry build checked (Viper ACR gets the Opel body file).
  Open: a Car skins skin on the same game car writes the same file (whichever is built last wins).
- **First test round fixes (2026-11-16):** road walls off now also removes the seen wall (the road model's wall mask is all
  "cut", `Network.WallMask`; the network cache key includes it). Collision tab shows the landscape (hill ground light green,
  its sides red). The 3D camera is kept per map (`View3D.CamForMap`, key = location id / map id). Custom car: the stats hide
  when a game car is replaced; the car preview sits on the right (sash "car_view_side") and keeps one size while turning
  (fits the circle the car sweeps). Replacer wheels: the record already pointed at the chosen wheels (checked with
  `bmbcli wheelof`); now the replaced car's own wheel file is also overwritten when no other game car uses it. Not tried in game.
- **Replacer wheels, second try:** in game the Mustang GT-R (record -> BMB_My_car_3 wheels) still showed its own wheels, so the
  game shows wheels from the car's own wheel file. Now the replacer leaves the record's wheel model alone and always writes the
  chosen wheels into the replaced car's own wheel file (a Legend / boss version sharing that file gets them too; the log says so).
  Wheel scale / depth fields still come from the chosen wheels' car. Also new: preview handles (wheels, body move, size), ground
  grid, camera buttons (Top / Side / Front / Orbit). Not tried in game.
- **Replacer, third round:** wheels do change in game (Shelby got the Foose rims), but they sit where the replaced car's own
  handling puts them, while the .glb body was fitted around the body car's wheels. Now an imported body on a replacer is fitted
  around the replaced car (`CarModel.FitCar` / `FitOf`: preview, side view and the built model), its wheel spacing (track / wb)
  is ignored and hidden (the replaced car keeps its wheel spots), and the driver seat comes from the replaced car. A game car can
  be replaced by one custom car only (the list marks taken ones). Not tried in game.
- **Replacer, fourth round (the user's choice):** fitting the body around the replaced car's wheels did not suit bodies of every
  shape, so it is back to the body car (as for a new car), and the replaced car takes this car's wheel spots too: the build
  clones the replaced car's dynamics (CA4000x1 = its handling) with geometry.wheelBase / trackWidthFront / trackWidthRear from
  the body car + the fit, and the record points at that copy. Body, tyres and their spots are this car's; the rest of the
  handling and the stats stay the game car's. Dry build checked (Mustang GT-R -> CA400001). Tried in game: works.
- **Bigger imported bodies (2026-11-16):** the room is the free trim space in a game model (`bmbcli glbroom GAME` lists every
  car: Bowler Nemesis ~14,600 triangles is the most; Opel ~9,600, Navara Rat ~6,700, Navara OffRoad ~8,800). Now every imported
  body is written into the Bowler model (`CarGlb.Container`), whatever the class; GlbBody stays the class's start car for a new
  car's handling. The fit, the preview, the wheel spots (geometry = Bowler's + fit), the driver seat and the wheel swap all use
  the container. NOT built / tested yet when written (the command checker was down). Later: grow model files for 20,000+.

## Lighting tab: car preview + simpler controls (2026-11-11, nothing committed, not tried in game)

- **Preview** (`LightPreview.cs`): a car built in code (smooth body, cabin with windows and pillars, 4 wheels with rims;
  2704 triangles) on a ground plane, drawn by a small software rasterizer (no GL). Clear-coat paint with fresnel mirrors
  the sky picture (yours or the preset's, read at 1024 x 256 from the same files the build uses); sun, sky light, light on
  objects, baked light (ground), lamp glow (emissive), fog + low fog, exposure (middle grey / min / max on the picture's
  average) and bloom follow the sliders. Soft shadow under the car, sun shadow when the sun is on. Drag = turn the camera.
  16-45 ms while dragging, 40-60 ms for the sharp picture (2x2 samples) that follows.
  Second pass, closer to how the game draws: exposure = middle grey / average brightness (centre weighted), kept between
  exposure min and max, then a straight gamma 2.2 (no film curve); soft bloom (x / (2 + x) above the threshold); distance fog
  exp(-distance x density) + a height-fog layer under 5 m; sky = picture x sky brightness, sky rotation = part of a full turn.
  The car is lit only by the light on objects x the baked colour (so with light on objects at 0 it is dark, like placed
  models), plus reflections that grow toward its edges and a rim light. Sun and sky light light the ground.
- **Third pass (after the user's in-game test: "does not look like the preview"):** the preview car is now the game's own
  **Dodge Challenger Tuner** (`GameCar.cs`): read from `root.pak.original` (a lower detail level, 9045 triangles, no
  interior), its blue body picture `aotexture_blue` on the parts with the picture, its main blue on the plain-paint parts,
  lamps / glass / tyres / rims by material. Made once into `Blur Map Builder\light_preview_car.bin` (about 1 MB) in the
  background at start-up, again when root.pak.original or the car format changes (so after an update too); loads in
  ~15 ms; the code car is the fallback if the game files cannot be read. Also: the ground is lit by the baked light (the
  user's pink sun / sky colours did not tint the ground in game), the sky = picture x alpha x alpha x brightness (as the
  game draws it), the sky's own fog colour + curve, depth-fog scale, height-fog height / falloff / scale and the 4 glow
  levels are read from the preset's record (the tab does not show them), glow = 4 blur sizes, a wider camera lens.
  Mount Haruna's height-fog scale is 0, so "Low fog" does nothing there. 20-25 ms while dragging, about 45 ms sharp.
  `BMB_ONLY=lightcar` (+ `BMB_WORLD=...world.json`) renders a world's lighting from behind the car;
  `BMB_ONLY=carinfo` lists a car model's parts and saves its pictures.
- **Fourth pass (second in-game test: white sky, pink ground, silver car):** the far ground now goes fully into the fog colour
  (no blend into the sky picture any more); the car's reflections are x the exposure (the game reflects a live picture of the
  scene that already has the exposure in it, then exposes again: that is why the paint looks silvery). The sky picture itself is
  not fogged in the game (only its own thin horizon fog), so the white sky in the test is most likely the map's 66 placed skyline
  objects far away, fully pink-fogged; the preview has no placed objects. Check: Fog density 0 -> the sky picture should show.
  **Confirmed in game (2026-11-11):** with Fog density 0 the city shows again: the white came from the fogged placed objects.
- **Fifth pass, the ground:** the game's asphalt picture (tarmacplain02, the Surface tab's tarmac) tiled every 3 m (mip levels,
  no flicker far away), its brightness set to the old plain ground's; wet patches (~20 %, placed by the game's cloudy mask
  uv_distort_04, 30 m) are darker and mirror the sky and the car (the car is drawn a second time upside down under the ground).
  30-40 ms while dragging, 70-80 ms sharp.
- **Sixth pass, a city ring:** simple blocks 250-700 m around the car (3-degree slices, some gaps), concrete lit by the baked
  light, about 1 in 5 windows glowing with the emissive colour ("Lamps and windows glow"); they take the distance fog colour
  like placed objects in game (with the user's pink fog 0.0054 they turn pink-white, as in the in-game test). The car and the
  wet patches reflect them. `BMB_FOG=0.0054` adds a lightcar picture of the world with that fog. 30-40 ms dragging, 65-100 ms sharp.
- **Seventh pass, every slider checked** (`BMB_SLIDERS=1` + `BMB_WORLD`: each slider 0 -> max, how much the picture
  changes). User: Sun, Sky light and Glow work in game. Now: Sun and Sky light = colour x strength (fits the old in-game test:
  sun 20 made everything far too bright; every city has strength 0) and light the ground and the buildings (the car stays lit
  by the light on objects x baked). Fixed a bug of this round that had set Baked + Lamps glow to 0 in the preview. Glow works
  but only shows on parts brighter than the glow threshold after the exposure (lamps; more with a brighter exposure).
  Still no effect in the preview: the strength of Baked and of Lamps glow (cities with strength 0 still look lit in game),
  and Sun when its colour is black (black x strength = 0).
- **Open question (the line below is OUT OF DATE for Sun / Sky light, see the seventh pass):** the game seems to use only the RGB of the Sun / Sky light / Baked / Emissive colours, not
  their 4th number (what our "strength" sliders change). So those 4 sliders may do nothing in game; the preview ignores them
  too. Check in game; if true, those sliders should scale the colour instead.
- **Controls** (`Panels.cs`, LightBuild): 8 main rows with plain names in 3 groups (Light / Sky and fog / Camera), the other 7
  under a folded **Advanced** button that says how many of them you changed. Fog = colour + density on one row. Tooltips
  give the old technical names. `*` still marks changed values; saved values and keys are unchanged.
- Self-test: `BMB_ONLY=lightcar` = car pictures for 5 presets + timings (`scratch\ui\lightcar_*.png`); the tour also takes
  `tour_light_more` (Advanced open) and `tour_light_other_layout`. Tour passed in English and Russian; full robot NOT run.

## UI / UX round (2026-11-08, test build publish_new14, nothing committed)

- One slim top bar: tabs on the left; ⚙ menu, Undo / Redo icons, Save, Play, Build on the right. Labels shorten (Save = ✔,
  Build) only when the row is too narrow; the full names and shortcuts are in the tooltips.
- ⚙ menu (UiChrome.cs, dark menus = DarkMenu): check for updates, update source, window layouts (load / save as / reset /
  delete), language, help, version. The bottom bar is only the status line + the language box.
- Map list: a row of icons (new map, new location, duplicate, rename, ⋯) and the same as a right-click menu; delete moved
  into the menus (was 8 big buttons, 2 of them red).
- Tool bars: Undo / Redo no longer repeated per tab; 3D and Collision have no bar of their own (the view's row has ❔);
  Lighting has no Fit. When a bar would wrap, its buttons drop the "(S)" key hints first (FitBar / Compact).
- 3D: the MAP panel steps aside below 1700 px wide (the 3D tab has its own two panels).
- Car list drawn like the map list (RoundList). Snap is a toggle button. Ctrl+1..9 = the tabs.
- Self-test: `BMB_ONLY=tour` = pictures of every tab, menus and windows (scratch\ui\tour_*.png); pictures now use
  PrintWindow (the window is captured even when covered).
- NOT run: the full robot test (some of its checks look at the old bottom bar / buttons and may need updating before a push).

## 2.3.0 second round (2026-11-07, not tried in the game yet, nothing committed)

- **Fast start** (assets/quickstart.lua v0.15, copied into the game by Play / Build: `Setup.RefreshPlugin`): with `fast = true` in
  target.lua (Play window checkbox, on by default, saved in data/play.json) the plugin does what the keys do on the intro
  screens: Activision movie -> GUI.StartGame(), Bizarre movie -> GoScreen Legal, attract movie -> AttractSplash_GoStartScreen(),
  Press Start -> ContextTable[Main].MessageUpdate(ButtonStart, 0, true) (the game's own invite code does this). Also for a
  normal start. The LAN walk waits less (600 frames max instead of 900, shorter step delays). The Amax login box is untouched.
  Checked only in a Lua 5.1 simulation (lupa), NOT in the game.
- **Landscape tab = the 3D view** (View3DLand.cs): ray marched brush, live textured hills, ring under the mouse, Paint tool,
  "Auto texture by slope" (land["auto_tex"], land["paint"] on the 8 m grid). Heights between the 8 m points = cubic B-spline,
  built at 4 / 6 / 8 ... m (finest that fits). Slope textures: ground / dirt / rock, borders get mixed pictures
  (grassdirt, dirtrock). Auto hills fill the strip to the road kerb with flat ground.
- **Game pictures** (GameTex.cs): read from base/root.pak.original models, index in data/gametex.json: tarmacplain02 (asphalt),
  ambient_rock02 (rock), concreteblock1, hay01 (dry grass; tinted = grass), drilltowertexture01 (worn), uv_distort_04 (mask).
  New surfaces: rock, drygrass, concrete (+ internal patch, worn, grassdirt, dirtrock). The exe did not grow.
- **Varied asphalt**: 4 variants made from the game asphalt + worn surface in cloudy patches, and random repair patches along
  every road (Surface.AutoPatches, not stored, never over the middle line).
- **Auto bumps** (Surface tab, BUMPS group): Terrain.AutoBumps, Auto or custom (height, spacing, longest bit, most road between).
- Short check: `BMB_ONLY=land bash tools/run_ui_test.sh` (23 checks + a build). Full robot NOT run (only before a push).
  Test exe: publish_new13.

## What is still different from Python

- **Wheels:** the C# build now copies the chosen car's **tyres and rim rings** into your car as well. In Python only the rim's face
  changes, so a wheel from another car shows the body car's tyre around it. See "Wheels" below.
- **Updates:** the button says if a new version is out and opens its page. It does not replace the program itself.
- **Map Tester** is not a separate exe. Start the same exe with `--tester`.
- **.exr skies** give an error. Use .hdr, .png or .jpg. (In Python they need an extra package too.)
- **Real shapes:** 55 of 61 sampled game models were read. The rest stay boxes. Bake made pictures for 869 of 949 models.
- **The 3D road** is drawn with the build's real road model, not Python's simpler drawing. So it should match the game
  better, but it looks a little different from Python's 3D tab.
- **Look:** scroll bars are the white Windows ones, not the slim blue ones, and the drop-down menus look a little different.
- **Saved layouts** are kept apart from Python's (`ui_layouts_csharp.json`).
- The first start does not download the BlurImportExport add-on. C# does not need it.

## Wheels

A wheel has 3 parts: the rim's face is in the game's wheel file; the tyre and the rim ring are inside the body car's model. Now all 3
follow your Wheels choice.

- A chosen tyre often has more points than the body car has room for. Then it gets fewer sides, but keeps its shape. The build log says "less detailed".
- Tested with every game car's wheels on the 4 body cars imported bodies use: 232 pairs, 227 complete. In the other 5, a corner keeps the
  body car's tyre or rim, and the build log gives a WARNING.
- The driving physics stay the body car's. A much bigger tyre may sink into the road a little, and a smaller one may float.
- **Tilt the road** (new, C# only; the Python program ignores it): select a point in 2D, use `,` and `.`, the Tilt row, or **Auto tilt for this bend**. In 3D: click a point, press R, drag the ring, or type the tilt.
  Orange edge = goes up, blue edge = goes down. Most 20°. The road, collision, walls, power-ups and AI path all follow it.
  The tilt comes in slowly (the road edges climb at most about 6 %), so it needs room: flat parts keep about 110 m clear around them, and a sharp change between close points is softened.
  It stays flat at the start, finish, bridges, branches and lane splits. The low side never goes under the ground: the road rises as much as that needs.
  **Not tested in game yet**, so the feel of the car and the AI on a tilted road are unknown. A map with no tilt builds byte for byte as before.
- **3D object list:** every row, named group and whole list has an eye (hide or show, in this view only: the game and the map file do not change) and a target (solo). Track points have the eye only. The eye resets when you open another map or close the program. X still removes an object from the game.
- **3D view light:** a low sun and hard shadows on the ground (button Sun + shadows). Shadows fall on the ground only, not on the road or on objects.
- **Car skins tab (2.1.0, 2026-11-03):** skins for the game's Boss / Legend / livery / Rat cars (38 cars; plain-paint cars have no body picture).
  Per car: Export picture, Export UV map, Load my skin, Use the game's picture, Skin on. "Build skins" writes the skins that are on straight into
  Blur REBORN's `rebrn
oot.pak` (and the game's picture back for skins turned off); Build + install keeps them too. Blur.exe and `cache\` are never touched.
  Skins live in `Blur Map Builder\skins\` (same files as the Python prototype). Car list, body picture and UV map checked against Python: same 38 cars.
  **Seen in game 2026-11-03: the user's Corvette C3 Rat skin shows in Blur REBORN.**
  **Also in normal Blur** (tick, off by default, asks first): Build skins also makes normal Blur's `cache
oot.pak` = the original + the skins;
  turned off (or Uninstall all), the original comes back byte for byte. Car models are only in root.pak (root_streaming.pak has none). **Seen in normal Blur too (2026-11-03): the Corvette C3 Rat skin shows.**
- **Panels:** the small arrow at the top corner of Locations, Object library, Objects in this map and the Map panel folds it to a thin strip; the arrow brings it back. It is kept with the layout.
- **Release:** version 2.4.0 (2.0.0 on 2026-10-31, 2.1.0 with Car skins on 2026-11-03, 2.2.0 plain-paint skins, 2.3.0 Landscape / Simple layout on 2026-11-10, 2.4.0 Lighting preview + car sounds on 2026-11-15; full robot 252/252), file name `Blur Map Builder.exe`, the name the Python updater looks for. It updates itself from GitHub releases like Python did; the last version stays beside it as `.old`. `Blur Map Tester.exe` stays the small Python one (it uses the same files). Released 2026-10-31 as v2.0.0; the source is in the `csharp` folder of the GitHub repo.
- **Language:** English or Russian. The first start asks once; the box at the bottom right changes it (the program restarts). The build log and names from the game stay in English. The choice is kept in `%LOCALAPPDATA%\BlurMapBuilderCS\language.txt`, not in the game folder.
- **Look:** the old icon, rounded buttons, dark lists and scroll bars, short help on every tab and window (Help, F1 or the ? button; All keys opens the long list).
- **Window size:** tested at 960x600, 1100x680, 1280x720 and 1920x1040. Narrow windows get shorter names, two rows on top; the 3D tab drops the object list and map panel below 1240 wide. Lighting and Custom car no longer show the map panels.
- The Wheels menu shows a picture of each car's wheel when the mouse is over a name.
- **A wheel that seems to disappear in a turn:** the car leans, so the wheels on the outside of the turn push up. If an imported body hangs lower than
  the top of the tyre, the wheel goes up inside the body. With `mdpro ii` the body's underside is 7 to 14 cm below the tyre top even standing still.
  Raise it with **Fit the body on the wheels: Up**, about 0.10 to 0.16 more. This explanation is measured from the files, not seen in game.
- **Not tested in game yet.** Check the tyre colour too: the tyre uses the body car's tyre picture.

## Speed, measured on this PC

| What | Python | C# |
|---|---|---|
| Whole build, 5 cars | 73.2 s | **9.9 s** |
| First start: library + all files | minutes | **3 s** |
| 2D map: drag a road point | 9 pictures a second | **60 a second** (the screen's limit) |
| Open the 3D tab | 1.9 s | 0.65 s |
| Turn the 3D view | 60 a second | 60 a second (no gain) |
| Program opens | 1.7 s | 1.5 s, then the start-up picture stays 2.5 s as in Python |

## Test results

- **Robot test of the window: 214 of 214 passed, in English and in Russian** (run again after the tilt + look change; the Windows test also tries 4 window sizes on every tab). It used the tools of every tab, undid everything, and the map came back
  exactly. `world.json` was the same byte for byte afterwards. Then it built from the window.
- **Your map + 5 cars, compared with Python file by file:**
  - gamedata pack: **all 623 files the same**.
  - root pack: **3,666 of 3,677 files the same**, including all 5 car models.
  - Level files: all the same (collision, lighting, race path).
- **The 11 root files that differ.** Expected, but check them in game:
  - 3 START / FINISH arch models, 1 minimap, the menu picture bundle: drawn by Windows, not Pillow. Same shapes, other pixels.
  - 1 sky: the same picture, packed by my simpler packer.
  - 4 car icon sheets: the same silhouettes, traced a little differently.
  - 1 painted model: the same triangles in another order.
- **First start on a copy of your game, compared with what Python made:** `Blur REBORN.exe`, both backups, the level template
  and all 53 unpacked files are the same byte for byte. The object library has the same 2,052 objects with the same names and sizes.
- **A brand-new install** opens and builds. That test found a real crash (no `world.json` yet), now fixed.
- **Other bugs found and fixed:** the road disappearing in the 3D view from far away, and the 2D Mirror working on the wrong axis.

**Not tested:**

- Inside the game, or by a person with a real mouse.
- Pressing Play. The robot only wrote the Play file on the copy and opened the window, because Blur must not be started.
- `--tester`.
- The update window when a newer version exists. (The "Up to date" answer from GitHub was tested.)
- The Windows file and colour pickers: the robot passes the file names directly.

**One open problem from before:** on a 3-lane split, 5 points of the divider's look sit up to 7 mm from Python's. You can't see it,
its collision is the same, and I still don't know the cause.

## Good to know

- Choices I made: **C# with .NET 10**, Windows Forms, and OpenGL drawn directly, with no extra packages for drawing.
  Details are in `tools\README.md`.
- `.dotnet` (784 MB) is only needed to change the code. The program in `publish` runs without it.
- `publish\Blur Map Builder.exe` is 59 MB and holds everything it needs.
- Copy it next to `Blur.exe` and it starts without `--game`.

### Start-up show and sounds (2026-11-16)
- Start sound (assets/startup.wav) and a "build done" sound (assets/build_done.wav) are built into the exe (converted to 16-bit WAV with ffmpeg from the user's files). A failed build still gives the Windows error sound.
- The splash is a see-through window over the whole screen, on its own thread, in the light-painting style of the user's reference video: an orange and a green stroke swoop in from the screen edges and each draw half of a rounded neon frame around the picture; the tails fade, the frame stays lit and flashes when it closes, then everything fades. Points every 3 px for smooth lines. A click on the picture ends it sooner. Built; the user checks the look.
- Splash Lab (`splash_lab.bat` / `--splash-lab`, src/Bmb.App/SplashLab.cs): sliders for speed, stroke count (1-6, the frame is shared out between them, each swoops in from the nearest screen edge), thickness, taper, glow, tail, gap, hold, and a colour per stroke; Play shows the real splash, Replay loops. Save writes `splash_style.json` next to the exe and the start-up reads it. Before a release: bake the user's saved values into SplashStyle's defaults (the json isn't shipped). `reopen.bat` closes and reopens the app on J.
- 2026-11-16: the user's lab look is baked into SplashStyle's defaults (2 strokes, speed 0.79, thick 1.13, glow 2.16, gap 0.19) and goes out in the next push. The start sound is now a style setting (Sound) too. The Splash Lab stays OURS ONLY: no button or menu, only `--splash-lab`; don't ship or push `splash_lab.bat` / `reopen.bat`, and don't mention the lab in release notes. If the user saves again (e.g. the sound), re-bake from bin/Release/net10.0-windows/splash_style.json.

### Custom car tab layout + game-car export by parts (2026-11-17)
- The Body page is now cards: IN GAME (new car or replace), 3D MODEL (body + wheels pickers, import / export / game body; an imported body shows its fit as steppers with their numbers: Body = size / forward / up, Wheels = front width / rear width / length, then Turn 90° (shows the angle) and Reset fit), LOOK (paint with a note when it can't be changed, logo with a "game logo" placeholder, menu + mini icon), EXHAUST FLAMES, then the STATS card. Body, wheels and menu icon lists show nice names (Skins.Nice through the combo Format event). Russian lines added.
- Look-only pictures: `BMB_ONLY=carui` self-test mode (`scratch/run_carui.sh`, add `BMB_LANG=ru`) saves carui_plain / _plain_down / _glb / _glb_small / _replace in scratch\ui.
- Export a game car (.glb): every game part is its own object with the game's element name and tree (car > e_exterior > doors > mirrors; e_wheels > each wheel > tyre / rim / disc / caliper), a wheel's object point at its middle; looks are shared per kind. Import back still reads it as one body. CLI `carelements GAME CAR` lists a car's elements and meshes.

### 2.6.2 released (2026-11-18)
- Power-up icons (on, `PowerupIcons.OnHold = false`), Custom car tab cards, game-car export by parts, themed drop-downs, map pick on Export / Import, updater restart fix. Drifter AI still held (Front Runner for all AI). Full robot 251/252 (Auto bumps = scratch data). Exe from `publish_v262`; the Map Tester asset is the unchanged small one.

## Road asphalt look + no self-light (2026-11-19, bin\Release only, NOT tried in game, nothing committed)

- The material picture's GREEN channel is the shader's self-light (emissive x colour); the road had 95 (37 % always lit),
  lines 160, banks 35. Now 0 for the asphalt, its paint, its banks and the asphalt kinds (tarmac / patch / worn): the
  level's sun, sky and lamps light the road. Cyan edge strips + blue top keep 255 (they are lights). R = shine 34
  (paint 60), B = smoothness 50 (paint 80). Other ground kinds (dirt, grass ...) still glow 75-90, unchanged.
- Road picture (Surface.RoadProfilePicture): the game's asphalt (tarmacplain02) as a small copy matched to the road
  picture's pixels (the 512 copy point-sampled gave salt-and-pepper noise), soft tone change, solid white edge lines
  (0.3 m, 0.5 m in) and a double yellow middle line (0.25 m lines, 0.3 m gap, roads 8 m+). Paint mask kept separately.
- Varied asphalt: no more drill-tower texture patches / dark blotches / black cracks; now sun-faded and oily areas, darker
  wheel paths per lane, 9 thin sealed cracks (x0.72). Repair patches: patch x0.64, worn x0.93 of the game asphalt.
- Look-only CLI: `roadpic GAME OUTDIR [WIDTH]` (road_plain / road_varied0..1 / road_mat PNGs).
- Risk: if the level gives placed objects little light, the road will look darker than before: raise Sun / Sky light.
- Same day: every ground kind (dirt, grass, gravel, sand, rock, concrete, water, mixes) glow 0 too. Hills may look darker at night now.
- Same day, sharper road: road pieces now carry a 1024 x 2048 picture (material 512 x 1024) instead of 256 x 256.
  CpModel.ResizeTexture grows a DXT1 picture inside a model: header = length (0x1C + data), height, width, 1, mips,
  "DXT1", (0, 3); nothing else in the file holds its size (checked on 256 / 1024 / 1024x2048 game models). Only the road
  pieces use it (RoadChunkFiles); painted surfaces, towers, chevrons, imports keep 256. ~1.8 MB per road piece; dry build
  of the user's maps 9 s, read back OK. TileNoise works at a smaller size for big pictures. Double yellow now 0.15 m lines.
  NOT tried in game: the first test is that the road shows at all (a model with a grown picture is new to the game).
- Tilted part darker (user test, mdpro map v1 1, 12 deg): normals checked (`roadnormals`): they match the slope (dot
  0.998). Likely the low sun's own shadow: a slope steeper than the sun's height, facing away, shadows itself; the old
  self-light hid it. Not fixed: answer = lighting (Light on placed objects / Sky), to be confirmed in game.
- CRASH at race start with the 1K road (2026-11-19, 0xc0000005 at exe+0x54b602): the 16-byte section headers at the top of a model hold ABSOLUTE positions of blocks near the end ("Mode" @4 and 3 more); ResizeTexture now moves those past the picture. Built model now has the same end distances as the game's (338/1126/1142/1178). Needs a game test.
- Dark corners (user test, arrow boards off = still dark): the far road turned dark teal = reflection. The game's asphalt (tarmacplain02) uses the no-material shader (shine/smooth 0); ours now 0/0 (paint 12/10, tarmac/patch/worn shine 0). Asphalt normals point straight up (RoadMesh LitFlat). If still dark: test Low fog (height_fog) = 0.
- Real cause of the dark bends: the raised edge (bank) faces you on every bend and was near-black blue (34,38,48) with glow 35 -> a black wall once glow went to 0. Bank is now the road asphalt x0.9, and its normals lean 60 % to straight up (RoadMesh.LitFlat).
- REAL cause of dark road pieces (user screenshot: black piece with a straight cut across the road): the game lights an object from the nearest level light point WITHIN 10 m, else none. A road piece round a bend has its middle off the road, far from our points along the road -> unlit (the old 37 % glow only made it dimmer). LevelLight.Write now puts a point at every road model's box middle and placed spot first (RoadMesh.LightSpots), then the road points. `lightcheck GAME LOC`: mdpro map v1 4/16 spots past 10 m -> 0; Flat Earth 5 -> 0.
- Side walls (banks) back to their old dark blue + glow 35 (user's wish; the dark bends were the level light, fixed above).
- Surface tab, new group ROAD PICTURE: "Own picture..." (copied into maps\road_pictures, map surface "road_pic" = its name),
  ↺ back to the game's asphalt, size (m) one copy covers ("road_pic_m", 0.5-20, default 3.5), Lines on/off ("lines").
  The picture is used as it is (its own colours), x along the road, y across from the middle; lines on top. Varied
  asphalt still works on it. .blurmap export/import carries it ("roadpic/NAME"). Checks line says when the file is missing.
  `roadpic GAME OUT WIDTH PICTURE` renders own / own_nolines. Russian lines added. NOT tried in game.
- Surface tab, VARIED ASPHALT group: switch + amount (%) ("variety_amt" 0-100, 50 = the old look; scales the wear in the road picture, cracks 9*k, and divides the space between repair patches by k) + "Patch picture..." ("variety_pic", file in maps\road_pictures, one copy every 8 m; worn = 10 % lighter; Surface.PatchTexture in RoadChunkFiles) + ↺. .blurmap carries it. Russian added. NOT tried in game.
- Stripes across the road (user test): one road picture now covers 28 m (RoadMesh.URepeat, was 14); the game asphalt keeps only its fine grain (pixel / its blur: the picture is lighter on one side) and two copies are mixed (28/8 and 28/11 m, both fit the picture); tone only +-1.5 %. Column brightness spread 1.5 -> 0.65. Varied asphalt amount up to 300 %: past 100 % the wear covers more road at the same strength (f 0.6-1.3), patches stop growing at 150 % (3x, the 64 ground models).
- Lines vanished far down the road (user test): mipmaps averaged the thin paint into the asphalt. Road pieces now use CpModel.EncodeMipsKeep: in every smaller copy a pixel with paint under it is at least 75 % paint colour (Surface.RoadTextureP gives the paint mask; side strips / dirt road clear it). Checked at mip 5: yellow line kept, white brighter.
- Texture filter fix ships with the map builder (user's wish 2026-11-19, after the in-game test: log "hooked SetSamplerState",
  16x, 80k stages anisotropic; NVIDIA override gave the same look). assets\aniso_fix.dll (embedded in Bmb.Core) + its
  source assets\aniso_fix.c (our own; from E:\blur - bak\aniso_fix). Game tweaks > Graphics > "Sharp textures far away",
  ON by default (tweaks.json "sharp_far"). Setup.RefreshFilter: on = DLL into amax\dlls (only when different; locked by a
  running game = kept) + ini Anisotropy 16 (a user's own non-zero level is kept); off = DLL + folder removed (locked =
  Anisotropy 0). Runs on Build + install, on Play (RefreshPlugin) and when the box changes. Works in normal Blur too (same
  amax\dlls). `filtertest FAKEGAME` passed (default on / off removes / on / on again). When releasing: copy both assets.
- Imported car glass was solid black (user report): the whole .glb went into trim parts with a picture, and the game's glass shader adds the picture's alpha (none in ours = solid). Now: glass materials (KHR transmission, alpha BLEND < 0.95, or a name with "glass" but not "mask") go into ONE trim part that gets the windscreen's material (veh_Glass_c_h: no picture, see-through by view angle; CarGlb.GlassRoom sets MeshInfo.MaterialAt). Smallest stream-3 part that holds them (266 / 398 / 432 / 2202 points). Checked with a made-up glb (bmbcli glbmodel + carmeshes): 2 glass triangles in the glass part, the black window mask stays solid. NOT tried in game.
- Glass test 1 (Audi_S5.glb): still black + a crash at the first lobby load (exe+0x27A3ED). Cause: the game gives glass its settings (g_vRenderSettings alpha / reflection, g_vDamageSettings) only on elements named e_window* / e_headlightcover*; our glass part was in e_interior. Now the glass part's mesh record also points at the windscreen's element (u16 at MaterialAt+16) and that element's box grows with the body. Read back OK. NOT tried in game.
- Glass test 2: no crash, but still dark = the game's own glass: 4 VEH_MaterialGlass in vehicles.bin shared by all cars (near-black tint, windscreen #161 10-75 % solid, side windows #42 30-100 %). Option B (user's choice): each imported-body car gets its own material set (CarGlb ClearGlassSet): copies of the game's default set C2D82C72 with parts 35/36/37 -> a clear copy of the windscreen glass (3-35 % solid, reflect 5-35 %); the car's baseVehicle.materialOverrides points at it (also on replacers). Uids 0xCA500000 + 8 * car. Dry build read back: OK, game default set unchanged. NOT tried in game.
- Glass test 3: still dark - the first set changed part codes 35/36/37 = the LIGHT COVERS. vehicles.bin VEH_PartCode: 23 Window, 24 WindowInterior. Now 23 + 24 -> clear glass; read back OK. Custom car preview: glass triangles are their own kind (glbglass), drawn in a 2nd pass blended over what is behind (CarUi.Picture); bmbcli carpic GAME MAPS CAR OUT.png. NOT tried in game.
- Glass test 4: windows (23/24) override still dark in game. Custom car tab: "See-through glass" checkbox (car "clear_glass", default on; off = no own set, preview draws the glass solid). TEMP: CarBuild.GlassTestRed = true makes the clear glass RED 70-90 % solid for ONE test build (red = the record is used, problem is behind the glass; dark = record ignored). SET BACK TO false before any push.
- Glass test 5 (red own set): installed pack + model checked OK (set CA50002C, red glass, glass part in e_window_front) but NOT red in lobby or race. Test 6: the game's own Window glass (33EF0DD5, every car) red too. TEMP code in ClearGlassSet (GlassTestRed) - remove both.
- Glass test 6: game cars' windows turned red (the records work), ours did not. Cause: the glass shader mixes the car's scratch / damage texture into colour AND alpha at the vertex uv (xy + zw): our glass points had body-picture uvs + zw 0 -> dark, solid. Now every glass point copies uv (8 bytes) + last 4 bytes from the nearest real windscreen point (CarGlb.WindowPoints / Place copyFrom). GlassTestRed back to false (both reds gone, checked). NOT tried in game.
- Glass (ON HOLD, 2026-11-19): the game's glass shader adds the body picture's alpha to the glass alpha and takes its colour from the picture where that alpha is 1. Our picture is DXT1 (solid), so the glass was solid black / showed the body picture. Now glass triangles use their own corner of the picture (bottom right, ClearSpot 64 px of the 1024 atlas, filled with the .glb glass colour); with See-through glass on, the build makes that corner DXT1 clear blocks (ClearCorner), and glass points copy only the damage coordinates (zw) from the real windscreen. In game: no longer black but light grey, still not see-through. Next test (not run yet): GlassTestInvisible = true (alpha + reflection 0) to tell whether the grey is our values or something else.
- 2.7.0 released 2026-11-19 (commit ad0721d, publish_v270). Robot 251/252 (Auto bumps check, failing since 11-17). Glass on hold.
- 2026-11-21 car materials: `bmbcli glbmats FILE.glb` (look only) lists what each .glb material holds and what the importer does not read. Findings + plan: see memory blur-car-materials-findings (no code change to the importer yet).
- Paintable body + decals (2026-11-21, bin\Release only, NOT tried in game): glb materials named like paint / carskin / bodycolour with NO picture are "paint". The build puts their triangles into the Bowler's stream-0 trim rooms and switches those rooms' material to the game's paint material (same trick as the glass), so the game paints them with the player's colour. Pictures with real see-through parts (badge, sticker; not glass) are "decals": tiled with their alpha into the 1024 livery picture (bowler_team_alpha, DXT5, written like a skin, all sizes); everything else in that picture is clear (alpha 0) so the paint shows; paint triangles look at a clear spot (bottom right). Room check first on a copy of the model: if the paint does not fit the stream-0 rooms it stays baked trim (log says so). Custom car tab: "Paintable body" switch (car["paint_body"], default on) + the paint colours are enabled for imported bodies; the preview draws paint triangles in the car's first paint colour. bmbcli glbmodel / glbmats / carpic to look. Next: matte vs shiny by roughness, more colour sources, wheels.
- 2026-11-21: paintable body is now OFF by default and hidden in the Custom car tab (user: imported cars keep their own colours). Code stays dormant (car key paint_body).
- 2026-11-21 decals (bin\Release only, NOT tried in game): pictures with real see-through parts (badges) go to the smallest stream-0 trim room that holds them, whose material is switched to the game alpha material (veh_Alpha_c, reads bowler_alpha 512 DXT5); the decal atlas is written there premultiplied (colour x alpha). Glass TEST build: GlassTestInvisible = true (alpha + reflection 0) - must go back to false. bmbcli meshtex shows mesh records / alpha meshes.
- 2026-11-21 DIAGNOSTIC build (CarBuild.Diag = true, must go back to false): every car picture solid in its own colour (bowler_1 orange, bowler_2 green, bowler_alpha blue, bowler_team_alpha yellow, DefaultColour magenta), our window glass white alpha .9, paint + decal routes both on. Reading the colours in game tells which picture each part reads and whether our glass record applies. Findings so far: windows keep the same grey even with all glass values 0 (so our glass record is probably not what the game uses for them); decals in the alpha part came out black.
- 2026-11-21 finding: a mesh record keeps its picture binding + draw flags in the 56 bytes after its element (second number = render instance); the windscreen reads bowler_alpha, our glass part read bowler_2 (DXT1, no real alpha). Now glass part + decal part COPY that header from the windscreen / alpha mesh (CopyMeshHeader), glass uv -> clear corner of the bowler_alpha atlas, decals premultiplied in it. Diag off. NOT tried in game.
- 2026-11-21 fast start: read the plugin log from the running game (tools: map_builder/exe/read_quickstart.py, now for "Blur REBORN.exe"): "attempt to index global GUI" = the plugin gave up. v0.16 sets the global GUI for the call + retries. BUT the two boot movies (atvi.bik, BizarreSplash.bik) play natively before the UI Lua exists (the plugin already saw the Press Start screen at frame 0), so Lua cannot skip them. New opt-in Game tweaks > Testing > "Skip the two start-up movies": renames UI\moviestvi.bik + BizarreSplash.bik to *.bmb_off (Setup.RefreshIntro, also on Build); NOT tried in game (a missing movie should be skipped by the game at once).
- 2026-11-21 shine: the 4 vertex bytes at the end of a trim vertex = ambient-occlusion spherical-harmonic terms; the FIRST byte x gives AO = 2x which the game multiplies the reflection by (and feeds the ambient light). The game keeps interiors near 10 (mean 11), paint 60-100. Ours was 56-86 everywhere = shiny cabin. Now matte glb materials (GlbMat.Matte: named interior/plastic/rubber/... or rough >= .6 & non-metal; chrome/mirror/metal never) get first byte 10 (Place shine). NOT tried in game. Tests still on: GlassTestDrop (left glass off), InteriorBoost back to 1.
- 2026-11-21: user confirmed the matte interior looks good; glass half test: side view shows the cabin + the far window through the near one (glass see-through OK). All glass/picture test flags are now false (GlassTestDrop/Invisible/Red, DefaultGlassRed, Diag); InteriorBoost 1.
- 2026-11-21: blue/red test: our glass record DOES apply to the Audi (windows blue). Black windows = dark tint over a dim cabin at night. Clear glass values now alpha 0-0.10, reflection .02-.15 (were .03-.35 / .05-.35). All test flags off.
- 2026-11-21 glass A/B (GlassCover = true, test): right half of the glass in the game's own headlight-cover glass meshes (native glass draw pass; HideLights/boxes spared for the used cover; window overrides now also for part codes 35-36-37; glass uids spaced 16/car), left half in the switched trim part. Hypothesis: our switched trim part is drawn in the wrong pass (opaque) so black whatever the glass values.
- 2026-11-21 GLASS FIXED (user test): the glass in the game's own headlight-cover glass meshes is see-through (a trim part switched to glass was drawn black whatever the values = wrong draw pass). Now ALL window glass goes there when the cover meshes have room (CarBuild.GlassCover, CarModel.ClearGlass on); else the old part. Cover elements spared by HideLights + their boxes grown; window overrides cover part codes 23 24 35 36 37. NOT yet checked with all glass there.
- 2.7.1 released 2026-11-21 (publish_v271). Robot 251/252 (Auto bumps, failing since 11-17).

## 2.8.0 dev (2026-11-23, bin\Release only, NOT committed, NOT released, NOT tried in game)
Asked by the user (list of 9). Short robot tests: `bash scratch_robot.sh anim` 28/28, `bash scratch_robot.sh emit` 15/15; the full robot NOT run. Build: DOTNET_ROOT=.dotnet (PowerShell, `scratch_build.ps1`).
1. **Animated import keeps its own size** (game's movers drop the placed scale): an animated import placed at another size than 1 gets its own model slot (ModelImport.VariantFirst = 128+, built at exactly that size, `SlotOf`, `SlotsToBuild`; normal slots now 0..127). Test: dry build log "(own size, for an animated copy)", actor def F1E38001.
   **Facing 180 degrees**: imports no longer get the +180 the game's movers need for built-in models (AnimExport.GameAngle(deg, import)). Guess from the report, needs a game test: if wrong, it is a one-line change (GameAngle).
2. **Timeline arrows**: hover a position key: small up / down arrows (0.5 m, Shift 5, Alt 0.1) change its height (AnimNudgeHeight).
3. **Rotation**: turn keys now blend smoothly (AnimEval.AngleAt) and are exported as many short pieces (about every 0.2 s, one turn value each, AnimExport keys branch); turn keys without any move key now play (5 cm move along the facing).
4. **Intro camera**: the game plays 3 shots: Vista, Pack (both per map, ours) and then the countdown cameras RaceStart4 / RaceStart3 / RaceStartGO (generic, relative to the player's car, the same on every map). Not changeable per map; not done.
5. **Bots slow down with nitro**: the computer cars brake when they go faster than the speed planned for that bit of road, and nitro pushes them past it. A fix would need a code patch of Blur REBORN.exe. Not done.
6. **Sounds sub-tab** + 7. **Particles sub-tab** (3D tab): Emitters.cs (catalog: 30 sounds = AudioEntityProxy uids of the game's own AudioActors, 33 effects = SpecialFX uids of its EffectGenerators), View3DEmit.cs (UI: spheres, click / drag / Ctrl+drag, panel in the right column, link to an animated object, trigger box for effects, copy, delete, preview play), AnimExport.AddEmitters (AudioActor / EffectGenerator appended to the tiles list; attached ones = AttacherMovementComponent {ParentActorCreate = the moving object's actor}, the game's own way for the train sounds; donor type from usa_amboy; effects by a trigger box = Deactivate 1 + TriggerRegion -> ActivateMessage). world.json: map "sounds" / "fx". Deleting objects renumbers the links (View3D.ReLink). Dry build checked (actors written). NOT tested in game: whether the sounds play on a map of another city (banks), whether the attach follows a keys animation.
8. **Photo mode free camera** (Game tweaks > Photo mode, off by default): PhotoCam.cs lifts the photo camera limits of the running game from this window (addresses from the Cinematic tool: cine_core.free_camera; debug floats + 2-byte ground check patch); nothing in game files. Needs the map builder open. **NORMAL Blur.exe ONLY**: the addresses are those of the 32-bit Blur.exe; Blur REBORN has other ones, so nothing happens there (UI says so). Photo Mode is also locked in LAN / online (the Cinematic tool unlocks it with a Lua CarouselIsAppLocked wrap: not done here). Warn: shows the road ahead in a race with others.
9. **UI**: typed-values panel shows the name large + details small; selection bar in the panel blue; the picked sound / effect in a card.
Russian lines added (assets\ru.txt). Version still 2.7.1 in the code.

### 2.8.0 dev, round 2 (2026-11-26): user's 7 points after testing the Sounds / Particles tabs
1. Animation key points ("anchors"): a click on a key dot in the 3D view picks it (the object goes to its time, SelKeys = that key); the normal move / rotate handles then sit there (blue arrow = up / down). Scale button hidden in the Animation sub-tab (a scale cannot be animated).
2. Bug: Sounds / Particles sub-tabs no longer keep the object picked in Objects / Animation (SetSub clears Sel; Handles() is null in them).
3. Sounds: own move handles (3 arrows: across / up / along) at the picked sphere.
6. A linked sound / effect is stored RELATIVE to its object: lx, ly, lz (object frame) + rot (turn from the object); x, y, z, wrot are derived (View3D.EmSync, runs on every change + scene rebuild) because the build uses world values. The game computes the attach offset itself from the world matrix at start, so the export is unchanged. Moving / turning the object in Objects moves its sounds with it. Old data migrates on first sync.
7. Particles: move arrows + a turn ring (Turn button / R), facing arrow, "Turn (°)" number (EffectGenerator WorldMatrix yaw: wrot / rot; in-game facing not yet tested), and a rough procedural preview (Play the effects: fire, smoke, sparks, steam, water, dust, leaves).
NOT DONE: 4. play the selected sound in the builder (the entity -> bank wave link is inside the game paks: needs research); 5. custom sound file for an emitter (would mean writing a wave into a game audio bank like the car sound import does: needs research + game test).
Robot: bash scratch_robot.sh emit = 26 checks pass (anchor click, handles drag, linked offset, fx turn + preview).

### Research for points 4 + 5 (2026-11-26): how a placed sound reaches its wave data (nothing built for it yet)
Probe: `bmbcli ambprobe GAME` (Bmb.Core/AmbProbe.cs; look only; output kept in scratch\ambprobe.txt). All 29 placeable sounds resolve:
- proxy (audio.bin, the uid in Emitters.Sounds) -> EntityDef (audioentities.bin, e.g. "AMB_Crowd_Small") -> 1 AudioObject (audio.bin,
  `filename` = `AMB_Crowd_Small.dat`) -> `\audio\dat\amb_crowd_small.dat` in root.pak (a small script: Start action, listener / object
  position inputs, distance rolloff) -> `\audio\datbanklists.wbl` line `AMB_Crowd_Small.dat,ENV_crowd_small.baf,;` -> the bank.
- The ambient banks are `ENV_*.baf` inside **root_streaming.pak**, stored UNCOMPRESSED (ZSize == Size; Pak.Read cannot read those, take
  `Stored(e)`). Same BANK/WAVE layout as the car banks: format 7 (4-bit ADPCM), mono, 48 kHz, so `SoundBank.Read/Decode` works as is.
  Examples: crowd_small = 3 long loops (17-33 s), party = 6 waves, birds_takeoff = 1 wave 2.1 s, cicadas = 1 wave 4.8 s.
- Not known: what the .dat script does with the waves (random pick, one-shot vs loop, volume curve). A preview that plays a bank wave
  (or the loop) is therefore "rough", like the particle preview.
Plan if wanted:
 4. Play selected sound: Emitters item -> bank (ENV_*.baf from root_streaming.pak) -> decode waves -> WAV in memory -> System.Media / NAudio-free
    player (like the engine Listen button). Small, safe, no game test needed. Buttons: Play / Stop + a wave picker when the bank has several.
 5. Custom sound: same recipe as the car engine copy (OwnSound): copy of the .dat (same length name), new bank copy with the player's
    sound encoded to VAG (OwnSound.EncodeVag, MakeBank-style), new AudioObject + entity copy + new proxy (+ the proxy uid the emitter
    exports), a datbanklists.wbl line. OPEN RISK needing a game test: the game may only load ENV_ banks from root_streaming.pak
    (streamed), while our copies go into the root pack; also the car trick needed the REBORN gamedata_boot.pak redirect for audio.bin /
    audioentities.bin (REBORN-only; plain Blur.exe reads them from its own pak). Do 4 first, then a small in-game test of 5 with one sound.

### Point 4 built (2026-11-26): "▶ Hear it" for a picked sound (NOT heard in game, builder side only)
Sounds sub-tab, picked card: **▶ Hear it / ■ Stop** plays one of the game's recordings of that sound (`AmbSound.cs`: proxy -> entity -> .dat -> wbl
-> ENV_*.baf in the game's cache\root_streaming.pak, decoded with SoundBank, 20 s at most, normalised); a "Which recording" list when the bank
has several. A rough idea only (the game's script picks / loops them, and distance makes it quieter). If root_streaming.pak is missing the
panel says so. `bmbcli ambwav GAME ID OUT.wav [N]` writes one as WAV (bell, crowd_s, birds checked: real audio, not noise).
Robot emit: 27 pass + the hear checks (skipped on the scratch game: it has no root_streaming.pak). Point 5 (custom sound) still not built.

### Point 5 built (2026-11-26): "MY OWN SOUND" for a placed sound (builder + dry build checked; NOT heard in game yet)
Sounds sub-tab, picked card: **Use my own sound here** (checkbox), **Import a sound (.wav / .mp3)...** (copied to `maps\cars\sounds\`, same
folder + reader as the car engine sound), **Plays once, not looping**; **Hear it** plays the own file when it is on. world.json, a sound:
`"own": "file.wav"` (empty/missing = the game's), `"own_file"` (kept when turned off), `"own_once": true`.
Build (`EmitterSound.cs`, the car-engine recipe): per different (kind, file, once) up to 36: a copy of the game's bank (`ENV_crowd_small` ->
`zq0_crowd_small`, every 4-bit recording in it = the player's sound, as long as the game's, looped or once, as loud as the game's; names +
layout kept), a copy of the .dat (`zq0_Crowd_Small.dat`), new AudioObject (BA600000 + 8 i), entity copy (+6), proxy (+7) in audio.bin /
audioentities.bin (also into the boot pack for REBORN), a line in datbanklists.wbl (merged with the cars' lines), and the map's AudioActor
points at the new proxy (`EmitterSound.ProxyUid`). The bank copy is written to the root pack twice, `\zq0_x.baf` (where the game's streamed
ENV banks are) and `\audio\zq0_x.baf`, because it is not known which one the game looks in.
Checked: `bmbcli ambown GAME ID SOUND.wav OUTDIR [once]` (copy made in memory: 3 waves decode, wbl line, proxy found in audio.bin) and a dry
build on a scratch copy of the maps with an own sound (log lines, `zq0_*` files in root_track.pak, wbl 20279 bytes with the cars' lines kept,
boot pack made). Robot emit: 28 pass (missing own file leaves the game's entry).
**To test in game (needs the user):** place "Small crowd", Import a short wav, Build + install, race: is the own sound heard (distance rolloff)?
If not: (a) the game may only load ENV banks from the streaming pack (the copies are in the root pack) - then a streaming-pack route is
needed; (b) the .dat's own name inside is kept (only the bank name was swapped); (c) plain Blur.exe reads audio.bin from its own pack, the
REBORN boot-pack redirect only covers REBORN.
- **First in-game test (2026-11-26): own sound = silence** (the game's own placed sounds on the same map DID play). Entity copy checked equal to the
  game's (only the audio object uid differs). Fix 1 (suspect): the .dat writes its own name as "AMB_Crowd_small" (file "AMB_Crowd_Small.dat"),
  so the case-sensitive swap missed it and two audio objects shared one name; now swapped in any case (NOT the bank name: the sounds in the
  bank are "env_crowd_small_01", which must stay). Still open if silent again: plain Blur.exe reads the sound tables from its own pack (only
  REBORN reads rebrn\gamedata_boot.pak): which exe was used? Then: the bank location (streaming pack vs root pack \audio\).

### "test v1" layout (2026-11-26): a third window layout, 2D map tab first (NOT released; builder side only)
Pick it: ⚙ > **Test v1 layout** (next to Simple / Advanced; remembered in `layout_mode.txt` as "testv1"; Simple/Advanced and the saved panel-size layouts
`ui_layouts_csharp.json` are untouched, Advanced stays the default). All other tabs look like Advanced in it. Code: `src\Bmb.App\TestV1.cs` (+ small
`if (TestV1 && Mode == "2d")` hooks in MainForm.cs, Panels.cs, SimpleUi.cs, UiChrome.cs, MapView.cs); backup of the old files: `scratch\v1_backup\`.
What the 2D tab does differently (design review with the frontend-design / design-critique skills):
- tool bar: one row (wraps on small windows), tools as chips with a key cap (A, S...) instead of "(A)" in the text, the chosen tool is lit (it was never
  lit at start before), tooltips = name + key + what a click does, groups Road / Branches / Power-ups, Measure / Wall / Snap / Fit / ? in one box.
  Second Type box + Snap chip are synced with the Advanced ones (keys 1-8, G).
- canvas: hint strip along the bottom (what the tool does, mouse keys, grid size), breadcrumb top left.
- right panel: Point / Map / Auto scenery / Minimap are cards that fold (click the title); Auto scenery + Minimap start folded.
- checks: one line "all 10 checks OK" / "n to fix" / "n to check" (green / red / yellow); click it to open the list.
Tests: `bash scratch_robot.sh v1tour` (14 checks + pictures `scratch\ui_v1tour\v1_*.png`); tour / anim / emit pass (28). New texts are in ru.txt.
Before/after pictures: `scratch\v1_shots\`. Next (when the user says so): the other tabs, one at a time.
- (2026-11-27) test v1 top tabs = folding groups (MAP / CARS / GAME / SHARE): only the group of the open tab shows its tabs, the others are one small title; switching tab (click, Ctrl+number) opens its group and folds the old one; clicking a folded title opens that group at its last tab. Code: V1TopRefresh in TestV1.cs; add a new group by adding it to V1Groups + the top-tab list in MainForm.MakeUi. Picture: scratch1_shots\AFTER2_top_tabs.png.
- (2026-11-27) test v1, the other tabs: (1) Surface / AI path / Landscape / Collision: the right panel uses the same folding cards + one-line checks (the Map card starts folded there: it is not what those tabs are about); (2) Surface + AI path: bottom hint strip on the canvas (what the brush / pen does, mouse keys); (3) Surface / Landscape / Car / Skins tool bars: every titled group is a darker rounded box with its title in plain letters (undone again when leaving test v1: V1SkinBars); (4) Lighting: the empty tool-bar row is gone (40 px more room). NOT changed in test v1: the 3D tab's own panels, the inside of Custom car / Car skins / Game tweaks / Export-Import, the Lighting sliders. Pictures: scratch\v1_shots\TABS_*.png. Robot: v1tour now takes a picture of every tab in test v1.

### "test v2" layout (2026-11-28): icon rail + dockable windows, 2D tab prototype (NOT released; builder side only)
⚙ > **Test v2 layout** (kept in `layout_mode.txt` as "testv2"; env `BMB_TESTV2=1` for the robot). It includes everything of test v1 (the 2D bar, cards, hint strip),
so Simple / Advanced / test v1 are unchanged. Code: `DockUi.cs` (dock system) + `TestV2.cs` (the layout) + small hooks in SimpleUi / TestV1 / MainForm / UiChrome.
- left: a rail of small tab icons (name + Ctrl+n on hover, the open tab is orange); bottom of the rail: ▤ Windows (show / hide / reset the windows) and ?.
- top: map picker chip (Location > Map; click: other maps, new, duplicate, rename, import / export, delete) + Undo / Save / Play / Build + ⚙.
- Properties, Checks and Maps (closed at start) are dock windows in a column at the left (a second column at the right appears when you drag a window there).
  Drag a tab by its title: onto a window's top part = above it, bottom part = below it, middle / title strip = a tab in it; dropped outside = it floats as its own
  window (drag its title bar back over a column: orange preview, drop = docks); double click a title = float; ✕ = close; ▤ = bring back. Sashes between windows resize them.
  Dock columns show on the map tabs (2D, Surface, AI, Landscape, Collision); other tabs keep their own page.
- not done yet: the window arrangement is not saved between starts; no side-by-side split inside a column (only the left and the right column); Ctrl keys do not work while a
  floating window has the focus; the 3D tab keeps its own object panels.
- tests: `bash scratch_robot.sh v2tour` (API + real mouse drags: tab merge, drag out = float, drop above). Pictures `scratch\v1_shots\V2_*.png`.
- (2026-11-28) test v2, round 2: (1) rail icons are drawn with lines (RailUi.cs: same weight + size, centred), the open tab orange; hover = a big name card (+ Ctrl key) that slides in within ~60 ms, the button softly grows; (2) docked windows get a themed slim scroll bar (ScrollUi.cs: the real bar is pushed out of sight, a dark one follows it); (3) Maps is open from the start (Maps / Properties / Checks, left column); (4) closing windows until one is left shows a note next to the ▤ button (once per start) and the button pulses orange; (5) side by side: drop on the left / right edge of a window = a new column beside it (a host holds several columns; the dock column gets wider by itself); (6) the arrangement is saved by itself (`ui_dock_v2.json` in the maps folder, key "auto") and restored at the next start; named arrangements: ▤ > Window layouts > Save this arrangement as...; ready-made ones: Classic, Two sides, Side by side, Map only; (7) Tab key = hide / show all the windows (map gets all the room), also in ▤ menu.
  Tests: `bash scratch_robot.sh v2tour` = 29 checks incl. real mouse drags (tab merge, drag out = float, drop above, drop on the right edge = 2nd column), save / load, presets, Tab, the note. Default-layout tour: only the window title strip and the mouse read-out in the status bar differ from the old pictures.
- (2026-11-29) test v2, round 3: tab hints no longer show Ctrl+10 / Ctrl+11 (only the tabs that really have a Ctrl number; note: the Ctrl+4..7 order in ProcessCmdKey differs from the Advanced bar's old tooltips - v2 shows the real one); **Tab = next tab, Shift+Tab or Tab+Space = previous tab** (also wraps; holding Tab does not run through them); hide / show all windows moved to **F4**; every window has minimise (—) and maximise (▢: the others fold to title strips) buttons next to ✕, saved with the arrangement; the **map name sits in the Maps window's title strip** (click it = map menu: pick, new, duplicate, rename, import / export, delete) and stays when Maps is minimised; the top bar is gone: **Save / Play / Build + install (and the update button) are the Actions window**; **Undo / Redo + a Layout button** (switch the window layout, window arrangements) are in the bottom bar next to the language box; **Settings tab** (gear at the bottom of the rail): layout cards (Simple / Advanced / Test v1 / Test v2), window arrangements, language, updates, key list; AI path icon arrow head fixed. Tests: v2tour 44 checks (incl. real mouse on the minimise button), v1tour / tour / anim / emit pass.
- (2026-11-30) test v1 / v2, round 4 (user list while asleep): (1) 3D tab: bars use the program's navy colours; the selected object's tools (Move / Rotate / Scale / Solo / Hide / Reset) float over the middle of the view instead of pushing it down; the long help line of a selection goes to the status bar; the 3D top bar is icons only (name on hover). (2) Landscape: nothing stays selected when leaving the 3D tab (View3D.SetMode clears it); its tool bar is one row of icons (tools, size, strength, paint, ground, auto texture, auto hills, clear) with hover names (TestV1Land.cs). (3) Lighting (test v1 / v2): centred two-column page: controls + sky picture at the left, a big preview at the right; laid out for the width it really has. (4) Actions window can not be closed (no ✕; it stays in presets, Map only and F4; the native close of a floated one is ignored). (5) Custom wheels: NOT built - see side-session-notes research_triangles_maps_wheels.md (plan + risks, needs game tests). (6) Custom car preview: 📏 Scale button: length / width / height in metres + a 1.78 m person (CarPanel.ScaleRef). (7) triangles and (8) more than 12 maps: research only, same notes file (ModelCap 64 / MaxVerts 2000 caps; the map limit is our uid bands, true ceiling about 13-14, game-side cap unknown). Robot: v2tour 47, v1tour / tour / anim / emit pass; `land` still has the old Auto bumps fail (scratch data).
- (2026-11-30) test v2, round 5: (1) Save / Play / Build + install now show on EVERY tab except Export / Import and Settings: tabs with dock columns keep the Actions window, the others (3D, Lighting, Custom car, Skins, Game tweaks) get the same three buttons as a strip along the bottom (TestV2.cs V2ActPlace). (2) Custom wheels half black: the points of a custom tyre / rim ring each copied the picture spot + colour bytes of their NEAREST game point, so neighbours landed on very different spots; now all take those bytes from ONE outer, outward-facing game point (Cars.cs Synthesise). NOT game-tested. (3)+(4) 3D top bar (top view, reset, drive, stop, sun) and the Landscape bar (tools, size, strength, paint, ground, auto hills, clear, fit) use drawn, centred icons (RailIcons, RoundButton.VIcon, V1Glyph). (5) object library: not changed (meaning unclear). (6) AI on a moto mesh: not started (meaning unclear). Robot: v2tour passes incl. 4 new strip checks.

(2026-12-02) test v2: 3D Object library / Objects / Triangle budget are dock windows (TestV2View3.cs, saved as "auto3"); Save/Play/Build in the bottom bar (Actions window hidden);
beta labels (Animation, Sounds, Particles, Custom wheels); dark scroll bar in drop-down lists; Lighting page sized to the window. Builds with 0 errors, NOT run (robot test only before a push).

- 2.8.0 released 2026-12-03 (publish_v280). Full robot English and Russian: 251/252 (Auto bumps, failing since 11-17). Own placed sounds, the custom wheel colour fix and animated-import size / facing are not confirmed in game.

## 2026-12-20: to-do points 2, 3, 8

- Point 2: "Key here" (and G / R) make keys with no stopwatch on (Key here turns Position + Rotation on). User checked: works.
- Point 8: Custom car tab: the last line has room above the status bar; the preview hint is 72 px high (a size that follows
  its text made the buttons above it jump: the preview redraw sets the text again).
- Point 3: rotation keys on all axes. Rotation keys have optional "rx" / "rz" (tilt, degrees) next to "angle"; the X / Z
  rings record them, the key editor has Tilt X / Z, the preview tilts (AnimEval.TiltAt). In the Animation sub-tab the
  move arrows and the turn rings show together. Export: an object whose keys tilt gets `RotTransMovementComponent`
  and a script of `MovementMoveAndAlignTo` {Actor = a marker SplineActor at the pose, Time, MovementType} every 0.25 s.
  Both types are in Blur.exe / REBORN but in no city pack, so their schema entries are made in KslfBuild.AddLike
  (like TranslatorMovementComponent / MovementSpinUpYAxis). Only added when a map has a tilting object; yaw-only keys
  still use the game-tested path mover. Dry build read back OK. NOT GAME-TESTED: experiment (facing, scale, loop).
- 2026-12-20 game test (REBORN, imported plane in 11 pieces, bank keys rz): the object did NOT show. The tilting mover
  is now OFF (AnimExport.TiltOn, BMB_TILT=1 for tests): tilt keys stay in the editor + preview, the build leaves them
  out (log line) and uses the tested path mover. Checked: schema "unk" is 0 for every type (not a name check), the mover
  type is a normal registered component. Cause unknown (runtime). Proven alternative for banking: Amboy's plane =
  IntelligentSplineFollowerMovementComponent on a SplineActor whose knotData has MovementControlData {distance,
  ControlMessages: SplineCtrl_SetBankAngle_Message {Angle, ReturnAngle}} + SplineCtrl_SetSpeed_Message. Bank (Z) only.
- 2026-12-20 BANKING built (NOT game-tested): keys with a Z tilt + 2+ position keys (AnimEval.Banks) export with
  AnimExport.Bank = IntelligentSplineFollowerMovementComponent (types from usa_amboy) on one SplineActor through the
  keys; its knotData = MovementControlData markers: SplineCtrl_SetSpeed_Message per piece (piece length / key time),
  SplineCtrl_SetBankAngle_Message every 0.25 s where the bank changes >= 0.5 deg, SplineCtrl_StopAndWait_Message
  (type from usa_la_river) for a piece with no length. Mount Haruna's KnotData lists no field, so
  KslfBuild.FillEmptyType copies Amboy's "distance" in (without it every marker read back at 0 m).
  Loop = MovementType 1 (LA River / Long Beach loop this mover), trigger = speed 0 + a script sending SetSpeed.
  FlipModelOrientation = 0 for imports, 1 for game objects (same rule as GameAngle). Bank sign: Amboy's +Angle goes with
  a heading-decreasing turn = the editor's +rz leaning into it, so no sign change. The mover always faces along the
  path: turn (Y) and X tilt keys are not used, and the preview does the same (AnimEval.Pose / ShowTilt).
  Read back from a dry build of the user's map: mover + 57 markers with distances. Robot anim 36/36, emit 28/28.
  First game-test suspects if it fails: StartFromNearestPoint 0 (every city uses 1), the speed markers, facing.
- 2026-12-20: user game-tested BANKING in REBORN: works well.

## 2026-12-22: layouts = Classic + Modern, one window system
- Simple and Advanced are gone as choices (Simple's own code deleted: rail, its tool bars). Advanced's tool bars stay as the
  base both layouts build on (SimpleUi.cs: MakeLayouts / LayoutBase / LayoutItems = the one list of layouts for every menu).
- Classic (was "test v1") = tabs on top, Save / Play / Build top right. Modern (was "test v2") = icon rail. SetLayout(modern).
  layout_mode.txt still "testv1" / "testv2" (old "simple" / "advanced" / no file = Classic). Robot: BMB_TESTV2=1 = Modern.
- BOTH use the same windows (DockUi.cs, ✕ / minimise / maximise / drag / float, the 3D tab's too): TestV2 now means "the windows
  are on", Modern = the rail. Classic reopens windows from ⚙ > Windows (same list as Modern's ▤: V2FillWindows). One saved
  arrangement for both. The window preset "Classic" is renamed "Standard" (clash with the layout name).
- Left unused (old Advanced): the ⚙ "Window layout" panel-size presets (LayoutLoad / LayoutSave), FoldShow, the Checks fold line.
- Robot: v1tour 25 PASS, v2tour 49 PASS, anim 36/36 + emit 28/28 in BOTH layouts. Two old checks were layout-bound and fixed
  (anim "map panel back in Objects", emit "dragging moves it": the click can land on the up arrow).
- 2026-12-22 fix: a layout switch left the tab loading bar up (ShowTab outside a tab change). The bar now shows only during SetMode (_tabChanging). Robot v1tour 27 PASS.
- 2026-12-22 to-do point 1: the 3D tab (Objects) has a Maps window (_dp3Maps in _dock3, key maps3). The ONE map list moves between the map tabs' Maps window and this one (V3MapsMove, run by V3DockLayout). Old saved 3D arrangements get it once, above the library. Robot v1tour 31 PASS (both layouts).
- 2026-12-22 to-do point 9: own mini icon. Car key "mini_pic" = a picture in maps\cars\icons\ (CarIcon.Folder). CarIcon.PicMask:
  see-through = background (no alpha: the corner colour is the background), empty edges cut, fitted in 480 x 200, then the same
  MaskShape as the Auto side view (one-colour shape; the game paints it). Choice() returns "own" first. Car tab: "⇩ Own mini icon
  (.png)" next to the Mini icon list ("Own picture" item while set; picking a shape drops it, one undo step). .blurcar export packs
  it under icon/. Deleting the car bins it. Robot carui (BMB_TEST_MINI=scratch\mini_test.png) 7 PASS; dry build logs
  "own picture". NOT seen in game yet. Built to scratch\testbin (the user's builder was open: bin\Release locked).
- 2026-12-22: Classic: closing a window sends the spark (FlyDot) to ⚙, which blinks orange (GearPulse); Modern unchanged (▤). Robot v1tour 32 PASS, v2tour 49 PASS.
- 2026-12-22: title bar in the program's colours (Look.Dress: DWM caption 35 = Theme.Panel, border 34 = Theme.Glass, text 36 = Theme.Text; Windows 11 only, every window).
## 2026-12-22: to-do points 4, 5, 6, 7, 11 (built, dry build checked; NO robot run; NOT game-tested)
- One obstacle list: Layout.Obstacles (Obstacles.cs) = hit boxes from above of everything breakable / movable / Solid + custom walls
  that stand on a drivable road at car height. Scenery and imports without Solid are not obstacles (cars drive through).
- Point 5: AI path tab draws them: red = stops a car, orange = breaks / rolls away. Cached per map change (MapView._aiRoad).
- Point 4: Layout.ClearCorridor: cheapest path over the road (0.5 m side grid), widest gap, early swing, then the free room beside it.
  Also for a drawn / racing line, branches and split lanes. No obstacle = the old corridor. `bmbcli aicheck GAME WORLD.json`
  (random obstacles): 0 overlaps with 20 random things per map; with 60 on a 30 m road 2 of them were still touched (cause not looked at).
- Point 6: 3D tab window "Obstacles" (View3DObstacles.cs, dock key obst, a tab beside the object list; old arrangements get it once).
  Automatic (ObstaclesAuto.cs: kinds, own objects, where, shape, solid, other places) + by hand. They are normal placed objects with
  "obs": auto / hand. Solid uses scenery models + a solid box, loose ones the movable / breakable models. The 2D tick moved here ("OLD WAY").
- Point 7: docs/map_limits.md. "More room in this map (test)" in the Triangle budget window (map key more_room): 288 / 712 / 128.
- Point 11: Maps off at the install = no custom map goes in; what an earlier install put in stays, unless "Also take my maps that are in
  the game out of it" is ticked. Installed.ForBuild / LeftOff, BuildOptions.RemoveMaps.
- More room: a dry build with 66 and 77 ground models in one map (hills at the finest 4 m grid) and one with 264 / 271 big objects both wrote their packs.

## 2026-12-22 (later): after the user's test (4, 5, 11 and the red boxes work; 6 confusing; 7 works but the game lags)
- Obstacles window: three pages (Automatic / By hand / On the road), old fixed set = one line in the list. Same slim scroll bar as the rest.
- White scroll bars: build log = ScrollHost; long text windows, tweaks and share pages = Look.DarkScroll. ScrollHost: no bar left over on a
  page that fits, and a list that is one line too long gets one.
- More room: JoinModels.cs joins small still imports (up to 1200 triangles, not Solid, not animated) of the same model within 250 m squares
  into one model at the build. Look only (cars drive through these anyway). User's map: 191 models -> 53, big objects 288 -> 177.
  `bmbcli joincheck GAME WORLD.json`: every point where the object's own was (34433 + 5100, 0 off). Dry build OK. `bmbcli roomcost` = counts.
  The hills are the same with and without More room on that map (33 models, 106,916 triangles), so they are not what More room added.
  The lag itself is NOT measured: the user has to test it in the game.
- To do 15: AUTO SCENERY (Panels.cs, map tab) moves to the 3D tab. Not started.
- User's 2nd test: lag better, only a few seconds left. "(test)" is gone from More room, it now says "may cause lag".
- Obstacles: Delete all (red, beside Place them and under the list) takes everything in the list, also normal placed objects on the road and the
  old fixed set, in one undo step (before: only things made in this window). Default place: left, between Maps and the library.
  Checked on a copy: 379 -> 365 objects, list empty, one undo brings all back. `bmbcli obstclear` = the same on the data.

## 2026-12-22 (evening): to-do points 12, 13, 14, 15 (built, dry build checked; NO robot run; NOT game-tested; 10 is for later)
- 15: "Auto scenery" is a window of the 3D tab now (View3DScenery.cs, dock key scen, under the object list). Gone from the 2D map tab.
- 14: glass / interior that comes and goes: the parts of the body car that hold them were only shown within 10 / 20 m of the camera. They are now
  drawn at any distance (CarGlb.ShowFar). How clear the glass is was not changed.
- 13: badges (Decals.cs): every separate badge takes the colour of the body right behind it. Before, one colour for all badges of a material, often
  the dark cabin's. Fully see-through triangles are left out. Test .glb with one badge material on a red front and a blue rear: red and blue.
- 12: custom wheels keep their pictures and colours (WheelFaces.cs). The rim goes into a wheel file with a picture (256 x 256, all pictures and
  colours of the .glb in one), the tyre too when it fits and has a picture, else it stays the game's rubber. The size and depth in the car's record
  fit it. A rim with too many points is made simpler (about 2100 points fit). Not possible with a different rear .glb: one plain colour, the
  Custom car tab says so. The old way is no longer black either. Turning a wheel round no longer mirrors its writing.
  `bmbcli wheelface` / `wheelrec` read the result back (size = the game tyre's, outer side out, pictures right). Game wheels: same output as before.
- Only a test in the game can show: shine of the rim, the fast-spin wheel, tyre shine, badges and glass from all angles.
- 13, after the user's test (back badges good, front rings had a dark box): a badge over a grille, a gap or dark trim is now cut out along the edge
  of its picture (Decals.CutOut / Thin, up to 900 triangles a car; Audi: 671), so the real grille shows through. Badges on even paint stay as they
  were. The Custom car preview takes its colours from the body's own triangle order (it could be mixed up on cars with badges).
- See-through pictures for ANY imported car (2026-12-22, night; Decals.cs + ModelImport.cs, not game-tested): any .glb unit (m / cm); alpha modes
  BLEND, MASK with its cutoff, OPAQUE (its alpha is ignored unless the material is named badge / decal / sticker / logo ...); palette PNGs; second uv
  set; moved / scaled textures; the older specular-glossiness materials; pictures that repeat or cross their edge; big stickers over several colours;
  badges lying exactly in the surface (moved 2 mm out). Used part of a badge sheet is cropped = sharper. 20 test .glb cars drawn and looked at, plus
  the Audi and car.glb. Room is shared: at most 900 triangles for cut-outs, coarser when the car is nearly full.
  Limits: half-clear pictures (fades, shadows, tinted foil) and fine meshes that repeat many times are blended over ONE colour behind, not really
  see-through; dozens of badges over a grille do not all fit; vertex colours (COLOR_0) are still not read.
- Front axle / Rear axle (2026-12-22, from pull request 1 by GameBreaker20XX, MdPro64/blur-map-builder): an imported car's axles move on their own,
  by the two new steppers or by dragging a wheel; own exhaust spots stay on the body (CarGlb.Axle / MoveAxle). Merged on
  GitHub 2026-12-22 for 2.9.0. Steppers, drag and undo checked off screen; the user tested both axles in the game 2026-12-22: good.
- Crash reports (2026-12-22, src\Bmb.App\CrashLog.cs). Before: only errors while the main window ran; a crash while starting, in a thread, or a hard
  stop left nothing. Now each leaves logs\crash_*.txt (folder not writable: %LOCALAPPDATA%\Blur Map Builder\logs) with version, Windows, memory, the
  last steps and the whole error; the Windows user name is taken out. Hard stops / freezes: logs\running_<pid>.txt exists while the program runs; the
  next start finds a left-over one, adds Windows' own record (Application event log) and tells the player. No record there = ended on purpose, no
  report. One report per different error, 20 a run. A failed build is still in last_build.txt, the setup in setup.log.
  Try it: BMB_TEST=1 + --crash-test start | window | thread | task | hard | deep | none (never runs the setup; no boxes). All tried 2026-12-22, a
  freeze only by replaying a real Windows record.
- Obstacles window (3D tab): default place is now a tab beside the object library. Between Maps and the library it left the library's list no height at
  1500 x 880 (found by the robot). Saved arrangements stay as they are. The robot's old fold-arrow checks are now F4 (hide / show windows) checks.
- 2.9.0 released 2026-12-22 (publish_v290). Full robot English and Russian: 251/252 (Auto bumps, failing since 11-17). Own placed sounds are still not
  confirmed in game.
- 2026-12-23 MUSIC tab (GAME > ♫ Music), first slice = race playlists. Ported to C# from Blur Music Modder 1.5.1 (Glowchaos98, MIT;
  its bundled backend "blur-re-main" make_music.py/blurbaf.py: no licence header of its own, credited "Blur modding community").
  Reference copies OUTSIDE the repo: E:\blur - bak\_ext\ (never commit/publish). Bmb.Core/Music.cs: playlists = folders in
  maps\music\, settings maps\music\music.json {playlists, originals}. Songs read by Media Foundation (Mp3.ReadAll, no ffmpeg),
  windowed-sinc to 48 kHz, BS.1770 loudness to -9 LUFS, look-ahead limiter 0.89, stereo ADPCM via OwnSound.EncodeVag (frames
  interleaved per channel), cache work\music_cache\. Controller: Jboa + AddTrack/Playlist (groups <= 32)/PlayTargets check, into
  the root pack (Build.cs). Bank: work\ingamemusic.baf (+.key); Music.Install (Dialogs install + CLI install, BEFORE the paks)
  patches cache\root_streaming.pak from base\root_streaming.pak.original (copied once; stored mode, Pak.ReplaceFiles stored:)
  only when the key changes; music off = original copied back. finalsubmix.dat untouched (as the modder's packed mode).
  Guards: controller play script must be the game's (23 songs), bank 24 waves, < 2 GB. Tests: dry build 2 and 42 songs
  (65 = 21+22+22 groups), decoded back corr 1.0, pak patch on scratch\musicgame copy byte-checked, off = identical original;
  robot BMB_ONLY=music (BMB_TEST_SONGS) 7 PASS; v1tour 32 PASS. CLI: music-install GAME MAPS WORK. NOT game-tested yet.
  Later: menu music, start-screen/loading clips, .blurmusic import/export, the effects option (finalsubmix).
  Fixes after review: unreadable songs are left out (logged; the bank .key file lists them so the reuse path matches), .ogg
  dropped (Windows can't read it), Install re-patches when the pak's bank size differs from the build's (Steam check put the
  original back). Tested: a real .mp3 + a broken file, Steam-restore simulation. THIRD_PARTY_NOTICES.txt = Blur Music Modder's
  MIT licence: must ship with any release (check the release packaging). Python-vs-C# controller byte compare NOT done (would
  need running their Python: ask the user first).
- 2026-12-23: Build + install window: 5th card Music (Music.Changed/HasInstalled from base\music_installed_state.txt; off = BuildOptions.Music false: the last install's controller (base\music_controller.installed.dat) goes in again, the bank is not touched). --pick-look picture checked; robot music 7 PASS.
- 2026-12-24 MUSIC switched to Blur Music Pack 1.2.2 (Ov3r-MAG1STR4L, used with permission); the old Blur Music Modder parts are
  gone (credit, notice, the old random-groups playlist code, _ext copies). Music.cs now: looping shuffle (new order per build, random
  start per session), the plugin's graph hooks (MusicType p+2 position start, 1000+p forced start, managed song ends), effects
  on/partial/off (finalsubmix + finalperksubmix), banner titles in hud.loc (TitleHash0 0x0B1E1000; ID3 tags or file name), the
  next-track sound (ingameui.baf HUD_MotorMashCount = race_fail_fill 1.7 s), assets/musicctl.lua (TRACKS filled) installed into
  amax\plugins\musicctl + plugins.lua line, taken out again when no playlist is ticked. Build: Music.Make runs before the gamedata
  pack (work\music_out\), RootFiles/HudTexts read it; install keeps a copy in base\music_installed\ (Music card unticked = that copy).
  Checked: with a fixed order (BMB_MUSIC_ORDER) the controller, finalsubmix and finalperksubmix are byte-identical to the pack's
  own Python output in all 3 modes; ingameui.baf layout identical; plugin text identical (one length 85.7 vs 85.8 s); install on a
  scratch game copy adds the plugin, music off removes it and restores root_streaming.pak. NOT game-tested. Open: the user's
  earlier "no music at all" with the old build is unexplained (our old controller was byte-identical to the Python one too).
  Later the same day: song lengths come from the bank's own wave table (a reused bank too, no 0 s tracks); normal Blur's
  cache\root.pak gets the same 4 music root files (Skins.InstallNormal, from base\music_installed\), because the plugin in the
  shared amax\plugins would drive normal Blur's untouched controller otherwise (normal Blur: no banner titles, its hud.loc is in
  the signed gamedata.pak). Without Make in the process, RootFiles/HudTexts read base\music_installed\. TODO before the push:
  the BMB_ONLY=music robot test still checks the old random-groups build (work\music_controller.dat): update it.

## 2026-12-26 - music confirmed in game, normal Blur song names, pull request 2, Fast start off
- Race music WORKS in game (REBORN + normal Blur). The "no music at all" before was the game's own Audio option
  "Licensed Soundtrack" = Off (that row is music_type; Off = no race music). Next-track key: the plugin also takes the number
  pad's 9 / 0 (CMN_KEYS_NUMPAD_9 / _0; the user pressed those) and logs the key names + refused skips (2 lines marked
  "Blur Map Builder" in assets/musicctl.lua; THIRD_PARTY_NOTICES says so). User confirmed: it skips.
- Normal Blur song names (Music tab tick, opt-in): normal Blur.exe has the pak signature check ON, so hud.loc can't change in
  cache\gamedata.pak; Music.InstallNormalNames unpacks base\gamedata.pak.original into <game>\gamedata\ (only hud.loc gets the
  titles, a made_by_blur_map_builder.txt mark) and renames cache\gamedata.pak/.sig *.bmb_off (Blur Music Pack's way); untick or
  no music = pak back first, then the folder removed; another mod's loose gamedata / .pak.off / Blur_Music_backup = left alone.
  Setup accepts the .bmb_off pak. Hand test confirmed by the user (names show, REBORN fine) before the code was written.
- Play window: Start Blur REBORN / Start normal Blur buttons; no "Not now"; no Fast start box (Play.Fast = false). Fast start
  findings: AMAX loads the plugins only at the Press Start screen (after both movies), and retail PC's StartScreen goes on only
  for MenuNext (Enter), never ButtonStart (quickstart.lua now sends MenuNext every 15 frames); the start was still ~18 s, so it
  is off for now. Game tweaks "Skip the two start-up movies" greyed out "still under work" (SkipIntro = false: the start took
  16 s without the movies, 10 s with them + Enter; 1-frame .bik copies made no difference).
- Music tab: a play button per song (MCI, owner-drawn list), the normal Blur heading + tick, the orange "where" line removed.
- Pull request 2 (GameBreaker20XX, car-tool-fixes) applied to this folder (+ map_builder\car\car_tab.py): real safe car body
  limits in the size message, Share > Export as .glb, logos widened 1.8x, 0-8 exhaust pipes + No flames, ru lines merged by
  hand; our fix: the No flames note. User game-tested: all good. Merge it on GitHub first at the push (author credit).
- Robot: BMB_ONLY=music now also checks the effects radios and the normal Blur tick.
- 2.10.0 released 2026-12-26 (commits 4d27606 + notices fix, publish_v2100, PR 2 merged first). Full robot English 251/252 (Auto bumps), Russian 250/252 (Auto bumps + Ground models: hills 0 - passed in English, Terrain.cs unchanged since 2.9.0; probably the scratch robot map's extra ramps from the stopped run, not checked). Robot now runs off-screen (BMB_ROBOT_SHOW=1 to see it). Music install notes moved from base\ to Blur Map Builder\ (base\ is linked into the scratch copy). Publish needs -p:PublishReadyToRun=true -p:EnableCompressionInSingleFile=true (else 120 MB).

## 2026-12-28: 2.11.0
- AI use mods: bots no longer get Mastermine (their third mod is Silent Running or ECM): many small mines at once dropped the frame rate. The
  player can still pick it. An exe patched by an older version is upgraded at Build + install. For now, until the lag itself is solved.
- Tested in Blur REBORN (offline LAN race, 2026-12-28), the sound recorded and compared with the song files: main menu music (own songs, one after
  another, the next one after a race), key 8 (off, on again = the same song from its start; back on by itself at the results screen), key 9,
  see-through glass of a car with 1632 glass points, safe area + 50 m (stands off the road, sent back only past the area).
  Not tried in the game / by hand: a file dragged from Explorer, safe area points, menu music with only the menu picked.
- Glass that vanished from some sides (user reports, every imported car): a car model holds a table of which parts can be seen from 512 viewing
  directions, made for the game car's own shape; our windows and body sit in other parts. CarGlb.ShowAllSides switches every part (but the buried
  lights) on for every direction, also in custom wheel faces. Seen in the showroom, a full round: windows and tail lights stay. Needs Build + install.
- Drag and drop takes .glb too: the window asks what it is (a new custom car's body, the picked car's body, its four wheels, a map object; the likely
  one is picked by its size and the open tab). A body or wheel with the name of another car's different file gets a new name (CopyIn), also with the
  Import buttons. Checked without Explorer, English + Russian; a real drag is for the user to try.
- Music tab: "In the game" = the keys (9 / 0 next, 8 off / on) and where the game's own switch is (Options > Audio > Licensed Soundtrack). Key 8 is
  new (assets/musicctl.lua, tried in the game's own Lua: 16 checks). "Use my own folder" = a playlist that plays a folder where it is (subfolders too,
  most 150 songs); the builder never changes or deletes files in it. music.json: "folders", "left_out".
- Drag .blurmap / .blurcar / .blurskin / .blurpowerups onto the window (DropImport.cs): a window lists what is inside and what it would replace;
  maps and cars come in as copies; own skins / icons are kept unless "Replace mine" is chosen.
- Car glass: windows with more than about 510 points did not fit the game's see-through part and went to the old part, which is drawn black. Now the
  see-through part swaps room with trim parts (CarGlb.LendToCovers); still too fine = made coarser, no holes (Coarser). Cars whose glass did fit:
  same bytes as before. Also seen as glass: window / windscreen / windshield (plain colour) and "glass" in other languages; and one picture for body
  and windows: the evenly half-clear triangles (Decals.OnBody).
- Safe area (SafeArea.cs, AreaView.cs, 2D tab, key O): how far a car can leave the road before the game puts it back = the width of the .aid's Logic
  line. map "safe_area": {"extra", "points"}. The gates get as wide. Never narrower than the road, never past the middle to another part of the road
  or the centre of a bend, no folded edge (`bmbcli safearea GAME MAPS`). Not set = same file as before.
- Russian: the window opened about 3x slower than in English (laid out again after every text); now the same (Lang.Watch, Lang.Fit).
- Main menu music (MenuMusic.cs, Music tab "Main menu music", music.json "menu"): the game's own / the race's songs / a playlist. New song objects in
  the music controller play the songs of the race music's file with the menu's volume (-4 dB), one after another, shuffled; the first at a random
  place. The title screen keeps the game's loop. Only the menu picked = the race music stays the game's, no plugin. `bmbcli menusongs` + a script
  simulator (scratch) checked 1, 3, 24 and 40 songs.
- Robot: "2D Safe area" checks added (5), main menu music (2).
- 2.11.0 released 2026-12-28 (publish_v2110). Full robot English and Russian: 256/257 (Auto bumps, failing since 11-17). "Ground models: hills 0" came
  from 30 old jump ramps left on the practice map (2.10.0 fails there too); with them taken off it passes.
