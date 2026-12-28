-- MusicCtl: race music driven by the plugin, with a "now playing" banner (projet I + L; also in the community pack).
--
-- How it works (CONNAISSANCES, projet L, all confirmed in game in Blur_test 2026-11-13):
--  - The audio graph (music_controller.dat, make_music.position_start) starts the shuffle at position p when the
--    "Music" option (music_type) is p + 2, then goes on in order by itself. The engine passes any value to the graph.
--  - TRACKS (written by make_music.write_titles) = {hud.loc hash of the title, seconds} per shuffle position, so the
--    plugin always knows which track plays: it picks a random start, follows the track ends with a timer, and shows
--    the title in a banner (HUD templates Pos_Backing + Position_Title cloned under HUD.ViewportId3d).
--  - Next track: L3 twice, or the keys ç / à (AZERTY: CMN_9 / CMN_0): music_type 0 then p + 2 (crossing the graph's
--    0.5 gate restarts the music at position p).
--  - 0.3.1 (pack 1.2.2, 2026-11-20, player reports): the plugin drives every track change in a race, like a skip, at
--    the end it computes (make_music.managed_chain: a track that ends no longer starts the next while MusicType is
--    ours), so the banner and the sound always change together (the old timer drifted from the graph's own chain); a
--    race starts either on the track still playing (enough of it left) or on a new one with MusicType FORCE + p
--    (make_music.force_start); career destruction / checkpoint events have their own music: the plugin stays out;
--    music volume 0 = no banner; the wreck screen (own context) no longer loses the banner; pause -> Options / Help /
--    popups no longer ends the race; clock = the frame times the game passes (os.time counted whole seconds).
--  - 0.3.2 (2026-12-05, player: track cut early, wrong title, next key sometimes dead): the game stops the race
--    music after every race (StopIngameMusic in RaceResults / SpRaceAwards / MpRaceAwards / LoadingUi / retry), so a
--    race always starts a new track (no carry-over: its timer was off); the clock of the track is anchored when the race
--    HUD comes up (the intro's length varies), frozen while a solo race is paused (the music is), and the destruction /
--    checkpoint test only runs in solo (SP_Is* may keep the career's answer in LAN: the plugin stayed out all race).
--  - 0.3.6 (2026-12-07, pack 1.2.2 check): bounded logs: musicctl.log holds this session (5000 lines at most), the
--    previous one goes to musicctl.old.log at load; MUSICCTL_BODY keeps its last 20000 characters; a logging error
--    never stops the music (log is protected). Uninstall removes both logs.
--  - 0.3.7 (2026-12-14, Blur_test check A2/A3: tracks cut about half-way, more after a pause or with the game in the
--    background): the clock counted 1/60 s per frame when the game passes no usable frame time, so it ran twice as
--    fast at 120 frames/s (AMAX fps plugin: 60 in a race, 120 elsewhere, pause and background included). The clock is
--    now real time (os.clock, checked against os.time; frame times only if it is missing or wrong). The pause screen
--    freezes the track's timers out of LAN, whatever IsGamePaused says (it did not freeze them: the track ended 6 s
--    after a pause). Diagnostics in the log (read in memory by read_luamarks.py when the file cannot be written): Lua
--    libraries and the log file's error at load, frames per minute and the frame time passed, pause / mode / IsGamePaused
--    at each screen of a race.
--  - 0.3.8 (2026-12-14, review of 0.37 before install): the game's Lua has no os library (Blur.exe: base, string,
--    table, math, debug; AMAX opens package and string only), so os.clock was nil and 0.37 fell back to 1/60 per
--    frame: the same fault. The os library of AMAX's lua5.1.dll is opened through package.loadlib (as railgun.lua does
--    with its dll), once, at the first frame or race start (never at load), and kept local: the global os stays as it was. Its clock
--    is the C runtime's clock(): wall time since the game started (msvcrt, ms), checked against os.time after 30 s.
--    Without it the clock counts 1/120 s per frame (the fps plugin's highest cap): it can run slow, never fast.
--    Diagnostics: every 15 s of a race, real time (os.time), plugin time, frames, IsGamePaused and the pause screen;
--    each IsGamePaused change; frame gaps over 0.5 s (game held: loading, background...). The session's random
--    start uses os.time (it was always seed 0).
-- Two rules learnt the hard way: never create at load time a table a hook fills (AMAX's lua5.1.dll and the game's
-- own Lua are two Lua copies: crash), and keep a gadget's z when moving it.
local M = {
	info = {
		name = "MusicCtl",
		description = "Race music: next track key (L3 x2, ç / à) and a now-playing banner",
		version = 0.38,
	},
}

local TRACKS = {}                         -- filled by make_music.write_titles: { {title hash, seconds, info hashes...}, ... }

local NEXT_MSG = "LeftThumb"              -- UIEnums.Message of L3 (R3 = RightThumb; the d-pad is used by the game)
local NEXT_KEY1, NEXT_KEY2 = "CMN_9", "CMN_0"
local NEXT_PAD1, NEXT_PAD2 = "CMN_KEYS_NUMPAD_9", "CMN_KEYS_NUMPAD_0"   -- Blur Map Builder: the number pad's 9 / 0 too
local PAUSE_KEY, PAUSE_PAD = "CMN_8", "CMN_KEYS_NUMPAD_8"               -- Blur Map Builder: music off / on (8, top row or number pad)
local SFX_NEXT = "MotorMashCount"         -- its ingameui.baf wave is our next-track sound (make_music.music_key_sounds)
local COOLDOWN = 2.0                      -- s between two skips
local DOUBLE_PRESS = 0.5                  -- s: L3 twice within this = next
local SWITCH_TIME = 0.75                  -- s between music_type 0 and p + 2 (> the graph's 0.5 s gate delay)
local SKIP_START = 1.5                    -- s from a skip to the new track's start (switch 0.75 + RaceStartDelay 0.5)

-- banner (player's design and placement, 2026-11-13; HUD units, parent HUD.ViewportId3d)
local POS_X, POS_Y = -4.5, 8.0
local TEXT_DX, TEXT_DY = 1.0, -0.5
local TEXT_SCALE = 1.25
local INFO_SCALE, INFO_LINES, LINE_DY = 0.85, 2, 1.6   -- info lines under the title (artist, album)
-- light streak across the screen (player's pick, 2026-11-13): the fan-demand win swirl (shp_FanSwirlWin, 854 x 482,
-- texture light_paint_02, green Support_0), cloned, recoloured to the blue of "Position" (Main_1 = 12 125 253) and
-- played with its own timeline (fan_demand_win_on: texture scroll 0.5-3 s, fade in and out) when the banner shows
local SWIRL, SWIRL_COLOUR, SWIRL_TL = true, "!255 12 125 253", "fan_demand_win_on"
local SWIRL_LEN = 3.2                            -- s: the swirl timeline (fade out ends at 3.125 s)
local SW_X, SW_Y, SW_SCALE = -44.0, 124.0, 1.2   -- streak offset from its default place and scale: placed by the player
                                                -- with live keys (2026-11-13): along the banner, bottom-left
local MID_MIN = 0.2                             -- backing middle piece height with no info line (HUD units)
local WIDTH_K, WIDTH_PAD, WIDTH_MIN = 1.0, 2.5, 6.0
local HOLD, SLIDE, SLIDE_DIST = 3.5, 0.6, 14.0
local FLICKER = { 0.0, 0.0, 0.05, 0.7, 0.10, 0.05, 0.18, 0.9, 0.22, 0.1, 0.35, 0.6, 0.40, 0.0, 0.48, 1.0, 0.53, 0.3, 0.60, 1.0 }

local in_race = false
local on_value = nil                      -- the player's Music option at race start (0 = off)
local own_music = false                   -- career destruction / checkpoint: the game's own music, the plugin stays out
local muted = false                       -- Blur Map Builder: the player turned the music off with the pause key (kept until pressed again)
local restore = nil                       -- Blur Map Builder: the player's Music option, put back at the first menu after a muted race
local suspended = false                   -- in a Shared\ screen or a popup from the pause menu (Options, Help, garage)
local shuffled = false                    -- the session's random start is drawn
local clock = 0                           -- s: real time (os.clock) since load; 1/FALLBACK_FPS per frame without it
local pause_screen = false                -- the race's pause menu is up (Ingame\Paused...): its music is frozen out of LAN
local OS = nil                            -- the os library (lua5.1.dll's, opened by us); false once out of reach
local OS_DLL = "lua5.1.dll"               -- AMAX's Lua dll, already in the process: found by name, no path
local FALLBACK_FPS = 120                  -- no real clock: s per frame = 1/120, the fps plugin's highest cap (slow, never fast)
local MAX_STEP = 5                        -- s: a longer gap between two frames is not counted (logged)
local real_last, real_ok = nil, true      -- last os.clock reading; false once os.clock is missing or proved wrong
local real_check = nil                    -- { os.clock, os.time } at the first reading: os.clock checked after 30 s
local DIAG_EVERY = 15                     -- s of plugin time between two diagnostic lines in a race
local diag = { t = 0, frames = 0, dt = nil, real0 = nil, plug0 = 0, last_frames = 0, paused = "?" }
local pending = nil                       -- { time, music_type } (created in hooks)
local last_action, last_l3, last_key = -100, -100, ""
local pos, track_start, shown = 0, nil, false   -- shuffle position playing, its start (clock), its banner shown
local wait_hud = false                    -- the race's first track: its start is set when the HUD comes up
local banner = nil
local hud_ready = false                   -- the race HUD screen is up (gadgets made under the intro sit elsewhere)
local n_log = 0
local wrapped_frame, wrapped_msg = false, false

local LOG_FILE = "amax/plugins/musicctl/musicctl.log"   -- next to the plugin (the game runs from its folder)
local OLD_FILE = "amax/plugins/musicctl/musicctl.old.log"   -- the previous session (a crash report stays readable)
local LOG_MAX = 5000                      -- lines written to the file per session (a few hundred per hour of play)
local BODY_MAX = 20000                    -- characters kept in MUSICCTL_BODY (read_luamarks.py: the last ~300 lines)

local function log_unsafe(text)
	text = string.format("%8.2f ", clock) .. tostring(text)   -- clock: s, the plugin's own (frame times)
	if n_log < LOG_MAX then
		pcall(function()                            -- a file the player can send us; nothing if io is missing
			local f = io.open(LOG_FILE, "a")
			if f then f:write(os.date("%H:%M:%S "), text, "\n") f:close() end
		end)
	end
	n_log = n_log + 1
	MUSICCTL_BODY = string.sub((MUSICCTL_BODY or "") .. "\n" .. text, -BODY_MAX)
	MUSICCTL_ALL = "MCALL#" .. n_log .. "#" .. MUSICCTL_BODY .. "#ALLEND"
end

local function log(text)                     -- a logging error never stops the music (1.2.2)
	pcall(log_unsafe, text)
end

local function log_rotate()                  -- at load: this session's log starts empty, the last one is kept as .old
	pcall(function()
		os.remove(OLD_FILE)                      -- os.rename does not replace a file on Windows
		if not os.rename(LOG_FILE, OLD_FILE) then  -- no log yet, or .old could not be removed (read-only...):
			local f = io.open(LOG_FILE, "w")      -- start the log empty anyway, so it stays bounded
			if f then f:close() end
		end
	end)
end

local function options()
	local ok, t = pcall(Amax.Options)     -- UIGlobals.OptionsTable is nil in a race
	if ok and type(t) == "table" then return t end
	return nil
end

local function set_music(v)
	local t = options()
	if not t then log("no options table") return end
	t.music_type = v
	log("music_type " .. tostring(v))
	local ok, err = pcall(Amax.UpdateAudioOptions, t)
	if not ok then log("UpdateAudioOptions failed: " .. tostring(err)) end
end

-- banner -------------------------------------------------------------------------------------------------------------
local function clone_label(parent, scale)               -- a "Position" label without its number children
	local id = UIButtons.CloneXtGadgetByName("hud_objects", "Position_Title")
	for _, child in ipairs({ "Position_Amount", "Position_AmountOf" }) do
		local c = UIButtons.FindChildByName(id, child)
		if c then UIButtons.SetActive(c, false) end
	end
	-- BottomLeft: the anchor the player's placement (-4.5, 8) was tuned with in music_probe (TopLeft put it at the top)
	UIButtons.SetParent(id, parent, UIEnums.Justify.BottomLeft)
	UIButtons.ChangeScale(id, scale, scale, 1.0)
	return id
end

local function banner_build()
	local parent = type(HUD) == "table" and type(HUD.ViewportId3d) == "table" and (HUD.ViewportId3d[1] or HUD.ViewportId3d[0])
	if not parent then return nil end
	local b = { info = {} }
	b.bg = UIButtons.CloneXtGadgetByName("hud_objects", "Pos_Backing")
	-- the backing is three hud_grad pieces (ui.json): Pos_Backing (top), its child Pos_BackingMiddle (stretchable) and
	-- that one's child Pos_BackingBottom: all three get the same width, the middle the height of the info lines (the
	-- "hole" of 2026-11-13 was the middle hidden while the bottom stayed, 12 wide)
	b.mid = UIButtons.FindChildByName(b.bg, "Pos_BackingMiddle")
	b.bottom = b.mid and UIButtons.FindChildByName(b.mid, "Pos_BackingBottom")
	log("backing pieces " .. tostring(b.bg) .. " " .. tostring(b.mid) .. " " .. tostring(b.bottom))
	UIButtons.SetParent(b.bg, parent, UIEnums.Justify.BottomLeft)
	b.txt = clone_label(parent, TEXT_SCALE)
	for i = 1, INFO_LINES do b.info[i] = clone_label(parent, INFO_SCALE) end
	local _, h = UIButtons.GetSize(b.bg)
	local _, _, z = UIButtons.GetPosition(b.bg)
	b.h, b.z, b.lines = h, z or 0.0, 0
	log("banner built: backing body " .. tostring(b.mid))
	local vp = type(HUD.ViewportId) == "table" and (HUD.ViewportId[1] or HUD.ViewportId[0])
	-- two twin streaks played in turn (player, 2026-11-14): a timeline starts by its label for every gadget that has it,
	-- so a second start of the same one would restart the streak still crossing; the fan-demand fail swirl is the
	-- same picture and animation under another label (fan_demand_fail_on). Skips 2 s apart, 3.2 s long: two suffice.
	b.swirls = {}
	if SWIRL and vp then
		for _, t in ipairs({ { "shp_FanSwirlWin", SWIRL_TL }, { "shp_FanSwirlFail", "fan_demand_fail_on" } }) do
			local ok, sw = pcall(UIButtons.CloneXtGadgetByName, "hud_objects", t[1])
			if ok and sw then
				UIButtons.SetParent(sw, vp, UIEnums.Justify.MiddleCentre)
				local sx, sy, sz = UIButtons.GetPosition(sw)
				pcall(UIButtons.ChangeColour, sw, SWIRL_COLOUR)
				b.swirls[#b.swirls + 1] = { id = sw, label = t[2], home = { sx or 0, sy or 0, sz or 0 } }
			end
			log("swirl " .. t[1] .. " " .. tostring(ok) .. " " .. tostring(sw))
		end
	end
	return b
end

local function banner_place(dx, alpha)
	UIButtons.ChangePosition(banner.bg, POS_X + dx, POS_Y, banner.z)
	UIButtons.ChangePosition(banner.txt, POS_X + dx + TEXT_DX, POS_Y + TEXT_DY, banner.z)
	UIButtons.ChangeAlpha(banner.txt, alpha)
	for i = 1, banner.lines do                            -- info lines under the title (y goes up)
		UIButtons.ChangePosition(banner.info[i], POS_X + dx + TEXT_DX, POS_Y + TEXT_DY - LINE_DY * i, banner.z)
		UIButtons.ChangeAlpha(banner.info[i], alpha)
	end
	UIButtons.ChangeAlpha(banner.bg, alpha)
	for _, piece in ipairs({ banner.bg, banner.mid, banner.bottom }) do   -- the backing draws its intensity as alpha
		pcall(UIButtons.SetAlphaIntensity, piece, alpha, alpha)
	end
end

local function banner_drop()                            -- hide every piece and forget them (a new set is built later)
	if banner then
		for _, sw in ipairs(banner.swirls or {}) do pcall(UIButtons.SetActive, sw.id, false) end
		for _, k in ipairs({ "bg", "txt" }) do
			if banner[k] then pcall(UIButtons.SetActive, banner[k], false) end
		end
		for i = 1, INFO_LINES do
			if banner.info[i] then pcall(UIButtons.SetActive, banner.info[i], false) end
		end
	end
	banner = nil
end

local function banner_hide()
	if banner and banner.t0 then
		pcall(UIButtons.SetActive, banner.bg, false)
		for _, sw in ipairs(banner.swirls or {}) do               -- both done by then (3.2 s < the banner's 4.7 s)
			pcall(UIButtons.SetActive, sw.id, false)
			sw.t0 = nil
		end
		pcall(UIButtons.SetActive, banner.txt, false)
		for i = 1, INFO_LINES do pcall(UIButtons.SetActive, banner.info[i], false) end
		banner.t0 = nil
	end
end

local function banner_show(p)                           -- true once dealt with (shown, or hidden on purpose)
	local track = TRACKS[p + 1]
	if not track or not hud_ready then log("banner waits (hud " .. tostring(hud_ready) .. ")") return false end
	local t = options()
	if t and tonumber(t.music_vol) == 0 then              -- music volume 0: no banner (player, 2026-11-20)
		banner_hide()
		return true
	end
	local ok, err = pcall(function()
		banner = banner or banner_build()
		if not banner then log("banner: no HUD viewport") return end
		UIButtons.ChangeText(banner.txt, track[1])
		local w = (UIButtons.GetStaticTextLength(banner.txt) or 0) * TEXT_SCALE
		banner.lines = 0
		for i = 1, INFO_LINES do
			local h = track[2 + i]                         -- TRACKS entry: title hash, seconds, info line hashes
			if h then
				banner.lines = i
				UIButtons.ChangeText(banner.info[i], h)
				w = math.max(w, (UIButtons.GetStaticTextLength(banner.info[i]) or 0) * INFO_SCALE)
			end
			UIButtons.SetActive(banner.info[i], h ~= nil)
		end
		w = math.max(WIDTH_MIN, w * WIDTH_K + WIDTH_PAD)
		UIButtons.ChangeSize(banner.bg, w, banner.h)
		if banner.mid then UIButtons.ChangeSize(banner.mid, w, MID_MIN + LINE_DY * banner.lines) end
		if banner.bottom then UIButtons.ChangeSize(banner.bottom, w, banner.h) end
		banner.t0 = clock
		banner_place(0, 0.0)
		UIButtons.SetActive(banner.bg, true)
		for _, sw in ipairs(banner.swirls) do               -- the game's own streak animation, in blue: a free one
			if not sw.t0 or clock - sw.t0 > SWIRL_LEN then  -- (the other may still be crossing: it ends on its own)
				sw.t0 = clock
				UIButtons.SetActive(sw.id, true)
				pcall(UIButtons.ChangePosition, sw.id, sw.home[1] + SW_X, sw.home[2] + SW_Y, sw.home[3])
				pcall(UIButtons.ChangeScale, sw.id, SW_SCALE, SW_SCALE, 1.0)
				pcall(UIButtons.TimeLineActive, sw.label, true, 0.0)
				break
			end
		end
		UIButtons.SetActive(banner.txt, true)
		log("banner: position " .. p)
	end)
	if not ok then                                       -- dead gadgets (HUD rebuilt): drop them, rebuilt next time
		log("banner failed: " .. tostring(err))
		banner = nil
	end
	return true
end

local function banner_tick()
	if not (banner and banner.t0) then return end
	local t = clock - banner.t0
	local on = FLICKER[#FLICKER - 1]
	local ok = pcall(function()
		if t < on then                                    -- a failing lamp: last key at or before t
			local a = 0.0
			for i = 1, #FLICKER - 1, 2 do
				if FLICKER[i] <= t then a = FLICKER[i + 1] end
			end
			banner_place(0, a)
		elseif t < on + HOLD then
			banner_place(0, 1.0)
		elseif t < on + HOLD + SLIDE then
			local q = (t - on - HOLD) / SLIDE
			banner_place(-SLIDE_DIST * q * q, 1.0 - q)    -- slides left, faster and faster, fading out
		else
			banner_hide()
		end
	end)
	if not ok then banner_hide() end
end

-- music --------------------------------------------------------------------------------------------------------------
local function music_on()
	return on_value ~= nil and on_value ~= 0 and #TRACKS > 0 and not own_music
end

local function solo()
	local ok, mode = pcall(Amax.GetGameMode)
	return ok and type(UIEnums) == "table" and type(UIEnums.GameMode) == "table" and mode == UIEnums.GameMode.SinglePlayer
end

local function own_music_event()                         -- career events with their own music graph (music_destruction,
	if not solo() then return nil end                    -- SP_Is* may keep the career's answer in LAN (2026-12-05)
	for _, f in ipairs({ "SP_IsDestructionRace", "SP_IsDestructionFD", "SP_IsCheckpointRace", "SP_IsCheckpointFD" }) do
		local ok, yes = pcall(Amax[f])                   -- music_checkpoint): names read in HUD.lua
		if ok and yes == true then return f end
	end
	return nil
end

local function switch_to(p, later)                              -- like a skip: 0 crosses the gate (the graph stops the track),
	pos, wait_hud = p, false                             -- then p + 2 once the value is back starts position p
	set_music(0)
	pending = { clock + SWITCH_TIME, pos + 2 }
	track_start = clock + SKIP_START
	-- later: shown once the new track starts, by the tick's path that shows each race's first title (a show made
	-- right at a track end never appeared, player 2026-12-05; a skip shows at once: the player's feedback)
	shown = not later and banner_show(pos)
end

local function next_track()
	if clock - last_action < COOLDOWN or not music_on() then
		log("next refused: " .. (music_on() and "too soon" or "music off"))   -- Blur Map Builder: 9-key check
		return
	end
	last_action = clock
	muted = false                                         -- Blur Map Builder: the next key also turns the music on again
	switch_to((pos + 1) % #TRACKS)
	pcall(function() UISystem.PlaySound(UIEnums.SoundEffect[SFX_NEXT]) end)
	log("next: position " .. pos)
end

-- Blur Map Builder: the pause key. The graph can't hold a track, only stop it: off = music_type 0 (the gate stops the track),
-- on = the same track again from its start. Only in a race, never for the career's own music
local function toggle_music()
	if clock - last_action < COOLDOWN or not music_on() or wait_hud then
		log("pause key refused: " .. (music_on() and "too soon" or "music off"))
		return
	end
	last_action = clock
	muted = not muted
	if muted then
		pending, track_start = nil, nil
		banner_hide()
		set_music(0)
	else
		switch_to(pos)
	end
	log("pause key: music " .. (muted and "off" or "on"))
end

local function catch_up()                                -- tracks the graph chained by itself while MusicType was 1
	while clock - track_start >= TRACKS[pos + 1][2] do
		track_start = track_start + TRACKS[pos + 1][2]
		pos = (pos + 1) % #TRACKS
	end
end

local function race_start()
	suspended = false
	if restore ~= nil then set_music(restore) restore = nil end   -- Blur Map Builder: a race right after a muted one
	local t = options()
	on_value = t and t.music_type or nil
	if on_value ~= nil and on_value >= 2 then on_value = 1 end   -- a value of ours left by a crash
	shown = false                                        -- the title in play is shown once the HUD is up
	own_music = false
	if on_value == nil or on_value == 0 or #TRACKS == 0 then log("race, music off or no track list") return end
	local event = own_music_event()
	if event then
		-- the game plays its own music here; a value of ours would start the playlist on top of it (player,
		-- 2026-11-20): leave the option alone, and start a known track at the next race
		own_music, track_start = true, nil
		log("race, " .. event .. ": the game's own music")
		return
	end
	-- the game stopped the previous race's track (StopIngameMusic, results / loading screens): always a new one
	if shuffled then
		pos = (pos + 1) % #TRACKS                        -- the order goes on
	else
		-- OS is looked for before race_start (first frame, or GoScreen's os_time() just before this call); without
		-- it, the plugin's own time (it varies with the time spent in the menus) rather than a fixed seed
		local ok, sec = pcall(function() return OS and OS.time() end)
		math.randomseed(ok and type(sec) == "number" and sec or math.floor(clock * 1000) % 2147483647)
		pos = math.random(0, #TRACKS - 1)
		shuffled = true
	end
	-- 0 now (crossing the gate stops a track still playing: a restart), the track itself when the HUD comes up, like
	-- a skip. The forced start (FORCE + p: stop then play in one script) gave silence over a track still playing
	-- (player, 2026-12-05: a restarted race stayed silent until our next track change)
	set_music(0)
	track_start, wait_hud = nil, true
	log("race, start position " .. pos .. " of " .. #TRACKS)
end

-- pause -> Options / Help / garage (Shared\...) or a popup (Popups\...): still the race. Before 0.5 these screens ended the race and the HUD
-- started a new one (a forced start mid-race does nothing: lost track). The option goes back to the player's value
-- (the Options screen shows it), the graph chains by itself meanwhile, and the race resumes on the HUD.
local function suspend()
	suspended, hud_ready = true, false
	banner_drop()
	-- ponytail: a skip half-way (0 sent, p + 2 pending) is resolved by the graph's own path (MusicType 1)
	pending = nil
	if music_on() then set_music(on_value) end
	log("race suspended (" .. tostring(pos) .. ")")
end

local function resume()
	suspended, shown = false, false
	local t = options()
	on_value = t and t.music_type or on_value            -- the player may have changed it in Options
	if on_value ~= nil and on_value >= 2 then on_value = 1 end
	if music_on() and track_start then
		catch_up()
		set_music(pos + 2)                               -- 1 -> p + 2: no gate crossing
	elseif music_on() and muted then
		set_music(0)                                     -- Blur Map Builder: still off
	end
	log("race resumed at position " .. pos)
end

local function race_end()
	pending, suspended = nil, false
	banner_hide()
	if muted and music_on() then
		restore = on_value                               -- Blur Map Builder: 0 -> 1 now would start a song: at the first menu
	elseif on_value ~= nil and not own_music then
		set_music(on_value)                              -- ours -> 1: no gate crossing, the music goes on
	end
	track_start, wait_hud = nil, false                   -- the game stops the race music after the race
	log("race over (position " .. pos .. ")")
end

local function get_os()                                  -- the os library, or false: looked for once
	if OS ~= nil then return OS end
	OS = false
	if type(os) == "table" and type(os.clock) == "function" and type(os.time) == "function" then
		OS = os
		log("time: os library present in the game's Lua")
		return OS
	end
	if not (type(package) == "table" and type(package.loadlib) == "function") then
		log("time: no package.loadlib, no real clock: 1/" .. FALLBACK_FPS .. " s per frame")
		return OS
	end
	local before = os                                     -- luaopen_os sets the global os: put it back after
	local ok, t = pcall(function()
		local open, err = package.loadlib(OS_DLL, "luaopen_os")
		if not open then error(tostring(err)) end
		return open()
	end)
	os = before
	if ok and type(t) == "table" and type(t.clock) == "function" and type(t.time) == "function" then
		OS = t
		log("time: os library of " .. OS_DLL .. " opened (clock, time)")
	else
		log("time: os library of " .. OS_DLL .. " not reached (" .. tostring(t) .. "): 1/" .. FALLBACK_FPS
			.. " s per frame")
	end
	return OS
end

local function os_time()                                 -- whole seconds of wall time, nil without the library
	if not get_os() then return nil end
	local ok, sec = pcall(OS.time)
	if ok and type(sec) == "number" then return sec end
	return nil
end

local function real_step()                               -- s since the last frame by os.clock (wall time with the
	if not real_ok or not get_os() then return nil end   -- C runtime: msvcrt clock()), nil if it cannot be used
	local ok, now = pcall(OS.clock)
	if not ok or type(now) ~= "number" then
		real_ok = false
		log("time: os.clock failed (" .. tostring(now) .. "): 1/" .. FALLBACK_FPS .. " s per frame")
		return nil
	end
	local sec = os_time()
	if not real_check then
		real_check = { now, sec }
	elseif real_check[2] and sec and sec - real_check[2] >= 30 then
		local ratio = (now - real_check[1]) / (sec - real_check[2])   -- ~1 if os.clock is wall time (CPU time: less)
		log(string.format("time: os.clock / os.time = %.2f", ratio))
		if ratio < 0.8 or ratio > 1.25 then
			real_ok = false
			log("time: os.clock is not real time here: 1/" .. FALLBACK_FPS .. " s per frame")
			return nil
		end
		real_check[2] = nil                              -- checked once
	end
	local d = real_last and now - real_last or 0
	real_last = now
	if d < 0 or d >= MAX_STEP then                       -- clock set back, or the game held (loading...): not counted
		log(string.format("time: gap of %.2f s not counted", d))
		return 0
	end
	if d > 0.5 and in_race then log(string.format("time: frame gap %.2f s", d)) end
	return d
end

local function is_lan()
	local ok, mode = pcall(Amax.GetGameMode)
	return ok and type(UIEnums) == "table" and type(UIEnums.GameMode) == "table" and mode == UIEnums.GameMode.Multiplayer
end

local function tick(dt)
	-- real time (0.38: os.clock of lua5.1.dll's os library). Counting frames at 1/60 ran twice too fast at 120
	-- frames/s (0.36); without a real clock, 1/FALLBACK_FPS per frame: slow if the game runs below it, never fast.
	-- The frame time the game passes (nil in A3) is only logged
	local raw = dt
	local step = real_step()
	if not step then step = 1 / FALLBACK_FPS end
	clock = clock + step
	if not in_race then return end
	local ok, paused = pcall(Amax.IsGamePaused)
	local p = ok and tostring(paused) or "error"
	diag.frames, diag.dt = diag.frames + 1, raw
	if p ~= diag.paused then                             -- each change of IsGamePaused, right away
		log("IsGamePaused " .. diag.paused .. " -> " .. p .. " (pause screen " .. tostring(pause_screen) .. ")")
		diag.paused = p
	end
	if clock - diag.t >= DIAG_EVERY then                 -- real time / plugin time / frames, whatever the situation
		local sec = os_time()
		log(string.format("diag real %s plugin %.1f frames %d (last %.0f s: %d) paused %s pause screen %s track %s"
			.. " dt %s", sec and diag.real0 and tostring(sec - diag.real0) or "?", clock - diag.plug0,
			diag.frames, clock - diag.t, diag.frames - diag.last_frames, p, tostring(pause_screen),
			track_start and string.format("%.1f/%d", clock - track_start, TRACKS[pos + 1][2]) or "-", tostring(raw)))
		diag.t, diag.last_frames = clock, diag.frames
	end
	-- a solo pause freezes the music (player, 2026-12-05): our timers too, or the track is cut early. The pause screen
	-- counts even if IsGamePaused says no (2026-12-14: the timers ran on); in LAN the race and the music go on
	if (pause_screen and not is_lan()) or (ok and paused == true and solo()) then
		if track_start then track_start = track_start + step end
		if pending then pending[1] = pending[1] + step end
	end
	if suspended then return end
	if pending and clock >= pending[1] then
		local v = pending[2]
		pending = nil
		set_music(v)
	end
	if track_start and music_on() and clock >= track_start then
		if not shown and hud_ready then                   -- the track has started and the HUD is up
			shown = banner_show(pos)
		end
		if not pending and clock - track_start >= TRACKS[pos + 1][2] then
			switch_to((pos + 1) % #TRACKS, true)          -- its end by our clock: we start the next one ourselves
			log("track end: position " .. pos)
		end
	end
	banner_tick()
	if UIButtons and UIButtons.GetKeyInput then
		local ok, key = pcall(UIButtons.GetKeyInput)
		key = ok and tostring(key or "") or ""
		if key ~= last_key then                           -- a held key keeps its value: new keys only
			last_key = key
			if key ~= "" then log("key " .. key) end         -- Blur Map Builder: which key names the game reports (9-key check)
			if key == NEXT_KEY1 or key == NEXT_KEY2 or key == NEXT_PAD1 or key == NEXT_PAD2 then next_track() end
			if key == PAUSE_KEY or key == PAUSE_PAD then toggle_music() end   -- Blur Map Builder
		end
	end
end

local function on_message(msg)
	if not in_race then return end
	local flow = UIEnums.GameFlowMessage
	if msg == flow.OutroStarted or msg == flow.QuitRace or msg == flow.RaceFailed then
		in_race, pause_screen = false, false
		race_end()
		return
	end
	if msg == UIEnums.Message[NEXT_MSG] then
		if clock - last_l3 <= DOUBLE_PRESS then           -- double press: a single one is too easy to make by mistake
			last_l3 = -100
			next_track()
		else
			last_l3 = clock
		end
	end
end

local function wrap()
	if not wrapped_frame and type(FrameUpdate_Wrapper) == "function" then
		wrapped_frame = true
		local org = FrameUpdate_Wrapper
		FrameUpdate_Wrapper = function(...)
			local r = org(...)
			pcall(tick, ...)                              -- FrameUpdate_Wrapper(delta): GuiBank.lua uses it as seconds
			return r
		end
	end
	if not wrapped_msg and type(MessageUpdate_Wrapper) == "function" then
		wrapped_msg = true
		local org = MessageUpdate_Wrapper
		MessageUpdate_Wrapper = function(msg, ...)
			pcall(on_message, msg)
			return org(msg, ...)
		end
	end
end

function M.GoScreen(screen, context)
	wrap()
	-- a screen in a context of its own (SpWrecked: HUD.lua opens it with UIEnums.Context.SpWrecked) sits over the HUD,
	-- which stays: nothing to do. Seen as leaving the HUD, the banner never came back after a wreck (player, 2026-11-20)
	local ctx = type(UIEnums) == "table" and UIEnums.Context
	if context ~= nil and type(ctx) == "table" and context ~= ctx.Main then return end
	local s = string.lower(tostring(screen))
	local ingame = string.sub(s, 1, 7) == "ingame\\"     -- HUD, pause, wrecked...: all part of the race
	local start = s == "ingame\\introrace.lua" or s == "ingame\\hud.lua"
	if ingame then pause_screen = string.find(s, "paus", 8, true) ~= nil end   -- Ingame\Paused.lua (and any MP twin)
	if in_race then
		local okp, gp = pcall(Amax.IsGamePaused)
		local okm, gm = pcall(Amax.GetGameMode)
		log("screen " .. s .. (context ~= nil and (" ctx " .. tostring(context)) or "")
			.. " (pause " .. tostring(pause_screen) .. ", IsGamePaused " .. tostring(okp and gp) .. ", mode "
			.. tostring(okm and gm) .. ")")
	end
	-- Options, Help, garage, popups (quit?): reached from the pause menu too, the race is not over
	local shared = string.sub(s, 1, 7) == "shared\\" or string.sub(s, 1, 7) == "popups\\"
	if start and not in_race then
		banner_hide()
		banner = nil
		in_race, hud_ready, pause_screen = true, false, false
		diag.t, diag.frames, diag.last_frames = clock, 0, 0
		diag.real0, diag.plug0, diag.paused = os_time(), clock, "?"
		race_start()                                      -- at the intro if possible: before RaceStartScript runs
	elseif shared and in_race then
		if not suspended then suspend() end
	elseif not ingame and in_race then
		in_race, hud_ready, pause_screen = false, false, false
		race_end()
	end
	if ingame and in_race and suspended then resume() end   -- back to the pause menu or the HUD
	if s == "ingame\\hud.lua" and in_race and not hud_ready then
		banner_drop()                                     -- built under the race HUD only: under the intro's view it
		hud_ready = true                                  -- sat top-left, off-screen (2026-11-13)
		if wait_hud then                                  -- the countdown: the race's first track, started like a skip
			if muted then wait_hud = false                -- Blur Map Builder: the music stays off (race_start sent 0)
			else switch_to(pos, true) end
		end
	elseif ingame and in_race and hud_ready and s ~= "ingame\\hud.lua" then
		banner_drop()                                     -- pause / options: back in the race the HUD is rebuilt and
		hud_ready = false                                 -- our old gadgets were dead (banner gone for good, 2026-11-13)
	elseif not ingame then
		if restore ~= nil then set_music(restore) restore = nil end   -- Blur Map Builder: after a muted race
		local t = options()                               -- menus: never leave a value of ours in the options
		if t and t.music_type ~= nil and t.music_type >= 2 then set_music(1) end
	end
end

M.PushScreen = M.GoScreen

function M.init()
	log_rotate()
	log("---- musicctl " .. M.info.version .. " loaded, " .. #TRACKS .. " tracks")
	pcall(function()                                     -- why the log file may be missing (2026-12-14: never written)
		local f, err = nil, "io.open missing"
		if type(io) == "table" and type(io.open) == "function" then f, err = io.open(LOG_FILE, "a") end
		if f then f:close() err = "ok" end
		log("lua: io " .. type(io) .. ", os " .. type(os) .. ", package.loadlib " .. type(package and package.loadlib)
			.. "; log file: " .. tostring(err))
	end)
	return true
end

return M
