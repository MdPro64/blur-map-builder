// Photo Mode with a free camera (Game tweaks > Photo mode). The game's photo camera (pause menu > Photo mode) stops at a range, a height and
// at walls; its limits are plain numbers of the running game, so this lifts them while the Map Builder is open:
//   the "Camera2.PhotoCamera2" debug numbers (range, height, move speed, up / down speed, camera size, push-out passes) and the
//   2-byte jump that keeps the old spot when no ground is under the camera. Nothing is written to a game file: the numbers are put
//   in the running game's memory, and are the game's own again at its next start.
// The addresses are those of Blur.exe / Blur REBORN.exe (image base 0x400000); the same as the Cinematic tool uses.
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Bmb.Core;

public static class PhotoCam
{
    const uint AccessRw = 0x0008 | 0x0010 | 0x0020 | 0x0400;     // VM_OPERATION | VM_READ | VM_WRITE | QUERY_INFORMATION
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int read);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, int size, out int written);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualProtectEx(IntPtr h, IntPtr addr, int size, uint prot, out uint old);

    // debug number objects: the value lives 0x24 after the object's address
    static readonly (int Addr, float Old, float New)[] Floats =
    {
        (0x111BAB0, 10f, 2000f),      // RangeRadius
        (0x111B938, 4f, 200f),        // HeightLimit
        (0x111B8C8, 12f, 30f),        // MoveSpeed
        (0x111B900, 4f, 15f),         // VerticalSpeed
        (0x111BB48, 0.5f, 0.01f),     // CameraRadius
    };
    const int SolverCount = 0x111B998, SolverOld = 30, GroundCheck = 0x411A7F;
    static readonly HashSet<int> Done = new();
    static readonly string[] Names = { "Blur", "Blur REBORN", "Blur_mod" };

    /// the running games in this game folder
    static IEnumerable<Process> Games(string gameDir)
    {
        foreach (var name in Names)
            foreach (var p in Process.GetProcessesByName(name))
            {
                string? f = null;
                try { f = p.MainModule?.FileName; } catch (Exception) { }
                if (f != null && f.StartsWith(gameDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) yield return p;
                else p.Dispose();
            }
    }

    static bool Read(IntPtr h, int addr, byte[] buf) => ReadProcessMemory(h, (IntPtr)addr, buf, buf.Length, out int n) && n == buf.Length;
    static bool Write(IntPtr h, int addr, byte[] buf) => WriteProcessMemory(h, (IntPtr)addr, buf, buf.Length, out int n) && n == buf.Length;

    /// one pass over the running games of the folder: returns a message when a game's limits were just lifted (else null)
    public static string? Poll(string gameDir)
    {
        string? say = null;
        foreach (var p in Games(gameDir))
        {
            using (p)
            {
                var h = OpenProcess(AccessRw, false, p.Id);
                if (h == IntPtr.Zero) continue;
                try
                {
                    var f4 = new byte[4];
                    // the debug numbers exist only after the game has started its camera code; the move speed still at the game's own value = ours to change
                    if (!Read(h, Floats[2].Addr + 0x24, f4)) continue;
                    float speed = BitConverter.ToSingle(f4, 0);
                    if (Math.Abs(speed - Floats[2].Old) > 1e-4) continue;           // already ours (or not the game we know)
                    var ground = new byte[2];
                    if (!Read(h, GroundCheck, ground)) continue;
                    bool known = ground[0] == 0x72 && ground[1] == 0x21;
                    if (!known && !(ground[0] == 0x90 && ground[1] == 0x90)) continue;   // another build of the game: do nothing
                    foreach (var (a, _, v) in Floats) Write(h, a + 0x24, BitConverter.GetBytes(v));
                    Write(h, SolverCount + 0x24, BitConverter.GetBytes(0));
                    if (known && VirtualProtectEx(h, (IntPtr)GroundCheck, 2, 0x40, out uint old))
                    {
                        Write(h, GroundCheck, new byte[] { 0x90, 0x90 });
                        VirtualProtectEx(h, (IntPtr)GroundCheck, 2, old, out _);
                    }
                    if (Done.Add(p.Id)) say = "Photo mode: the free camera is on for the running game (pause > Photo mode)";
                }
                finally { CloseHandle(h); }
            }
        }
        return say;
    }
}
