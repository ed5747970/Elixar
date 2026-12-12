// Elixar core: cleaning items, file helpers and system helpers.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CDriveCleaner
{
    public enum Tier { Safe, Review, Caution }

    // Names that come from outside (a file, a program, an extension) shown as plain text. Right-to-left control letters
    // reorder what you see: "invoice\u202Efdp.exe" shows as "invoiceexe.pdf". They are shown as [?], and the checks
    // treat a name that has them as a trick.
    public static class NameText
    {
        public static bool IsBidi(char c) { return (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069') || c == '\u200E' || c == '\u200F' || c == '\u061C'; }
        public static bool HasBidi(string s) { return !string.IsNullOrEmpty(s) && s.Any(IsBidi); }

        // for whole messages: only the letters that reorder text around them (embeddings, overrides, isolates) become [?];
        // the plain left-to-right / right-to-left marks stay, the Hebrew texts use them
        public static bool IsOverride(char c) { return (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069'); }
        public static string NoOverrides(string s)
        {
            if (string.IsNullOrEmpty(s) || !s.Any(IsOverride)) return s;
            var sb = new System.Text.StringBuilder(s.Length + 8);
            foreach (char c in s) sb.Append(IsOverride(c) ? "[?]" : c.ToString());
            return sb.ToString();
        }
        public static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) sb.Append(IsBidi(c) ? "[?]" : char.IsControl(c) ? " " : c.ToString());
            return sb.ToString();
        }
    }

    public class CleanItem
    {
        // the folders or files this item works in, for "Show files" (null: the Where folder, if it is one)
        public Func<System.Collections.Generic.IEnumerable<string>> Paths;
        public string Name;
        public Tier Tier;
        public bool DefaultOn;
        public string Where;
        public string Info;
        public string[] Procs = new string[0];
        public Func<long> Measure;          // -1 = size unknown until it runs
        public Action<Action<string>> Clean; // gets a log callback
        public long Size;
        public bool SizeUnknown;
        public bool Privacy;               // traces of what you did, not disk space
        public bool PerAccount;            // in each Windows account's own folders, though "Where" doesn't show the path (Business: measured in every account)
        public string RootScript;          // Linux: fixed commands run as root after one password prompt (null: runs as you)
        public string Drive;               // "D:" for items on another drive (null: C: and the system)
    }

    // ---------------- file helpers ----------------
    // Numbers read from outside text (a tool's output, a phone, a mail server): \d in a pattern also matches digits of other
// scripts, and a long run overflows - Parse threw on both (found by fuzzing). These never throw: -1 when it isn't a number.
public static class Num
{
    public static long L(string s) { long v; return long.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : -1; }
    public static int I(string s) { int v; return int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : -1; }
    public static double D(string s) { double v; return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : -1; }
}

public static class Fs
    {
        public static long SizeOf(string path)
        {
            if (MinAgeDays > 0) return OldSize(path, Cutoff);   // only what the policy lets go
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                if (!Directory.Exists(path)) return 0;
                // a junction or symlink points somewhere else: do not count what it points to
                if ((new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0) return 0;
            }
            catch { return 0; }
            if (Win.IsWindows) { long fast = FastSize(path); if (fast >= 0) return fast; }

            long total = 0;
            var stack = new Stack<string>();
            stack.Push(path);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                try
                {
                    var di = new DirectoryInfo(dir);
                    foreach (var f in di.EnumerateFiles())
                    {
                        try { if (!Lx.On || (f.Attributes & FileAttributes.ReparsePoint) == 0) total += f.Length; } catch { }
                    }
                    foreach (var d in di.EnumerateDirectories())
                    {
                        // skip junctions and symlinks so nothing is counted twice; on Linux also /proc, /sys and other disks
                        if ((d.Attributes & FileAttributes.ReparsePoint) == 0 && !Lx.SkipDir(d.FullName, path)) stack.Push(d.FullName);
                    }
                }
                catch { }
            }
            return total;
        }

        // ---- the same count, the fast way (Windows): one call per batch of names, with sizes and attributes, no short names ----
        // WIN32_FIND_DATAW exactly: its times are two 4-byte halves each (a "long" there would move every field after it
        // by 4 bytes, and the names with it)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FindData
        {
            public uint Attributes; public uint CreatedLo, CreatedHi, AccessedLo, AccessedHi, WrittenLo, WrittenHi; public uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int infoLevel, out FindData data, int searchOp, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFileW(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        public static bool FastSizeOff;   // self-test: compare with the plain way
        // self-test: the layout Windows writes into (592 bytes, the name at byte 44)
        public static bool FindDataLayoutOk() { return Marshal.SizeOf(typeof(FindData)) == 592 && Marshal.OffsetOf(typeof(FindData), "Name").ToInt32() == 44; }
        // -1: couldn't (the plain way is used then)
        public static long FastSize(string path)
        {
            if (FastSizeOff) return -1;
            try
            {
                long total = 0;
                var stack = new Stack<string>(); stack.Push(Path.GetFullPath(path).TrimEnd('\\'));
                bool first = true;
                while (stack.Count > 0)
                {
                    string dir = stack.Pop();
                    // always the \\?\ form: no 260-character limit, and a name is taken as it is (without it Windows drops a
                    // trailing dot or space, so "abc." would be read as a different folder "abc")
                    string q = (!dir.StartsWith(@"\\?\") ? (dir.StartsWith(@"\\") ? @"\\?\UNC\" + dir.Substring(2) : @"\\?\" + dir) : dir) + "\\*";
                    FindData d;
                    IntPtr h = FindFirstFileExW(q, 1 /* basic: no short names */, out d, 0, IntPtr.Zero, 2 /* large fetch */);
                    if (h == new IntPtr(-1)) { if (first) return -1; continue; }   // the top one can't be read: the plain way decides
                    first = false;
                    try
                    {
                        do
                        {
                            if (d.Name == "." || d.Name == "..") continue;
                            // a name that can't be one (empty, or with a separator in it) means the listing wasn't read right:
                            // stop and let the plain way count (never go round the same folder again)
                            if (string.IsNullOrEmpty(d.Name) || d.Name.IndexOf('\\') >= 0 || d.Name.IndexOf('/') >= 0) return -1;
                            if ((d.Attributes & 0x10) != 0)   // a folder: never through a junction or link (nothing counted twice)
                            {
                                if ((d.Attributes & 0x400) == 0) stack.Push(dir + "\\" + d.Name);
                            }
                            else total += ((long)d.SizeHigh << 32) | d.SizeLow;
                        }
                        while (FindNextFileW(h, out d));
                    }
                    finally { FindClose(h); }
                }
                return total;
            }
            catch { return -1; }
        }

        // The same count as SizeOf, with several folders read at once (any folder, at any depth, goes to whichever worker is
        // free). On a cold or slow disk every folder is a wait, and one giant folder (a few hundred thousand files) took minutes
        // one by one. Windows only, with the fast listing; anything else (or a listing that looks wrong) is the plain SizeOf.
        public static long SizeOfParallel(string path, int workers)
        {
            if (!Win.IsWindows || FastSizeOff || MinAgeDays > 0 || workers <= 1) return SizeOf(path);
            string top;
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                if (!Directory.Exists(path)) return 0;
                if ((new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0) return 0;
                top = Path.GetFullPath(path).TrimEnd('\\');
            }
            catch { return 0; }
            // workers wait (asleep) for folders to read; a new one starts only when more than one folder is waiting, so a small
            // folder is read on this thread alone. Any error in a worker: the plain way counts (never a crash).
            var gate = new object();
            var work = new Stack<string>(); work.Push(top);
            long total = 0; int busy = 0; bool bad = false, topRead = false;
            var threads = new List<Thread>();
            var priority = Thread.CurrentThread.Priority;   // helpers work at the caller's priority (the Cure Agent measures gently)
            Action loop = null;
            loop = () =>
            {
                var subs = new List<string>();
                while (true)
                {
                    string dir;
                    lock (gate)
                    {
                        while (work.Count == 0 && busy > 0 && !bad) Monitor.Wait(gate);
                        if (work.Count == 0 || bad) { Monitor.PulseAll(gate); return; }
                        dir = work.Pop(); busy++;
                    }
                    subs.Clear();
                    long bytes = 0; int r = 0;
                    try { r = ListDir(dir, subs, out bytes); } catch { r = -1; }
                    lock (gate)
                    {
                        busy--;
                        if (r < 0) bad = true;                        // a name that can't be one, or an error: the plain way counts
                        else if (r > 0)
                        {
                            if (dir == top) topRead = true;
                            total += bytes;
                            foreach (var sd in subs) work.Push(sd);
                            if (work.Count > 1 && threads.Count < workers - 1)
                            {
                                var t = new Thread(() => { try { loop(); } catch { lock (gate) { bad = true; Monitor.PulseAll(gate); } } }) { IsBackground = true, Name = "Elixar size", Priority = priority };
                                threads.Add(t); t.Start();
                            }
                        }
                        Monitor.PulseAll(gate);
                    }
                }
            };
            try { loop(); } catch { lock (gate) { bad = true; Monitor.PulseAll(gate); } }
            Thread[] all; lock (gate) all = threads.ToArray();
            foreach (var t in all) t.Join();
            if (bad || !topRead) return SizeOf(path);   // the top one can't be read this way: the plain way decides
            return total;
        }

        // one folder, the fast way: 1 = read (its files' bytes and its real subfolders), 0 = can't be read, -1 = a name that
        // can't be one (the listing wasn't read right)
        static int ListDir(string dir, List<string> subs, out long bytes)
        {
            bytes = 0;
            string q = (!dir.StartsWith(@"\\?\") ? (dir.StartsWith(@"\\") ? @"\\?\UNC\" + dir.Substring(2) : @"\\?\" + dir) : dir) + "\\*";
            FindData d;
            IntPtr h = FindFirstFileExW(q, 1 /* basic: no short names */, out d, 0, IntPtr.Zero, 2 /* large fetch */);
            if (h == new IntPtr(-1)) return 0;
            try
            {
                do
                {
                    if (d.Name == "." || d.Name == "..") continue;
                    if (string.IsNullOrEmpty(d.Name) || d.Name.IndexOf('\\') >= 0 || d.Name.IndexOf('/') >= 0) return -1;
                    if ((d.Attributes & 0x10) != 0) { if ((d.Attributes & 0x400) == 0) subs.Add(dir + "\\" + d.Name); }   // never through a link
                    else bytes += ((long)d.SizeHigh << 32) | d.SizeLow;
                }
                while (FindNextFileW(h, out d));
            }
            finally { FindClose(h); }
            return 1;
        }

        public static string[] Children(string dir, string pattern)
        {
            try
            {
                if (!Directory.Exists(dir)) return new string[0];
                return Directory.GetFileSystemEntries(dir, pattern);
            }
            catch { return new string[0]; }
        }

        public static long MeasureIn(string dir, string pattern = "*")
        {
            long t = 0;
            foreach (var c in Children(dir, pattern)) t += SizeOf(c);
            return t;
        }

        // Deletes everything inside dir that matches pattern. The folder itself stays.
        // Files that are in use are skipped. With an age limit from the policy, only files older than it go.
        public static void ClearIn(string dir, string pattern = "*")
        {
            foreach (var c in Children(dir, pattern)) Delete(c);
        }

        // ---- the policy's age limit for one item: "only files older than N days" ----
        [ThreadStatic] public static int MinAgeDays;
        static DateTime Cutoff { get { return DateTime.UtcNow.AddDays(-MinAgeDays); } }
        public static long WithMinAge(int days, Func<long> work)
        {
            int was = MinAgeDays; MinAgeDays = days;
            try { return work(); } finally { MinAgeDays = was; }
        }

        // a file older than the cutoff, or a folder with nothing newer in it (a link inside counts as new: it is left alone)
        public static bool IsOld(string path, DateTime cutoffUtc)
        {
            try
            {
                if (File.Exists(path)) return File.GetLastWriteTimeUtc(path) < cutoffUtc;
                if (!Directory.Exists(path)) return false;
                var stack = new Stack<string>(); stack.Push(path);
                while (stack.Count > 0)
                {
                    var di = new DirectoryInfo(stack.Pop());
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                    foreach (var f in di.EnumerateFiles()) if (f.LastWriteTimeUtc >= cutoffUtc || (f.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                    foreach (var d in di.EnumerateDirectories()) stack.Push(d.FullName);
                }
                return true;
            }
            catch { return false; }
        }

        static void DeleteOld(string path, DateTime cutoffUtc)
        {
            try
            {
                if (File.Exists(path)) { if (File.GetLastWriteTimeUtc(path) < cutoffUtc) DeleteNow(path); return; }
                if (!Directory.Exists(path) || (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0) return;
                if (IsOld(path, cutoffUtc)) { DeleteNow(path); return; }
                foreach (var c in Directory.GetFileSystemEntries(path)) DeleteOld(c, cutoffUtc);
            }
            catch { }
        }

        static long OldSize(string path, DateTime cutoffUtc)
        {
            try
            {
                if (File.Exists(path)) return File.GetLastWriteTimeUtc(path) < cutoffUtc ? new FileInfo(path).Length : 0;
                if (!Directory.Exists(path) || (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0) return 0;
                long t = 0;
                foreach (var c in Directory.GetFileSystemEntries(path)) t += OldSize(c, cutoffUtc);
                return t;
            }
            catch { return 0; }
        }

        // the paths (or, inside a folder that has newer files, the files and folders) old enough to go
        public static List<string> OldOnly(IEnumerable<string> paths)
        {
            var cutoff = Cutoff; var res = new List<string>();
            Action<string> walk = null;
            walk = p =>
            {
                try
                {
                    if (IsOld(p, cutoff)) { res.Add(p); return; }
                    if (Directory.Exists(p) && (new DirectoryInfo(p).Attributes & FileAttributes.ReparsePoint) == 0)
                        foreach (var c in Directory.GetFileSystemEntries(p)) walk(c);
                }
                catch { }
            };
            foreach (var p in paths) walk(p);
            return res;
        }

        // Deletes a file or a whole folder. Junctions/symlinks are removed as links, never followed.
        public static void Delete(string path)
        {
            if (MinAgeDays > 0) { DeleteOld(path, Cutoff); return; }   // the policy keeps newer files for this item
            DeleteNow(path);
        }

        static void DeleteNow(string path)
        {
            if (Win.IsWindows) { try { SafeDelete.Delete(path); } catch { } return; }
            DeleteLinux(path, new HashSet<string>(Lx.Mounts().Select(m => m.Point)));
        }

        // Linux: a link is removed as a link (its target is never touched, and its permissions are never changed),
        // and a folder where another disk, a network share or a cloud drive is mounted is left alone completely.
        static void DeleteLinux(string path, HashSet<string> mountPoints)
        {
            try
            {
                if (mountPoints.Contains(path.TrimEnd('/'))) return;
                if (File.Exists(path)) { File.Delete(path); return; }
                if (!Directory.Exists(path)) return;
                var di = new DirectoryInfo(path);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) { Directory.Delete(path, false); return; }
                foreach (var c in Directory.GetFileSystemEntries(path)) DeleteLinux(c, mountPoints);
                Directory.Delete(path, false);
            }
            catch { }
        }

        public static List<string> ProfileCaches(string userDataRoot)
        {
            var list = new List<string>();
            try
            {
                if (!Directory.Exists(userDataRoot)) return list;
                foreach (var p in Directory.GetDirectories(userDataRoot))
                {
                    string n = Path.GetFileName(p);
                    if (n == "Default" || n.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                    {
                        list.Add(Path.Combine(p, "Cache"));
                        list.Add(Path.Combine(p, "Code Cache"));
                        list.Add(Path.Combine(p, "GPUCache"));
                    }
                }
            }
            catch { }
            return list;
        }

        public static string Fmt(long b)
        {
            if (b < 0) return "varies";
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("N1") + " GB";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("N0") + " MB";
            if (b > 0) return Math.Max(1, b / 1024).ToString("N0") + " KB";
            return "0";
        }
    }

    // ---------------- system helpers ----------------
    public static class Sys
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        public static void TryDpiAware() { try { SetProcessDPIAware(); } catch { } }

        public static void EmptyRecycleBin()
        {
            // no confirmation, no progress window, no sound
            int hr = SHEmptyRecycleBin(IntPtr.Zero, "C:\\", 0x7);
            // Windows sometimes says no (no desktop, as in a scheduled task or a remote session) and empties nothing, which
            // went unnoticed: then your own bin's files (C:\$Recycle.Bin\<your account>) are removed directly, link-safe
            string mine = MyRecycleBin();
            if (mine != null && Directory.Exists(mine) && Directory.GetFileSystemEntries(mine, "$R*").Length + Directory.GetFileSystemEntries(mine, "$I*").Length > 0)
            {
                foreach (var e in Directory.GetFileSystemEntries(mine))
                {
                    string n = Path.GetFileName(e);
                    if (!n.StartsWith("$R") && !n.StartsWith("$I")) continue;   // desktop.ini and the like stay
                    try { SafeDelete.Delete(e); } catch { }
                }
            }
            if (hr != 0 && hr != 1 && mine != null && Directory.Exists(mine) && Directory.GetFileSystemEntries(mine, "$R*").Length > 0)
                throw new IOException("Windows didn't empty the Recycle Bin (code 0x" + hr.ToString("X8") + ").");
        }

        static string MyRecycleBin()
        {
            try { using (var id = System.Security.Principal.WindowsIdentity.GetCurrent()) return Path.Combine(@"C:\$Recycle.Bin", id.User.Value); } catch { return null; }
        }

        public static long Free() { try { return new DriveInfo(Win.IsWindows ? "C" : "/").AvailableFreeSpace; } catch { return 0; } }
        public static long Total() { try { return new DriveInfo(Win.IsWindows ? "C" : "/").TotalSize; } catch { return 0; } }
        public static string Root { get { return Win.IsWindows ? @"C:\" : "/"; } }
        public static string Main { get { return Win.IsWindows ? "C:" : "/"; } }      // short label

        public static bool IsAdmin()
        {
            if (!Win.IsWindows) return Lx.IsRoot;
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static string Run(string exe, string args, int timeoutMs)
        {
            var psi = new ProcessStartInfo(Win.SystemExe(exe), args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi))
            {
                var o = p.StandardOutput.ReadToEndAsync();
                var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    ChangeLog.Command(exe, args, "timed out", -1);
                    return "timed out";
                }
                string r = (o.Result + " " + e.Result).Trim();
                int code = 0; try { code = p.ExitCode; } catch { }
                ChangeLog.Command(exe, args, r, code);
                return r;
            }
        }

        // on another computer: \\server\share, //server/share, \\?\UNC\..., or a device path that can lead anywhere (\\.\, \\?\GLOBALROOT)
        public static bool IsNetworkPath(string p)
        {
            p = (p ?? "").Trim().Trim('"');
            if (p.StartsWith("//")) return true;
            if (!p.StartsWith(@"\\")) return false;
            if (System.Text.RegularExpressions.Regex.IsMatch(p, @"^\\\\\?\\[A-Za-z]:\\")) return false;   // \\?\C:\... is a long local path
            return true;
        }

        // a PowerShell string literal: PowerShell also ends a '...' string at the curly quotes, so those are doubled too
        public static string PsQuote(string v)
        {
            var sb = new StringBuilder("'");
            foreach (char c in v ?? "") { if (c == '\'' || c == '\u2018' || c == '\u2019' || c == '\u201A' || c == '\u201B') sb.Append(c); sb.Append(c); }
            return sb.Append('\'').ToString();
        }

        // TLS 1.2 (and 1.3 where Windows offers it) only. Adding 1.2 to the old default would still allow SSL 3 and TLS 1.0.
        public static void SecureTls()
        {
            var keep13 = System.Net.ServicePointManager.SecurityProtocol & (System.Net.SecurityProtocolType)12288;
            System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072 | keep13;
        }

        // PowerShell looks for the commands it loads (Remove-AppxPackage, Checkpoint-Computer...) in the folders listed in
        // PSModulePath, starting with Documents\WindowsPowerShell\Modules, which any program you run can write to.
        // As administrator, a planted module there would run instead of Windows' own. So only Windows' modules are used.
        public static string PsSafe(string script)
        {
            return "$env:PSModulePath = Join-Path $PSHOME 'Modules'; " + script;
        }

        // How Elixar starts PowerShell: the script as plain, readable text on the command line. No encoded (base64) command
        // and no execution-policy bypass - that is how malware hides what it runs, and antivirus programs flag it.
        // RemoteSigned lets Windows' own modules load (a company's Group Policy still decides over it).
        public const int MaxPsArgs = 30000;   // Windows allows 32767 characters for a whole command line
        public static string PsArgs(string script)
        {
            return "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -Command " + ArgQuote(PsSafe(script));
        }

        // one command-line argument, exactly as Windows' programs read it back (quotes and the backslashes before them escaped)
        public static string ArgQuote(string s)
        {
            var sb = new StringBuilder("\"");
            int bs = 0;
            foreach (char c in s ?? "")
            {
                if (c == '\\') { bs++; continue; }
                if (c == '"') { sb.Append('\\', bs * 2 + 1).Append('"'); bs = 0; continue; }
                sb.Append('\\', bs).Append(c); bs = 0;
            }
            return sb.Append('\\', bs * 2).Append('"').ToString();
        }

        public static string RunPowerShell(string script, int timeoutMs)
        {
            string args = PsArgs(script);
            if (args.Length > MaxPsArgs) { ChangeLog.PowerShell(script, "too long"); return "ERROR: the PowerShell script is too long"; }
            string r = Run("powershell.exe", args, timeoutMs);
            ChangeLog.PowerShell(script, r);
            return r;
        }

        // Stops the services that are running; returns their names so they can be started again.
        public static List<string> StopServices(params string[] names)
        {
            var stopped = new List<string>();
            foreach (var n in names)
            {
                try
                {
                    using (var sc = new ServiceController(n))
                    {
                        if (sc.Status != ServiceControllerStatus.Stopped)
                        {
                            sc.Stop();
                            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                            stopped.Add(n);
                        }
                    }
                }
                catch { }
            }
            return stopped;
        }

        public static void StartServices(IEnumerable<string> names)
        {
            foreach (var n in names)
            {
                try { using (var sc = new ServiceController(n)) sc.Start(); } catch { }
            }
        }

        public static List<Process> FindProcesses(string[] patterns)
        {
            var found = new List<Process>();
            foreach (var p in Process.GetProcesses())
            {
                string n;
                try { n = p.ProcessName; } catch { continue; }
                foreach (var pat in patterns)
                {
                    bool hit = pat.EndsWith("*")
                        ? n.StartsWith(pat.TrimEnd('*'), StringComparison.OrdinalIgnoreCase)
                        : n.Equals(pat, StringComparison.OrdinalIgnoreCase);
                    if (hit) { found.Add(p); break; }
                }
            }
            return found;
        }
    }

    // ---------------- what can be cleaned ----------------
}
