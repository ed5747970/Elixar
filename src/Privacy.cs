// Privacy: traces of what you did. Never ticked for you, never part of the weekly clean.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace CDriveCleaner
{
    public static class Privacy
    {
        static readonly string[] HistoryFiles = { "History", "History-journal", "Visited Links", "Top Sites", "Top Sites-journal", "Shortcuts", "Shortcuts-journal",
                                                  "Network Action Predictor", "Network Action Predictor-journal" };
        static readonly string[] CookieFiles = { "Cookies", "Cookies-journal", Path.Combine("Network", "Cookies"), Path.Combine("Network", "Cookies-journal") };

        public static List<string> BrowserRoots()
        {
            string L = UserDirs.Local;
            return new[] { Path.Combine(L, "Google", "Chrome", "User Data"), Path.Combine(L, "Microsoft", "Edge", "User Data"),
                           Path.Combine(L, "BraveSoftware", "Brave-Browser", "User Data") }.ToList();
        }

        // files with these names in every browser profile (Default, Profile 1, ...)
        public static List<string> ProfileFiles(IEnumerable<string> roots, string[] names)
        {
            var list = new List<string>();
            foreach (var root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var p in Directory.GetDirectories(root))
                    {
                        string n = Path.GetFileName(p);
                        if (n != "Default" && !n.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (var f in names) { string full = Path.Combine(p, f); if (File.Exists(full)) list.Add(full); }
                    }
                }
                catch { }
            }
            return list;
        }

        public static List<string> FirefoxCookies(string profilesRoot)
        {
            var list = new List<string>();
            try
            {
                if (!Directory.Exists(profilesRoot)) return list;
                foreach (var p in Directory.GetDirectories(profilesRoot))
                    foreach (var f in new[] { "cookies.sqlite", "cookies.sqlite-wal", "cookies.sqlite-shm" })
                    { string full = Path.Combine(p, f); if (File.Exists(full)) list.Add(full); }
            }
            catch { }
            return list;
        }

        static string KeepNote(List<string> keep) { return keep.Count == 0 ? "" : (Lang.Hebrew ? " · שומר " + keep.Count + " אתרים" : " · keeps " + keep.Count + (keep.Count == 1 ? " site" : " sites")); }
        static string KeepInfo(List<string> keep)
        {
            string few = string.Join(", ", keep.Take(4)) + (keep.Count > 4 ? (Lang.Hebrew ? " ועוד " : " and ") + (keep.Count - 4) + (Lang.Hebrew ? "" : " more") : "");
            return Lang.Hebrew ? "מסיר את העוגיות של כל שאר האתרים (עוקבים, אתרים שביקרת בהם פעם). נשארים מחוברים ל: " + few + ". הקובץ המקורי עובר לביטול ל-7 ימים."
                               : "Removes the cookies of every other site (trackers, sites you visited once). You stay signed in to: " + few + ". The original file goes to Undo for 7 days.";
        }
        static long Sum(IEnumerable<string> files) { long t = 0; foreach (var f in files) { try { t += new FileInfo(f).Length; } catch { } } return t; }
        static void DeleteAll(IEnumerable<string> files) { foreach (var f in files) Fs.Delete(f); }

        // registry lists of things you typed or opened (Run box, Explorer address bar, Explorer search, Open/Save dialogs)
        public static readonly string[] TraceKeys =
        {
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\OpenSavePidlMRU",
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\LastVisitedPidlMRU",
        };

        static long TraceSize()
        {
            long t = 0;
            if (!Win.IsWindows) return 0;
            foreach (var key in TraceKeys)
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(key))
                    {
                        if (k == null) continue;
                        foreach (var n in k.GetValueNames()) { var v = k.GetValue(n); t += v is byte[] ? ((byte[])v).Length : (v ?? "").ToString().Length * 2; }
                        foreach (var sub in k.GetSubKeyNames())
                            using (var sk = k.OpenSubKey(sub))
                                if (sk != null) foreach (var n in sk.GetValueNames()) { var v = sk.GetValue(n); t += v is byte[] ? ((byte[])v).Length : 16; }
                    }
                }
                catch { }
            }
            return t;
        }

        static void ClearTraces(Action<string> log)
        {
            foreach (var key in TraceKeys)
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(key, true))
                    {
                        if (k == null) continue;
                        var names = k.GetValueNames(); var subs = k.GetSubKeyNames();
                        foreach (var n in names) k.DeleteValue(n, false);
                        foreach (var sub in subs) k.DeleteSubKeyTree(sub, false);
                        RegLog.ClearedKey(k, null, names.Length, subs.Length, "Privacy: cleared the list of recently used items (what was in it is not written down)");
                    }
                }
                catch (Exception e) { if (log != null) log("  " + key + ": " + e.Message); }
            }
        }

        // Windows' clipboard history (Win+V, Windows 10 1809 and later): Windows' own call clears it; pinned items stay
        public const string ClipboardHistoryScript =
            "[void][Windows.ApplicationModel.DataTransfer.Clipboard,Windows.ApplicationModel.DataTransfer,ContentType=WindowsRuntime]; " +
            "if ([Windows.ApplicationModel.DataTransfer.Clipboard]::IsHistoryEnabled()) { if ([Windows.ApplicationModel.DataTransfer.Clipboard]::ClearHistory()) { 'cleared' } else { 'refused' } } else { 'off' }";
        static void ClearClipboardHistory(Action<string> log)
        {
            if (!Win.IsWindows || Environment.OSVersion.Version.Build < 17763) return;
            try
            {
                string r = (Sys.RunPowerShell(ClipboardHistoryScript, 20000) ?? "").Trim();
                if (log != null) log(r.EndsWith("cleared") ? "  Clipboard history (Win+V) cleared; pinned items kept" : r.EndsWith("off") ? "  Clipboard history (Win+V) is off" : r.EndsWith("refused") ? "  Clipboard history (Win+V): Windows didn't clear it (clear it yourself: Win+V > Clear all)" : "  Clipboard history: " + r);
            }
            catch (Exception e) { if (log != null) log("  Clipboard history: " + e.Message); }
        }

        public static List<CleanItem> Items()
        {
            string R = UserDirs.Roaming;
            string recent = Path.Combine(R, "Microsoft", "Windows", "Recent");
            string ff = Path.Combine(R, "Mozilla", "Firefox", "Profiles");
            var chromium = new[] { "chrome", "msedge", "brave" };
            var keep = Win.IsWindows || CookieKeep.ListFileOverride != null ? CookieKeep.Load() : new List<string>();
            Func<List<string>> history = () => ProfileFiles(BrowserRoots(), HistoryFiles);
            Func<List<string>> cookies = () => ProfileFiles(BrowserRoots(), CookieFiles);
            Func<List<string>> recentFiles = () =>
            {
                var l = new List<string>();
                try { if (Directory.Exists(recent)) l.AddRange(Directory.GetFiles(recent, "*.lnk")); } catch { }
                foreach (var sub in new[] { "AutomaticDestinations", "CustomDestinations" })
                    try { string d = Path.Combine(recent, sub); if (Directory.Exists(d)) l.AddRange(Directory.GetFiles(d)); } catch { }
                return l;
            };
            return new List<CleanItem>
            {
                new CleanItem { Name = "Browsing history (Chrome, Edge, Brave)", Tier = Tier.Review, Privacy = true, Where = "Browser profiles", Procs = chromium,
                    Info = "Sites you visited, the address-bar suggestions and the most-visited tiles. Passwords, bookmarks and saved logins are not touched. Close the browser first.",
                    Paths = () => history(), Measure = () => Sum(history()), Clean = log => DeleteAll(history()) },
                new CleanItem { Name = "Cookies (Chrome, Edge, Brave)", Tier = Tier.Review, Privacy = true, Where = "Browser profiles" + KeepNote(keep), Procs = chromium,
                    Info = keep.Count > 0 ? KeepInfo(keep) + " Close the browser first."
                                          : "Remove trackers and site data. You will be signed out of websites. Close the browser first. (Cookies to keep... keeps you signed in to the sites you choose.)",
                    Paths = () => cookies(), Measure = () => Sum(cookies()), Clean = log => { var k = CookieKeep.Load(); if (k.Count > 0) CookieKeep.Clean(CookieKeep.Dbs().Where(d => d.Browser != "Firefox"), k, log); else DeleteAll(cookies()); } },
                new CleanItem { Name = "Cookies (Firefox)", Tier = Tier.Review, Privacy = true, Where = ff + KeepNote(keep), Procs = new[] { "firefox" },
                    Info = keep.Count > 0 ? KeepInfo(keep) + " Your Firefox history and bookmarks are not touched."
                                          : "Remove trackers and site data. You will be signed out of websites. Your Firefox history and bookmarks are not touched.",
                    Paths = () => FirefoxCookies(ff), Measure = () => Sum(FirefoxCookies(ff)), Clean = log => { var k = CookieKeep.Load(); if (k.Count > 0) CookieKeep.Clean(CookieKeep.Dbs().Where(d => d.Browser == "Firefox"), k, log); else DeleteAll(FirefoxCookies(ff)); } },
                new CleanItem { PerAccount = true, Name = "Browser databases, packed tighter (Chrome, Edge, Brave)", Tier = Tier.Review, Where = "Browser profiles", Procs = chromium,
                    Info = "History, icons and autofill keep the space of what was deleted from them. Packed tighter, like the browser does now and then, they take less space and open faster. Nothing in them is removed; passwords and cookies aren't opened. Close the browser first. The old files go to Undo.",
                    Paths = () => CookieKeep.ShrinkFiles(false), Measure = () => CookieKeep.ShrinkFiles(false).Sum(f => CookieKeep.FreeBytes(f)), Clean = log => CookieKeep.Shrink(CookieKeep.ShrinkFiles(false), chromium, log) },
                new CleanItem { PerAccount = true, Name = "Browser databases, packed tighter (Firefox)", Tier = Tier.Review, Where = ff, Procs = new[] { "firefox" },
                    Info = "Firefox's history, icons and form data keep the space of what was deleted from them. Packed tighter, they take less space and open faster. Nothing in them is removed; passwords and cookies aren't opened. Close Firefox first. The old files go to Undo.",
                    Paths = () => CookieKeep.ShrinkFiles(true), Measure = () => CookieKeep.ShrinkFiles(true).Sum(f => CookieKeep.FreeBytes(f)), Clean = log => CookieKeep.Shrink(CookieKeep.ShrinkFiles(true), new[] { "firefox" }, log) },
                new CleanItem { Name = "Recent files and jump lists", Tier = Tier.Review, Privacy = true, Where = recent,
                    Info = "The lists of files you opened lately (Explorer Quick access, taskbar right-click lists). Also clears items you pinned in those lists. The files themselves are not touched.",
                    Paths = () => recentFiles(), Measure = () => Sum(recentFiles()), Clean = log => DeleteAll(recentFiles()) },
                new CleanItem { Name = "Typed history (Run box, Explorer, Open/Save)", Tier = Tier.Review, Privacy = true, Where = @"HKCU\...\Explorer",
                    Info = "What you typed in Win+R and Explorer's address and search bars, and the recent folders in Open/Save windows.",
                    Measure = TraceSize, Clean = ClearTraces },
                new CleanItem { Name = "Clipboard", Tier = Tier.Review, Privacy = true, Where = "Clipboard",
                    Info = "Empties what you last copied (a password or a message you copied stays there until you copy something else), and Windows' clipboard history (Win+V). Items you pinned there stay.",
                    Measure = () => -1, Clean = log => { IPhone.Sta(() => { try { System.Windows.Forms.Clipboard.Clear(); } catch { } return 0; }); ClearClipboardHistory(log); } },
                new CleanItem { Name = "DNS cache", Tier = Tier.Review, Privacy = true, Where = "Windows network cache",
                    Info = "The list of websites this PC looked up recently. Windows fills it again as you browse.",
                    Measure = () => -1, Clean = log => { try { var p = Process.Start(new ProcessStartInfo(Win.SystemExe("ipconfig.exe"), "/flushdns") { UseShellExecute = false, CreateNoWindow = true }); p.WaitForExit(30000); ChangeLog.Command("ipconfig.exe", "/flushdns", "", 0); } catch { } } },
            };
        }
    }
}
