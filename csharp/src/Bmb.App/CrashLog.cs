// Crash reports. Whatever stops the program leaves a file crash_*.txt in "Blur Map Builder\logs":
//   an error in the window (the program goes on), an error while starting or in background work (it closes), and a hard stop no program can catch
//   itself (graphics driver, frozen and closed): Windows keeps a record of those, which the next start turns into a report.
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Text;
using System.Text.RegularExpressions;
using Bmb.Core;

namespace Bmb.App;

static class CrashLog
{
    static readonly object _lock = new();
    static readonly Queue<string> _steps = new();
    static readonly HashSet<string> _seen = new();
    static readonly DateTime _started = DateTime.Now;
    static string? _running; static string _last = ""; static bool _showing, _closing;
    static readonly Exception?[] _thrown = new Exception?[16]; static int _throws;
    const int MaxFiles = 20;          // in one run: an error in the drawing would come back with every picture

    static bool Quiet => Environment.GetEnvironmentVariable("BMB_TEST") != null;

    /// first thing in Main: from here on nothing goes by unseen
    public static void Install()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => InWindow(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Fatal(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "unknown error"));
        // Windows Forms hands over only the innermost error: the last ones thrown are kept to find the whole one
        AppDomain.CurrentDomain.FirstChanceException += (_, e) => _thrown[(uint)Interlocked.Increment(ref _throws) % (uint)_thrown.Length] = e.Exception;
        // background work nobody waited for: the program is fine, but it is worth a file
        TaskScheduler.UnobservedTaskException += (_, e) => { e.SetObserved(); Save("background work", e.Exception); };
    }

    /// what the player did last (kept in memory; disk = also in the file the next start reads after a hard stop)
    public static void Step(string s, bool disk = false)
    {
        lock (_lock)
        {
            if (string.IsNullOrWhiteSpace(s)) return;
            // a drag says the same with new numbers at every move: only its last message counts
            string kind = Regex.Replace(s, @"[-+]?[\d.,]+", "#");
            if (kind == _last && _steps.Count > 0) { var keep = _steps.Take(_steps.Count - 1).ToList(); _steps.Clear(); foreach (var k in keep) _steps.Enqueue(k); }
            _last = kind;
            _steps.Enqueue($"{DateTime.Now:HH:mm:ss}  {(s.Length > 200 ? s[..200] : s).ReplaceLineEndings(" ")}");
            while (_steps.Count > 25) _steps.Dequeue();
            if (disk) WriteRunning();
        }
    }

    // ---- the reports ---------------------------------------------------------------------------------------------
    static void InWindow(Exception e)
    {
        string? name = Save("in the window (the program went on)", e);
        if (name == null || Quiet || _showing) return;
        _showing = true;
        try
        {
            if (MessageBox.Show($"Sorry, the map builder hit an error.\n\nA report was saved:\n{name}\n\nPlease send that file to {UiText.Discord} on Discord. Your maps are safe (auto-save).\n\nOpen the folder with the report?",
                "Blur Map Builder - something went wrong", MessageBoxButtons.YesNo, MessageBoxIcon.Error) == DialogResult.Yes) Open(name);
        }
        catch (Exception) { }
        finally { _showing = false; }
    }

    static void Fatal(Exception e)
    {
        if (_closing) return; _closing = true;
        string? name = Save("the program had to close", e);
        Stopped();
        if (Quiet) return;
        // the plain Windows box: the program's own may be what broke
        try
        {
            System.Windows.Forms.MessageBox.Show(Lang.T(name == null ? $"Sorry, the map builder has to close.\n\n{e.Message}"
                : $"Sorry, the map builder has to close.\n\nA report was saved:\n{name}\n\nPlease send that file to {UiText.Discord} on Discord. Your maps are safe (auto-save)."), Lang.T("Blur Map Builder - something went wrong"));
        }
        catch (Exception) { }
    }

    static void Open(string file) { try { Process.Start("explorer.exe", $"/select,\"{file}\""); } catch (Exception) { } }

    /// writes one report; null when this same error already has one in this run, or no folder takes it
    static string? Save(string where, Exception e)
    {
        try
        {
            lock (_lock)
            {
                e = _thrown.FirstOrDefault(t => t != null && t != e && t.GetBaseException() == e) ?? e;
                string at = string.Join("|", (e.StackTrace ?? "").Split('\n').Take(4).Select(l => l.Trim()));
                if (_seen.Count >= MaxFiles || !_seen.Add(e.GetType().Name + "|" + at + (at == "" ? e.Message : ""))) return null;
                return Write($"where: {where}\n\nlast steps:\n{Steps()}\n\nerror:\n{e}\n", DateTime.Now, Paths.Version);
            }
        }
        catch (Exception) { return null; }
    }

    static string Steps() => _steps.Count == 0 ? "  (none)" : string.Join("\n", _steps.Select(s => "  " + s));

    static string? Write(string what, DateTime time, string version)
    {
        string mem = ""; try { using var p = Process.GetCurrentProcess(); mem = $"{p.WorkingSet64 >> 20} MB used, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20} MB in this PC"; } catch (Exception) { }
        string text = $"Blur Map Builder (C#) {version}\ntime: {time:yyyy-MM-dd HH:mm:ss}   (this run started {_started:HH:mm:ss})\ngame folder: {Paths.Game}\nprogram: {Environment.ProcessPath}\n"
                    + $"Windows: {Environment.OSVersion.Version}, .NET {Environment.Version}, language {Lang.Code}\nmemory: {mem}\n{what}";
        text = Private(text);
        foreach (var dir in Folders())
            try
            {
                Directory.CreateDirectory(dir);
                string name = Path.Combine(dir, $"crash_{time:yyyyMMdd_HHmmss}.txt");
                for (int n = 2; File.Exists(name); n++) name = Path.Combine(dir, $"crash_{time:yyyyMMdd_HHmmss}_{n}.txt");
                File.WriteAllText(name, text.ReplaceLineEndings("\r\n"));
                return name;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        return null;
    }

    /// the game's folder first; one that can't be written (Program Files) or is not known yet: the player's own
    static IEnumerable<string> Folders()
    {
        if (Paths.Logs != "") yield return Paths.Logs;
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blur Map Builder", "logs");
        yield return Path.GetTempPath();
    }

    /// reports are posted on Discord: the Windows user name (often a real name) stays out
    internal static string Private(string s)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 3) s = s.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase).Replace(home.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return Regex.Replace(s, @"(?<=[\\/]Users[\\/])[^\\/\r\n]+(?=[\\/])", "...", RegexOptions.IgnoreCase);
    }

    // ---- hard stops: a small file that is there while the program runs ------------------------------------------------
    /// after the folders are known; the file goes away when the program ends in the normal way
    public static void Running()
    {
        try
        {
            Directory.CreateDirectory(Paths.Logs);
            lock (_lock) { _running = Path.Combine(Paths.Logs, $"running_{Environment.ProcessId}.txt"); WriteRunning(); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _running = null; }
    }

    static void WriteRunning()
    {
        if (_running == null) return;
        try { File.WriteAllText(_running, $"{_started.Ticks}\n{Paths.Version}\n{Steps()}\n"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Stopped()
    {
        lock (_lock) { if (_running != null) try { File.Delete(_running); } catch (Exception) { } _running = null; }
    }

    /// did the last run end hard? Reads what Windows wrote down about it. Runs in the background; tell gets the report's file
    public static void LookBack(Action<string> tell) => Task.Run(async () =>
    {
        try
        {
            foreach (var f in Directory.GetFiles(Paths.Logs, "running_*.txt"))
            {
                if (!int.TryParse(Path.GetFileNameWithoutExtension(f)["running_".Length..], out int pid)) continue;
                var l = File.ReadAllText(f).Split('\n', 3);
                if (l.Length < 3 || !long.TryParse(l[0], out long ticks)) { if (pid != Environment.ProcessId) File.Delete(f); continue; }
                var began = new DateTime(ticks);
                if (Alive(pid, began)) continue;
                var end = File.GetLastWriteTime(f);
                string found = WindowsSays(pid, began);
                if (found == "") { await Task.Delay(6000); found = WindowsSays(pid, began); }      // Windows takes a moment when the program is started again at once
                File.Delete(f);
                // nothing written down = the PC was switched off or the program was ended on purpose: no crash
                if (found == "") continue;
                if (Write($"where: the program stopped hard or froze (seen at the next start; it ran from {began:yyyy-MM-dd HH:mm:ss})\n\nlast steps:\n{l[2].TrimEnd()}\n\nwhat Windows wrote down:\n{found}\n", DateTime.Now, l[1].Trim()) is { } name && !Quiet) tell(name);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    });

    static bool Alive(int pid, DateTime began)
    {
        if (pid == Environment.ProcessId) return true;
        // (a number can be used again by another program: it must have started at the same time)
        try { using var p = Process.GetProcessById(pid); return !p.HasExited && Math.Abs((p.StartTime - began).TotalSeconds) < 60; }
        catch (ArgumentException) { return false; }
        catch (Exception) { return true; }
    }

    static string WindowsSays(int pid, DateTime began)
    {
        var o = new StringBuilder(); string exe = Path.GetFileName(Environment.ProcessPath ?? "Blur Map Builder.exe"); DateTime? first = null;
        try
        {
            string q = $"*[System[Provider[@Name='.NET Runtime' or @Name='Application Error' or @Name='Application Hang'] and TimeCreated[@SystemTime>='{began.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ}']]]";
            using var r = new EventLogReader(new EventLogQuery("Application", PathType.LogName, q));
            for (var e = r.ReadEvent(); e != null; e = r.ReadEvent())
                using (e)
                {
                    string values = string.Join("\n", e.Properties.Select(p => p.Value?.ToString() ?? "")), s = "";
                    if (!values.Contains(exe, StringComparison.OrdinalIgnoreCase)) continue;
                    // two map builders at once: Windows gives the number of the one that stopped, as 1a2b or 6699 (not in .NET's own note: that one comes right with it)
                    if (e.ProviderName != ".NET Runtime" && !Regex.IsMatch(values, $@"(?im)^((0x)?0*{pid:x}|{pid})\s*$")) continue;
                    try { s = e.FormatDescription() ?? ""; } catch (EventLogException) { }
                    if (s == "") s = values;
                    first ??= e.TimeCreated;
                    o.Append($"[{e.TimeCreated:yyyy-MM-dd HH:mm:ss}  {e.ProviderName} {e.Id}]\n{(s.Length > 6000 ? s[..6000] + " ..." : s).Trim()}\n\n");
                    if (o.Length > 20000) break;
                }
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException or InvalidOperationException) { }
        return o.ToString().TrimEnd();
    }

    /// makes the program crash, to try the reports (only with BMB_TEST set): --crash-test start | window | thread | task | hard | deep
    public static void Test(string kind, Form? f)
    {
        if (!Quiet) return;
        switch (kind)
        {
            case "start" when f == null: throw new InvalidOperationException("crash test: while starting");
            case "window" when f != null: for (int i = 0; i < 3; i++) f.BeginInvoke(Boom); break;
            case "thread" when f != null: new Thread(() => throw new InvalidOperationException("crash test: in a thread")).Start(); break;
            case "task" when f != null: Lost(); GC.Collect(); GC.WaitForPendingFinalizers(); break;
            case "hard" when f != null: System.Runtime.InteropServices.Marshal.WriteInt32(new IntPtr(0x7ff000001234), 1); break;
            case "deep" when f != null: Deep(1); break;
        }
    }
    static int Deep(int n) => Deep(n + 1) + n;
    static void Boom() => throw new InvalidOperationException("crash test: in the window", new IOException("file " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "x.glb")));
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Lost() { var t = Task.Run(() => throw new InvalidOperationException("crash test: in background work")); ((IAsyncResult)t).AsyncWaitHandle.WaitOne(); }
}
