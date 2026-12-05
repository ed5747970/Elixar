// Low-space alert and weekly auto-clean, run by Windows Task Scheduler.
//   --check-space N : shows a notification when C: has less than N% free (no admin needed)
//   --auto-clean    : cleans the default Safe items (needs admin; the task runs with highest rights)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Xml;

namespace CDriveCleaner
{
    public class TaskState
    {
        public bool Exists;
        public string Arguments = "";
        public string Command = "";
        public DateTime? Start;
        public string Day = "";   // for weekly tasks, e.g. "Sunday"
        public bool Enabled = true;
    }

    public static class Automation
    {
        public const string Folder = @"Elixar\";
        public const string CheckTask = Folder + "Low space check";
        public const string LogonTask = Folder + "Low space check at sign-in";
        public const string CleanTask = Folder + "Weekly clean";
        public const string MailTask = Folder + "Email reports";
        public const string TidyTask = Folder + "Daily tidy";
        public const string PolicyCleanTask = Folder + "Policy cleaning";
        // schedules saved before the rename (version 1.3/1.4 was called "C Drive Cleaner")
        public const string OldFolder = @"C Drive Cleaner\";
        public static readonly string[] OldTasks = { OldFolder + "Low space check", OldFolder + "Low space check at sign-in", OldFolder + "Weekly clean" };
        public static readonly string[] Days = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };

        static string BaseDir { get { return Paths.Data; } }
        // the same log as the window's (Logs shows both), in the folder only administrators can read: it names your files and
        // apps. Before 1.2.72 the scheduled parts kept writing next to the settings, which every account can read.
        static string LogFile { get { return Paths.LogIn("cleaner-log.txt"); } }
        public static string HistoryFile { get { return Path.Combine(BaseDir, "auto-clean-history.txt"); } }

        public static void Log(string m)
        {
            m = Redact.Emails(m);
            try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [auto] " + m + Environment.NewLine); } catch { }
        }

        // ---------- pure helpers (tested by the self-test) ----------
        public static bool ShouldWarn(long free, long total, int percent)
        {
            if (total <= 0) return false;
            return free * 100.0 / total < percent;
        }

        static string Quote(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }

        public static string CreateCheckArgs(string exe, int percent, string hhmm)
        {
            return "/Create /F /TN " + Quote(CheckTask) + " /TR " + Quote("\"" + exe + "\" --check-space " + percent) + " /SC DAILY /ST " + hhmm;
        }

        public static string CreateLogonArgs(string exe, int percent)
        {
            return "/Create /F /TN " + Quote(LogonTask) + " /TR " + Quote("\"" + exe + "\" --check-space " + percent) + " /SC ONLOGON /DELAY 0003:00";
        }

        // a task with administrator rights: on Windows, through the launcher that clears risky environment variables
        public static string ElevatedAction(string exe, string arg)
        {
            if (Win.IsWindows && Install.IsProtectedExe(exe)) return "\"" + Install.CmdExe + "\" " + Install.LauncherArgs(arg);
            return "\"" + exe + "\" " + arg;
        }

        public static string CreateCleanArgs(string exe, string day, string hhmm)
        {
            return "/Create /F /TN " + Quote(CleanTask) + " /TR " + Quote(ElevatedAction(exe, "--auto-clean")) +
                   " /SC WEEKLY /D " + day.Substring(0, 3).ToUpperInvariant() + " /ST " + hhmm + " /RL HIGHEST";
        }

        // runs as administrator: the Google sign-in is kept in a folder only administrators can open
        public static string CreateMailArgs(string exe, string hhmm)
        {
            return "/Create /F /TN " + Quote(MailTask) + " /TR " + Quote(ElevatedAction(exe, "--mail-daily")) + " /SC DAILY /ST " + hhmm + " /RL HIGHEST";
        }

        // the daily tidy (old Recycle Bin items, Undo, a Safe clean when C: is low) runs as administrator, through the launcher
        public static string CreateTidyArgs(string exe, string hhmm)
        {
            return "/Create /F /TN " + Quote(TidyTask) + " /TR " + Quote(ElevatedAction(exe, "--daily-tidy")) + " /SC DAILY /ST " + hhmm + " /RL HIGHEST";
        }

        public static string DeleteArgs(string task) { return "/Delete /F /TN " + Quote(task); }

        // the folders you allowed Elixar to keep in check: daily, as administrator, through the launcher
        public static string CreateKeepArgs(string exe)
        {
            return "/Create /F /TN " + Quote(FolderGrowth.Task) + " /TR " + Quote(ElevatedAction(exe, "--keep-in-check")) + " /SC DAILY /ST 12:40 /RL HIGHEST";
        }

#if BUSINESS
        // Elixar for Business on the Cure Server: every hour, as administrator, through the launcher - email alerts to IT
        public static string CreateCureAlertArgs(string exe)
        {
            return "/Create /F /TN " + Quote(CureAlerts.Task) + " /TR " + Quote(ElevatedAction(exe, "--cure-alerts")) + " /SC HOURLY /RL HIGHEST";
        }
#endif

        // every half hour, as administrator, through the launcher: it cleans only the items whose time has come (the policy decides)
        public static string CreatePolicyCleanArgs(string exe)
        {
            return "/Create /F /TN " + Quote(PolicyCleanTask) + " /TR " + Quote(ElevatedAction(exe, "--policy-clean")) + " /SC MINUTE /MO 30 /RL HIGHEST";
        }

        // ---------- the schedules, from the policy (Policy manager sets every time) ----------
        public class SchedStep { public string Task = "", What = "", Args = "", Time = "", Day = ""; public bool Remove; }

        // what Task Scheduler should hold: one step for each schedule, either create it at the policy's time or remove it
        public static List<SchedStep> Plan(string exe, int percent, bool tidyOn, bool mailOn)
        {
            var l = new List<SchedStep>();
            Action<string, string, bool, Func<string>, string, string> step = (task, what, on, args, time, wday) =>
                l.Add(on ? new SchedStep { Task = task, What = what, Args = args(), Time = time, Day = wday } : new SchedStep { Task = task, What = "remove " + what, Args = DeleteArgs(task), Remove = true });
            string chk = Policy.Get("sched.check"), day = Policy.Get("sched.clean.day"), ct = Policy.Get("sched.clean.time"), tt = Policy.Get("sched.tidy"), mt = Policy.Get("sched.mail.time");
            step(CheckTask, "daily space check", chk != "off", () => CreateCheckArgs(exe, percent, chk), chk, "");
            step(LogonTask, "space check at sign-in", Policy.Get("sched.logon") == "on", () => CreateLogonArgs(exe, percent), "", "");
            step(TidyTask, "daily tidy", tidyOn, () => CreateTidyArgs(exe, tt), tt, "");
            step(CleanTask, "weekly clean", day != "off", () => CreateCleanArgs(exe, day, ct), ct, day);
            step(MailTask, "email reports", mailOn, () => CreateMailArgs(exe, mt), mt, "");
            step(PolicyCleanTask, "policy cleaning", Policy.AnyAuto(), () => CreatePolicyCleanArgs(exe), "", "");
            return l;
        }

