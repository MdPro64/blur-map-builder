// Sounds and particle effects placed on a map (the 3D tab's Sounds and Particles sub-tabs).
// Only things the game itself uses in its own cities: an AudioActor (a sound the game knows, by its AudioEntityProxy uid)
// and an EffectGenerator (a SpecialFX of dynamiceffects.bin: smoke, fire, sparks, water ...). Fixed in place, or attached to a
// moving object the way the game attaches the train sounds (AttacherMovementComponent). world.json, in a map:
//   "sounds": [{"id": "crowd_m", "x": .., "y": .., "z": .., "link": "obj:3"}]
//   "fx":     [{"id": "fire", "x": .., "y": .., "z": .., "link": "obj:3", "start": "race"|"trigger",
//               "trigger": {"x": .., "y": .., "z": .., "w": 40, "h": 20, "d": 40}}]
// x, y, z = where it is when its object stands at its placed spot ("rest"); a linked one keeps that distance and turn while the object moves.
// A linked one is measured from its object: lx, ly, lz = its place in the object's frame, rot = its turn from the object (degrees); x, y, z and
// wrot are worked out from them by the app (View3D.EmSync) for the build. An unlinked effect has rot = its own turn (degrees, 0 = +Z).
namespace Bmb.Core;

public sealed record EmitterItem(string Id, string Name, string Group, uint Uid, double T2 = 1.0);

public static class Emitters
{
    public static readonly EmitterItem[] Sounds =
    {
        new("crowd_s", "Small crowd", "Crowds", 0x5526BBF3), new("crowd_m", "Medium crowd", "Crowds", 0x2B6AB5B6), new("crowd_l", "Large crowd", "Crowds", 0x582CC295),
        new("party", "Party music", "Music", 0x983D0B7C), new("funfair", "Funfair", "Music", 0xF6CD34AD),
        new("flare", "Road flare hiss", "Fire and sparks", 0xADF7AEE0), new("flame", "Flames", "Fire and sparks", 0x4A239485),
        new("sparks", "Sparks", "Fire and sparks", 0xA34082E5), new("arc", "Electric arc", "Fire and sparks", 0xFE2D1EA9),
        new("neon", "Neon sign buzz", "Machines", 0x4FC8972D), new("oil", "Oil derrick", "Machines", 0x520E332E), new("crane", "Crane", "Machines", 0x1CC2FF02),
        new("docks", "Docks at work", "Machines", 0x548B3B5B), new("floodgate", "Floodgate", "Machines", 0x19C933F5), new("cafe", "Cafe sign", "Machines", 0xAAD23133),
        new("heli", "Helicopter", "Vehicles", 0x66A0943B), new("plane", "Plane", "Vehicles", 0x0633B588), new("train", "Train engine", "Vehicles", 0x5A1F07B9),
        new("subway", "Subway train", "Vehicles", 0xC62BD40B), new("police", "Police car", "Vehicles", 0xF5E58F87), new("truck", "Truck cab", "Vehicles", 0x1DF76376),
        new("trucks", "Trucks passing", "Vehicles", 0x4A1F4BD6), new("traffic", "Traffic", "Vehicles", 0xBE84B28A), new("highway", "Highway", "Vehicles", 0x081BD4AF),
        new("boathorn", "Boat horn", "Vehicles", 0xE4715A71),
        new("birds", "Birds", "Nature", 0x50E5E8CD), new("cicadas", "Cicadas", "Nature", 0xC3F9834B),
        new("bell", "Church bell", "Town", 0x4DB9060D), new("siren", "Siren", "Town", 0x3EE46070), new("crossing", "Level crossing bell", "Town", 0xE7DF9E46),
    };

    public static readonly EmitterItem[] Fx =
    {
        new("fire", "Fire", "Fire and smoke", 0x74B4EB98, 2.0), new("flames", "Flames (big)", "Fire and smoke", 0xFFCD8100, 10.0), new("lantern", "Flames (lantern)", "Fire and smoke", 0x97D5FBC3),
        new("smoke_dark", "Dark smoke", "Fire and smoke", 0x511259ED), new("smoke_light", "Light smoke", "Fire and smoke", 0xB860A293, 2.0),
        new("smoke_dark2", "Dark smoke (thin)", "Fire and smoke", 0xABF51122), new("smoke_light2", "Light smoke (thin)", "Fire and smoke", 0xDEB0D84C),
        new("smoke_red", "Red smoke", "Fire and smoke", 0x38D5B8CA), new("flare", "Hand flare", "Fire and smoke", 0x645E8C9E, 2.0),
        new("factory", "Factory smoke", "Fire and smoke", 0x46C2C0BF), new("pollution", "City haze", "Fire and smoke", 0x50445DA6),
        new("sparks", "Sparks", "Sparks and light", 0xE34F796B), new("welding", "Welding sparks", "Sparks and light", 0x6CC26D28, 2.0), new("flash", "Electric flash", "Sparks and light", 0xDFC9F5CE),
        new("fireworks1", "Fireworks (launcher 1)", "Sparks and light", 0x70820E97), new("fireworks3", "Fireworks (launcher 3)", "Sparks and light", 0xEC94ABBF),
        new("steam_vent", "Steam vent", "Steam and dust", 0x875CCE84), new("steam_small", "Small steam", "Steam and dust", 0x6FE02CFE, 2.0), new("steam_street", "Street steam", "Steam and dust", 0x09727588),
        new("dust", "Dust cloud", "Steam and dust", 0x73D75BF6, 10.0), new("dust_docks", "Dust (docks)", "Steam and dust", 0xE4C32C2C), new("mist", "Rolling mist", "Steam and dust", 0x68517F61),
        new("smog", "Smog", "Steam and dust", 0x527B7E20), new("heli_dust", "Helicopter dust", "Steam and dust", 0xF16124F1),
        new("fountain", "Fountain", "Water", 0xB78E3C6F), new("spray_boat", "Boat spray", "Water", 0x732B31F6), new("splash", "River splashes", "Water", 0x1E6B5A59),
        new("floodgate", "Floodgate spray", "Water", 0x5119CACC),
        new("leaves", "Blowing leaves", "Wind", 0xA2F91DBC), new("litter", "Blowing litter", "Wind", 0xB80119F4),
    };

    public static EmitterItem? Sound(string? id) => Sounds.FirstOrDefault(s => s.Id == id);
    public static EmitterItem? FxItem(string? id) => Fx.FirstOrDefault(s => s.Id == id);
    public static EmitterItem[] Of(string kind) => kind == "sound" ? Sounds : Fx;
    public static string Key(string kind) => kind == "sound" ? "sounds" : "fx";

    public static List<JObj> List(JObj? map, string kind) => map == null ? new() : map.Objs(Key(kind)).ToList();
    public static bool Any(JObj? map) => map != null && (map.Arr("sounds")?.Count > 0 || map.Arr("fx")?.Count > 0);

    /// the uids the actor pack has to know (AudioEntityProxy / SpecialFX) for these emitters
    public static IEnumerable<(uint Uid, string Type)> Uids(JObj? map)
    {
        foreach (var e in List(map, "sound")) if (Sound(e.Str("id")) is { } s) yield return (EmitterSound.ProxyUid(e, s.Uid), "AudioEntityProxy");
        foreach (var e in List(map, "fx")) if (FxItem(e.Str("id")) is { } s) yield return (s.Uid, "SpecialFX");
    }
}
