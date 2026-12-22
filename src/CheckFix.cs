// Dashboard > Check & fix: one button for the everyday care of a PC. It checks, then shows what it found; only the safe
// fixes are ticked and nothing is done until you click Fix. Every fix is one Elixar already has (the weekly clean's Safe
// items, the Startup switch, winget updates, the Recycle Bin), so each one is logged and can be undone the same way.
// It's also the one summary of the PC's health: what PC health found (Defender, backups, crashes...) is listed with the
// fixes, grouped by how urgent it is, each with what was found, why it matters and what a click does. Those findings
// only open the tool or Windows page that deals with them; nothing about them is changed from here.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CDriveCleaner
{
    public enum FixKind { Clean, Startup, Updates, RecycleBin, Info, Finding }
    // how urgent: the groups the window shows, in this order
    public enum FixGroup { Now, Recommended, Decide, Info }

    public class FixItem
    {
        public FixKind Kind; public string Title = "", Detail = "", Tag = "", Right = "";
        public string Why = "", Does = "";        // why it matters / what ticking it (or its button) does, in plain words
        public FixGroup Group = FixGroup.Recommended;
        public HFind Finding;                     // Kind == Finding: what PC health found (its button opens a tool or a page)
        public long Bytes = -1; public bool On, Locked, Warning;
        public List<CleanItem> Cleans = new List<CleanItem>();
        public List<StartupEntry> Startups = new List<StartupEntry>();
        public List<AppUpdate> Updates = new List<AppUpdate>();
    }

    public class CheckReport
    {
        public List<FixItem> Items = new List<FixItem>();
        public long CanFree; public int SlowStartup = -1, Updates = -1; public string Disk = "", DiskLevel = "";
        public TimeSpan Took;
        public HealthReport Health;               // PC health's report, when the window asked for it (null: not known)
        public int In(FixGroup g) { return Items.Count(i => i.Group == g); }
    }

    public class FixResult { public long Freed; public int StartupOff, Updated, UpdateFailed; public string RestorePoint = ""; public List<string> Lines = new List<string>(); }

    public static class CheckFix
    {
        // self-test hooks
        public static Func<List<CleanItem>> CleansOverride;
        public static Func<List<StartupEntry>> StartupOverride;
        public static Func<StartupImpactData> ImpactOverride;
        public static Func<List<AppUpdate>> UpdatesOverride;
        public static Func<string> DiskOverride;          // "Healthy" / "Warning" / "Failing"
        public static Func<bool> RestartOverride;
        public static Func<string, bool> SetStartupOverride;   // name -> ok
        public static Func<string> RestorePointOverride;

        // startup programs you can start yourself when you need them: game launchers, chat, music, updaters.
        // Never security software, drivers' helpers (audio, touchpad, graphics) or anything that syncs your files.
        static readonly string[][] Optional =
        {
            new[] { "steam.exe", "Steam" }, new[] { "epicgameslauncher.exe", "Epic Games" }, new[] { "eadesktop.exe", "EA app" }, new[] { "origin.exe", "Origin" },
            new[] { "battle.net.exe", "Battle.net" }, new[] { "upc.exe", "Ubisoft Connect" }, new[] { "ubisoftconnect.exe", "Ubisoft Connect" }, new[] { "galaxyclient.exe", "GOG Galaxy" },
            new[] { "discord", "Discord" }, new[] { "spotify.exe", "Spotify" }, new[] { "skype.exe", "Skype" }, new[] { "zoom.exe", "Zoom" }, new[] { "slack.exe", "Slack" },
            new[] { "whatsapp", "WhatsApp" }, new[] { "telegram.exe", "Telegram" }, new[] { "ms-teams.exe", "Teams" }, new[] { "teams.exe", "Teams" },
            new[] { "ccxprocess.exe", "Adobe Creative Cloud" }, new[] { "creative cloud.exe", "Adobe Creative Cloud" }, new[] { "adobecollabsync.exe", "Adobe Acrobat sync" },
            new[] { "acrotray.exe", "Adobe Acrobat" }, new[] { "ituneshelper.exe", "iTunes helper" }, new[] { "utorrent.exe", "uTorrent" }, new[] { "qbittorrent.exe", "qBittorrent" },
            new[] { "opera_autoupdate", "Opera updater" }, new[] { "browser_assistant.exe", "Opera browser assistant" }, new[] { "cortana", "Cortana" },
        };

        public static string OptionalName(StartupEntry e)
        {
            string f = Path.GetFileName((e.File ?? "").Replace('/', '\\').Split('\\').Last()).ToLowerInvariant(), cmd = (e.Command ?? "").ToLowerInvariant();
            foreach (var o in Optional)
                if (o[0].EndsWith(".exe") ? f == o[0] : (f.Contains(o[0]) || cmd.Contains(o[0]))) return o[1];
            return null;
        }

        public static bool RestartPendingNow() { return RestartPending(); }

        static bool RestartPending()
        {
            if (RestartOverride != null) return RestartOverride();
            if (!Win.IsWindows) return false;
            try
            {
                using (var b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                using (var a = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
                using (var c = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
                    return a != null || c != null;
            }
            catch { return false; }
        }

        static string H(string en, string he) { return Lang.Hebrew ? he : en; }

        public static CheckReport Scan(Action<string> status) { return Scan(status, null); }

        // health: PC health's report (the Dashboard's recent one, or a fresh quiet check), read on this thread; null: none
        public static CheckReport Scan(Action<string> status, Func<HealthReport> health)
        {
            var started = DateTime.Now;
            var r = new CheckReport();
            Action<string> say = s => { if (status != null) status(s); };

            // 1. the Safe items (the same ones the weekly clean does)
            say("Measuring what can be cleaned safely...");
            var cleans = (CleansOverride != null ? CleansOverride() : Automation.AutoItems()).Where(i => i.Tier == Tier.Safe).ToList();
            var measured = new List<CleanItem>();
            foreach (var it in cleans) { long b = -1; try { b = it.Measure != null ? it.Measure() : -1; } catch { } it.Size = b; if (b > 0) measured.Add(it); }
            long safe = measured.Sum(i => i.Size);
            if (safe >= (50L << 20))
            {
                var top = measured.OrderByDescending(i => i.Size).Take(3).Select(i => i.Name + " " + Fs.Fmt(i.Size));
                r.Items.Add(new FixItem { Kind = FixKind.Clean, Title = "Clean the Safe items", Tag = "Safe", On = true, Bytes = safe, Right = Fs.Fmt(safe), Cleans = measured,
                                          Detail = string.Join(", ", top) + (measured.Count > 3 ? " and " + (measured.Count - 3) + " more" : "") + ". Open apps are skipped, never closed.",
                                          Why = H("Temporary files and caches that Windows and your apps make again when they need them: they only take space.", "קבצים זמניים ומטמונים ש-Windows והאפליקציות יוצרים מחדש כשצריך: הם רק תופסים מקום."),
                                          Does = H("Deletes them (about " + Fs.Fmt(safe) + "). Each one is listed in Logs.", "מוחק אותם (בערך " + Fs.Fmt(safe) + "). כל אחד מהם רשום ביומן.") });
            }
            r.CanFree = safe;

            // 2. startup programs you can start yourself
            say("Reading the programs that start with Windows...");
            var startup = new List<StartupEntry>();
            try { startup = StartupOverride != null ? StartupOverride() : StartupApps.Read(false); } catch { }
            StartupImpactData impact = null;
            try { impact = ImpactOverride != null ? ImpactOverride() : (Win.IsWindows ? StartupImpact.Read() : null); } catch { }
            var optional = startup.Where(e => e.Enabled && !e.Missing && e.Flag != StartupFlag.Danger && OptionalName(e) != null).ToList();
            if (!Policy.Allowed("startup.change")) optional.Clear();   // the company's policy decides (Policy manager)
            r.SlowStartup = optional.Count;
            if (optional.Count > 0)
            {
                long ms = optional.Sum(e => { var a = impact == null ? null : impact.For(e.File); return a == null ? 0 : a.AvgMs; });
                r.Items.Add(new FixItem { Kind = FixKind.Startup, Tag = "Safe", On = true, Startups = optional,
                                          Title = "Turn off " + optional.Count + " startup program" + (optional.Count == 1 ? "" : "s") + " you can open yourself when you need " + (optional.Count == 1 ? "it" : "them"),
                                          Right = ms >= 1000 ? "about " + (ms / 1000) + " s faster start" : "",
                                          Detail = string.Join(", ", optional.Select(OptionalName).Distinct()) + " - turn any back on in Tools > Startup.",
                                          Why = H("Each one makes Windows take longer to start and keeps running in the background.", "כל אחת מאריכה את עליית Windows וממשיכה לרוץ ברקע."),
                                          Does = H("Stops them starting with Windows. They still work when you open them, and Tools > Startup turns any back on.", "מונע מהן לעלות עם Windows. הן עדיין עובדות כשפותחים אותן, וכלים > הפעלה מחזיר כל אחת.") });
            }

            // 3. app updates from winget / the Microsoft Store
            say("Checking for app updates...");
            var ups = new List<AppUpdate>();
            try { if (UpdatesOverride != null) ups = UpdatesOverride(); else if (Win.IsWindows && WinGet.Available) { string e; ups = WinGet.List(out e); } } catch { }
            ups = ups.Where(u => WinGet.TrustedSource(u.Source)).ToList();
            r.Updates = ups.Count;
            if (!Policy.Allowed("apps.update")) ups.Clear();   // counted, but not offered: the company's policy decides
            if (ups.Count > 0)
                r.Items.Add(new FixItem { Kind = FixKind.Updates, Tag = "Safe", On = true, Updates = ups, Right = "",
                                          Title = "Update " + ups.Count + " app" + (ups.Count == 1 ? "" : "s"),
                                          Detail = string.Join(", ", ups.Take(6).Select(u => u.Name)) + (ups.Count > 6 ? " and " + (ups.Count - 6) + " more" : "") + " (from winget / Microsoft Store). An app that is open may be closed to update.",
                                          Why = H("Updates close security holes and fix bugs.", "עדכונים סוגרים פרצות אבטחה ומתקנים באגים."),
                                          Does = H("Installs the new versions with Windows' own winget. A restore point is made first.", "מתקין את הגרסאות החדשות עם winget של Windows. קודם נוצרת נקודת שחזור.") });

            // 4. the Recycle Bin: your decision, never ticked
            var bin = (CleansOverride != null ? CleansOverride() : Catalog.Build()).FirstOrDefault(i => i.Name == "Recycle Bin");
            if (bin != null)
            {
                long b = -1; try { b = bin.Measure(); } catch { }
                if (b >= (100L << 20))
                    r.Items.Add(new FixItem { Kind = FixKind.RecycleBin, Tag = "Your decision", On = false, Bytes = b, Right = Fs.Fmt(b), Cleans = new List<CleanItem> { bin },
                                              Title = "Empty the Recycle Bin", Detail = "Files you deleted. Look inside first if you're not sure.", Group = FixGroup.Decide,
                                              Why = H("Files you deleted still take space until the bin is emptied.", "קבצים שמחקתם עדיין תופסים מקום עד שמרוקנים את הסל."),
                                              Does = H("Empties the Recycle Bin for good: these files can't be put back afterwards.", "מרוקן את סל המיחזור לצמיתות: אי אפשר להחזיר את הקבצים האלה אחר כך.") });
            }

            // 5. how Windows and the disk are doing: information only
            say("Checking the disk and Windows...");
            string disk = "";
            try { disk = DiskOverride != null ? DiskOverride() : (Win.IsWindows ? DiskHealth.Read().Worst.ToString() : ""); } catch { }
            r.DiskLevel = disk;
            r.Disk = disk == "Failing" ? "Failing" : disk == "Warning" ? "Worn" : disk == "Healthy" ? "Good" : "Unknown";
            bool restart = RestartPending();
            string nothing = H("Nothing is changed from here.", "שום דבר לא משתנה מכאן.");
            if (disk == "Failing")
                r.Items.Add(new FixItem { Kind = FixKind.Info, Locked = true, Warning = true, Tag = "Important", Title = "The disk is failing", Detail = "Back up your files now and replace the disk (Tools > Disk health).", Group = FixGroup.Now,
                                          Why = H("A failing disk can stop working any day, and your files with it.", "דיסק שכושל יכול להפסיק לעבוד בכל יום, ואיתו הקבצים שלכם."), Does = nothing });
            else if (disk == "Warning")
                r.Items.Add(new FixItem { Kind = FixKind.Info, Locked = true, Warning = true, Tag = "Info", Title = "The disk is worn", Detail = "Keep a backup and plan to replace it (Tools > Disk health).", Group = FixGroup.Recommended,
                                          Why = H("Worn disks fail more often than new ones.", "דיסקים שחוקים כושלים יותר מחדשים."), Does = nothing });
            r.Items.Add(new FixItem { Kind = FixKind.Info, Locked = true, Tag = "Info", Group = restart ? FixGroup.Recommended : FixGroup.Info,
                                      Title = restart ? "Windows is waiting for a restart" : "Windows looks healthy",
                                      Detail = restart ? "Restart to finish updates; it also frees what they leave behind." : "No restart pending. If Windows misbehaves: Tools > Repair Windows.",
                                      Why = restart ? H("Some updates aren't finished until Windows restarts.", "חלק מהעדכונים לא מסתיימים עד ש-Windows מופעל מחדש.") : "",
                                      Does = restart ? H("Nothing is changed from here: restart when it suits you.", "שום דבר לא משתנה מכאן: הפעילו מחדש מתי שנוח לכם.") : "" });

            // 6. what PC health found (security, stability, backups...), with the fixes above: one summary of the PC
            if (health != null)
            {
                say(H("Reading PC health...", "קורא את בריאות המחשב..."));
                HealthReport h = null;
                try { h = health(); } catch { }
                r.Health = h;
                if (h != null)
                {
                    bool diskRow = disk == "Failing" || disk == "Warning";
                    foreach (var f in h.Items)
                    {
                        if (f.Ignored || f.Level == HLevel.Ok) continue;
                        // left out only when a row above really says it: an update list the policy hides, a nearly full C: or an
                        // unwanted program that starts by itself must not disappear
                        if (f.Act == HAct.UpdateApps && r.Items.Any(i => i.Kind == FixKind.Updates) || f.Act == HAct.Restart && restart || f.Act == HAct.DiskHealth && diskRow) continue;
                        r.Items.Add(FromFinding(f));
                    }
                    // "Windows looks healthy" only meant "no restart pending": with PC health's findings beside it, it says just that
                    var calm = r.Items.FirstOrDefault(i => i.Kind == FixKind.Info && i.Title == "Windows looks healthy");
                    if (calm != null && h.Items.Any(f => !f.Ignored && (f.Level == HLevel.Bad || f.Level == HLevel.Warn)))
                        calm.Title = H("No restart is pending", "אין הפעלה מחדש שממתינה");
                }
            }
            // the most urgent first; the order inside a group stays as found
            var order = r.Items.Select((it, i) => new { it, i }).OrderBy(x => (int)x.it.Group).ThenBy(x => x.i).Select(x => x.it).ToList();
            r.Items.Clear(); r.Items.AddRange(order);
            r.Took = DateTime.Now - started;
            return r;
        }

        // findings whose button changes something itself: they go through PC health, which asks first
        public static readonly HashSet<HAct> ChangesThings = new HashSet<HAct> { HAct.PowerBalanced, HAct.RestorePoint, HAct.UpdateApps };
        // findings whose button opens a page of Windows' own settings
        public static readonly HashSet<HAct> WindowsPages = new HashSet<HAct> { HAct.Defender, HAct.Firewall, HAct.Uac, HAct.BitLocker, HAct.Backup, HAct.Memory, HAct.Restart, HAct.SystemProtection, HAct.WindowsUpdate, HAct.RecallSettings };

        public static string WhyArea(string area)
        {
            switch (area)
            {
                case "Security": return H("It keeps viruses and break-ins out.", "זה שומר מפני וירוסים ופריצות.");
                case "Stability": return H("Crashes and errors can lose your work.", "קריסות ושגיאות יכולות לאבד את העבודה שלכם.");
                case "Speed": return H("It makes the PC slower to start or to use.", "זה מאט את עליית המחשב או את העבודה בו.");
                case "Space": return H("A nearly full C: slows Windows and stops updates from installing.", "כונן C: כמעט מלא מאט את Windows ומונע התקנת עדכונים.");
                case "Drives": return H("A failing drive can lose your files.", "כונן שכושל יכול לאבד את הקבצים שלכם.");
                case "Safety net": return H("It's how you get your files or Windows back after a problem.", "כך מחזירים את הקבצים או את Windows אחרי תקלה.");
                case "Battery": return H("A worn battery runs out sooner and can shut the laptop down suddenly.", "סוללה שחוקה נגמרת מהר יותר ויכולה לכבות את המחשב פתאום.");
            }
            return "";
        }

        public static string DoesAct(HFind f)
        {
            if (f.Act == HAct.CheckFix) return H("The clean here frees space; Tools > Space map shows what else is big.", "הניקוי כאן מפנה מקום; כלים > מפת מקום מראה מה עוד גדול.");
            if (f.Act == HAct.None || f.Button.Length == 0) return H("Nothing to click: it's for your information.", "אין על מה ללחוץ: זה לידיעתכם.");
            if (ChangesThings.Contains(f.Act)) return H("Opens PC health, which asks before it changes anything.", "פותח את 'בריאות המחשב', שם שואלים לפני כל שינוי.");
            if (WindowsPages.Contains(f.Act)) return H("Opens Windows' own page for it. Nothing changes until you change it there.", "פותח את הדף של Windows עצמו לזה. שום דבר לא משתנה עד שתשנו שם.");
            return H("Opens the Elixar tool for it. Nothing changes until you choose there.", "פותח את הכלי של Elixar לזה. שום דבר לא משתנה עד שתבחרו שם.");
        }

        // a finding with a button here ("Check & fix..." is this window: no button for it)
        public static bool HasButton(HFind f) { return f != null && f.Button.Length > 0 && f.Act != HAct.None && f.Act != HAct.CheckFix; }

        // why a finding matters, in its own words where the area's would be wrong ("BitLocker keeps viruses out" isn't true)
        public static string WhyFinding(HFind f)
        {
            switch (f.Key)
            {
                case "bitlocker": return H("If the PC is lost or stolen, an unencrypted drive can be read by anyone.", "אם המחשב אובד או נגנב, כל אחד יכול לקרוא כונן לא מוצפן.");
                case "secureboot": return H("It stops harmful code from loading before Windows starts.", "זה מונע מקוד מזיק להיטען לפני ש-Windows עולה.");
                case "uac": return H("It asks you before a program changes Windows, so nothing does it behind your back.", "זה שואל אתכם לפני שתוכנה משנה את Windows, כך ששום דבר לא קורה מאחורי הגב.");
                case "wu": case "winsupport": return H("Without updates, security holes stay open.", "בלי עדכונים, פרצות אבטחה נשארות פתוחות.");
                case "power": return H("A power-saving plan while plugged in makes the PC slower than it needs to be.", "תוכנית חיסכון בחשמל כשהמחשב מחובר מאטה אותו בלי צורך.");
                case "memory": return H("When memory is full, Windows uses the disk instead, and everything slows down.", "כשהזיכרון מלא, Windows משתמש בדיסק במקום, והכל מאט.");
                case "restore": return H("A restore point takes Windows back to before a bad update or driver.", "נקודת שחזור מחזירה את Windows למצב שלפני עדכון או דרייבר בעייתי.");
                case "backup": case "elixarbackup": return H("A backup is the only way back after a dead drive, theft or ransomware.", "גיבוי הוא הדרך היחידה לחזור אחרי כונן שמת, גניבה או כופרה.");
                case "hosts": return H("Changed web addresses can send you to fake sites.", "כתובות אינטרנט ששונו יכולות לשלוח אתכם לאתרים מזויפים.");
                case "autostarts": return H("Unwanted software that starts by itself can slow the PC, show ads or spy on you.", "תוכנה לא רצויה שעולה מעצמה יכולה להאט את המחשב, להציג פרסומות או לרגל אחריכם.");
                case "recall": return H("Recall keeps snapshots of your screen, which take space and record what you do.", "Recall שומר צילומי מסך, שתופסים מקום ומתעדים מה אתם עושים.");
            }
            return WhyArea(f.Area);
        }

        static FixItem FromFinding(HFind f)
        {
            var g = f.Level == HLevel.Bad ? FixGroup.Now : f.Level == HLevel.Warn ? FixGroup.Recommended : FixGroup.Info;
            return new FixItem
            {
                Kind = FixKind.Finding, Finding = f, Locked = true, Warning = f.Level == HLevel.Bad, Group = g,
                Title = f.Title, Detail = f.Detail, Tag = f.Area, Right = "",
                Why = WhyFinding(f), Does = DoesAct(f),
            };
        }

        public static string RestorePoint()
        {
            if (RestorePointOverride != null) return RestorePointOverride();
            if (!Win.IsWindows) return "";
            try
            {
                return Sys.RunPowerShell("try { Checkpoint-Computer -Description 'Before Elixar Check and fix' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningVariable w -WarningAction SilentlyContinue; " +
                    "if ($w) { 'Restore point not created: ' + ($w -join ' ') } else { 'Restore point created.' } } catch { 'Restore point not created: ' + $_.Exception.Message }", 5 * 60 * 1000).Trim();
            }
            catch (Exception ex) { return "Restore point not created: " + ex.Message; }
        }

        public static FixResult Fix(IEnumerable<FixItem> chosen, Action<string> log)
        {
            var res = new FixResult();
            // checked again here, whoever asks: a fix the policy blocks is never done
            var sel = chosen.Where(i => i.On && !i.Locked && (i.Kind != FixKind.Startup || Policy.Allowed("startup.change")) && (i.Kind != FixKind.Updates || Policy.Allowed("apps.update"))).ToList();
            Action<string> say = s => { res.Lines.Add(s); if (log != null) log(s); };
            if (sel.Count == 0) return res;
            using (ChangeLog.In("Check & fix"))
            {
                if (sel.Any(i => i.Kind == FixKind.Startup || i.Kind == FixKind.Updates))
                {
                    say("Creating a restore point first...");
                    res.RestorePoint = RestorePoint(); if (res.RestorePoint.Length > 0) say("  " + res.RestorePoint);
                }
                foreach (var it in sel.Where(i => i.Kind == FixKind.Clean || i.Kind == FixKind.RecycleBin))
                    foreach (var c in it.Cleans)
                    {
                        if (c.Procs.Length > 0 && Sys.FindProcesses(c.Procs).Count > 0) { say("Skipped " + c.Name + " (the app is open)."); continue; }
                        long before = Sys.Free(); string problem = null;
                        try { c.Clean(m => { }); } catch (Exception ex) { problem = ex.Message; }
                        long got = Math.Max(0, Sys.Free() - before);
                        if (CleansOverride != null && got == 0 && problem == null) got = Math.Max(0, c.Size);   // the self-test's items free nothing real
                        ChangeLog.Cleaned(c, got, problem, "Check & fix");
                        res.Freed += got;
                        say(problem == null ? "Cleaned " + c.Name + ": " + Fs.Fmt(got) : "Problem with " + c.Name + ": " + problem);
                    }
                foreach (var it in sel.Where(i => i.Kind == FixKind.Startup))
                    foreach (var e in it.Startups)
                    {
                        bool ok = SetStartupOverride != null ? SetStartupOverride(e.Name) : StartupApps.SetEnabled(e, false);
                        if (ok) res.StartupOff++;
                        say((ok ? "Turned off at startup: " : "Couldn't turn off: ") + e.Name);
                    }
                foreach (var it in sel.Where(i => i.Kind == FixKind.Updates))
                    foreach (var u in it.Updates)
                    {
                        say("Updating " + u.Name + "...");
                        if (WinGet.Upgrade(u, s => say(s.Trim()))) res.Updated++; else res.UpdateFailed++;
                    }
            }
            string sum = "Check & fix: " + string.Join(", ", new[] {
                res.Freed > 0 ? "freed " + Fs.Fmt(res.Freed) : null,
                res.StartupOff > 0 ? res.StartupOff + " startup program" + (res.StartupOff == 1 ? "" : "s") + " off" : null,
                res.Updated > 0 ? res.Updated + " app" + (res.Updated == 1 ? "" : "s") + " updated" : null }.Where(x => x != null));
            Activity.Add("clean", sum, res.Freed);
            return res;
        }
    }

    // ============================ the window ============================
    public class CheckFixForm : Form
    {
        readonly Func<int, int> S;
        readonly Label head, sub, status; readonly TableLayoutPanel cards, rows; readonly Button btnFix, btnClose;
        readonly Dictionary<string, Label> cardValue = new Dictionary<string, Label>();
        CheckReport report; readonly List<CheckBox> boxes = new List<CheckBox>();
        public event Action Scanned, Fixed;
        public event Action<HFind> OpenFinding;   // a PC health finding's button: the main window opens its tool or page
        public Func<HealthReport> Health;          // where PC health's report comes from (null: Check & fix alone)
        public List<string> SectionsForTest = new List<string>();
        public List<Button> FindingButtons = new List<Button>();
        static string H(string en, string he) { return Lang.Hebrew ? he : en; }
        public CheckReport Report { get { return report; } }
        public FixResult LastFix;
        public int RowCount { get { return report == null ? 0 : report.Items.Count; } }
        public string StatusText { get { return status.Text; } }

        public CheckFixForm(bool testMode, Func<int, int> scale)
        {
            S = scale;
            Text = Lang.T("Check & fix"); Font = new Font("Segoe UI", 9.5f); StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false; MaximizeBox = false; ShowIcon = false; ShowInTaskbar = false;
            ClientSize = new Size(S(780), S(660)); MinimumSize = new Size(S(600), S(440)); BackColor = Color.White; WindowFit.Watch(this);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(S(18), S(14), S(18), S(14)) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            head = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 15f), Text = Lang.T("Checking this PC..."), Margin = new Padding(0, 0, 0, S(2)) };
            sub = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(680), 0), Text = Lang.T("Nothing is changed while Elixar checks."), Margin = new Padding(S(1), 0, 0, S(10)) };
            cards = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 5, RowCount = 1, Margin = new Padding(0, 0, 0, S(10)) };
            foreach (var k in new[] { "PC health", "Can be freed", "Slows startup", "App updates", "Disk health" })
            {
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
                var p = new Panel { Dock = DockStyle.Fill, Height = S(62), Margin = new Padding(0, 0, S(8), 0), BorderStyle = BorderStyle.FixedSingle };
                var v = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 15f), Text = "...", Location = new Point(S(8), S(24)) };
                // a long caption (another language, a narrow window) ends in "..." instead of running past the tile
                var cap = new Label { AutoSize = false, AutoEllipsis = true, Text = Lang.T(k).ToUpperInvariant(), Font = new Font("Segoe UI", 7.5f), ForeColor = Color.DimGray, Bounds = new Rectangle(S(8), S(6), Math.Max(S(40), p.Width - S(12)), S(16)), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                new ToolTip().SetToolTip(cap, cap.Text);
                p.Controls.Add(cap);
                p.Controls.Add(v); cardValue[k] = v; cards.Controls.Add(p);
            }
            rows = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 3, Margin = new Padding(0) };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(26))); rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(680), 0), Margin = new Padding(S(1), S(8), 0, S(4)), Text = "" };
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0) };
            btnClose = new Button { Text = Lang.T("Close"), AutoSize = true, Margin = new Padding(S(6), 0, 0, 0) };
            btnFix = new Button { Text = Lang.T("Fix selected"), AutoSize = true, Enabled = false, Font = new Font("Segoe UI Semibold", 9.5f), BackColor = Color.FromArgb(91, 76, 196), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnFix.FlatAppearance.BorderSize = 0;
            var note = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, S(6), S(12), 0), Text = Lang.T("A restore point is made first. Every change is in Logs.") };
            bottom.Controls.AddRange(new Control[] { btnClose, btnFix, note });
            root.Controls.Add(head, 0, 0); root.Controls.Add(sub, 0, 1); root.Controls.Add(cards, 0, 2); root.Controls.Add(rows, 0, 3); root.Controls.Add(status, 0, 4); root.Controls.Add(bottom, 0, 5);
            Controls.Add(root);
            AcceptButton = btnFix; CancelButton = btnClose;
            btnClose.Click += (o, e) => Close();
            btnFix.Click += (o, e) => DoFix();
            if (Lang.Rtl) { RightToLeft = RightToLeft.Yes; RightToLeftLayout = true; }
            Shown += (o, e) => { Theme.Apply(this); Theme.DarkTitle(this); if (!testMode) StartScan(); };
        }

        void UI(Action a) { if (IsDisposed || !IsHandleCreated) return; try { BeginInvoke(a); } catch { } }

        public void StartScan()
        {
            var health = Health;
            Task.Factory.StartNew(() => CheckFix.Scan(s => UI(() => sub.Text = Lang.T(s)), health), TaskCreationOptions.LongRunning).ContinueWith(t => UI(() =>
            {
                if (t.IsFaulted) { head.Text = Lang.T("Couldn't finish the check"); sub.Text = t.Exception.GetBaseException().Message; return; }
                ShowReport(t.Result);
            }));
        }

        public void ShowReport(CheckReport r)
        {
            report = r;
            head.Text = Lang.T("Here's what Elixar found");
            int secs = Math.Max(1, (int)r.Took.TotalSeconds);
            sub.Text = Lang.T("Checked in " + secs + (secs == 1 ? " second" : " seconds") + ". Only the safe fixes are ticked; nothing is done until you click Fix.");
            Action<string, string, Color> card = (k, v, c) => { cardValue[k].Text = Lang.T(v); cardValue[k].ForeColor = c; };
            Color green = Color.FromArgb(46, 125, 50), orange = Color.FromArgb(180, 95, 6), red = Color.FromArgb(198, 40, 40), violet = Color.FromArgb(91, 76, 196);
            int score = r.Health == null ? -1 : r.Health.Total;
            card("PC health", score < 0 ? "-" : score + "/100", score < 0 ? Color.DimGray : score >= 85 ? green : score >= 65 ? orange : red);
            card("Can be freed", Fs.Fmt(r.CanFree), r.CanFree > 0 ? green : Color.DimGray);
            card("Slows startup", r.SlowStartup < 0 ? "?" : r.SlowStartup + (r.SlowStartup == 1 ? H(" app", " אפליקציה") : H(" apps", " אפליקציות")), r.SlowStartup > 0 ? orange : green);
            card("App updates", r.Updates < 0 ? "?" : r.Updates.ToString(), r.Updates > 0 ? orange : green);
            string diskWord = r.Disk == "Failing" ? H("Failing", "כושל") : r.Disk == "Worn" ? H("Worn", "שחוק") : r.Disk == "Good" ? H("Good", "תקין") : H("Unknown", "לא ידוע");
            card("Disk health", diskWord, r.Disk == "Failing" ? red : r.Disk == "Worn" ? orange : r.Disk == "Good" ? green : Color.DimGray);
            rows.SuspendLayout(); rows.Controls.Clear(); rows.RowStyles.Clear(); boxes.Clear(); SectionsForTest.Clear(); FindingButtons.Clear();
            int row = 0;
            // one group after the other, the most urgent first; a group with nothing in it isn't shown
            var groups = new[] {
                Tuple.Create(FixGroup.Now, H("Needs attention now", "דורש טיפול עכשיו"), red, H("Deal with these first.", "כדאי לטפל באלה קודם.")),
                Tuple.Create(FixGroup.Recommended, H("Recommended", "מומלץ"), orange, H("Worth doing: the safe fixes are ticked; the rest need you.", "כדאי לעשות: התיקונים הבטוחים מסומנים; השאר צריכים אתכם.")),
                Tuple.Create(FixGroup.Decide, H("Your decision", "ההחלטה שלכם"), violet, H("Only you know if these can go: never ticked for you.", "רק אתם יודעים אם אפשר לוותר על אלה: לא מסומן בשבילכם.")),
                Tuple.Create(FixGroup.Info, H("For your information", "לידיעתכם"), Color.DimGray, H("Nothing here needs doing; the buttons are optional.", "אין כאן משהו שחייבים לעשות; הכפתורים הם רשות.")) };
            foreach (var g in groups)
            {
                var inGroup = r.Items.Where(i => i.Group == g.Item1).ToList();
                if (inGroup.Count == 0) continue;
                var headRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, row == 0 ? S(2) : S(14), 0, S(2)) };
                headRow.Controls.Add(new Label { AutoSize = true, Text = g.Item2 + " (" + inGroup.Count + ")", Font = new Font("Segoe UI Semibold", 10.5f), ForeColor = g.Item3, Margin = new Padding(0), UseMnemonic = false });
                headRow.Controls.Add(new Label { AutoSize = true, Text = g.Item4, ForeColor = Color.DimGray, Margin = new Padding(S(10), S(3), 0, 0), UseMnemonic = false });
                rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                rows.Controls.Add(headRow, 0, row); rows.SetColumnSpan(headRow, 3);
                SectionsForTest.Add(g.Item1 + ":" + inGroup.Count);
                row++;
                foreach (var it in inGroup)
                {
                    var cb = new CheckBox { AutoSize = true, Checked = it.On, Enabled = !it.Locked, Visible = !it.Locked, Tag = it, Margin = new Padding(S(2), S(10), 0, 0) };
                    cb.CheckedChanged += (o, e) => { ((FixItem)((CheckBox)o).Tag).On = ((CheckBox)o).Checked; UpdateFix(); };
                    boxes.Add(cb);
                    bool action = !it.Locked || it.Kind == FixKind.Finding && CheckFix.HasButton(it.Finding);
                    string tag = it.Kind == FixKind.Finding ? (!action ? it.Group == FixGroup.Info ? H("Info", "מידע") : H("Good to know", "כדאי לדעת") : it.Group == FixGroup.Info ? H("Optional", "רשות") : H("Needs you", "צריך אתכם")) + " · " + Lang.T(it.Tag) : Lang.T(it.Tag);
                    var tagColor = it.Warning ? red : it.Tag == "Safe" ? green : it.Tag == "Your decision" ? violet : action && it.Group != FixGroup.Info ? orange : Color.DimGray;
                    var text = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, S(8), 0, S(4)) };
                    var titleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                    titleRow.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(440), 0), Text = Lang.T(it.Title), Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = it.Warning ? red : Color.FromArgb(24, 32, 43), Margin = new Padding(0), UseMnemonic = false });
                    titleRow.Controls.Add(new Label { AutoSize = true, Text = tag, Font = new Font("Segoe UI", 8f), ForeColor = tagColor, Margin = new Padding(S(8), S(2), 0, 0), UseMnemonic = false });
                    text.Controls.Add(titleRow);
                    text.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(520), 0), Text = Lang.T(it.Detail), ForeColor = Color.DimGray, Margin = new Padding(0, S(1), 0, 0), UseMnemonic = false });
                    // why it matters, and what a click does: the two things a person needs before saying yes
                    if (it.Why.Length > 0) text.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(520), 0), Text = H("Why it matters: ", "למה זה חשוב: ") + it.Why, ForeColor = Color.FromArgb(60, 64, 72), Margin = new Padding(0, S(2), 0, 0), UseMnemonic = false });
                    if (it.Does.Length > 0) text.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(S(520), 0), Text = (it.Locked && it.Kind != FixKind.Finding ? "" : H("What it does: ", "מה זה עושה: ")) + it.Does, ForeColor = Color.FromArgb(60, 64, 72), Margin = new Padding(0, S(1), 0, 0), UseMnemonic = false });
                    Control right;
                    if (it.Kind == FixKind.Finding && CheckFix.HasButton(it.Finding))
                    {
                        var b = new Button { Text = Lang.T(it.Finding.Button), AutoSize = true, Tag = it.Finding, UseMnemonic = false, Margin = new Padding(S(8), S(8), 0, 0) };
                        b.Click += (o, e) => { var f = (HFind)((Button)o).Tag; if (OpenFinding != null) OpenFinding(f); };
                        FindingButtons.Add(b);
                        right = b;
                    }
                    else right = new Label { AutoSize = true, Text = Lang.T(it.Right), ForeColor = Color.DimGray, Margin = new Padding(S(8), S(10), 0, 0) };
                    rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    rows.Controls.Add(cb, 0, row); rows.Controls.Add(text, 1, row); rows.Controls.Add(right, 2, row);
                    row++;
                }
            }
            rows.RowCount = row + 1; rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rows.ResumeLayout();
            UpdateFix();
            if (Scanned != null) Scanned();
        }

        void UpdateFix()
        {
            int n = report == null ? 0 : report.Items.Count(i => i.On && !i.Locked);
            btnFix.Enabled = n > 0;
            btnFix.Text = Lang.T(n > 0 ? "Fix selected (" + n + ")" : "Fix selected");
        }

        public void DoFix()
        {
            if (report == null) return;
            var chosen = report.Items.Where(i => i.On && !i.Locked).ToList();
            if (chosen.Count == 0) return;
            btnFix.Enabled = false; foreach (var b in boxes) b.Enabled = false;
            // a finding's button closes this window to open a tool: not while fixes are running
            foreach (var b in FindingButtons) b.Enabled = false;
            head.Text = Lang.T("Fixing...");
            Task.Factory.StartNew(() => CheckFix.Fix(chosen, s => UI(() => status.Text = Lang.T(s))), TaskCreationOptions.LongRunning).ContinueWith(t => UI(() =>
            {
                foreach (var b in FindingButtons) b.Enabled = true;
                if (t.IsFaulted) { head.Text = Lang.T("Couldn't finish"); status.Text = t.Exception.GetBaseException().Message; return; }
                LastFix = t.Result;
                head.Text = Lang.T("Done");
                var parts = new List<string>();
                if (LastFix.Freed > 0) parts.Add("freed " + Fs.Fmt(LastFix.Freed));
                if (LastFix.StartupOff > 0) parts.Add(LastFix.StartupOff + " startup program" + (LastFix.StartupOff == 1 ? "" : "s") + " turned off");
                if (LastFix.Updated > 0) parts.Add(LastFix.Updated + " app" + (LastFix.Updated == 1 ? "" : "s") + " updated");
                if (LastFix.UpdateFailed > 0) parts.Add(LastFix.UpdateFailed + " update" + (LastFix.UpdateFailed == 1 ? "" : "s") + " didn't work");
                sub.Text = Lang.T(parts.Count > 0 ? char.ToUpperInvariant(parts[0][0]) + string.Join(", ", parts).Substring(1) + "." : "Nothing needed changing.");
                status.Text = Lang.T("Every change is in Logs; cleaned items that go to Undo can be put back in Tools > Undo." + (LastFix.RestorePoint.StartsWith("Restore point created") ? " A restore point was made first." : ""));
                btnClose.Text = Lang.T("Close");
                if (Fixed != null) Fixed();
            }));
        }
    }

    public partial class MainForm
    {
        public CheckFixForm LastCheckFix;   // self-test and previews
        public bool CheckFixShown { get { return btnCheckFix != null && !LinuxUi; } }

        public void OpenCheckFix()
        {
            using (var f = new CheckFixForm(testMode, S))
            {
                LastCheckFix = f;
                f.Fixed += () => RefreshCurrentDrive();
                // one summary: PC health's findings too (the Dashboard's recent check, else a quiet one; it only reads)
                var recent = healthNow != null && healthNow.Facts != null && (DateTime.Now - healthAt).TotalMinutes < 30 ? healthNow : null;
                f.Health = () => recent ?? (Win.IsWindows && !LinuxUi ? Health.CheckQuiet() : null);
                f.Scanned += () => { var h = f.Report == null ? null : f.Report.Health; if (h != null && h != recent && h.Facts != null) ShowHealthReport(h); };
                f.OpenFinding += finding => CheckFixOpen(f, finding);
                if (testMode) return;
                f.ShowDialog(this);
            }
        }

        // a PC health finding's button in Check & fix: a Windows settings page opens beside it; Elixar's own tool opens after
        // Check & fix closes; a button that changes something goes through PC health, which asks first
        public HAct LastCheckFixOpened = HAct.None;   // self-test
        void CheckFixOpen(CheckFixForm f, HFind finding)
        {
            LastCheckFixOpened = finding.Act;
            if (testMode) return;
            if (CheckFix.WindowsPages.Contains(finding.Act)) { string e = Health.Open(finding.Act); if (e != null) Lang.Box(f, "Couldn't open it: " + e, "Elixar", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            f.Close();
            if (CheckFix.ChangesThings.Contains(finding.Act)) BeginInvoke((Action)OpenHealth);
            else BeginInvoke((Action)(() => HealthGo(finding.Act)));
        }
    }
}
