// The sounds of the Sounds sub-tab as something to listen to: the placed sound (an entry of audio.bin) -> its entity -> its .dat ->
// datbanklists.wbl -> the ENV_*.baf bank in root_streaming.pak (stored uncompressed). The game's own script decides which of the bank's
// sounds plays and when; the preview plays one of them as it is, so it is only a rough idea of what the game does.
namespace Bmb.Core;

public static class AmbSound
{
    public sealed record Info(string Bank, List<(string Name, double Seconds)> Waves);

    static readonly Dictionary<string, SoundBank?> _banks = new();
    static readonly object _lock = new();

    static SoundBank? Bank(string id)
    {
        lock (_lock)
        {
            if (_banks.TryGetValue(id, out var hit)) return hit;
            SoundBank? bank = null;
            try
            {
                var it = Emitters.Sound(id);
                if (it != null)
                {
                    using var root = new Pak(Paths.RootOriginal);
                    string? bn = CarSoundPreview.AmbBankName(it.Uid, root);
                    if (bn != null)
                    {
                        string sp = Path.Combine(Paths.Game, "cache", "root_streaming.pak");
                        byte[]? d = null;
                        if (File.Exists(sp))
                        {
                            using var st = new Pak(sp);
                            var e = st.Find("\\" + bn.ToLowerInvariant());
                            if (e != null) d = e.ZSize == e.Size ? st.Stored(e).ToArray() : st.Read(e);
                        }
                        d ??= root.Read("\\audio\\" + bn.ToLowerInvariant());
                        if (d != null) bank = SoundBank.Read(d);
                    }
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or ArgumentException or IndexOutOfRangeException or KeyNotFoundException) { }
            return _banks[id] = bank;
        }
    }

    /// the sounds in the bank of a placed sound (null if the game files are not there or the chain is not found)
    public static Info? Of(string? id)
    {
        if (id == null) return null;
        var b = Bank(id);
        if (b == null || b.Waves.Count == 0) return null;
        return new Info(b.Name, b.Waves.Select(w => (w.Name, w.Samples / (double)Math.Max(1, w.Rate))).ToList());
    }

    /// a 16-bit mono WAV of one sound of the bank (at most maxSeconds long, faded out at the end if cut); null if it can't be read
    public static byte[]? Wav(string? id, int index, double maxSeconds = 20)
    {
        if (id == null) return null;
        var b = Bank(id);
        if (b == null || index < 0 || index >= b.Waves.Count) return null;
        var w = b.Waves[index];
        var s = b.Decode(w);
        if (s == null || s.Length == 0) return null;
        int rate = w.Rate > 0 ? w.Rate : 48000;
        int n = Math.Min(s.Length, (int)(maxSeconds * rate));
        var x = new float[n]; Array.Copy(s, x, n);
        if (n < s.Length) { int f = Math.Min(n, rate / 3); for (int i = 0; i < f; i++) x[n - 1 - i] *= i / (float)f; }
        float peak = 0; foreach (var v in x) peak = Math.Max(peak, Math.Abs(v));
        if (peak > 0) { float g = 0.8f / peak; for (int i = 0; i < n; i++) x[i] *= g; }
        return OwnSound.Wav16(x, rate);
    }
}