        // where Task Scheduler differs from the plan (an empty list: it follows the policy)
        public static List<string> ScheduleDifferences(List<SchedStep> plan, Func<string, TaskState> query)
        {
            var d = new List<string>();
            foreach (var s in plan)
            {
                var t = query(s.Task);
                string name = s.Remove ? s.What.Substring(7) : s.What;
                name = char.ToUpperInvariant(name[0]) + name.Substring(1);
                if (s.Remove) { if (t.Exists) d.Add(name + ": scheduled, but off in the policy."); continue; }
                if (!t.Exists) { d.Add(name + ": not scheduled yet."); continue; }
                if (s.Time.Length > 0 && t.Start.HasValue && Policy.HalfHour(t.Start.Value.TimeOfDay) != s.Time) d.Add(name + ": runs at " + t.Start.Value.ToString("HH:mm") + ", the policy says " + s.Time + ".");
                if (s.Day.Length > 0 && t.Day.Length > 0 && t.Day != s.Day) d.Add(name + ": runs on " + t.Day + ", the policy says " + s.Day + ".");
            }
            return d;
        }

        public static int PercentFromArgs(string args, int fallback)
        {
            var parts = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length - 1; i++)
            {
                int v;
                if (parts[i] == "--check-space" && int.TryParse(parts[i + 1], out v) && v > 0 && v < 100) return v;
            }
            return fallback;
        }

        public static List<Tuple<DateTime, long>> ReadHistory(string file)
        {
            var list = new List<Tuple<DateTime, long>>();
            try
            {
                if (!File.Exists(file)) return list;
                foreach (var line in File.ReadAllLines(file))
                {
                    var p = line.Split('\t');
                    DateTime t; long b;
                    if (p.Length == 2 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && long.TryParse(p[1], out b))
                        list.Add(Tuple.Create(t, b));
                }
            }
            catch { }
            return list;
        }

        public static TaskState ParseTaskXml(string xml)
        {
            var st = new TaskState();
            if (string.IsNullOrWhiteSpace(xml) || xml.IndexOf("<Task", StringComparison.Ordinal) < 0) return st;
            // no DTDs and no outside references: the XML can't make Elixar read other files or reach the network
            var doc = new XmlDocument { XmlResolver = null };
            var xs = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1 << 20 };
            using (var xr = XmlReader.Create(new System.IO.StringReader(xml.Substring(xml.IndexOf("<", StringComparison.Ordinal))), xs)) doc.Load(xr);
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");
            st.Exists = true;
            var cmd = doc.SelectSingleNode("//t:Exec/t:Command", ns);
            if (cmd != null) st.Command = cmd.InnerText.Trim().Trim('"');
            var args = doc.SelectSingleNode("//t:Exec/t:Arguments", ns);
            if (args != null) st.Arguments = args.InnerText;
            var en = doc.SelectSingleNode("//t:Settings/t:Enabled", ns);
            if (en != null) st.Enabled = en.InnerText.Trim().ToLowerInvariant() != "false";
            var start = doc.SelectSingleNode("//t:CalendarTrigger/t:StartBoundary", ns);
            DateTime d;
            if (start != null && DateTime.TryParse(start.InnerText, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) st.Start = d;
            var days = doc.SelectSingleNode("//t:ScheduleByWeek/t:DaysOfWeek", ns);
            if (days != null && days.FirstChild != null) st.Day = days.FirstChild.LocalName;
            return st;
        }

        // ---------- Task Scheduler ----------
        // the last check before Task Scheduler gets a task with administrator rights: it may only start Elixar's launcher in
        // Program Files (which starts the protected copy). Every schedule already does; this keeps a future mistake from
        // making a task that runs, as administrator, a copy any program can replace.
        public static bool ElevatedTaskOk(string args)
        {
            if (args == null || !Win.IsWindows || args.IndexOf("/Create", StringComparison.OrdinalIgnoreCase) < 0 ||
                args.IndexOf("/RL HIGHEST", StringComparison.OrdinalIgnoreCase) < 0) return true;
            string tr = "/TR " + Quote("\"" + Install.CmdExe + "\" /d /c \"\"" + Install.Launcher + "\" ");
            tr = tr.Substring(0, tr.Length - 1);   // the value goes on with the argument
            return args.IndexOf(tr, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static int RunSchtasks(string args, out string output)
        {
            output = "";
            if (Lx.On) { int lc = LxTimers.Apply(args, out output); ChangeLog.Command("schtasks", args, output, lc); return lc; }
            if (!ElevatedTaskOk(args)) { output = "refused: a task with administrator rights may only start Elixar's protected copy"; ChangeLog.Command("schtasks.exe", args, output, -1); return -1; }
            try
            {
                var psi = new ProcessStartInfo(Win.SystemExe("schtasks.exe"), args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync();
                    var e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } output = "timed out"; ChangeLog.Command("schtasks.exe", args, output, -1); return -1; }
                    output = (o.Result + " " + e.Result).Trim();
                    ChangeLog.Command("schtasks.exe", args, output, p.ExitCode);
                    return p.ExitCode;
                }
            }
            catch (Exception ex) { output = ex.Message; return -1; }
        }

        public static TaskState Query(string task)
        {
            if (Lx.On) return LxTimers.Query(task);
            string xml;
            if (RunSchtasks("/Query /XML /TN " + Quote(task), out xml) != 0) return new TaskState();
            try { return ParseTaskXml(xml); } catch { return new TaskState { Exists = true }; }
        }

        // Schedules with administrator rights saved by Elixar 2.1 or older start Elixar.exe directly. They are moved to the
        // launcher (same day and time) the next time Elixar runs as administrator.
        public static List<string> UpgradeElevatedTasks()
        {
            var done = new List<string>();
            if (!Win.IsWindows || !Sys.IsAdmin()) return done;
            var clean = Query(CleanTask); var mail = Query(MailTask);
            bool cleanOld = clean.Exists && !Install.IsSafeElevatedTask(clean.Command, clean.Arguments, "--auto-clean");
            bool mailOld = mail.Exists && !Install.IsSafeElevatedTask(mail.Command, mail.Arguments, "--mail-daily");
            if (!cleanOld && !mailOld) return done;
            if (Install.Ensure() != null) return done;
            string o;
            if (cleanOld && clean.Start.HasValue && Days.Contains(clean.Day) &&
                RunSchtasks(CreateCleanArgs(Install.Exe, clean.Day, clean.Start.Value.ToString("HH:mm", CultureInfo.InvariantCulture)), out o) == 0) done.Add("weekly clean");
            if (mailOld && mail.Start.HasValue &&
                RunSchtasks(CreateMailArgs(Install.Exe, mail.Start.Value.ToString("HH:mm", CultureInfo.InvariantCulture)), out o) == 0) done.Add("email reports");
            return done;
        }

        // ---------- what the scheduled runs do ----------
        public static Action<string, string> NotifyOverride;   // self-test: what would be shown
        public static void Notify(string title, string text, ToolTipIcon kind, bool openOnClick)
        {
            if (NotifyOverride != null) { NotifyOverride(title, text); return; }
            if (Lx.On) { Lx.Notify(Lang.T(title), Lang.T(text.Replace(" Click to open Elixar.", "")), kind != ToolTipIcon.Info); return; }
            using (var icon = new NotifyIcon())
            {
                try { icon.Icon = Brand.Load(16) ?? SystemIcons.Information; } catch { icon.Icon = SystemIcons.Information; }
                icon.Text = "Elixar";
                icon.Visible = true;
                var timer = new Timer { Interval = 20000 };
                Action quit = () => { timer.Stop(); icon.Visible = false; Application.ExitThread(); };
                timer.Tick += (o, e) => quit();
                icon.BalloonTipClicked += (o, e) =>
                {
                    if (openOnClick) { try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = false }); } catch { } }   // started directly: never through a file-type handler someone could redefine
                    quit();
                };
                icon.BalloonTipClosed += (o, e) => quit();
                icon.ShowBalloonTip(15000, title, text, kind);
                timer.Start();
                Application.Run();
                icon.Visible = false;
            }
        }

        public static int CheckSpace(int percent)
        {
            long total = Sys.Total(), free = Sys.Free();
            SpaceHistory.Record(free, total);   // one reading a day for the space trend
            if (Win.IsWindows) { CheckDisks(); CheckOtherDrives(percent); SmartReminder(DateTime.Today); } else CheckSnaps(total);
            FolderGrowth.DayResult g = null;
            if (Win.IsWindows)
                try { g = FolderGrowth.DailyRun(DateTime.Now, Log, null); FolderGrowth.Notify(g); if (g.Fast.Count > 0) Log("Growing fast: " + g.Fast.Count + " folder(s)."); }
                catch (Exception e) { Log("Growing folders: " + e.Message); }
            // C: lost 10 GB or more in a week: said at once, with the folder that took it when the check found one
            if (Win.IsWindows)
            try
            {
                var top = g == null ? null : g.Fast.OrderByDescending(x => x.Grew).FirstOrDefault();
                string drop = SpaceHistory.DropNotice(DateTime.Today, top == null ? null : FolderGrowth.ShortPath(top.Path), top == null ? 0 : top.Grew);
                if (drop != null) { Log("Space dropped fast: " + drop); Notify("C: is filling up fast", drop, ToolTipIcon.Warning, true); }
            }
            catch (Exception e) { Log("Space drop: " + e.Message); }
            if (Win.IsWindows) SecurityAlerts.Run(Log);   // antivirus or firewall off, a blue screen, PC health down 10+
            if (!ShouldWarn(free, total, percent))
            {
                Log("Space check: " + Fs.Fmt(free) + " free (" + Math.Round(free * 100.0 / Math.Max(1, total)) + "%). No alert needed (limit " + percent + "%).");
                return 0;
            }
            if (Win.IsWindows && StartLowClean()) return 0;   // the clean says itself how it went, and warns if C: is still low
            Log("Space check: only " + Fs.Fmt(free) + " free. Showing the alert.");
            Notify(Win.IsWindows ? "Drive C: is almost full" : "Your system disk is almost full",
                "Only " + Fs.Fmt(free) + " free (" + Math.Round(free * 100.0 / total) + "%). Click to open Elixar.",
                ToolTipIcon.Warning, true);
            return 0;
        }

        // "Safe clean by itself when C: is low" is on and hasn't run today: the daily tidy (which has administrator rights)
        // is started now instead of waiting for its time. This check runs without them, so it can't clean itself.
        public static Func<string, int> RunTaskOverride;   // self-test
        public static bool StartLowClean()
        {
            try
            {
                var p = TidyPrefs.Load();
                if (!p.LowClean || p.LastLowClean == DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) return false;
                int code;
                if (RunTaskOverride != null) code = RunTaskOverride(TidyTask);
                else
                {
                    var t = Query(TidyTask);
                    if (!t.Exists || !Install.IsSafeElevatedTask(t.Command, t.Arguments, "--daily-tidy")) return false;
                    string o; code = RunSchtasks("/Run /TN " + Quote(TidyTask), out o);
                }
                Log(code == 0 ? "Space check: C: is low, so the Safe clean runs first (the daily tidy started now)." : "Space check: the daily tidy didn't start (" + code + "); showing the alert.");
                return code == 0;
            }
            catch (Exception e) { Log("Space check: " + e.Message); return false; }
        }

        // after the Safe clean that ran because C: was low: what it freed, and a warning only if C: is still low
        public static string LowCleanNotice(long before, long after, long total, int percent, out bool stillLow)
        {
            stillLow = ShouldWarn(after, total, percent);
            long freed = Math.Max(0, after - before);
            if (Lang.Hebrew)
                return stillLow ? "Elixar פינה " + Fs.Fmt(freed) + " (הפריטים הבטוחים), אבל ב-C: עדיין פנויים רק " + Fs.Fmt(after) + ". לחצו כדי לפתוח את Elixar."
                                : "C: היה כמעט מלא: " + Fs.Fmt(before) + " \u2192 " + Fs.Fmt(after) + " פנויים. שום קובץ שלך לא נגע. ביטול: כלים > ביטול.";
            return stillLow ? "Elixar freed " + Fs.Fmt(freed) + " (the Safe items), but C: still has only " + Fs.Fmt(after) + " free. Click to open Elixar."
                            : "C: was low: " + Fs.Fmt(before) + " \u2192 " + Fs.Fmt(after) + " free. Nothing of yours was touched. Undo: Tools > Undo.";
        }

        // once a month at most: a nudge to run Smart scan on your other drives (never runs it by itself)
        public static bool SmartReminderDue(string lastScan, string lastReminder, DateTime today)
        {
            Func<string, bool> recent = v => { DateTime d; return DateTime.TryParseExact(v ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d) && (today - d).TotalDays < 30; };
            return !recent(lastScan) && !recent(lastReminder);
        }

        static void SmartReminder(DateTime today)
        {
            try
            {
                var drives = DriveClean.Others().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.RootDirectory.FullName.Substring(0, 2)).ToList();
                if (drives.Count == 0 || !SmartReminderDue(Settings.Get("SmartScanAt", ""), Settings.Get("SmartRemindAt", ""), today)) return;
                Settings.Set("SmartRemindAt", today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                Notify("Time for a Smart scan", "Check " + string.Join(", ", drives) + " for duplicate files and files you haven't used for months: Dashboard > pick the drive > Smart scan. Click to open Elixar.", ToolTipIcon.Info, true);
            }
            catch (Exception e) { Log("Smart scan reminder: " + e.Message); }
        }

        // your other internal drives (D:, E:...) with the same limit; USB drives are left out (they come and go)
        static void CheckOtherDrives(int percent)
        {
            try
            {
                foreach (var d in DriveClean.Others().Where(x => x.DriveType == DriveType.Fixed))
                {
                    long f = d.AvailableFreeSpace, t = d.TotalSize;
                    string letter = d.RootDirectory.FullName.Substring(0, 2);
                    if (!ShouldWarn(f, t, percent)) { Log("Space check " + letter + " " + Fs.Fmt(f) + " free."); continue; }
                    Log("Space check: " + letter + " has only " + Fs.Fmt(f) + " free. Showing the alert.");
                    Notify("Drive " + letter + " is almost full", "Only " + Fs.Fmt(f) + " free (" + Math.Round(f * 100.0 / t) + "%). Click to open Elixar.", ToolTipIcon.Warning, true);
                }
            }
            catch (Exception e) { Log("Other drives check failed: " + e.Message); }
        }

        // Linux: Snap apps taking far more than usual (at most one reminder a week)
        static void CheckSnaps(long total)
        {
            try
            {
                long b = LxSystem.Snaps(LxSystem.SnapDir).Sum(a => a.Bytes);
                if (!LxSystem.SnapsLarge(b, total)) return;
                Log("Snap apps take " + Fs.Fmt(b) + ".");
                if (!LxSystem.SnapWarnDue(Settings.Get("SnapAlert", ""), DateTime.Today)) return;
                Settings.Set("SnapAlert", DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
                Notify("Snap apps take a lot of space", "Snap apps take " + Fs.Fmt(b) + " on your system disk. The Linux tab in Elixar shows which ones.", ToolTipIcon.Warning, true);
            }
            catch (Exception e) { Log("Snap check failed: " + e.Message); }
        }

        // read only; runs with the same rights as the space check
        static void CheckDisks()
        {
            try
            {
                var r = DiskHealth.Read();
                if (r.Error != null) { Log("Disk health: " + r.Error); return; }
                Log("Disk health: " + r.Summary);
                var w = r.Worst;
                if (!DiskHealth.ShouldAlert(w, Settings.Get("DiskAlert", ""), DateTime.Today)) return;
                Settings.Set("DiskAlert", DiskHealth.Stamp(w, DateTime.Today));
                var d = r.Disks.First(x => x.Level == w);
                Notify(w == HealthLevel.Failing ? "A drive may fail soon: back up now" : "A drive needs attention",
                       d.Label + ": " + (d.Reasons.Count > 0 ? d.Reasons[0] : DiskHealth.LevelText(w)) + " Click to open Elixar.", w == HealthLevel.Failing ? ToolTipIcon.Error : ToolTipIcon.Warning, true);
            }
            catch (Exception e) { Log("Disk health check failed: " + e.Message); }
        }

        public static readonly string[] AutoLeftovers = { "Windows upgrade media ($GetCurrent)", "Recovery update leftovers ($WinREAgent)" };

        public static List<CleanItem> AutoItems()
        {
            // only the Safe items that are ticked by default; never Review, DISM or browser caches. Of the Caution items only
            // Windows' own update leftovers ($GetCurrent, $WinREAgent), and only when they are ticked: no update or upgrade is
            // running and nothing waits for a restart. They go to Undo first.
            // (Linux: only what runs as you; the system parts need your password, so they're never done unattended)
            return Catalog.Build().Where(i => i.DefaultOn && i.RootScript == null && (i.Tier == Tier.Safe || AutoLeftovers.Contains(i.Name)) && i.Tier <= Policy.MaxTier && !Policy.Never(i)).ToList();
        }

        public static int SavedPercent()
        {
            try { var t = Query(CheckTask); if (!t.Exists) t = Query(LogonTask); return PercentFromArgs(t.Arguments, 15); } catch { return 15; }
        }

        public static List<string> ApplySchedules(int pct, Action<string> log)
        {
            var errors = new List<string>();
            var tidy = TidyPrefs.Load(); var mp = MailPrefs.Load();
            bool mailOn = MailAccount.Email != null && (mp.Alerts || mp.Summary) && Policy.Allowed("email");
            var plan = Plan(Application.ExecutablePath, pct, tidy.AnyDaily, mailOn);
            if (plan.Any(s => !s.Remove))
            {
                // schedules always start the protected copy in Program Files, which only administrators can change
                string ierr = Install.Ensure();
                if (ierr != null) { errors.Add("Elixar could not put its protected copy in " + Install.Dir + ": " + ierr + ". The schedules were not changed."); return errors; }
                plan = Plan(Install.Exe, pct, tidy.AnyDaily, mailOn);
            }
            foreach (var s in plan)
            {
                if (s.Remove && !Query(s.Task).Exists) continue;   // nothing to remove
                string outp;
                int code = RunSchtasks(s.Args, out outp);
                if (code != 0) errors.Add(s.What + ": " + outp);
                if (log != null) log((code == 0 ? "Saved: " : "Could not save: ") + s.What + (s.Remove || s.Time.Length == 0 ? "" : " (" + (s.Day.Length > 0 ? s.Day + " " : "") + s.Time + ")") + (code == 0 ? "" : " (" + outp + ")"));
            }
            // clean up schedules left from the old name
            foreach (var oldTask in OldTasks)
                if (Query(oldTask).Exists) { string o2; if (RunSchtasks(DeleteArgs(oldTask), out o2) == 0 && log != null) log("Removed old schedule: " + oldTask); }
            return errors;
        }

        public static int AutoClean(bool notify) { using (ChangeLog.In("Weekly clean")) return AutoCleanIn(notify, true); }
        // when C: is low every Safe item helps, also what comes back fast (the weekly clean leaves those out)
        public static int LowClean() { using (ChangeLog.In("Daily tidy")) return AutoCleanIn(false, false); }
        static int AutoCleanIn(bool notify, bool weekly)
        {
            string what = weekly ? "Weekly clean" : "Safe clean (C: was low)";
            if (Win.IsWindows && !Sys.IsAdmin()) { Log(what + " skipped: it needs administrator rights."); return 1; }
            Log(what + " started.");
            long start = Sys.Free();
            var results = new List<MailReports.CleanResult>();
            var grow = Regrowth.Load();
            foreach (var it in AutoItems())
            {
                if (weekly && Regrowth.Fast(grow, it.Name))
                {
                    Log("  Skipped " + it.Name + ": it comes back in a day or two, so a weekly clean doesn't help (it would only make the app slower).");
                    continue;
                }
                if (it.Procs.Length > 0 && Sys.FindProcesses(it.Procs).Count > 0)
                {
                    Log("  Skipped " + it.Name + " (the app is open; it is never closed automatically).");
                    results.Add(new MailReports.CleanResult { Name = it.Name, Skipped = Lang.Hebrew ? "האפליקציה הייתה פתוחה" : "the app was open" });
                    continue;
                }
                long before = Sys.Free(); string problem = null;
                try { it.Clean(m => Log(m)); } catch (Exception ex) { Log("  Problem with " + it.Name + ": " + ex.Message); problem = ex.Message; }
                long got = Math.Max(0, Sys.Free() - before);
                ChangeLog.Cleaned(it, got, problem, "Weekly clean");
                results.Add(new MailReports.CleanResult { Name = it.Name, Freed = got });
                Log("  " + it.Name + ": freed " + Fs.Fmt(got));
            }
            long freed = Math.Max(0, Sys.Free() - start);
            Quarantine.PurgeOld(m => Log(m));
            Log(what + " done. Freed " + Fs.Fmt(freed) + ".");
            try { File.AppendAllText(HistoryFile, DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\t" + freed + Environment.NewLine); } catch { }
            try
            {
                if (MailAccount.Email != null && MailPrefs.Load().CleanReport && Policy.Allowed("email"))
                {
                    string e = MailReports.CleanReport(results, freed, Sys.Free(), Sys.Total(), MailReports.Measure()).Send();
                    Log("Email: weekly clean report " + (e == null ? "sent." : "not sent: " + e));
                }
            }
            catch (Exception ex) { Log("Email: weekly clean report not sent: " + ex.Message); }
            if (notify)
                Notify("Weekly clean finished", "Freed " + Fs.Fmt(freed) + " on C:. " + Fs.Fmt(Sys.Free()) + " is free now.", ToolTipIcon.Info, false);
            return 0;
        }
    }

    public partial class MainForm
    {
        TabPage pageAuto;
        CheckBox chkAlert, chkLogon, chkClean;
        NumericUpDown numPercent;
        TimeBox timeCheck, timeClean;
        ComboBox cmbDay;
        Label lblAlertState, lblCleanState, lblAutoItems;
        Button btnSaveAuto, btnTestAlert, btnRunAuto, btnTidyNow;
        CheckBox chkBin, chkLowClean, chkSecAlerts;
        ComboBox cmbBinDays, cmbUndoDays;
        Label lblTidyState, lblSchedCheck, lblSchedClean;
        int alertPercent;   // 0 = not read yet
        public string TidyStateText { get { return lblTidyState == null ? "" : lblTidyState.Text; } }   // self-test

        void BuildAutomation()
        {
            pageAuto = new TabPage("Automation") { BackColor = Color.FromArgb(246, 248, 251) };
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(S(16), S(12), S(16), S(12)), AutoScroll = true };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 6; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var title = new Label { AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), Text = "Automation", Margin = new Padding(0, 0, 0, S(2)) };
            var intro = new Label
            {
                AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(900), 0), Margin = new Padding(S(1), 0, 0, S(12)),
                Text = !LinuxUi ? "These run through Windows Task Scheduler, even when this program is closed. If you move the program folder, open this tab and click Save again."
                                     : "These run as systemd timers for your account, even when Elixar is closed. They never run as root, so the system items (which need your password) are left for when you clean yourself."
            };

            // --- alert
            var gAlert = new GroupBox { Text = "Low-space alert", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left | AnchorStyles.Top, Padding = new Padding(S(12), S(8), S(12), S(10)), Margin = new Padding(0, 0, 0, S(12)), MinimumSize = new Size(S(760), 0) };
            var fa = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var r1 = Row();
            chkAlert = new CheckBox { AutoSize = true, Text = !LinuxUi ? "Warn me when C: (or another internal drive) has less than" : "Warn me when the system disk has less than", Margin = new Padding(0, S(4), S(4), 0) };
            numPercent = new NumericUpDown { Minimum = 5, Maximum = 50, Value = 15, Width = S(56) };
            // when it checks is set in Policy manager; here only how low is too low
            chkAlert.Visible = false;
            r1.Controls.AddRange(new Control[] { chkAlert, Lbl(chkAlert.Text), numPercent, Lbl("% free") });
            var r2 = Row();
            timeCheck = new TimeBox { Width = S(80), Value = DateTime.Today.AddHours(12), Visible = false };
            chkLogon = new CheckBox { AutoSize = true, Checked = true, Text = "and a few minutes after I sign in", Margin = new Padding(S(10), S(4), 0, 0), Visible = false };
            lblSchedCheck = new Label { AutoSize = true, Margin = new Padding(S(2), S(6), S(10), 0), UseMnemonic = false, Font = new Font("Segoe UI Semibold", 9f) };
            var btnTimes1 = MakeButton("Change the times in Policy manager...");
            btnTimes1.Click += (o, e) => ShowPolicy();
            r2.Controls.AddRange(new Control[] { lblSchedCheck, timeCheck, chkLogon, btnTimes1 });
            lblAlertState = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(S(22), S(6), 0, 0), Text = "Checking..." };
            // security and PC health alerts: saved at once (the low-space check runs them)
            chkSecAlerts = new CheckBox { AutoSize = true, Text = "Also warn me about security and PC health (antivirus or firewall off, a blue screen, PC health down 10 points or more)",
                                          Margin = new Padding(0, S(8), 0, 0), Visible = !LinuxUi, Checked = SecurityAlerts.On, Enabled = !Policy.Fixes("sec.alerts") };
            chkSecAlerts.CheckedChanged += (o, e) => { if (!testMode && !Policy.Fixes("sec.alerts")) SecurityAlerts.SetOn(chkSecAlerts.Checked); };
            var secNote = new Label { AutoSize = true, ForeColor = Color.DimGray, Visible = !LinuxUi, Margin = new Padding(S(18), 0, 0, 0), MaximumSize = new Size(S(700), 0),
                                      Text = "Once a day, with the low-space check. One alert per problem, again only if it comes back after being fixed. With email connected, also by email." };
            fa.Controls.AddRange(new Control[] { r1, r2, lblAlertState, chkSecAlerts, secNote });
            gAlert.Controls.Add(fa);

            // --- weekly clean
            var gClean = new GroupBox { Text = "Weekly auto-clean", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left | AnchorStyles.Top, Padding = new Padding(S(12), S(8), S(12), S(10)), Margin = new Padding(0, 0, 0, S(12)), MinimumSize = new Size(S(760), 0) };
            var fc = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var r3 = Row();
            chkClean = new CheckBox { AutoSize = true, Text = "Clean the Safe items automatically every", Margin = new Padding(0, S(4), S(4), 0) };
            cmbDay = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(110) };
            cmbDay.Items.AddRange(Automation.Days);
            cmbDay.SelectedIndex = 6;   // Sunday (by position: the names are translated in Hebrew)
            timeClean = new TimeBox { Width = S(80), Value = DateTime.Today.AddHours(20) };
            chkClean.Visible = cmbDay.Visible = timeClean.Visible = false;
            lblSchedClean = new Label { AutoSize = true, Margin = new Padding(S(2), S(6), S(10), 0), UseMnemonic = false, Font = new Font("Segoe UI Semibold", 9f) };
            var btnTimes2 = MakeButton("Change in Policy manager...");
            btnTimes2.Click += (o, e) => ShowPolicy();
            r3.Controls.AddRange(new Control[] { chkClean, cmbDay, timeClean, lblSchedClean, btnTimes2 });
            lblAutoItems = new Label
            {
                AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(700), 0), Margin = new Padding(S(22), S(6), 0, 0),
                Text = "Cleans: " + string.Join(", ", Automation.AutoItems().Select(i => i.Name)) +
                       (!LinuxUi ? ".\nNever: Caution items, Recycle Bin, browser caches or DISM. Open apps are skipped, never closed. A notification shows what was freed."
                                      : ".\nNever: the Trash, browser caches or anything that needs your password. Open apps are skipped, never closed. A notification shows what was freed.")
            };
            lblCleanState = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(S(22), S(6), 0, 0), Text = "Checking..." };
            fc.Controls.AddRange(new Control[] { r3, lblAutoItems, lblCleanState });
            gClean.Controls.Add(fc);

            // --- trash and Undo
            var gTidy = new GroupBox { Text = "Recycle Bin and Undo", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Left | AnchorStyles.Top, Padding = new Padding(S(12), S(8), S(12), S(10)), Margin = new Padding(0, 0, 0, S(12)), MinimumSize = new Size(S(760), 0) };
            var ft = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var r5 = Row();
            chkBin = new CheckBox { AutoSize = true, Text = "Every day, empty what has been in the Recycle Bin for more than", Margin = new Padding(0, S(4), S(4), 0) };
            cmbBinDays = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(90) };
            foreach (var d in TidyPrefs.BinChoices) cmbBinDays.Items.Add(d + " days");
            cmbBinDays.SelectedIndex = 1;   // 30 days
            r5.Controls.AddRange(new Control[] { chkBin, cmbBinDays });
            var binNote = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(700), 0), Margin = new Padding(S(22), S(2), 0, S(4)),
                Text = !LinuxUi ? "On every internal drive, only your own Recycle Bin. What you deleted recently stays, so you can still get it back." : "Only what has been in the Trash that long." };
            var r6 = Row();
            cmbUndoDays = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = S(90) };
            foreach (var d in TidyPrefs.UndoChoices) cmbUndoDays.Items.Add(d + " days");
            cmbUndoDays.SelectedIndex = 1;  // 30 days
            r6.Controls.AddRange(new Control[] { Lbl("Keep files you remove (Smart scan, Duplicates) in Undo for"), cmbUndoDays });
            var undoNote = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(700), 0), Margin = new Padding(S(2), S(2), 0, S(4)),
                Text = "Tools > Undo puts them back, also from USB drives (which have no Recycle Bin). After that they are deleted for good. Undo uses your second drive when you have one, so C: gets its space back right away." };
            chkLowClean = new CheckBox { AutoSize = true, Text = "When C: drops under the alert limit, first run the Safe clean by itself; the alert shows only if C: is still low (at most once a day)", Margin = new Padding(0, S(6), 0, 0) };
            lblTidyState = new Label { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(S(700), 0), Margin = new Padding(S(2), S(8), 0, 0), Text = "Checking..." };
            ft.Controls.AddRange(new Control[] { r5, binNote, r6, undoNote, chkLowClean, lblTidyState });
            gTidy.Controls.Add(ft);

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0) };
            btnSaveAuto = MakeButton("Save");
            btnSaveAuto.Font = new Font("Segoe UI Semibold", 9.5f);
            btnTestAlert = MakeButton("Show a test alert");
            btnRunAuto = MakeButton("Run the weekly clean now");
            btnTidyNow = MakeButton("Empty old Recycle Bin items now...");
            buttons.Controls.AddRange(new Control[] { btnSaveAuto, btnTestAlert, btnRunAuto, btnTidyNow });

            root.Controls.Add(title, 0, 0);
            root.Controls.Add(intro, 0, 1);
            root.Controls.Add(gAlert, 0, 2);
            root.Controls.Add(gClean, 0, 3);
            root.Controls.Add(gTidy, 0, 4);
            root.Controls.Add(buttons, 0, 5);
            pageAuto.Controls.Add(root);

            if (testMode) btnSaveAuto.Enabled = btnRunAuto.Enabled = btnTidyNow.Enabled = false;
            chkBin.CheckedChanged += (o, e) => cmbBinDays.Enabled = chkBin.Checked;
            cmbBinDays.SelectedIndexChanged += (o, e) => LoadTidyState(false);
            btnTidyNow.Click += (o, e) => TidyNow();
            LoadTidyState(true);
            btnSaveAuto.Click += (o, e) => SaveAutomation();
            btnTestAlert.Click += (o, e) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--test-alert") { UseShellExecute = false });
                    Log("Test alert shown.");
                }
                catch (Exception ex) { Log("Could not show the test alert: " + ex.Message); }
            };
            btnRunAuto.Click += (o, e) =>
            {
                if (testMode) return;
                if (Lang.Box(this, "Run the weekly clean now?\n\nIt cleans: " + string.Join(", ", Automation.AutoItems().Select(i => i.Name)) + ".",
                    "Elixar", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                SetBusy(true);
                btnRunAuto.Enabled = false;
                System.Threading.Tasks.Task.Factory.StartNew(() => Automation.AutoClean(false)).ContinueWith(t => UI(() =>
                {
                    btnRunAuto.Enabled = true;
                    SetBusy(false);
                    Log("Weekly clean ran now. Details are in cleaner-log.txt.");
                    LoadAutomationState();
                    StartMeasure(() => RefreshDashboard());
                }));
            };
        }

        bool tidyUnscheduled;

        // the Dashboard's Auto-delete switch: the daily tidy on (old Recycle Bin items, Undo, a clean when C: is low) or off
        public void SetAutoDelete(bool on)
        {
            if (testMode || LinuxUi) return;
            var p = TidyPrefs.Load();
            if (on && Lang.Box(this, Lang.T("Turn on auto-delete?") + "\n\n" +
                    Lang.T("Every day, Elixar deletes for good what has been in your Recycle Bin for more than " + p.BinChoice + " days (what you deleted more recently stays), deletes Undo items whose time is up, and runs the Safe clean when C: is under your alert limit.") + "\n\n" +
                    Lang.T("You can change the details in Automation."), "Elixar", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            p.BinDays = on ? p.BinChoice : 0;
            p.LowClean = on;
            var tile = tiles != null ? tiles[3] : null;
            if (tile != null) { tile.SwitchBusy = true; tile.Invalidate(); }
            System.Threading.Tasks.Task.Factory.StartNew(() => ApplyTidy(p)).ContinueWith(t => UI(() =>
            {
                string err = t.IsFaulted ? t.Exception.GetBaseException().Message : t.Result;
                if (tile != null) { tile.SwitchBusy = false; tile.SwitchOn = err == null ? on : !on; tile.Invalidate(); }
                Log(Lang.T(err == null ? (on ? "Auto-delete is on: every day, old Recycle Bin items and expired Undo items are deleted." : "Auto-delete is off.") : "Auto-delete could not be changed: " + err));
                if (err != null) Lang.Box(this, Lang.T("Auto-delete could not be changed: " + err), "Elixar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (chkBin != null) LoadTidyState(true);
                tidyUnscheduled = false;
                RefreshOverview();
            }));
        }

        // saves the settings and puts the daily schedule in place (or removes it); null when it worked
        static string ApplyTidy(TidyPrefs p)
        {
            string exe = Application.ExecutablePath;
            if (p.AnyDaily)
            {
                string ierr = Install.Ensure();
                if (ierr != null) return "Elixar could not put its protected copy in " + Install.Dir + ": " + ierr;
                exe = Install.Exe;
            }
            if (!p.Save()) return "The settings could not be saved.";
            string outp, hhmm = Policy.Get("sched.tidy");   // the daily tidy runs at the policy's time
            int code = Automation.RunSchtasks(p.AnyDaily ? Automation.CreateTidyArgs(exe, hhmm) : Automation.DeleteArgs(Automation.TidyTask), out outp);
            return code == 0 || !p.AnyDaily ? null : "Task Scheduler said: " + outp;
        }
        int BinDaysChosen { get { return TidyPrefs.BinChoices[Math.Max(0, cmbBinDays.SelectedIndex)]; } }

        // the settings (from Elixar's protected folder) and how full the Recycle Bin and Undo are
        void LoadTidyState(bool settingsToo)
        {
            if (settingsToo)
            {
                var p = TidyPrefs.Load();
                chkBin.Checked = p.BinDays > 0;
                cmbBinDays.SelectedIndex = Math.Max(0, Array.IndexOf(TidyPrefs.BinChoices, p.BinDays > 0 ? p.BinDays : p.BinChoice));
                cmbBinDays.Enabled = chkBin.Checked;
                cmbUndoDays.SelectedIndex = Math.Max(0, Array.IndexOf(TidyPrefs.UndoChoices, p.UndoDays));
                chkLowClean.Checked = p.LowClean;
                ApplyPolicyUi();   // what the policy fixes is shown, and locked
            }
            int days = BinDaysChosen;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                long total, old; RecycleAging.Stats(days, out total, out old);
                var u = Quarantine.List();
                return Tuple.Create(total, old, u.Count, u.Sum(b => b.Bytes));
            }).ContinueWith(t => UI(() =>
            {
                if (t.IsFaulted) { lblTidyState.Text = ""; return; }
                var r = t.Result;
                lblTidyState.Text = Lang.T(!LinuxUi
                    ? "Your Recycle Bin: " + Fs.Fmt(r.Item1) + (r.Item1 > 0 ? ", of which " + Fs.Fmt(r.Item2) + " was deleted more than " + days + " days ago." : ".") +
                      "  Undo: " + (r.Item3 == 0 ? "empty." : r.Item3 + (r.Item3 == 1 ? " item, " : " items, ") + Fs.Fmt(r.Item4) + ".")
                    : "Undo: " + (r.Item3 == 0 ? "empty." : r.Item3 + (r.Item3 == 1 ? " item, " : " items, ") + Fs.Fmt(r.Item4) + "."));
                if (tidyUnscheduled) { lblTidyState.Text += "\n" + Lang.T("Not scheduled yet: click Save to start the daily tidy."); lblTidyState.ForeColor = CautionColor; }
                else lblTidyState.ForeColor = Color.DimGray;
                btnTidyNow.Enabled = !testMode && r.Item2 > 0;
            }));
        }

        void TidyNow()
        {
            if (testMode) return;
            int days = BinDaysChosen;
            if (Lang.Box(this, Lang.T("Delete for good what has been in your Recycle Bin for more than " + days + " days?") + "\n\n" + Lang.T("What you deleted more recently stays in the Recycle Bin."),
                    "Elixar", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            btnTidyNow.Enabled = false;
            System.Threading.Tasks.Task.Factory.StartNew(() => { int n; long b = RecycleAging.EmptyOld(days, Log, out n); return Tuple.Create(n, b); }).ContinueWith(t => UI(() =>
            {
                string msg = t.IsFaulted ? "Could not empty the old items: " + t.Exception.GetBaseException().Message
                                         : "Recycle Bin: " + t.Result.Item1 + " old items removed (" + Fs.Fmt(t.Result.Item2) + ").";
                Log(Lang.T(msg));
                if (!t.IsFaulted && t.Result.Item1 > 0) try { Activity.Add("clean", "Recycle Bin: " + t.Result.Item1 + " old items removed", t.Result.Item2); } catch { }
                LoadTidyState(false);
                StartMeasure(() => RefreshDashboard());
            }));
        }

        FlowLayoutPanel Row() { return new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(2), 0, S(2)) }; }
        Label Lbl(string t, int left = 0) { return new Label { AutoSize = true, Text = t, Margin = new Padding(left, S(6), S(6), 0) }; }

        public void LoadAutomationState()
        {
            System.Threading.Tasks.Task.Factory.StartNew(() => new[] { Automation.Query(Automation.CheckTask), Automation.Query(Automation.LogonTask), Automation.Query(Automation.CleanTask),
                                                                        Automation.Query(Automation.OldTasks[0]), Automation.Query(Automation.OldTasks[1]), Automation.Query(Automation.OldTasks[2]), Automation.Query(Automation.TidyTask) })
            .ContinueWith(t => UI(() =>
            {
                if (t.IsFaulted) { lblAlertState.Text = lblCleanState.Text = "Could not read Task Scheduler."; return; }
                var check = t.Result[0]; var logon = t.Result[1]; var clean = t.Result[2];
                bool old = t.Result[3].Exists || t.Result[4].Exists || t.Result[5].Exists;
                bool fromOld = old && !check.Exists && !logon.Exists && !clean.Exists;
                if (fromOld) { check = t.Result[3]; logon = t.Result[4]; clean = t.Result[5]; }   // show the old settings so Save moves them
                chkAlert.Checked = check.Exists || logon.Exists;
                chkLogon.Checked = logon.Exists || !check.Exists;
                int pct = Automation.PercentFromArgs(check.Exists ? check.Arguments : logon.Arguments, 15);
                numPercent.Value = Math.Max(numPercent.Minimum, Math.Min(numPercent.Maximum, pct));
                if (check.Start.HasValue) timeCheck.Value = DateTime.Today.Add(check.Start.Value.TimeOfDay);
                lblAlertState.Text = !chkAlert.Checked ? "Off." :
                    "On: warns under " + pct + "% free" + (check.Exists ? ", checks daily at " + timeCheck.Value.ToString("HH:mm") : "") +
                    (logon.Exists ? (check.Exists ? " and" : ", checks") + " after sign-in" : "") + "." + (check.Enabled ? "" : " (disabled in Task Scheduler)");

                chkClean.Checked = clean.Exists;
                if (clean.Day.Length > 0 && Automation.Days.Contains(clean.Day)) cmbDay.SelectedIndex = Array.IndexOf(Automation.Days, clean.Day);
                if (clean.Start.HasValue) timeClean.Value = DateTime.Today.Add(clean.Start.Value.TimeOfDay);
                var hist = Automation.ReadHistory(Automation.HistoryFile);
                string last = hist.Count == 0 ? "Not run yet." :
                    "Last run " + hist.Last().Item1.ToString("d MMM HH:mm") + ", freed " + Fs.Fmt(hist.Last().Item2) +
                    ".  All runs: " + hist.Count + ", " + Fs.Fmt(hist.Sum(h => h.Item2)) + " freed in total.";
                if (fromOld)
                {
                    lblAlertState.Text = "Found schedules saved under the old name (C Drive Cleaner). Click Save to move them to Elixar.";
                    lblAlertState.ForeColor = CautionColor;
                }
                else if (old) { lblAlertState.Text += "  Old C Drive Cleaner schedules are still there; Save removes them."; }
                var unsafeTasks = new[] { check, logon }.Where(x => x.Exists && !Install.IsProtectedExe(x.Command)).ToList();
                if (clean.Exists && !Install.IsSafeElevatedTask(clean.Command, clean.Arguments, "--auto-clean")) unsafeTasks.Add(clean);
                var tidyTask = t.Result[6];
                if (tidyTask.Exists && !Install.IsSafeElevatedTask(tidyTask.Command, tidyTask.Arguments, "--daily-tidy")) unsafeTasks.Add(tidyTask);
                if (unsafeTasks.Count > 0)
                {
                    lblAlertState.Text += "  Not protected: a schedule starts Elixar from a folder other programs can change. Click Save to secure it.";
                    lblAlertState.ForeColor = CautionColor;
                }
                lblCleanState.Text = Lang.T((clean.Exists ? "On: every " + cmbDay.SelectedItem + " at " + timeClean.Value.ToString("HH:mm") + ".  " : "Off.  ") + last);
                alertPercent = pct;
                ShowScheduleText();
                // Task Scheduler against the policy's times (email reports are checked in Policy manager)
                var states = new Dictionary<string, TaskState> { { Automation.CheckTask, check }, { Automation.LogonTask, logon }, { Automation.CleanTask, clean }, { Automation.TidyTask, t.Result[6] } };
                var diff = Automation.ScheduleDifferences(Automation.Plan(Install.Exe, pct, TidyPrefs.Load().AnyDaily, false).Where(x => x.Task != Automation.MailTask).ToList(),
                                                          task => states.ContainsKey(task) ? states[task] : new TaskState());
                if (diff.Count > 0 && !fromOld)
                {
                    lblAlertState.Text = Lang.T(lblAlertState.Text) + "\n" + Lang.T("Task Scheduler doesn't follow the policy yet: click Save.") + "\n  " + string.Join("\n  ", diff.Select(Lang.T));
                    lblAlertState.ForeColor = CautionColor;
                }
                if (lblAlertState.Text == "Off.") lblAlertState.Text = Lang.T("Off.");
                tidyUnscheduled = TidyPrefs.Load().AnyDaily && !tidyTask.Exists && !testMode;
                LoadTidyState(false);
            }));
        }

        // the times, as the policy sets them
        void ShowScheduleText()
        {
            if (lblSchedCheck == null) return;
            string chk = Policy.Get("sched.check"), day = Policy.Get("sched.clean.day");
            bool logon = Policy.Get("sched.logon") == "on";
            const string sfx = " (set in Policy manager)";
            lblSchedCheck.Text = Lang.T(chk == "off" && !logon ? "When: off" + sfx :
                                        "When: " + (chk != "off" ? "every day at " + chk : "") + (chk != "off" && logon ? " and " : "") + (logon ? "a few minutes after you sign in" : "") + sfx);
            lblSchedClean.Text = Lang.T(day == "off" ? "Weekly clean: off" + sfx : "Weekly clean: every " + day + " at " + Policy.Get("sched.clean.time") + sfx);
        }

        // how low is too low (the % in Automation), from the schedule when it isn't on screen yet
        int AlertPercent()
        {
            if (alertPercent > 0) return alertPercent;
            try
            {
                var t = Automation.Query(Automation.CheckTask); if (!t.Exists) t = Automation.Query(Automation.LogonTask);
                return alertPercent = Automation.PercentFromArgs(t.Arguments, 15);
            }
            catch { return 15; }
        }

        // puts Task Scheduler in line with the policy: each schedule at the policy's time, or removed. Returns what didn't work.
        public List<string> ApplySchedules(Action<string> log)
        {
            if (testMode) return new List<string>();
            return Automation.ApplySchedules(AlertPercent(), log);
        }

        // once, when Elixar starts as administrator: the schedules from Automation move into the policy;
        // and when an organization sets the times, Task Scheduler is put in line with them
        void StartupSchedules()
        {
            try
            {
                if (!Policy.Moved && Policy.MoveSchedules(Automation.Query, MailPrefs.Load().Day))
                    UI(() => { Log(Lang.T("Your schedules moved to Policy manager (Custom policy), with the same times as before.")); PolicyLoadUi(); ShowScheduleText(); });
                if (!testMode && !LinuxUi && Tweaks.ApplyPolicy(m => UI(() => Log(m))) > 0) UI(() => { if (pageTweaks != null) RefreshTweaks(); });
                if (Policy.Org().Keys.Any(k => Policy.IsSchedule(k) || Policy.IsItemKey(k)))
                {
                    var tidy = TidyPrefs.Load(); var mp = MailPrefs.Load();
                    var plan = Automation.Plan(Install.Exe, AlertPercent(), tidy.AnyDaily, MailAccount.Email != null && (mp.Alerts || mp.Summary) && Policy.Allowed("email"));
                    if (Automation.ScheduleDifferences(plan, Automation.Query).Count > 0)
                    {
                        var errs = ApplySchedules(null);
                        UI(() => Log(Lang.T(errs.Count == 0 ? "Schedules set to your organization's policy." : "Your organization's schedules could not be set: " + string.Join("; ", errs))));
                    }
                }
            }
            catch { }
        }

        void SaveAutomation()
        {
            if (testMode) return;
            var tidy = TidyPrefs.Load();
            tidy.UndoDays = TidyPrefs.UndoChoices[Math.Max(0, cmbUndoDays.SelectedIndex)];
            tidy.BinDays = chkBin.Checked ? BinDaysChosen : 0;
            tidy.BinChoice = BinDaysChosen;
            tidy.LowClean = chkLowClean.Checked;
            alertPercent = (int)numPercent.Value;
            var errors = new List<string>();
            if (!tidy.Save()) errors.Add("Recycle Bin and Undo settings: could not be saved");
            errors.AddRange(ApplySchedules(Log));
            LoadAutomationState();
            if (errors.Count > 0)
                Lang.Box(this, "Some settings could not be saved:\n\n" + string.Join("\n", errors), "Elixar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else
                Lang.Box(this, "Saved.", "Elixar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
