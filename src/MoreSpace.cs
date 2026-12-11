// More space: Windows.old, the hibernation file, "Free X GB for me", moving personal folders and games off C:.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CDriveCleaner
{
    // ============================ Windows.old and upgrade leftovers (Windows' own Disk Cleanup) ============================
    public static class WindowsOld
    {
        public static readonly string[] Folders = { @"C:\Windows.old", @"C:\$Windows.~BT", @"C:\$Windows.~WS" };
        // Disk Cleanup handlers that remove them the supported way
        public static readonly string[] Handlers = { "Previous Installations", "Temporary Setup Files", "Windows Upgrade Log Files" };
        const string VolumeCaches = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\";
        public const int Slot = 4242;   // cleanmgr /sagerun:4242 uses only what Elixar ticks here
        public static string FlagName { get { return "StateFlags" + Slot.ToString("0000", CultureInfo.InvariantCulture); } }

        public static long Size()
        {
            long n = 0; bool unknown = false;
            foreach (var f in Folders) { long m = WinLeftovers.Measure(f); if (m < 0) unknown = true; else n += m; }
            return n == 0 && unknown ? -1 : n;
        }

        public static void Clean(Action<string> log)
        {
            if (!Win.IsWindows) return;
            var set = new List<string>();
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    foreach (var h in Handlers)
                        using (var k = hklm.OpenSubKey(VolumeCaches + h, true))
                            if (k != null) { RegLog.Set(k, FlagName, 2, RegistryValueKind.DWord, "Previous Windows installation: tells Windows Disk Cleanup what to remove (taken off again right after)"); set.Add(h); }
                if (log != null) log("  Windows Disk Cleanup is removing the previous Windows installation (" + string.Join(", ", set) + "). This can take 10-30 minutes...");
                Sys.Run("cleanmgr.exe", "/sagerun:" + Slot, 2 * 60 * 60 * 1000);
                var left = Folders.Where(Directory.Exists).ToList();
                if (log != null)
                    log(left.Count == 0 ? "  The previous Windows installation is removed."
                                        : "  Still there: " + string.Join(", ", left) + ". Windows keeps it while it can still go back, or while an upgrade runs. " +
                                          "Remove it in Settings > System > Storage > Temporary files > Previous Windows installation(s), or restart and clean again.");
            }
            finally
            {
                // leave Disk Cleanup exactly as it was
                try
                {
                    using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                        foreach (var h in set)
                            using (var k = hklm.OpenSubKey(VolumeCaches + h, true))
                                if (k != null) RegLog.Delete(k, FlagName, "Previous Windows installation: Windows Disk Cleanup left as it was");
                }
                catch { }
            }
        }
    }

    // ============================ leftovers of Windows updates and upgrades ($GetCurrent, $WinREAgent) ============================
    // Windows makes these and doesn't always remove them. They are safe to delete once no update or upgrade is running and
    // nothing waits for a restart. Some of their folders are protected (only Windows may open them), so they are moved
    // with Windows' backup rights switched on for just that time (see BackupRights), never by changing permissions.
    public static class WinLeftovers
    {
        public static string GetCurrent { get { return SysRoot + "$GetCurrent"; } }
        public static string WinREAgent { get { return SysRoot + "$WinREAgent"; } }
        public static string Esd { get { return SysRoot + "ESD"; } }                         // the Media Creation Tool's download
        public static string UpgradeAssistant { get { return SysRoot + "Windows10Upgrade"; } }   // the Windows Update Assistant's folder
        static string SysRoot { get { try { string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows); return string.IsNullOrEmpty(w) ? @"C:\" : Path.GetPathRoot(w); } catch { return @"C:\"; } } }
        public static bool Allowed(string path)
        {
            string p; try { p = Path.GetFullPath(path).TrimEnd('\\'); } catch { return false; }
            return new[] { GetCurrent, WinREAgent, Esd, UpgradeAssistant }.Concat(WindowsOld.Folders).Any(x => string.Equals(x.TrimEnd('\\'), p, StringComparison.OrdinalIgnoreCase));
        }

        // pure: whether it is safe to remove them now, and why not
        public static string NotNowReason(bool restartPending, bool setupRunning, DateTime lastChange, DateTime now)
        {
            if (setupRunning) return "A Windows update or upgrade is running right now.";
            if (restartPending) return "Windows is waiting for a restart to finish an update.";
            if ((now - lastChange).TotalHours < 24) return "Windows changed it in the last day: an update may still be using it.";
            return null;
        }

        public static string NotNow(string path)
        {
            if (!Win.IsWindows) return null;
            bool restart = false, setup = false;
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var a = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
                using (var b = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
                    restart = a != null || b != null;
            }
            catch { }
            try { setup = Process.GetProcesses().Any(p => { try { var n = p.ProcessName.ToLowerInvariant(); return n == "setuphost" || n == "setupprep" || n == "windows10upgraderapp" || n == "windowsupdatebox" || n == "mediacreationtool"; } catch { return false; } }); } catch { }
            DateTime changed = DateTime.MinValue;
            try { if (Directory.Exists(path)) changed = Directory.GetLastWriteTime(path); } catch { }
            return NotNowReason(restart, setup, changed, DateTime.Now);
        }

        // a size even when part of it can't be read: -1 (shown as "size known after it runs") instead of a wrong 0
        public static long Measure(string path)
        {
            if (!Directory.Exists(path)) return 0;
            long n = Fs.SizeOf(path);
            if (n > 0) return n;
            try { return Directory.EnumerateFileSystemEntries(path).Any() ? n : 0; } catch { return -1; }
        }

        // counted with the backup rights on, so the protected parts are counted too
        public static long MeasureProtected(string path)
        {
            if (!Directory.Exists(path)) return 0;
            long n = 0; BackupRights.ReadWith(() => n = Measure(path)); return n;
        }

        public static void Remove(string label, string path, Action<string> log)
        {
            if (!Directory.Exists(path)) return;
            string why = NotNow(path);
            if (why != null) { if (log != null) log("  Skipped " + path + ": " + why + " Clean it again later."); return; }
            if (string.Equals(path, WinREAgent, StringComparison.OrdinalIgnoreCase))
            {
                // a recovery image left mounted inside it keeps its files locked: Microsoft's tool releases it
                try { Sys.Run("dism.exe", "/Cleanup-Mountpoints", 10 * 60 * 1000); } catch { }
            }
            // with Windows' backup rights, so its protected parts can be moved too (permissions stay as they are)
            BackupRights.With(() => Quarantine.MoveToUndo(label, new[] { path }, log), log);
            if (Left(path) && log != null) log("  Still there: part of " + path + " couldn't be removed (in use or protected by Windows). Restart the PC and clean it again.");
        }

        static bool Left(string path) { try { return Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any(); } catch { return Directory.Exists(path); } }
    }

    // Administrators hold Windows' backup and restore rights, switched off by default. Switched on, they let Elixar open
    // files that only Windows may open, for reading and moving, without changing anyone's permissions. Elixar switches
    // them on only while it removes Windows' own leftovers, and off again right after. Its file moves work by handle and
    // never follow links, so the rights reach nothing outside those folders.
    public static class BackupRights
    {
        [StructLayout(LayoutKind.Sequential)] struct Luid { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct TokenPriv { public int Count; public Luid Luid; public int Attr; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out Luid luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPriv state, int len, IntPtr prev, IntPtr retLen);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static readonly object gate = new object();

        static bool Set(string name, bool on)
        {
            IntPtr tok;
            if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28 /* adjust + query */, out tok)) return false;
            try
            {
                Luid l; if (!LookupPrivilegeValue(null, name, out l)) return false;
                var tp = new TokenPriv { Count = 1, Luid = l, Attr = on ? 2 : 0 };
                return AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(tok); }
        }

        public static void With(Action work, Action<string> log) { With(work, log, true); }
        // only for reading (counting what's there): the right to write anywhere stays off. The rights are the whole program's,
        // and other items are counted at the same time (1.2.72), so counting never switches on more than it needs.
        public static void ReadWith(Action work) { With(work, null, false); }
        public static bool RestoreOnForTest;   // self-test: what was switched on while the work ran
        static void With(Action work, Action<string> log, bool write)
        {
            if (!Win.IsWindows) { RestoreOnForTest = write; work(); return; }
            lock (gate)
            {
                RestoreOnForTest = write;
                bool b = Set("SeBackupPrivilege", true), r = !write || Set("SeRestorePrivilege", true);
                if (!(b && r) && log != null) log("  Windows' backup rights aren't available (Elixar isn't running as administrator?): protected files stay.");
                try { work(); }
                finally { Set("SeBackupPrivilege", false); if (write) Set("SeRestorePrivilege", false); }
            }
        }
    }

    // ============================ hibernation file ============================
    public static class Hibernation
    {
        public static long FileSize()
        {
            try
            {
                var f = new DirectoryInfo(@"C:\").GetFiles("hiberfil.sys");   // read from the folder listing, the file itself is locked
                return f.Length > 0 ? f[0].Length : 0;
            }
            catch { return 0; }
        }

        // "full", "reduced", "off" (or "" when unknown)
        public static string State()
        {
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power"))
                {
                    if (k == null) return "";
                    object en = k.GetValue("HibernateEnabled"), type = k.GetValue("HiberFileType");
                    if (en is int && (int)en == 0) return "off";
                    if (type is int) return (int)type == 1 ? "reduced" : "full";
                    return FileSize() > 0 ? "on" : "off";
                }
            }
            catch { return ""; }
        }

        public static string Describe(long size, string state)
        {
            switch (state)
            {
                case "off": return "Hibernation is off (no hiberfil.sys).";
                case "reduced": return "Hibernation file: " + Fs.Fmt(size) + " (reduced: keeps Fast Startup, no Hibernate).";
                case "full": return "Hibernation file: " + Fs.Fmt(size) + " (full: Hibernate and Fast Startup).";
                default: return size > 0 ? "Hibernation file: " + Fs.Fmt(size) + "." : "No hibernation file.";
            }
        }

        public static string Set(string mode)   // "reduced", "off", "full"
        {
            string args = mode == "off" ? "/hibernate off" : mode == "reduced" ? "/hibernate /type reduced" : "/hibernate on";
            string o = Sys.Run("powercfg.exe", args, 60000);
            if (mode == "full") o += Sys.Run("powercfg.exe", "/hibernate /type full", 60000);
            return o.Trim().Length == 0 ? "Done." : o.Trim();
        }
    }

    // ============================ "Free X GB for me" ============================
    public static class Planner
    {
        public class Plan { public List<CleanItem> Items = new List<CleanItem>(); public long Bytes, Target, MaxPossible; public bool Reached { get { return Bytes >= Target; } } }

        static int Rank(CleanItem i) { return i.Tier == Tier.Safe ? 0 : i.Tier == Tier.Review ? 1 : 2; }

        // the safest items first (Safe, then Review, then Caution if allowed), biggest first within each, until the target is reached
        public static Plan Pick(IEnumerable<CleanItem> items, long target, bool allowCaution, bool allowRecycleBin)
        {
            var pool = items.Where(i => !i.Privacy && !i.SizeUnknown && i.Size > 0 && (allowCaution || i.Tier != Tier.Caution) &&
                                        (allowRecycleBin || !i.Name.StartsWith("Recycle Bin", StringComparison.OrdinalIgnoreCase)))
                            .OrderBy(Rank).ThenByDescending(i => i.Size).ToList();
            var plan = new Plan { Target = target, MaxPossible = pool.Sum(i => i.Size) };
            foreach (var i in pool)
            {
                if (plan.Bytes >= target) break;
                plan.Items.Add(i); plan.Bytes += i.Size;
            }
            // drop picks that are no longer needed, the riskiest and smallest first (a big one picked later can make them unnecessary)
            foreach (var i in plan.Items.OrderByDescending(Rank).ThenBy(x => x.Size).ToList())
                if (plan.Bytes - i.Size >= target) { plan.Items.Remove(i); plan.Bytes -= i.Size; }
            return plan;
        }
    }

    // ============================ moving personal folders and games off C: ============================
    public class UserFolder
    {
        public string Name, Id;   // Id = Windows' KNOWNFOLDERID
        public string Path = ""; public long Bytes = -1; public bool OneDrive;
        public bool OnC { get { return Path.StartsWith(@"C:\", StringComparison.OrdinalIgnoreCase); } }
    }

    public class SteamGame { public string Name = "", Library = "", Folder = ""; public long Bytes; }

    public static class Mover
    {
        public static readonly string[][] Known =
        {
            new[] { "Downloads", "374DE290-123F-4565-9164-39C4925E467B" },
            new[] { "Documents", "FDD39AD0-238F-46AF-ADB4-6C85480369C7" },
            new[] { "Pictures", "33E28130-4E1E-4676-835A-98395C3BC3BB" },
            new[] { "Videos", "18989B1D-99B5-455B-841C-AB7C74E4DDFC" },
            new[] { "Music", "4BD8D571-6D19-48D3-BE97-422220080E43" },
            new[] { "Desktop", "B4BFCC3A-DB2C-424C-B029-7FE99A87C641" },
        };

        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);
        [DllImport("shell32.dll")] static extern int SHSetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, [MarshalAs(UnmanagedType.LPWStr)] string path);

        public static string GetPath(string id)
        {
            IntPtr p;
            if (SHGetKnownFolderPath(new Guid(id), 0, IntPtr.Zero, out p) != 0) return null;
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }

        public static bool SetPath(string id, string path) { return SHSetKnownFolderPath(new Guid(id), 0, IntPtr.Zero, path) == 0; }

        public static List<UserFolder> ReadFolders(bool measure)
        {
            var list = new List<UserFolder>();
            if (!Win.IsWindows) return list;
            foreach (var k in Known)
            {
                var f = new UserFolder { Name = k[0], Id = k[1], Path = GetPath(k[1]) ?? "" };
                f.OneDrive = f.Path.IndexOf("\\OneDrive", StringComparison.OrdinalIgnoreCase) >= 0;
                if (measure) f.Bytes = Fs.SizeOf(f.Path);
                list.Add(f);
            }
            return list;
        }

        // the usual new place: X:\Users\<you>\<Folder>
        public static string TargetFor(string drive, string folderName)
        {
            string user = Environment.UserName;
            return System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.Combine(drive, "Users"), user), folderName);
        }

        public static string HomeFor(string folderName)
        {
            return System.IO.Path.Combine(UserDirs.Home, folderName);
        }

        public class Result { public int Copied, Failed, LeftBehind; public long Bytes; public bool Switched; public List<string> Problems = new List<string>(); }

        // 1. copy everything (nothing deleted yet)  2. check every copy  3. point Windows at the new place  4. delete the originals
        public static Result Move(string from, string to, Func<string, bool> switchTo, Action<string> log)
        {
            var r = new Result();
            if (!Directory.Exists(from)) { r.Problems.Add("Folder not found: " + from); return r; }
            string unsafeWhy = PrepareTarget(to);
            if (unsafeWhy != null) { r.Problems.Add(unsafeWhy + " Nothing was changed."); return r; }
            var copied = new List<string>();
            CopyTree(from, to, r, copied, log);
            if (r.Failed > 0) { r.Problems.Insert(0, r.Failed + " files could not be copied; nothing was changed. Close programs using them and try again."); return r; }
            if (switchTo != null && !switchTo(to)) { r.Problems.Add("Windows did not accept the new place; your files are still in " + from + " (a copy is in " + to + ")."); return r; }
            r.Switched = true;
            foreach (var f in copied)
            {
                bool gone = false;
                try { gone = Win.IsWindows ? SafeDelete.Delete(f) : Del(f); } catch { }
                if (!gone) r.LeftBehind++;
            }
            RemoveEmptyDirs(from);
            if (r.LeftBehind > 0) r.Problems.Add(r.LeftBehind + " files were in use and stay in " + from + "; delete them later.");
            return r;
        }

        // a copy where every file is read and written through checked handles (links are skipped, never followed)
        public static Result CopyChecked(string src, string dst)
        {
            var r = new Result(); var copied = new List<string>();
            CopyTree(src, dst, r, copied, null);
            return r;
        }

        static void CopyTree(string src, string dst, Result r, List<string> copied, Action<string> log)
        {
            DirectoryInfo di;
            try { di = new DirectoryInfo(src); if ((di.Attributes & FileAttributes.ReparsePoint) != 0) return; } catch { return; }
            try { SafeFile.MakeDir(dst); } catch (Exception e) { r.Failed++; r.Problems.Add(dst + ": " + e.Message); return; }
            FileInfo[] files; DirectoryInfo[] dirs;
            try { files = di.GetFiles(); dirs = di.GetDirectories(); } catch (Exception e) { r.Failed++; r.Problems.Add(src + ": " + e.Message); return; }
            foreach (var f in files)
            {
                string target = Path.Combine(dst, f.Name);
                try
                {
                    // a file already there counts only if it is the same, byte for byte (same size isn't enough:
                    // it may be another version, or something someone else put there)
                    if (!(File.Exists(target) && SameContent(f.FullName, target)))
                    {
                        if (File.Exists(target)) { if (Win.IsWindows) SafeDelete.Delete(target); else Del(target); }
                        SafeFile.Copy(f.FullName, target);   // read and written through checked handles: a link can't redirect it
                    }
                    if (new FileInfo(target).Length != f.Length) throw new IOException("copy is a different size");
                    copied.Add(f.FullName); r.Copied++; r.Bytes += f.Length;
                }
                catch (Exception e) { r.Failed++; if (r.Problems.Count < 20) r.Problems.Add(f.FullName + ": " + e.Message); }
            }
            foreach (var d in dirs) CopyTree(d.FullName, Path.Combine(dst, d.Name), r, copied, log);
        }

        static bool Del(string f) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); return true; }

        public static bool SameContent(string a, string b)
        {
            try
            {
                using (var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (x.Length != y.Length) return false;
                    var bx = new byte[1 << 20]; var by = new byte[1 << 20];
                    while (true)
                    {
                        int n = x.Read(bx, 0, bx.Length);
                        if (n == 0) return true;
                        int m = 0; while (m < n) { int k = y.Read(by, m, n - m); if (k == 0) return false; m += k; }
                        for (int i = 0; i < n; i++) if (bx[i] != by[i]) return false;
                    }
                }
            }
            catch { return false; }
        }

        // The new place becomes one of your folders, so it has to be yours. On a drive other than C:, Windows lets every
        // account on the PC make and change folders at the top. So: never into a folder (or one on the way) that another
        // account made, which could read, change or swap your files; the folders Elixar makes are set up like C:\Users
        // (Users) and like your own folder there (only you, Windows and administrators).
        public static string PrepareTarget(string to)
        {
            if (!Win.IsWindows) { Directory.CreateDirectory(to); return null; }
            string full = Path.GetFullPath(to).TrimEnd('\\');
            string root = Path.GetPathRoot(full);
            string fs = ""; try { fs = new DriveInfo(root).DriveFormat ?? ""; } catch { }
            bool acl = fs.Equals("NTFS", StringComparison.OrdinalIgnoreCase) || fs.Equals("ReFS", StringComparison.OrdinalIgnoreCase);
            System.Security.Principal.SecurityIdentifier me;
            using (var id = System.Security.Principal.WindowsIdentity.GetCurrent()) me = id.User;
            var parts = full.Substring(root.Length).Split('\\').Where(x => x.Length > 0).ToList();
            string cur = root.TrimEnd('\\');
            for (int i = 0; i < parts.Count; i++)
            {
                cur = cur + "\\" + parts[i];
                if (Directory.Exists(cur))
                {
                    if (!SafeDelete.NoLinks(cur)) return cur + " is a link to another place.";
                    if (acl)
                    {
                        System.Security.Principal.SecurityIdentifier o = null;
                        try { o = (System.Security.Principal.SecurityIdentifier)new DirectoryInfo(cur).GetAccessControl(System.Security.AccessControl.AccessControlSections.Owner).GetOwner(typeof(System.Security.Principal.SecurityIdentifier)); } catch { }
                        if (!TrustedOwner(o, me))
                            return cur + " was made by another account on this PC" + (o == null ? "" : " (" + AccountName(o) + ")") + ", which could read or change your files there. Choose another drive, or remove that folder first.";
                    }
                    continue;
                }
                // made with its rights in one step: setting them afterwards, by name, could land on whatever another account
                // put there a moment later (a link to one of Windows' folders, say)
                try
                {
                    bool usersLevel = i == 0 && parts.Count >= 2 && parts[0].Equals("Users", StringComparison.OrdinalIgnoreCase);
                    if (acl) Directory.CreateDirectory(cur, usersLevel ? UsersAcl() : PrivateAcl(me)); else Directory.CreateDirectory(cur);
                }
                catch (Exception e) { return cur + ": couldn't be made (" + e.Message + ")."; }
                if (!SafeDelete.NoLinks(cur)) return cur + " is a link to another place.";
                if (!acl) continue;
                try
                {
                    var made = new DirectoryInfo(cur).GetAccessControl();
                    if (!TrustedOwner((System.Security.Principal.SecurityIdentifier)made.GetOwner(typeof(System.Security.Principal.SecurityIdentifier)), me) || !made.AreAccessRulesProtected)
                        return cur + " was made by someone else at the same moment.";
                }
                catch (Exception e) { return cur + ": couldn't be checked (" + e.Message + ")."; }
            }
            return null;
        }

        static readonly System.Security.Principal.SecurityIdentifier TrustedInstaller = new System.Security.Principal.SecurityIdentifier("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");
        public static bool TrustedOwner(System.Security.Principal.SecurityIdentifier o, System.Security.Principal.SecurityIdentifier me)
        {
            if (o == null) return false;
            return o.Equals(me) || o.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid) ||
                   o.IsWellKnown(System.Security.Principal.WellKnownSidType.LocalSystemSid) || o.Equals(TrustedInstaller);
        }
        static string AccountName(System.Security.Principal.SecurityIdentifier s)
        {
            try { return s.Translate(typeof(System.Security.Principal.NTAccount)).Value; } catch { return s.Value; }
        }
        static System.Security.AccessControl.FileSystemAccessRule Rule(System.Security.Principal.IdentityReference who, System.Security.AccessControl.FileSystemRights r)
        {
            return new System.Security.AccessControl.FileSystemAccessRule(who, r,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Allow);
        }
        static System.Security.Principal.SecurityIdentifier Wk(System.Security.Principal.WellKnownSidType t) { return new System.Security.Principal.SecurityIdentifier(t, null); }
        // like C:\Users: Windows and administrators change it, everyone else can look in
        public static System.Security.AccessControl.DirectorySecurity UsersAcl()
        {
            var ds = new System.Security.AccessControl.DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            ds.AddAccessRule(Rule(Wk(System.Security.Principal.WellKnownSidType.LocalSystemSid), System.Security.AccessControl.FileSystemRights.FullControl));
            ds.AddAccessRule(Rule(Wk(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid), System.Security.AccessControl.FileSystemRights.FullControl));
            ds.AddAccessRule(Rule(Wk(System.Security.Principal.WellKnownSidType.BuiltinUsersSid), System.Security.AccessControl.FileSystemRights.ReadAndExecute));
            return ds;
        }
        // like your folder in C:\Users: you, Windows and administrators
        public static System.Security.AccessControl.DirectorySecurity PrivateAcl(System.Security.Principal.SecurityIdentifier me)
        {
            var ds = new System.Security.AccessControl.DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            ds.AddAccessRule(Rule(me, System.Security.AccessControl.FileSystemRights.FullControl));
            ds.AddAccessRule(Rule(Wk(System.Security.Principal.WellKnownSidType.LocalSystemSid), System.Security.AccessControl.FileSystemRights.FullControl));
            ds.AddAccessRule(Rule(Wk(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid), System.Security.AccessControl.FileSystemRights.FullControl));
            try { ds.SetOwner(me); } catch { }
            return ds;
        }

        static void RemoveEmptyDirs(string dir)
        {
            try
            {
                foreach (var d in Directory.GetDirectories(dir)) RemoveEmptyDirs(d);
                if (Directory.GetFileSystemEntries(dir).Length == 0 && !Protect.IsProtected(dir)) SafeDelete.RemoveEmptyDir(dir);
            }
            catch { }
        }

        // ---- Steam games ----
        static readonly Regex VdfPair = new Regex("\"(?<k>[^\"]+)\"\\s+\"(?<v>[^\"]*)\"", RegexOptions.Compiled);

        public static List<string> SteamLibraries(string steamPath)
        {
            var libs = new List<string>();
            if (string.IsNullOrEmpty(steamPath)) return libs;
            libs.Add(steamPath);
            try
            {
                string vdf = Path.Combine(Path.Combine(steamPath, "steamapps"), "libraryfolders.vdf");
                if (File.Exists(vdf) && new FileInfo(vdf).Length < (4 << 20))   // Steam's folder is open to everyone: a real one is small
                    foreach (Match m in VdfPair.Matches(File.ReadAllText(vdf)))
                        if (m.Groups["k"].Value == "path") libs.Add(m.Groups["v"].Value.Replace("\\\\", "\\"));
            }
            catch { }
            return libs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static readonly char[] BadNameChars = Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', '"', '|', '?', '*' }).Concat(Enumerable.Range(0, 32).Select(i => (char)i)).Distinct().ToArray();
        public static bool PlainFolderName(string dir)
        {
            // one plain name: no folder separators, "..", or characters Windows doesn't allow in a name (those made Path.Combine
            // throw - found by fuzzing: a crafted Steam file stopped the Games list)
            return !string.IsNullOrEmpty(dir) && dir.Length <= 255 && dir.IndexOfAny(new[] { '\\', '/', ':' }) < 0 && dir.IndexOfAny(BadNameChars) < 0
                && dir.Trim().Trim('.').Length > 0 && !dir.Contains("..");
        }

        public static SteamGame ParseManifest(string acfText, string library)
        {
            string name = null, dir = null; long size = 0;
            foreach (Match m in VdfPair.Matches(acfText ?? ""))
            {
                string k = m.Groups["k"].Value, v = m.Groups["v"].Value;
                if (k == "name" && name == null) name = v;
                else if (k == "installdir" && dir == null) dir = v;
                else if (k == "SizeOnDisk" && size == 0) long.TryParse(v, out size);
            }
            if (name == null || dir == null) return null;
            // the folder name comes from a file any program can change: one plain name, nothing that climbs out of the library
            if (!PlainFolderName(dir)) return null;
            return new SteamGame { Name = name, Library = library, Folder = Path.Combine(Path.Combine(Path.Combine(library, "steamapps"), "common"), dir), Bytes = size };
        }

        public static List<SteamGame> SteamGamesOn(string drive, string steamPath)
        {
            var games = new List<SteamGame>();
            foreach (var lib in SteamLibraries(steamPath).Where(l => l.StartsWith(drive, StringComparison.OrdinalIgnoreCase)))
                try
                {
                    foreach (var acf in Directory.GetFiles(Path.Combine(lib, "steamapps"), "appmanifest_*.acf"))
                    {
                        if (new FileInfo(acf).Length > (1 << 20)) continue;
                        var g = ParseManifest(File.ReadAllText(acf), lib);
                        if (g != null) games.Add(g);
                    }
                }
                catch { }
            return games.OrderByDescending(g => g.Bytes).ToList();
        }

        // other fixed drives with room
        public static List<DriveInfo> TargetDrives()
        {
            var list = new List<DriveInfo>();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                    try { if (d.DriveType == DriveType.Fixed && d.IsReady && !d.Name.StartsWith("C", StringComparison.OrdinalIgnoreCase) && d.DriveFormat == "NTFS") list.Add(d); } catch { }
            }
            catch { }
            return list.OrderByDescending(d => d.AvailableFreeSpace).ToList();
        }
    }

    // ============================ Docker ============================
    public static class Docker
    {
        // Only Docker Desktop's own copy in Program Files, signed by Docker. A docker.exe found through PATH could sit in a
        // folder any program can write to (for example one in your user folder), and Elixar would run it as administrator.
        public static string Exe()
        {
            string pf = Win.ProgramFiles;
            string std = Path.Combine(pf ?? "", @"Docker\Docker\resources\bin\docker.exe");
            if (!File.Exists(std)) return null;
            if (Win.IsWindows && !Trust.SignedBy(std, Trust.DockerInc)) return null;
            return std;
        }

        // Docker reads its settings, sign-in helpers and plugins from folders in your account that any program you run can
        // change (%USERPROFILE%\.docker). Run as administrator, it would hand those administrator rights. So Elixar runs
        // Docker's prune with your normal rights, just as typing it in a command window would.
        public static string Prune(string exe)
        {
            if (!Win.IsWindows || !Sys.IsAdmin()) return Sys.Run(exe, "system prune -f", 30 * 60 * 1000);
            string outFile = Path.Combine(UserDirs.Temp, "elixar-docker-" + Guid.NewGuid().ToString("N") + ".txt");
            int code;
            Unelevated.Start(Install.CmdExe, PruneArgs(exe, outFile), 30 * 60 * 1000, out code);
            string text = ReadOwnOutput(outFile);
            try { SafeDelete.Delete(outFile); } catch { }
            return text;
        }
        public static string PruneArgs(string exe, string outFile) { return "/d /c \"\"" + exe + "\" system prune -f > \"" + outFile + "\" 2>&1\""; }

        // the text the unelevated Docker wrote: only a plain file with one name (never a link to another file), at most 64 KB
        static string ReadOwnOutput(string file)
        {
            try
            {
                if (!File.Exists(file) || !SafeDelete.RealPathMatches(file) || SmartScan.Links(file) != 1) return "";
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var buf = new byte[Math.Min(fs.Length, 65536)];
                    int n = fs.Read(buf, 0, buf.Length);
                    return System.Text.Encoding.UTF8.GetString(buf, 0, n);
                }
            }
            catch { return ""; }
        }

        // "Total reclaimed space: 1.2GB" -> bytes
        public static long ParseReclaimed(string output)
        {
            var m = Regex.Match(output ?? "", @"Total reclaimed space:\s*([\d.]+)\s*([kKMG]?B)");
            if (!m.Success) return 0;
            double v; if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return 0;
            switch (m.Groups[2].Value.ToUpperInvariant()) { case "KB": v *= 1e3; break; case "MB": v *= 1e6; break; case "GB": v *= 1e9; break; }
            return (long)v;
        }
    }
}
