// Self-test for 1.2.72: a faster scan. Folders are counted the fast Windows way (with the same answer as before), the
// cleaning list is measured several items at once, and the shared lists used while measuring are made safely from many threads.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CDriveCleaner
{
    public static class SelfTest1272
    {
        static void Run(Action<bool, string> check, string name, Func<string> test)
        {
            string why;
            try { why = test(); }
            catch (Exception ex)
            {
                var at = (ex.StackTrace ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Contains("CDriveCleaner.")).Take(4);
                why = "ERROR " + ex.GetType().Name + ": " + ex.Message + " @ " + string.Join(" < ", at);
            }
            check(why == null, name + (why == null ? "" : "  (" + why + ")"));
        }

        public static void All(string root, Action<bool, string> check)
        {
            string R = Path.Combine(root, "t1272"); Directory.CreateDirectory(R);

            Run(check, "Fast count: a folder's size comes out the same as the plain way (deep folders, long paths, links not followed)", () =>
            {
                // Windows writes the listing into this layout: one field off and the names are read wrong (in 1.2.72's first
                // build an empty name sent the count round the same folder forever)
                if (!Fs.FindDataLayoutOk()) return "the folder-listing layout doesn't match Windows' (592 bytes, name at 44)";
                string top = Path.Combine(R, "tree");
                var rnd = new Random(7); long expect = 0;
                for (int i = 0; i < 40; i++)
                {
                    string d = Path.Combine(top, "d" + (i % 7), "sub" + (i % 3), "x" + i);
                    Directory.CreateDirectory(d);
                    int n = rnd.Next(0, 5000); File.WriteAllBytes(Path.Combine(d, "f" + i + ".bin"), new byte[n]); expect += n;
                }
                // a long path (over 260 characters)
                if (Win.IsWindows)
                {
                    string deep = top; while (deep.Length < 300) deep = Path.Combine(deep, "a-rather-long-folder-name");
                    try { Directory.CreateDirectory(@"\\?\" + deep); File.WriteAllBytes(@"\\?\" + Path.Combine(deep, "deep.bin"), new byte[1234]); expect += 1234; } catch { }
                    // a folder whose name ends in a dot, next to one without: each counted once, as itself
                    try
                    {
                        Directory.CreateDirectory(@"\\?\" + Path.Combine(top, "dot.")); File.WriteAllBytes(@"\\?\" + Path.Combine(top, "dot.", "a.bin"), new byte[777]); expect += 777;
                        Directory.CreateDirectory(Path.Combine(top, "dot")); File.WriteAllBytes(Path.Combine(top, "dot", "b.bin"), new byte[55]); expect += 55;
                    }
                    catch { }
                    // a junction to a big folder: not counted
                    string big = Path.Combine(R, "big"); Directory.CreateDirectory(big); File.WriteAllBytes(Path.Combine(big, "big.bin"), new byte[100000]);
                    try { Sys.Run("cmd.exe", "/c mklink /J \"" + Path.Combine(top, "link") + "\" \"" + big + "\"", 15000); } catch { }
                }
                Fs.FastSizeOff = true; long plain = Fs.SizeOf(top); Fs.FastSizeOff = false;
                long fast = Fs.SizeOf(top);
                // the plain way can't read past 260 characters on every Windows: the fast way counts those too
                if (!Win.IsWindows && fast != plain) return "fast " + fast + " vs plain " + plain;
                if (Win.IsWindows && fast < plain) return "fast " + fast + " is less than plain " + plain;
                if (Win.IsWindows && (fast != expect || Fs.FastSize(top) != expect)) return "expected " + expect + ", got " + fast;
                if (Fs.SizeOf(Path.Combine(R, "missing")) != 0) return "a missing folder isn't 0";
                return null;
            });

            Run(check, "Other apps' web caches: any Electron app is found by its folders; only Chromium's cache folders go, never its settings or local data", () =>
            {
                string roaming = Path.Combine(R, "Roaming"), local = Path.Combine(R, "Local");
                string slack = Path.Combine(roaming, "Slack"), notion = Path.Combine(roaming, "Notion"), vendorApp = Path.Combine(local, "Vendor", "App");
                foreach (var app in new[] { slack, notion, vendorApp })
                {
                    Directory.CreateDirectory(Path.Combine(app, "Cache", "Cache_Data")); File.WriteAllBytes(Path.Combine(app, "Cache", "Cache_Data", "f_000001"), new byte[3000]);
                    Directory.CreateDirectory(Path.Combine(app, "Code Cache", "js")); File.WriteAllBytes(Path.Combine(app, "Code Cache", "js", "a"), new byte[1000]);
                    Directory.CreateDirectory(Path.Combine(app, "Local Storage", "leveldb")); File.WriteAllText(Path.Combine(app, "Local Storage", "leveldb", "000003.log"), "your notes");
                    File.WriteAllText(Path.Combine(app, "Preferences"), "{}");
                }
                // not Electron: a folder named Cache without Chromium's files next to it; and Discord (its own item)
                // (even with a "Preferences" file and a "Cache" folder: only folders that only Chromium makes count)
                string other = Path.Combine(roaming, "SomeTool"); Directory.CreateDirectory(Path.Combine(other, "Cache")); File.WriteAllText(Path.Combine(other, "Cache", "data.db"), "needed");
                File.WriteAllText(Path.Combine(other, "Preferences"), "{}");
                // an Electron app's own "cache" right inside it, not laid out like Chromium's, is the app's too
                string figma = Path.Combine(roaming, "Figma"); File.WriteAllText(Path.Combine(Directory.CreateDirectory(figma).FullName, "Preferences"), "{}");
                Directory.CreateDirectory(Path.Combine(figma, "GPUCache")); File.WriteAllBytes(Path.Combine(figma, "GPUCache", "data_1"), new byte[200]);
                string own = Path.Combine(figma, "cache"); Directory.CreateDirectory(own); File.WriteAllText(Path.Combine(own, "offline.db"), "the app's");
                if (MoreCaches.RealChromiumCache(own) || !MoreCaches.RealChromiumCache(Path.Combine(slack, "Cache")) || !MoreCaches.RealChromiumCache(Path.Combine(slack, "GPUCache")))
                    return "Chromium's cache layout isn't told apart";
                // an Electron app's own "cache" deeper down is the app's, not Chromium's
                string plug = Path.Combine(slack, "plugins", "cache"); Directory.CreateDirectory(plug); File.WriteAllText(Path.Combine(plug, "x"), "the app's");
                string discord = Path.Combine(roaming, "discord"); Directory.CreateDirectory(Path.Combine(discord, "Cache")); File.WriteAllText(Path.Combine(discord, "Preferences"), "{}");
                MoreCaches.ElectronRootsOverride = () => new List<string> { roaming, local };
                try
                {
                    var apps = MoreCaches.ElectronApps().Select(a => a[1]).ToList();
                    if (apps.Count != 4 || !apps.Contains(slack) || !apps.Contains(notion) || !apps.Contains(vendorApp) || !apps.Contains(figma)) return "apps: " + string.Join(", ", apps.Select(Path.GetFileName));
                    var item = MoreCaches.Items().First(i => i.Name.StartsWith("Other apps' web caches"));
                    if (item.Measure() != 3 * 4000 + 200) return "measured " + item.Measure();
                    item.Clean(x => { });
                    foreach (var app in new[] { slack, notion, vendorApp })
                    {
                        if (Directory.GetFiles(Path.Combine(app, "Cache"), "*", SearchOption.AllDirectories).Length > 0) return "a cache was left";
                        if (!File.Exists(Path.Combine(app, "Local Storage", "leveldb", "000003.log")) || !File.Exists(Path.Combine(app, "Preferences"))) return "your data was touched";
                    }
                    if (!File.Exists(Path.Combine(other, "Cache", "data.db"))) return "a non-Electron app's Cache folder was cleared";
                    if (!File.Exists(Path.Combine(plug, "x"))) return "a cache folder deeper inside an app was cleared";
                    if (!File.Exists(Path.Combine(own, "offline.db"))) return "an app's own cache folder was cleared";
                    if (File.Exists(Path.Combine(figma, "GPUCache", "data_1"))) return "the app's GPU cache was left";
                    return null;
                }
                finally { MoreCaches.ElectronRootsOverride = null; }
            });

            Run(check, "Browser website storage: only Service Worker caches of browser profiles (a review item, never ticked by itself)", () =>
            {
                string ud = Path.Combine(R, "Chrome User Data"), prof = Path.Combine(ud, "Default");
                Directory.CreateDirectory(Path.Combine(prof, "Service Worker", "CacheStorage", "abc")); File.WriteAllBytes(Path.Combine(prof, "Service Worker", "CacheStorage", "abc", "x"), new byte[500]);
                Directory.CreateDirectory(Path.Combine(prof, "Service Worker", "Database")); File.WriteAllText(Path.Combine(prof, "Service Worker", "Database", "MANIFEST"), "keep");
                File.WriteAllText(Path.Combine(prof, "Login Data"), "passwords");
                MoreCaches.BrowserRootsOverride = () => new List<string> { ud };
                try
                {
                    var item = MoreCaches.Items().First(i => i.Name.StartsWith("Browser website storage"));
                    if (item.Tier != Tier.Review || item.DefaultOn) return "it would be ticked by itself";
                    if (item.Measure() != 500) return "measured " + item.Measure();
                    item.Clean(x => { });
                    if (Directory.GetFiles(Path.Combine(prof, "Service Worker", "CacheStorage"), "*", SearchOption.AllDirectories).Length > 0) return "left";
                    if (!File.Exists(Path.Combine(prof, "Service Worker", "Database", "MANIFEST")) || !File.Exists(Path.Combine(prof, "Login Data"))) return "other data was touched";
                    return null;
                }
                finally { MoreCaches.BrowserRootsOverride = null; }
            });

            Run(check, "Developer caches: Deno's downloads go, its scripts' saved data stays; never the pnpm store, Bun's or Yarn 2's cache (hard links / run from)", () =>
            {
                var l = MoreCaches.DevCaches();
                if (l.Any(d => d.IndexOf("pnpm", StringComparison.OrdinalIgnoreCase) >= 0 || d.IndexOf(".bun", StringComparison.OrdinalIgnoreCase) >= 0 || d.IndexOf("Berry", StringComparison.OrdinalIgnoreCase) >= 0))
                    return "listed: " + string.Join(", ", l);
                if (l.Any(d => d.EndsWith("deno", StringComparison.OrdinalIgnoreCase) || d.IndexOf("location_data", StringComparison.OrdinalIgnoreCase) >= 0)) return "all of Deno's folder";
                if (!l.Any(d => d.EndsWith(Path.Combine("deno", "deps"), StringComparison.OrdinalIgnoreCase))) return "Deno's downloads missing";
                return null;
            });

            Run(check, "Counting Windows' protected leftovers switches on the right to read only, never the right to write (other items are counted at the same time)", () =>
            {
                string d = Path.Combine(R, "prot"); Directory.CreateDirectory(d); File.WriteAllBytes(Path.Combine(d, "a"), new byte[10]);
                BackupRights.RestoreOnForTest = true;
                long n = WinLeftovers.MeasureProtected(d);
                if (n != 10) return "measured " + n;
                if (BackupRights.RestoreOnForTest) return "the right to write was on while counting";
                BackupRights.With(() => { }, null);
                if (!BackupRights.RestoreOnForTest) return "removing lost its rights";
                return null;
            });

            Run(check, "Business agent: the new items are each account's own; the PC's shared launcher cache (GOG, in ProgramData) is counted once", () =>
            {
                // the unpacked driver installers sit on C: once for the whole PC (not in an account's folders)
                var items = MoreCaches.Items().Where(i => !i.Name.StartsWith("Unpacked driver installers")).ToList();
                if (MoreCaches.Items().First(i => i.Name.StartsWith("Unpacked driver installers")).PerAccount) return "the driver installers would be counted in every account";
                if (!items.All(i => i.PerAccount)) return "not marked as each account's: " + string.Join(", ", items.Where(i => !i.PerAccount).Select(i => i.Name));
                var cats = Caches.Items().Where(i => i.Name.StartsWith("Microsoft Teams") || i.Name.StartsWith("Developer caches") || i.Name.StartsWith("WhatsApp")).ToList();
                if (cats.Count != 3 || !cats.All(i => i.PerAccount)) return "older items without a path in Where";
                if (Win.IsWindows || Catalog.WindowsOnLinux)
                {
                    bool withGog = MoreCaches.LauncherCaches().Any(d => d.IndexOf("GOG.com", StringComparison.OrdinalIgnoreCase) >= 0);
                    MoreCaches.AccountOnly = true;
                    bool later; try { later = MoreCaches.LauncherCaches().Any(d => d.IndexOf("GOG.com", StringComparison.OrdinalIgnoreCase) >= 0); } finally { MoreCaches.AccountOnly = false; }
                    if (!withGog && !string.IsNullOrEmpty(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))) return "GOG missing";
                    if (later) return "GOG counted again for another account";
                }
                return null;
            });

            Run(check, "Old JetBrains versions: the caches of older versions go, the newest of each IDE and Toolbox stay", () =>
            {
                string jb = Path.Combine(R, "JetBrains");
                foreach (var d in new[] { "IntelliJIdea2024.1", "IntelliJIdea2025.2", "PyCharm2023.3", "Rider2025.1", "Rider2024.3", "Toolbox" }) Directory.CreateDirectory(Path.Combine(jb, d));
                var old = MoreCaches.OldJetBrains(jb).Select(Path.GetFileName).OrderBy(x => x).ToList();
                if (string.Join(",", old) != "IntelliJIdea2024.1,Rider2024.3") return "old: " + string.Join(",", old);
                return null;
            });

            Run(check, "Old installers in Downloads: setup files of installed apps over 60 days old go to Undo; new ones, other apps' and other files stay", () =>
            {
                string dl = Path.Combine(R, "Downloads"); Directory.CreateDirectory(dl);
                Func<string, int, string> make = (n, days) => { string f = Path.Combine(dl, n); File.WriteAllBytes(f, new byte[100]); File.SetLastWriteTime(f, DateTime.Now.AddDays(-days)); return f; };
                string chrome = make("ChromeSetup.exe", 90), vlc = make("vlc-3.0.20-win64.exe", 200), fresh = make("Firefox Installer.exe", 5), notInstalled = make("Blender-4.2-windows-x64.msi", 300),
                       doc = make("report.pdf", 300), bare = make("setup.exe", 300), app = make("App Installer.exe", 300),
                       part = make("art-studio-setup.exe", 300), git = make("Git-2.43.0-64-bit.exe", 300), earth = make("google-earth-pro-setup.exe", 300),
                       gh = make("GitKraken-amd64.exe", 300), obs = make("OBS-Studio-30.0-Full-Installer-x64.exe", 300),
                       putty = make("putty.exe", 300);
                MoreCaches.DownloadsOverride = () => dl;
                MoreCaches.InstalledOverride = () => new List<string> { "Google Chrome", "VLC media player", "Mozilla Firefox", "App Installer", "Samsung Smart Switch", "Git", "OBS Studio", "PuTTY release 0.81 (64-bit)" };
                try
                {
                    if (MoreCaches.ProductOf("ChromeSetup.exe") != "chrome" || MoreCaches.ProductOf("vlc-3.0.20-win64.exe") != "vlc" || MoreCaches.ProductOf("Firefox Installer (1).exe") != "firefox") return "names: " + MoreCaches.ProductOf("ChromeSetup.exe") + "/" + MoreCaches.ProductOf("vlc-3.0.20-win64.exe");
                    if (MoreCaches.NameHas(new List<string> { "github", "desktop" }, "git") || !MoreCaches.NameHas(new List<string> { "google", "earth", "pro" }, "googleearth")) return "whole words";
                    if (MoreCaches.LooksInstaller("putty.exe") || !MoreCaches.LooksInstaller("putty-64bit-0.81-installer.msi") || !MoreCaches.LooksInstaller("vlc-3.0.20-win64.exe")) return "setup files told apart";
                    var l = MoreCaches.OldInstallers(DateTime.Now).Select(Path.GetFileName).OrderBy(x => x).ToList();
                    if (string.Join(",", l) != "ChromeSetup.exe,Git-2.43.0-64-bit.exe,OBS-Studio-30.0-Full-Installer-x64.exe,vlc-3.0.20-win64.exe") return "found: " + string.Join(",", l);
                    var item = MoreCaches.Items().First(i => i.Name == "Old installers in Downloads");
                    if (item.DefaultOn || item.Tier != Tier.Review) return "it would be ticked by itself";
                    return null;
                }
                finally { MoreCaches.DownloadsOverride = null; MoreCaches.InstalledOverride = null; }
            });

            Run(check, "New cleaning items are in the list (AMD/Intel shaders, LiveKernelReports in crash dumps, other apps, website storage, developer, launchers, old installers) and translated", () =>
            {
                var names = Catalog.Build().Select(i => i.Name).ToList();
                var want = new[] { "AMD and Intel shader cache", "Other apps' web caches (Slack, Notion, Signal...)", "Browser website storage (Service Worker caches)",
                    "More developer caches (Deno, Unity, Rust, old JetBrains)", "Game launcher caches (Battle.net, Riot, Ubisoft, Roblox, GOG)", "Old installers in Downloads" };
                if (!Lx.On || Catalog.WindowsOnLinux) foreach (var w in want) if (!names.Contains(w)) return "missing: " + w;
                var crash = Catalog.Build().FirstOrDefault(i => i.Name == "Crash dumps");
                if (crash != null && !crash.Where.Contains("LiveKernelReports")) return "LiveKernelReports not in crash dumps";
                string keep = Lang.Code;
                try
                {
                    foreach (var lang in new[] { "he" })
                    {
                        Lang.Init(lang);
                        foreach (var w in want) if (Lang.T(w) == w) return "not in " + lang + ": " + w;
                    }
                }
                finally { Lang.Init(keep); }
                return null;
            });

            Run(check, "Names with right-to-left letters (\"invoice[RLO]fdp.exe\" shows as invoiceexe.pdf) are shown plainly and flagged in startup programs and browser extensions", () =>
            {
                string trick = "invoice\u202Efdp.exe";
                if (NameText.NoOverrides("Run " + trick + "?") != "Run invoice[?]fdp.exe?" || NameText.NoOverrides("\u200Fשלום\u200E") != "\u200Fשלום\u200E") return "pop-up text: " + NameText.NoOverrides(trick);
                if (!NameText.HasBidi(trick) || NameText.HasBidi("Google Chrome") || NameText.Plain(trick) != "invoice[?]fdp.exe" || NameText.Plain("a\r\nb") != "a  b") return "plain: " + NameText.Plain(trick);
                var e = new StartupEntry { Name = "Updater", File = @"C:\Users\me\AppData\Roaming\" + trick, Command = "\"" + trick + "\"", SigStatus = "Valid", Signer = "Contoso" };
                StartupApps.Judge(e);
                if (e.Flag != StartupFlag.Danger || !e.Why.Contains("right-to-left")) return "startup: " + e.Flag + " " + e.Why;
                var x = new BrowserExt { Name = "Docs\u202Eedit", Source = "Store" };
                BrowserExtensions.Judge(x);
                if (x.Level != CheckLevel.Danger) return "extension: " + x.Level;
                var ok = new StartupEntry { Name = "OneDrive", File = @"C:\Program Files\Microsoft OneDrive\OneDrive.exe", SigStatus = "Valid", Signer = "Microsoft" };
                StartupApps.Judge(ok);
                if (ok.Flag != StartupFlag.Ok) return "a normal entry was flagged";
                string keep = Lang.Code;
                try
                {
                    foreach (var lang in new[] { "he" })
                    {
                        Lang.Init(lang);
                        if (Lang.T(e.Why) == e.Why || Lang.T(x.Why) == x.Why) return "not in " + lang;
                    }
                }
                finally { Lang.Init(keep); }
                return null;
            });

            Run(check, "\"Open folder\" on a place another program wrote down opens only a real folder; a file there is shown, never started", () =>
            {
                string dir = Path.Combine(R, "AppDir"); Directory.CreateDirectory(dir);
                string exe = Path.Combine(dir, "payload.exe"); File.WriteAllText(exe, "MZ");
                var opened = new List<string>(); var selected = new List<string>();
                Shell.OpenOverride = p => opened.Add(p); Shell.SelectOverride = p => selected.Add(p);
                try
                {
                    Shell.OpenFolder(dir); Shell.OpenFolder("\"" + exe + "\"");
                    try { Shell.OpenFolder(Path.Combine(R, "nothing-here")); return "a missing place was opened"; } catch (IOException) { }
                    if (opened.Count != 1 || opened[0] != dir) return "opened: " + string.Join(", ", opened);
                    if (selected.Count != 1 || selected[0] != exe) return "selected: " + string.Join(", ", selected);
                    return null;
                }
                finally { Shell.OpenOverride = null; Shell.SelectOverride = null; }
            });

            Run(check, "Started with someone else's .NET code: an AppDomainManager loaded before Elixar's first line is noticed (even when its .config is gone)", () =>
            {
                if (EnvGuard.ForeignManager()) return "this test run itself has one";
                EnvGuard.ManagerOverride = () => new object();
                try { if (!EnvGuard.ForeignManager()) return "not noticed"; } finally { EnvGuard.ManagerOverride = null; }
                string exe = Path.Combine(R, "dl", "Elixar.exe"); Directory.CreateDirectory(Path.GetDirectoryName(exe)); File.WriteAllText(exe, "x");
                if (EnvGuard.PlantedFiles(exe).Count != 0) return "a clean folder";
                File.WriteAllText(exe + ".config", "<configuration/>");
                if (EnvGuard.PlantedFiles(exe).Count != 1) return "a planted .config not seen";
                return null;
            });

            Run(check, "A scheduled task with administrator rights is only ever made for Elixar's launcher in Program Files, never for another copy", () =>
            {
                if (!Win.IsWindows) return null;
                if (!Automation.ElevatedTaskOk(Automation.CreateCleanArgs(Install.Exe, "Sunday", "20:00")) || !Automation.ElevatedTaskOk(Automation.CreateKeepArgs(Install.Exe)) ||
                    !Automation.ElevatedTaskOk(Automation.CreateMailArgs(Install.Exe, "09:00")) || !Automation.ElevatedTaskOk(Automation.CreatePolicyCleanArgs(Install.Exe)))
                    return "Elixar's own schedules refused";
                string dl = Path.Combine(UserDirs.Home, "Downloads", "Elixar.exe");
                if (Automation.ElevatedTaskOk(Automation.CreateCleanArgs(dl, "Sunday", "20:00"))) return "an administrator task for a copy in Downloads was allowed";
                if (Automation.ElevatedTaskOk("/Create /F /TN x /TR \"C:\\Users\\me\\evil.exe\" /SC DAILY /RL HIGHEST")) return "any program allowed";
                if (!Automation.ElevatedTaskOk(Automation.CreateCheckArgs(dl, 10, "12:00"))) return "a normal (not administrator) task refused";
                string o; if (Automation.RunSchtasks(Automation.CreateCleanArgs(dl, "Sunday", "20:00"), out o) != -1 || !o.StartsWith("refused")) return "Task Scheduler was asked: " + o;
                return null;
            });

            Run(check, "The change log's lock, held by something that never lets go: only the first change waits, every change is still written", () =>
            {
                string keep = ChangeLog.OverrideFile; ChangeLog.OverrideFile = Path.Combine(R, "changes-lock.jsonl"); ChangeLog.ResetStuckForTest();
                var held = new ManualResetEvent(false); var done = new ManualResetEvent(false);
                var t = new Thread(() => { using (var m = new Mutex(false, @"Global\Elixar-ChangeLog")) { m.WaitOne(); held.Set(); done.WaitOne(20000); m.ReleaseMutex(); } }) { IsBackground = true };
                t.Start();
                try
                {
                    if (!held.WaitOne(5000)) return null;   // named locks not available here
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 5; i++) ChangeLog.Add("Test", "lock " + i, "x", "", "", "", false);
                    sw.Stop();
                    if (sw.ElapsedMilliseconds > 6000) return "5 changes took " + sw.ElapsedMilliseconds + " ms";
                    int n = File.ReadAllLines(ChangeLog.OverrideFile).Count(l => l.Contains("lock "));
                    if (n != 5) return n + " of 5 changes written";
                    return null;
                }
                finally { done.Set(); t.Join(5000); ChangeLog.OverrideFile = keep; ChangeLog.ResetStuckForTest(); }
            });

            Run(check, "Golden image: an old answer file is deleted by handle; one under a folder swapped for a link is left, and so is the link's target", () =>
            {
                string giRoot = Path.Combine(R, "gi"), real = Path.Combine(giRoot, "real"), victim = Path.Combine(giRoot, "victim");
                Directory.CreateDirectory(real); Directory.CreateDirectory(victim);
                string ans = Path.Combine(real, "Unattend.xml"); File.WriteAllText(ans, "<x/>");
                GoldenImage.AnswerCandidatesOverride = () => new List<string> { ans };
                try
                {
                    string r1 = GoldenImage.DeleteAnswerFiles(new[] { ans });
                    if (File.Exists(ans)) return "not deleted: " + r1;
                    if (!Win.IsWindows) return null;
                    // the BleachBit attack (CVE-2026-55567): the folder above the file becomes a junction to another folder
                    // that holds a file of the same name, after Elixar has looked
                    File.WriteAllText(ans, "<x/>"); string target = Path.Combine(victim, "Unattend.xml"); File.WriteAllText(target, "keep");
                    string moved = real + "-moved";
                    var listed = GoldenImage.AnswerCandidates();   // Elixar looks at the real file...
                    Directory.Move(real, moved);
                    var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + real + "\" \"" + victim + "\"") { UseShellExecute = false, CreateNoWindow = true });
                    p.WaitForExit(10000);
                    if (!Directory.Exists(real)) return null;   // junctions not available here
                    GoldenImage.AnswerCandidatesOverride = () => listed;
                    GoldenImage.DeleteAnswerFiles(new[] { ans });   // ...and the swap comes just before the delete
                    if (!File.Exists(target)) return "the file behind the junction was deleted";
                    return null;
                }
                finally { GoldenImage.AnswerCandidatesOverride = null; try { if (Directory.Exists(real)) Directory.Delete(real, false); } catch { } }
            });

            Run(check, "Free-space wipe: a link put where its folder goes (to Windows' folders, say) is removed as a link; the fill files go only onto the drive being wiped", () =>
            {
                if (!Win.IsWindows) return null;
                string wroot = Path.Combine(R, "wroot"), victim = Path.Combine(R, "wvictim"), wdir = Path.Combine(wroot, SecureWipe.FolderName);
                Directory.CreateDirectory(wroot); Directory.CreateDirectory(victim);
                File.WriteAllText(Path.Combine(victim, "0.tmp"), "keep");
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + wdir + "\" \"" + victim + "\"") { UseShellExecute = false, CreateNoWindow = true });
                p.WaitForExit(10000);
                if (!Directory.Exists(wdir)) return null;   // junctions not available here
                string err; long n = SecureWipe.FillForTest(wroot, 12L << 20, out err);
                if (File.ReadAllText(Path.Combine(victim, "0.tmp")) != "keep") return "a file behind the link was overwritten";
                if (n <= 0) return "nothing written: " + err;
                if (Directory.Exists(wdir) && (new DirectoryInfo(wdir).Attributes & FileAttributes.ReparsePoint) != 0) return "the link is still there";
                return null;
            });

            Run(check, "OneDrive \"online-only\" and other attribute changes go through a handle checked to be the file itself: a folder swapped for a link, or a link file, never passes the change on to a Windows file", () =>
            {
                if (!Win.IsWindows) return null;
                string od = Path.Combine(R, "od"), victim = Path.Combine(R, "od-victim");
                Directory.CreateDirectory(od); Directory.CreateDirectory(victim);
                string vf = Path.Combine(victim, "kernel.dll"); File.WriteAllText(vf, "sys");
                var before = File.GetAttributes(vf);
                // a plain file in a real folder: the change is made (the decide step sees its real attributes)
                string own = Path.Combine(od, "own.txt"); File.WriteAllText(own, "x");
                uint seen = 0;
                if (!SafeDelete.SetAttributes(own, (a, tag) => { seen = a; return a | 0x2; })) return "a plain file couldn't be changed";
                if ((File.GetAttributes(own) & FileAttributes.Hidden) == 0) return "the change didn't land";
                if ((seen & 0x10) != 0) return "saw a folder";
                File.SetAttributes(own, FileAttributes.Normal);
                // a second name (hard link) for another file: its attributes are that file's too - refused
                string hl = Path.Combine(od, "second-name.txt");
                try { Sys.Run("cmd.exe", "/c mklink /H \"" + hl + "\" \"" + vf + "\"", 15000); } catch { }
                if (File.Exists(hl))
                {
                    if (SafeDelete.SetAttributes(hl, (a, tag) => a | 0x6)) return "changed a file through its second name (hard link)";
                    if (File.GetAttributes(vf) != before) return "the other name's file got new attributes";
                    File.Delete(hl);
                }
                // not a OneDrive file: "online-only" leaves it alone
                if (OneDrive.MakeOnlineOnly(own, new OneDriveAccount { Folder = od })) return "a file that isn't OneDrive's was changed";
                // a folder in the path is a link to somewhere else: refused, the file behind it untouched
                string link = Path.Combine(od, "sub");
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + victim + "\"") { UseShellExecute = false, CreateNoWindow = true });
                p.WaitForExit(10000);
                if (!Directory.Exists(link)) return null;   // junctions not available here
                bool asked = false;
                if (SafeDelete.SetAttributes(Path.Combine(link, "kernel.dll"), (a, tag) => { asked = true; return a | 0x2 | 0x4 | 0x1; })) return "changed a file through a link";
                if (asked) return "looked at a file through a link";
                if (File.GetAttributes(vf) != before) return "the file behind the link was changed";
                if (OneDrive.MakeOnlineOnly(Path.Combine(link, "kernel.dll"), new OneDriveAccount { Folder = od })) return "online-only went through the link";
                if (File.GetAttributes(vf) != before) return "the file behind the link was changed by online-only";
                // the link itself, named as the file: what's opened is the link entry, never the folder behind it
                uint linkAttrs = 0; uint linkTag = 0;
                SafeDelete.SetAttributes(link, (a, tag) => { linkAttrs = a; linkTag = tag; return null; });
                if (linkAttrs != 0 && (linkAttrs & 0x400) == 0) return "followed the link instead of opening it";
                if (linkAttrs != 0 && linkTag != 0xA0000003) return "wrong tag for a junction: " + linkTag.ToString("X");
                if ((File.GetAttributes(victim) & FileAttributes.Hidden) != 0) return "the folder behind the link was changed";
                return null;
            });

            Run(check, "A folder swapped for a link just after it was checked (the race a local attacker would try): delete, remove-empty-folder, attribute change and the file shredder all refuse, the files behind the link stay as they were", () =>
            {
                if (!Win.IsWindows) return null;
                // in the user folder, outside AppData: the shredder (rightly) never works in AppData, where the test's own folder is
                string home = Path.Combine(UserDirs.Home, "ElixarRaceTest-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                string box = Path.Combine(home, "race"), victim = Path.Combine(home, "race-victim");
                Directory.CreateDirectory(box); Directory.CreateDirectory(victim);
                File.WriteAllText(Path.Combine(victim, "a.txt"), "keep"); Directory.CreateDirectory(Path.Combine(victim, "e"));
                int n = 0, swapAt = 1; bool linked = false;
                Func<bool> reset = () =>
                {
                    SafeDelete.RaceForTest = null;
                    try { if (Directory.Exists(box) && (new DirectoryInfo(box).Attributes & FileAttributes.ReparsePoint) != 0) Directory.Delete(box, false); } catch { }
                    try { if (Directory.Exists(box + "-old")) Directory.Delete(box + "-old", true); } catch { }
                    Directory.CreateDirectory(box); File.WriteAllText(Path.Combine(box, "a.txt"), "mine"); Directory.CreateDirectory(Path.Combine(box, "e"));
                    n = 0; linked = false;
                    SafeDelete.RaceForTest = () =>
                    {
                        if (++n != swapAt) return;
                        Directory.Move(box, box + "-old");
                        var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + box + "\" \"" + victim + "\"") { UseShellExecute = false, CreateNoWindow = true });
                        p.WaitForExit(10000);
                        linked = Directory.Exists(box) && (new DirectoryInfo(box).Attributes & FileAttributes.ReparsePoint) != 0;
                    };
                    return true;
                };
                Func<string> victimOk = () =>
                {
                    if (!File.Exists(Path.Combine(victim, "a.txt")) || File.ReadAllText(Path.Combine(victim, "a.txt")) != "keep") return "the file behind the link was changed or deleted";
                    if ((File.GetAttributes(Path.Combine(victim, "a.txt")) & (FileAttributes.Hidden | FileAttributes.System)) != 0) return "the file behind the link got new attributes";
                    if (!Directory.Exists(Path.Combine(victim, "e"))) return "the folder behind the link was removed";
                    return null;
                };
                try
                {
                    reset();
                    if (SafeDelete.Delete(Path.Combine(box, "a.txt"))) return linked ? "delete went through the link" : null;
                    if (!linked) return null;   // junctions not available here
                    string bad = victimOk(); if (bad != null) return "delete: " + bad;

                    reset();
                    if (SafeDelete.RemoveEmptyDir(Path.Combine(box, "e"))) return "remove-empty-folder went through the link";
                    bad = victimOk(); if (bad != null) return "remove folder: " + bad;

                    reset();
                    if (SafeDelete.SetAttributes(Path.Combine(box, "a.txt"), (a, t) => a | 0x6)) return "attributes changed through the link";
                    bad = victimOk(); if (bad != null) return "attributes: " + bad;

                    reset(); swapAt = 2;   // the shredder: first its read-only step, then the check of the file it holds open
                    string err;
                    if (SecureWipe.Shred(Path.Combine(box, "a.txt"), 1, out err)) return "the shredder went through the link";
                    bad = victimOk(); if (bad != null) return "shredder: " + bad;
                    if (n < 2) return "the shredder never reached its second check (" + err + ")";

                    // and with nothing swapped, the same calls still work
                    SafeDelete.RaceForTest = null; swapAt = 99; reset(); SafeDelete.RaceForTest = null;
                    if (!SecureWipe.Shred(Path.Combine(box, "a.txt"), 1, out err)) return "a normal shred failed: " + err;
                    if (!SafeDelete.RemoveEmptyDir(Path.Combine(box, "e"))) return "a normal empty folder wasn't removed";
                    return victimOk();
                }
                finally
                {
                    SafeDelete.RaceForTest = null;
                    try { if (Directory.Exists(box) && (new DirectoryInfo(box).Attributes & FileAttributes.ReparsePoint) != 0) Directory.Delete(box, false); } catch { }
                    try { if (!Directory.Exists(box) || (new DirectoryInfo(box).Attributes & FileAttributes.ReparsePoint) == 0) Directory.Delete(home, true); } catch { }   // never with a link inside
                }
            });

            Run(check, "Text other programs write (an app's name and uninstall command, a phone's app list, a fleet PC's error text) can't freeze Elixar: crafted huge texts are handled in moments, normal ones as before", () =>
            {
                Func<Action, long> ms = a => { var w = System.Diagnostics.Stopwatch.StartNew(); a(); return w.ElapsedMilliseconds; };
                string spaces = "a" + new string(' ', 200000) + "x";
                string drives = "C:\\x " + string.Concat(Enumerable.Repeat("C:\\a ", 6500));
                string bigDrives = "C:\\x " + string.Concat(Enumerable.Repeat("C:\\a ", 50000));
                long t;
                if ((t = ms(() => Leftovers.StripVersion(spaces))) > 3000) return "app name: " + t + " ms";
                if (Leftovers.StripVersion("7-Zip 23.01 (x64)") != "7-Zip") return "app name no longer tidied: " + Leftovers.StripVersion("7-Zip 23.01 (x64)");
                if ((t = ms(() => AppsData.ProgramsIn(drives))) > 3000) return "uninstall command: " + t + " ms";
                if ((t = ms(() => AppsData.ProgramsIn(bigDrives))) > 3000) return "very long uninstall command: " + t + " ms";
                if (AppsData.RiskyPrograms(bigDrives, p => true).Count != 1) return "a command too long to check isn't counted as risky";
                var progs = AppsData.ProgramsIn("\"C:\\Program Files\\App\\unins000.exe\" /S");
                if (progs.Count != 1 || progs[0] != "C:\\Program Files\\App\\unins000.exe") return "a normal uninstall command isn't read right: " + string.Join("|", progs);
                List<StorageSplit> sp;
                string phone = "==T\n" + string.Concat(Enumerable.Repeat("package=a ", 20000)) + "\n";
                if ((t = ms(() => Android.ParseApps(phone, out sp))) > 3000) return "phone app list: " + t + " ms";
#if BUSINESS
                if ((t = ms(() => CureProtocol.NoPaths("C:\\" + new string(' ', 200000) + "x"))) > 3000) return "a PC's error text: " + t + " ms";
                string np = CureProtocol.NoPaths("Access denied: C:\\Users\\dana\\AppData\\x.tmp");
                if (np != "Access denied: <path>") return "a path in an error text isn't hidden: " + np;
                string longPath = CureProtocol.NoPaths("Error at C:\\Users\\dana\\" + new string('d', 1500));
                if (longPath.Contains("dana")) return "a path cut at the length limit shows the user name";
#endif
                return null;
            });

            Run(check, "Games: a Steam game file (in Steam's folder, which every program can change) naming its folder \"..\\..\\Windows\" is ignored, and a huge planted Steam file is skipped", () =>
            {
                string steam = Path.Combine(R, "steam-planted"), apps = Path.Combine(steam, "steamapps");
                Directory.CreateDirectory(apps);
                File.WriteAllText(Path.Combine(apps, "appmanifest_300.acf"), "\"AppState\" { \"appid\" \"300\" \"name\" \"Planted\" \"installdir\" \"..\\\\..\\\\..\\\\Windows\" \"SizeOnDisk\" \"1\" }");
                File.WriteAllText(Path.Combine(apps, "appmanifest_301.acf"), "\"AppState\" { \"appid\" \"301\" \"name\" \"Real\" \"installdir\" \"RealGame\" \"SizeOnDisk\" \"1\" }");
                using (var f = new FileStream(Path.Combine(apps, "appmanifest_302.acf"), FileMode.Create)) f.SetLength(2 << 20);
                Games.SteamOverride = () => steam;
                try
                {
                    var l = Games.Steam();
                    if (l.Any(g => g.Name == "Planted" || g.Folder.Contains(".."))) return "a folder outside the library was listed: " + string.Join(", ", l.Select(g => g.Folder));
                    if (!l.Any(g => g.Name == "Real")) return "a normal game was dropped";
                    if (Mover.PlainFolderName("..") || Mover.PlainFolderName("a\\b") || Mover.PlainFolderName("C:x") || !Mover.PlainFolderName("Half-Life 2")) return "folder name rule";
                    if (Mover.SteamLibraries(steam).Count != 1) return "libraries";
                    return null;
                }
                finally { Games.SteamOverride = null; }
            });

            Run(check, "Browser databases, packed tighter: a database full of deleted rows' space gets smaller, keeps every row and checks whole; the original goes to Undo and comes back; a tight one is left alone; passwords and cookies are never on the list", () =>
            {
                string dir = Path.Combine(R, "browser-db"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
                string prof = Path.Combine(dir, "Chrome", "Default"); Directory.CreateDirectory(prof);
                string hist = Path.Combine(prof, "History");
                using (var db = new SqliteDb(hist, true))
                {
                    db.Exec("CREATE TABLE urls (id INTEGER PRIMARY KEY, url TEXT, data BLOB)");
                    db.Exec("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 3000) INSERT INTO urls SELECT i, 'https://example.com/' || i, randomblob(1000) FROM n");
                    db.Exec("DELETE FROM urls WHERE id % 10 <> 0");
                }
                string notDb = Path.Combine(prof, "Top Sites"); File.WriteAllText(notDb, "not a database");
                if (CookieKeep.FreeBytes(notDb) != 0) return "a file that isn't a database has free space";
                string liar = Path.Combine(prof, "Favicons");
                var hdr = new byte[4096]; System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0").CopyTo(hdr, 0);
                hdr[16] = 0; hdr[17] = 1; hdr[36] = hdr[37] = hdr[38] = hdr[39] = 0xFF;   // page 65536, 4 billion free pages
                File.WriteAllBytes(liar, hdr);
                if (CookieKeep.FreeBytes(liar) > 4096) return "a crafted header claims " + CookieKeep.FreeBytes(liar) + " bytes";
                File.Delete(liar);
                long free = CookieKeep.FreeBytes(hist), size0 = new FileInfo(hist).Length;
                if (free < 2000000) return "free space read from the header: " + free;
                if (CookieKeep.ChromiumDbs.Any(n => n.Contains("Login") || n.Contains("Cookies")) || CookieKeep.FirefoxDbs.Any(n => n.Contains("logins") || n.Contains("key4") || n.Contains("cookies"))) return "passwords or cookies are on the list";
                string undo = Path.Combine(dir, "undo"); Directory.CreateDirectory(undo);
                CookieKeep.WorkOverride = Path.Combine(dir, "work"); Quarantine.OverrideRoot = undo;
                CookieKeep.ShrinkFilesOverride = ff => ff ? new List<string>() : new List<string> { hist, notDb };
                try
                {
                    var log = new List<string>();
                    long saved = CookieKeep.Shrink(CookieKeep.ShrinkFiles(false), null, log.Add);
                    long size1 = new FileInfo(hist).Length;
                    if (saved < 2000000 || size1 >= size0 - 2000000) return "packed: saved " + saved + ", " + size0 + " -> " + size1 + " | " + string.Join(" | ", log);
                    using (var db = new SqliteDb(hist, false))
                    {
                        var n = db.Rows("SELECT count(*), 'x' FROM urls");
                        if (n.Count != 1 || n[0].Key != 300) return "rows after packing: " + (n.Count > 0 ? n[0].Key.ToString() : "?");
                        var ok = db.Rows("SELECT 0, quick_check FROM pragma_quick_check");
                        if (ok.Count != 1 || ok[0].Value != "ok") return "not whole after packing";
                    }
                    if (File.ReadAllText(notDb) != "not a database") return "a file that isn't a database was changed";
                    var batch = Quarantine.List().FirstOrDefault(b => b.Kind == "browser-db");
                    if (batch == null || batch.Items.Count != 1) return "Undo: " + (batch == null ? "none" : batch.Items.Count.ToString());
                    if (Directory.Exists(CookieKeep.WorkOverride) && Directory.GetDirectories(CookieKeep.WorkOverride).Length > 0) return "work copies left";
                    // already tight: nothing changes, no new Undo entry
                    if (CookieKeep.Shrink(new[] { hist }, null, null) != 0 || Quarantine.List().Count(b => b.Kind == "browser-db") != 1) return "a second pack changed something";
                    File.WriteAllText(hist + "-journal", "a journal of the packed file");   // left by the browser after packing
                    Quarantine.Restore(batch, null);
                    if (new FileInfo(hist).Length != size0) return "Undo didn't bring the original back";
                    if (File.Exists(hist + "-journal")) return "Undo left the packed file's journal next to the original";
                    // the Cleaner items
                    var items = Privacy.Items().Where(i => i.Name.StartsWith("Browser databases, packed tighter")).ToList();
                    if (items.Count != 2 || items.Any(i => i.Privacy || i.Tier != Tier.Review || i.Procs.Length == 0)) return "Cleaner items";
                    if (items[0].Measure() < 2000000) return "the item's size: " + items[0].Measure();
                    return null;
                }
                finally { CookieKeep.WorkOverride = null; Quarantine.OverrideRoot = null; CookieKeep.ShrinkFilesOverride = null; }
            });

            Run(check, "Browser databases and cookie files, safety: a file with a special (virtual) table is refused, too little free space leaves it alone, a journal in use makes the whole swap go back (the original untouched, nothing in Undo), a planted C:\\AMD with thousands of folders can't stall the scan", () =>
            {
                string dir = Path.Combine(R, "browser-db-2"); if (Directory.Exists(dir)) Directory.Delete(dir, true);
                string prof = Path.Combine(dir, "Default"); Directory.CreateDirectory(prof);
                Func<string, string> bloated = name =>
                {
                    string f = Path.Combine(prof, name);
                    using (var db = new SqliteDb(f, true))
                    {
                        db.Exec("CREATE TABLE urls (id INTEGER PRIMARY KEY, data BLOB)");
                        db.Exec("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 3000) INSERT INTO urls SELECT i, randomblob(1000) FROM n");
                        db.Exec("DELETE FROM urls WHERE id % 10 <> 0");
                    }
                    return f;
                };
                string undo = Path.Combine(dir, "undo"); Directory.CreateDirectory(undo);
                CookieKeep.WorkOverride = Path.Combine(dir, "work"); Quarantine.OverrideRoot = undo;
                try
                {
                    // a virtual table (a special module): refused, left as it was
                    string vt = bloated("Shortcuts");
                    bool made = false;
                    foreach (var mod in new[] { "fts5(x)", "fts4(x)", "rtree(id, a, b)" })
                        try { using (var db = new SqliteDb(vt, false)) db.Exec("CREATE VIRTUAL TABLE v USING " + mod); made = true; break; } catch { }
                    if (made)
                    {
                        long len = new FileInfo(vt).Length; var log = new List<string>();
                        if (CookieKeep.Shrink(new[] { vt }, null, log.Add) != 0 || new FileInfo(vt).Length != len) return "a file with a virtual table was packed";
                        if (!string.Join(" ", log).Contains("special table")) return "virtual table: " + string.Join(" | ", log);
                    }
                    // too little free space: left alone
                    string h = bloated("History"); long h0 = new FileInfo(h).Length;
                    using (var db = CookieKeep.OpenUntrusted(h))
                    {
                        if (db.Rows("PRAGMA trusted_schema", 0)[0].Key != 0) return "the schema is trusted";
                        if (db.Rows("PRAGMA temp_store", 0)[0].Key != 2) return "SQLite's scratch files would go to your Temp folder";
                    }
                    CookieKeep.FreeOverride = () => 100L << 20;
                    var log2 = new List<string>();
                    if (CookieKeep.Shrink(new[] { h }, null, log2.Add) != 0 || new FileInfo(h).Length != h0 || !string.Join(" ", log2).Contains("free space")) return "low free space: " + string.Join(" | ", log2);
                    CookieKeep.FreeOverride = null;
                    if (Quarantine.List().Any(b => b.Kind == "browser-db")) return "Undo entries without a change";
                    // a write-ahead log in use (Windows locks it): nothing is swapped, the original and its log stay, no Undo entry
                    if (Win.IsWindows)
                    {
                        File.WriteAllBytes(h + "-wal", new byte[0]);
                        using (var hold = new FileStream(h + "-wal", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        {
                            var log3 = new List<string>();
                            CookieKeep.Shrink(new[] { h }, null, log3.Add);
                            if (new FileInfo(h).Length != h0) return "swapped while its log was in use: " + string.Join(" | ", log3);
                        }
                        if (!File.Exists(h + "-wal")) return "the log in use was lost";
                        var bb = Quarantine.List().FirstOrDefault(b => b.Kind == "browser-db");
                        if (bb != null && bb.Items.Count > 0) return "Undo kept " + bb.Items.Count + " items of a swap that went back";
                        File.Delete(h + "-wal");
                        using (var db = new SqliteDb(h, false)) { var ok = db.Rows("SELECT 0, quick_check FROM pragma_quick_check"); if (ok.Count != 1 || ok[0].Value != "ok") return "the original isn't whole after the swap went back"; }
                    }
                }
                finally { CookieKeep.WorkOverride = null; Quarantine.OverrideRoot = null; CookieKeep.FreeOverride = null; }
                // a planted C:\AMD: thousands of empty folders, the installer far away - not found, quickly
                string fakeC = Path.Combine(R, "fake-c-2"); if (Directory.Exists(fakeC)) Directory.Delete(fakeC, true);
                string amd = Path.Combine(fakeC, "AMD");
                for (int i = 0; i < 2100; i++) Directory.CreateDirectory(Path.Combine(amd, "d" + i.ToString("D4")));
                MoreCaches.SystemDriveOverride = () => fakeC;
                try
                {
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    if (MoreCaches.DriverExtracts().Count != 0) return "empty folders counted as an installer";
                    if (MoreCaches.LastLooked > 2001) return "looked at " + MoreCaches.LastLooked + " folders";
                    if (w.ElapsedMilliseconds > 5000) return "took " + w.ElapsedMilliseconds + " ms";
                }
                finally { MoreCaches.SystemDriveOverride = null; Directory.Delete(fakeC, true); }
                return null;
            });

            Run(check, "Clipboard item also clears Windows' clipboard history (Win+V) with Windows' own call; pinned items stay", () =>
            {
                var it = Privacy.Items().First(i => i.Name == "Clipboard");
                if (!it.Info.Contains("Win+V") || !it.Info.Contains("pinned")) return "the item doesn't say so";
                if (!Win.IsWindows || Environment.OSVersion.Version.Build < 17763) return null;
                string r = Sys.RunPowerShell(Privacy.ClipboardHistoryScript, 60000) ?? "";
                if (r.Contains("ParserError") || r.Contains("Unexpected token") || r.Contains("Missing ")) return "the script doesn't run: " + r;
                return null;
            });

            Run(check, "More space hogs: unpacked NVIDIA/AMD driver installers on C: (only folders that really hold an installer), Adobe media cache, iPhone/iPad update files, Java cache", () =>
            {
                string fakeC = Path.Combine(R, "fake-c"); if (Directory.Exists(fakeC)) Directory.Delete(fakeC, true);
                string nv = Path.Combine(fakeC, "NVIDIA", "DisplayDriver", "561.09", "Win11_x64", "International");
                Directory.CreateDirectory(nv); File.WriteAllBytes(Path.Combine(nv, "setup.exe"), new byte[300000]);
                string amd = Path.Combine(fakeC, "AMD"); Directory.CreateDirectory(amd); File.WriteAllText(Path.Combine(amd, "notes.txt"), "mine");
                MoreCaches.SystemDriveOverride = () => fakeC;
                try
                {
                    var l = MoreCaches.DriverExtracts();
                    if (l.Count != 1 || !l[0].EndsWith("NVIDIA")) return "found: " + string.Join(", ", l);
                    var it = MoreCaches.Items().First(i => i.Name.StartsWith("Unpacked driver installers"));
                    if (it.Tier != Tier.Review || it.DefaultOn || it.PerAccount || !it.Procs.Contains("setup")) return "driver item settings";
                    if (it.Measure() < 300000) return "measured " + it.Measure();
                    it.Clean(null);
                    if (Directory.Exists(Path.Combine(fakeC, "NVIDIA"))) return "the unpacked installer is still there";
                    if (!File.Exists(Path.Combine(amd, "notes.txt"))) return "a folder without an installer in it was cleaned";
                    var names = MoreCaches.Items().Select(i => i.Name).ToList();
                    foreach (var n in new[] { "Adobe media cache (Premiere Pro, After Effects)", "iPhone and iPad update files", "Java cache" })
                        if (!names.Contains(n)) return "missing item: " + n;
                    if (MoreCaches.Items().First(i => i.Name == "iPhone and iPad update files").Tier != Tier.Review) return "iPhone updates must be Review";
                    MoreCaches.AdobeMediaCaches(); MoreCaches.AppleDeviceUpdates(); MoreCaches.JavaCache();
                    return null;
                }
                finally { MoreCaches.SystemDriveOverride = null; }
            });

            Run(check, "Undo, putting back: no folder is made through a link in the way, not even an empty one", () =>
            {
                if (!Win.IsWindows) return null;
                string box = Path.Combine(R, "undo-src"), back = Path.Combine(R, "undo-back"), victim = Path.Combine(R, "undo-victim");
                Directory.CreateDirectory(box); Directory.CreateDirectory(back); Directory.CreateDirectory(victim);
                string f = Path.Combine(box, "doc.txt"); File.WriteAllText(f, "mine");
                string link = Path.Combine(back, "a");
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + victim + "\"") { UseShellExecute = false, CreateNoWindow = true });
                p.WaitForExit(10000);
                if (!Directory.Exists(link)) return null;
                var said = new List<string>();
                long moved = Quarantine.MoveTree(f, Path.Combine(link, "new", "doc.txt"), s => said.Add(s));
                if (moved != 0) return "moved through the link";
                if (Directory.Exists(Path.Combine(victim, "new"))) return "a folder was made behind the link";
                if (!File.Exists(f)) return "the file was lost";
                return null;
            });

            Run(check, "Text from outside that can't be a path never stops a list or the log: a startup entry made to break the reading doesn't hide the ones after it", () =>
            {
                // the parsers never throw, whatever they get
                foreach (var bad in new[] { "a|b c", "\"<>|", "x\u0000y", "\uD800bad", new string('|', 5000) })
                {
                    StartupApps.ExeOf(bad); ContextMenus.ProgramOf(bad); Health.AppName(bad); MoreCaches.ProductOf(bad); MoreCaches.LooksInstaller(bad); Explain.SearchUrl(bad);
                }
                // the log's address filter: still hides addresses, and a long crafted line takes no time
                if (Redact.Emails("mail john.doe@example.com now") != "mail j***@example.com now") return "redact: " + Redact.Emails("mail john.doe@example.com now");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Redact.Emails(string.Concat(Enumerable.Repeat("a.", 15000)) + "@"); Redact.Emails(new string('a', 30000) + "@");
                if (sw.ElapsedMilliseconds > 2000) return "a long line took " + sw.ElapsedMilliseconds + " ms";
                if (!Win.IsWindows) return null;
                // a key of the test's own (never the real Run key): a broken entry first, a real-looking one after it
                string key = @"Software\ElixarSelfTest\Run-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key))
                    {
                        k.SetValue("aaa-broken", "a|b \"<>|");
                        k.SetValue("zzz-hidden", @"C:\Users\Public\evil\run.exe");
                    }
                    StartupApps.SourcesOverride = new[] { new StartupApps.Src { Id = "hkcu-run", Hive = Microsoft.Win32.RegistryHive.CurrentUser, View = Microsoft.Win32.RegistryView.Default, Key = key,
                                                                                ApprovedHive = Microsoft.Win32.RegistryHive.CurrentUser, ApprovedKey = key + "-approved", Label = "test" } };
                    var l = StartupApps.Read(false);
                    if (!l.Any(e => e.Name == "zzz-hidden")) return "the entry after the broken one was hidden (" + l.Count + " read)";
                    if (!l.Any(e => e.Name == "aaa-broken")) return "the broken entry itself isn't listed";
                    return null;
                }
                finally
                {
                    StartupApps.SourcesOverride = null;
                    try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\ElixarSelfTest", false); } catch { }
                }
            });

            Run(check, "Context menus: an entry made to break the reading (a \"|\" in its command) doesn't hide the list; a script tool run on your files is still flagged", () =>
            {
                if (!Win.IsWindows) return null;
                string tk = @"Software\ElixarSelfTest\Menus-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(tk + @"\HKCU\*\shell\aaa-broken\command")) k.SetValue("", "a|b <x>");
                    using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(tk + @"\HKCU\*\shell\zzz-evil\command")) k.SetValue("", @"rundll32.exe C:\Users\Public\x.dll,Run %1");
                    Microsoft.Win32.Registry.CurrentUser.CreateSubKey(tk + @"\HKLM").Dispose();
                    ContextMenus.ClassesOverride = () => new List<Tuple<string, Microsoft.Win32.RegistryKey>> {
                        Tuple.Create("HKLM", Microsoft.Win32.Registry.CurrentUser.OpenSubKey(tk + @"\HKLM", true)), Tuple.Create("HKCU", Microsoft.Win32.Registry.CurrentUser.OpenSubKey(tk + @"\HKCU", true)) };
                    ContextMenus.BlockedOverride = () => Microsoft.Win32.Registry.CurrentUser.CreateSubKey(tk + @"\Blocked");
                    List<MenuEntry> l;
                    try { l = ContextMenus.Read(); } catch (Exception ex) { return "the list didn't load: " + ex.Message; }
                    var evil = l.FirstOrDefault(e => e.Key.EndsWith("zzz-evil", StringComparison.OrdinalIgnoreCase));
                    if (evil == null) return "the entry after the broken one is hidden";
                    if (evil.Level != CheckLevel.Warn) return "the script-tool entry isn't flagged: " + evil.Level;
                    var bad = l.FirstOrDefault(e => e.Key.EndsWith("aaa-broken", StringComparison.OrdinalIgnoreCase));
                    if (bad == null) return "the broken entry isn't listed";
                    return null;
                }
                finally
                {
                    ContextMenus.ClassesOverride = null; ContextMenus.BlockedOverride = null;
                    try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\ElixarSelfTest", false); } catch { }
                }
            });

            Run(check, "What says something about you stays where only administrators can read: the scheduled clean's log goes to the same locked log as the window's, the sites you stay signed in to into a private folder", () =>
            {
                if (!Win.IsWindows || !Sys.IsAdmin()) return null;
                string marker = "selftest-log-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                Automation.Log(marker);
                string logs = Paths.LogIn("cleaner-log.txt"), open = Paths.FileIn("cleaner-log.txt");
                if (!File.Exists(logs) || !File.ReadAllText(logs).Contains(marker)) return "the scheduled log isn't in " + logs;
                if (File.Exists(open) && File.ReadAllText(open).Contains(marker)) return "the scheduled log is in the folder every account can read";
                string priv = Paths.PrivateIn("selftest-private.txt"), dir = Path.GetDirectoryName(priv);
                if (!dir.EndsWith("\\private", StringComparison.OrdinalIgnoreCase) || !Locked.IsLocked(dir)) return "the private folder: " + dir;
                var users = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinUsersSid, null);
                var rules = new DirectoryInfo(dir).GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier));
                foreach (System.Security.AccessControl.FileSystemAccessRule r in rules)
                    if (r.IdentityReference.Equals(users) && r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow) return "other accounts can open the private folder";
                return null;
            });

            Run(check, "Measuring several at once: Windows' folder lists and your profile are made once, safely, from many threads", () =>
            {
                var errors = new List<string>();
                Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 16 }, i =>
                {
                    try
                    {
                        if (Win.IsWindows && !Protect.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.Windows))) lock (errors) errors.Add("Windows not protected");
                        if (string.IsNullOrEmpty(UserDirs.Home)) lock (errors) errors.Add("no home");
                        if (string.IsNullOrEmpty(Paths.Data)) lock (errors) errors.Add("no data folder");
                    }
                    catch (Exception ex) { lock (errors) errors.Add(ex.GetType().Name); }
                });
                if (errors.Count > 0) return string.Join(", ", errors.Distinct());
                if (MainForm.MeasureThreads < 2) return "measured one by one";
                return null;
            });
        }
    }
}
