// Potionseller: "what is C:\ProgramData\Package Cache? can I delete it?" - a folder or file path typed or pasted into the
// chat, explained: what it is, which app made it, how big it is and whether it's safe to clean. It only reads: nothing here
// changes anything. A network or device path is never opened (that would make Windows connect to another computer), and a
// link (junction) is never followed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CDriveCleaner
{
    public static class HelpPath
    {
        public static Func<string, string> ResolveOverride;   // self-test: a typed path -> a real folder on this machine (null: not there)
        public static Func<string, string> DriveKindOverride; // self-test: "fixed" / "network" / ... for a path

        const RegexOptions Ro = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        // a drive path (C:\..., C:/...), an environment path (%LOCALAPPDATA%\...), or a network/device path (refused, but recognised)
        static readonly Regex PathRx = new Regex(@"""([A-Za-z]:[\\/][^""\r\n]{0,400}|%[A-Za-z_()0-9]{2,30}%(?:[\\/][^""\r\n]{0,400})?)""|(?<![\w\\])([A-Za-z]:[\\/][^\r\n""<>|?*]{0,400}|%[A-Za-z_()0-9]{2,30}%(?:[\\/][^\r\n""<>|?*]{0,400})?|\\\\[?.]\\[^\s""<>|*]{1,400}|\\\\[^\s""<>|?*]{1,400})", Ro, TimeSpan.FromMilliseconds(250));
        // where the path ends when it isn't in quotes: before "and/is/safe/can..." or Hebrew words after its last folder
        static readonly Regex Tail = new Regex(@"\s+(?:and|is|are|safe|can|could|should|to|what|why|how|it|do|does|ok|okay|or|folder|file|for|mean|means|used|need|needed|delete|remove|clean|so|really)\b.*$|\s*[\u0590-\u05FF].*$|[\s.,;:!)\]]+$", Ro, TimeSpan.FromMilliseconds(250));
        static readonly string[] EnvOk = { "LOCALAPPDATA", "APPDATA", "TEMP", "TMP", "USERPROFILE", "PROGRAMDATA", "ALLUSERSPROFILE", "WINDIR", "SYSTEMROOT", "PROGRAMFILES", "PROGRAMFILES(X86)", "COMMONPROGRAMFILES", "PUBLIC", "SYSTEMDRIVE", "HOMEDRIVE" };

        // the path in a question, as typed (null: none)
        public static string FindPath(string q)
        {
            q = q ?? "";
            if (q.Length > HelpKb.MaxQuestion) q = q.Substring(0, HelpKb.MaxQuestion);
            try
            {
                var m = PathRx.Match(q);
                if (!m.Success) return null;
                if (m.Groups[1].Success) return m.Groups[1].Value.Trim();
                string p = m.Groups[2].Value;
                if (p.StartsWith(@"\\", StringComparison.Ordinal)) return p.TrimEnd('.', ',', ';', ':', '!', ')', '?');
                // the part after the last folder separator may run into the question's words
                int cut = Math.Max(p.LastIndexOf('\\'), p.LastIndexOf('/'));
                string head = cut >= 0 ? p.Substring(0, cut + 1) : "", last = cut >= 0 ? p.Substring(cut + 1) : p;
                last = Tail.Replace(last, "");
                string r = (head + last).Trim();
                return r.Length >= 3 ? r : null;
            }
            catch (RegexMatchTimeoutException) { return null; }
        }

        // the path made plain: C:\A\B (no "..", no forward slashes, %VARS% filled in). Null with a reason when it can't be looked at.
        public static string Normalize(string typed, out string problem)
        {
            problem = "";
            string p = (typed ?? "").Trim().Trim('"');
            if (p.Length == 0 || p.Length > 400) { problem = "long"; return null; }
            if (p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal)) { problem = "network"; return null; }
            var env = Regex.Match(p, @"^%([A-Za-z_()0-9]{2,30})%", Ro, TimeSpan.FromMilliseconds(100));
            if (env.Success)
            {
                string name = env.Groups[1].Value.ToUpperInvariant();
                if (!EnvOk.Contains(name)) { problem = "env"; return null; }
                string v = ResolveOverride != null ? (name == "LOCALAPPDATA" ? @"C:\Users\You\AppData\Local" : name == "APPDATA" ? @"C:\Users\You\AppData\Roaming" : name == "TEMP" || name == "TMP" ? @"C:\Users\You\AppData\Local\Temp" : name == "PROGRAMDATA" ? @"C:\ProgramData" : name == "WINDIR" || name == "SYSTEMROOT" ? @"C:\Windows" : @"C:\Users\You")
                                                   : Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrEmpty(v) || !Regex.IsMatch(v, @"^[A-Za-z]:\\", Ro, TimeSpan.FromMilliseconds(100))) { problem = "env"; return null; }
                p = v.TrimEnd('\\') + p.Substring(env.Length);
            }
            p = p.Replace('/', '\\');
            if (!Regex.IsMatch(p, @"^[A-Za-z]:\\", Ro, TimeSpan.FromMilliseconds(100))) { problem = "odd"; return null; }
            // a second ':' is a file stream (C:\a.txt:hidden), never a folder
            if (p.IndexOf(':', 2) >= 0) { problem = "odd"; return null; }
            var segs = new List<string>();
            foreach (var s0 in p.Substring(3).Split('\\'))
            {
                string t = s0.Trim();
                if (t == "..") { if (segs.Count > 0) segs.RemoveAt(segs.Count - 1); continue; }
                string s = s0.TrimEnd(' ', '.');   // as Windows reads a name ("Temp." is "Temp")
                if (s.Length == 0) continue;
                if (s.IndexOfAny(new[] { '<', '>', '|', '"', '?', '*' }) >= 0 || s.Any(c => c < 32)) { problem = "odd"; return null; }
                // CON, NUL, COM1...: Windows' device names, never folders
                if (Regex.IsMatch(s, @"^(?:con|prn|aux|nul|com[0-9\u00b9\u00b2\u00b3]|lpt[0-9\u00b9\u00b2\u00b3]|conin\$|conout\$|clock\$)(?:\..*)?$", Ro, TimeSpan.FromMilliseconds(100))) { problem = "device"; return null; }
                segs.Add(s);
            }
            return char.ToUpperInvariant(p[0]) + @":\" + string.Join(@"\", segs);
        }

        static string H(bool he, string en, string hebrew) { return he ? hebrew : en; }
        static string Cut(string s) { s = (s ?? "").Trim(); return s.Length > 80 ? s.Substring(0, 77) + "..." : s; }
        static string Shown(string p) { return Cut(NameText.Plain(p)); }

        // the explanation (null: no path)
        public static HelpReply Explain(string typed, bool he, HelpFacts f)
        {
            string problem;
            string path = Normalize(typed, out problem);
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "tools" };
            if (path == null)
            {
                r.Title = Shown(typed);
                r.Text = problem == "network" ? H(he, "That's a network or device path: Potionseller doesn't open those (Windows would connect to another computer to look). Ask about a folder on this PC, like C:\\ProgramData\\Package Cache.",
                                                       "זה נתיב רשת או התקן: Potionseller לא פותח כאלה (Windows היה מתחבר למחשב אחר כדי להסתכל). שאלו על תיקייה במחשב הזה, למשל C:\\ProgramData\\Package Cache.")
                       : problem == "device" ? H(he, "That's one of Windows' device names (like CON or NUL), not a folder: Potionseller doesn't open those.", "זה אחד משמות ההתקנים של Windows (כמו CON או NUL), לא תיקייה: Potionseller לא פותח כאלה.")
                       : problem == "env" ? H(he, "I only know the usual places like %LOCALAPPDATA%, %APPDATA%, %TEMP% and %PROGRAMDATA%. Paste the full path instead (it starts with C:\\).",
                                                  "אני מכיר רק את המקומות הרגילים כמו %LOCALAPPDATA%, %APPDATA%, %TEMP% ו-%PROGRAMDATA%. הדביקו את הנתיב המלא (מתחיל ב-C:\\).")
                       : H(he, "That doesn't look like a folder path. Paste it as it shows in File Explorer, like C:\\ProgramData\\Package Cache.", "זה לא נראה כמו נתיב של תיקייה. הדביקו אותו כמו שהוא מופיע בסייר הקבצים, למשל C:\\ProgramData\\Package Cache.");
                return r;
            }
            r.Title = Shown(path);
            var l = new List<string>();
            string low = path.ToLowerInvariant();

            // what Elixar knows about it: one of Windows' own places, or one of the Cleaner's items
            // the most exact first: the last folder's own name, then a Cleaner item that works there, then the whole path
            // (C:\ProgramData\Package Cache is Package Cache, not ProgramData)
            var segs = path.Substring(3).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            WinThing thing = null;
            if (segs.Length > 0)
            {
                string last = segs[segs.Length - 1].ToLowerInvariant();
                var tries = new List<string> { last + " folder", last };
                for (int i = segs.Length - 2; i >= Math.Max(0, segs.Length - 3); i--) tries.Add(string.Join("\\", segs.Skip(i)).ToLowerInvariant());
                foreach (var t in tries) { thing = HelpWin.Find(t); if (thing != null) break; }
            }
            HelpWin.ItemInfo item = null;
            foreach (var it in HelpWin.Items())
                if (it.Where.Length > 3 && (string.Equals(it.Where, path, StringComparison.OrdinalIgnoreCase) || path.StartsWith(it.Where + "\\", StringComparison.OrdinalIgnoreCase)))
                    if (item == null || it.Where.Length > item.Where.Length) item = it;
            if (thing == null && item == null) thing = HelpWin.Find(low.Replace('\\', ' ') + " " + low);
            if (thing != null)
            {
                string words = HelpWin.VerdictWords(thing.Verdict, he), body = he ? thing.TextHe : thing.Text;
                if (body.EndsWith(" " + words + ".", StringComparison.Ordinal)) body = body.Substring(0, body.Length - words.Length - 2);   // said once
                l.Add((he ? thing.NameHe : thing.Name) + ": " + words + ". " + body);
                if (thing.Page.Length > 0) r.Page = thing.Page;
            }
            else if (item != null)
            {
                string tier = item.Tier == Tier.Safe ? H(he, "safe to clean", "בטוח לנקות") : item.Tier == Tier.Review ? H(he, "worth a look first", "כדאי לבדוק קודם") : H(he, "careful", "בזהירות");
                l.Add(H(he, "The Cleaner's item \u201C" + item.Name + "\u201D (" + tier + "): ", "פריט המנקה \u201C" + (item.NameHe.Length > 0 ? item.NameHe : item.Name) + "\u201D (" + tier + "): ") + (he && item.InfoHe.Length > 0 ? item.InfoHe : item.Info));
                r.Page = "cleaner";
            }

            // how fast it grew, if Elixar has been watching it
            var fast = f == null ? null : f.Fast.FirstOrDefault(x => string.Equals((x.Path ?? "").TrimEnd('\\'), path, StringComparison.OrdinalIgnoreCase));
            if (fast != null) { l.Add(H(he, "It grew " + Fs.Fmt(fast.Grew) + " in " + fast.Days + (fast.Days == 1 ? " day" : " days") + " (now " + Fs.Fmt(fast.Now) + ").", "היא גדלה ב-" + Fs.Fmt(fast.Grew) + " ב-" + fast.Days + " ימים (עכשיו " + Fs.Fmt(fast.Now) + ").")); r.Page = "dashboard"; }

            // the folder itself, read (never changed): who writes there, what's inside, how big
            string real = ResolveOverride != null ? ResolveOverride(path) : (Win.IsWindows ? path : null);
            string kind = real == null ? "" : DriveKindOverride != null ? DriveKindOverride(path) : DriveKind(path);
            bool isDir = false, isFile = false, link = false;
            // a link anywhere on the way (a folder that points somewhere else, maybe another computer): not followed
            string through = real != null && kind == "fixed" ? LinkOnTheWay(real) : null;
            if (through != null)
            {
                l.Add(H(he, "Part of this path is a link (junction) to another place: Potionseller doesn't follow links.", "חלק מהנתיב הזה הוא קישור (junction) למקום אחר: Potionseller לא עוקב אחרי קישורים."));
                real = null; kind = "link";
            }
            if (real != null && kind == "fixed")
            {
                try
                {
                    isDir = Directory.Exists(real); isFile = !isDir && File.Exists(real);
                    if (isDir || isFile) link = (File.GetAttributes(real) & FileAttributes.ReparsePoint) != 0;
                }
                catch { isDir = isFile = false; }
            }
            if (real != null && kind.Length > 0 && kind != "fixed")
                l.Add(H(he, "It's on a " + kind + " drive: Potionseller only looks at this PC's own drives.", "היא בכונן מסוג " + kind + ": Potionseller מסתכל רק על הכוננים של המחשב עצמו."));
            else if (link)
                l.Add(H(he, "It's a link (junction) to another place: Elixar doesn't follow links, and deleting a link doesn't free space.", "זה קישור (junction) למקום אחר: Elixar לא עוקב אחרי קישורים, ומחיקת קישור לא מפנה מקום."));
            else if (isFile)
            {
                long len = 0; try { len = new FileInfo(real).Length; } catch { }
                l.Add(H(he, "It's a file: " + Fs.Fmt(len) + ".", "זה קובץ: " + Fs.Fmt(len) + "."));
            }
            else if (isDir)
            {
                FolderStudy st = null;
                try { st = FolderGrowth.Study(real, FolderGrowth.OwnerNames(), DateTime.Now); } catch { }
                if (st != null)
                {
                    l.Add(H(he, "Size: " + Fs.Fmt(st.Bytes) + (st.Files >= 50000 ? " or more (the first 50,000 files)" : "") + ".", "גודל: " + Fs.Fmt(st.Bytes) + (st.Files >= 50000 ? " או יותר (50,000 הקבצים הראשונים)" : "") + "."));
                    if (st.Owner.Length > 0 && (st.OwnerKnown || st.Kind != GrowKind.Look)) l.Add(H(he, "Who writes here: ", "מי כותב כאן: ") + Shown(he ? Lang.HeOf(st.Owner) : st.Owner) + ".");
                    if (st.Inside.Length > 0) { string ins = NameText.Plain(st.Inside).Trim(); l.Add(H(he, "Inside: ", "בפנים: ") + (ins.Length > 220 ? ins.Substring(0, 217) + "..." : ins)); }
                    // the folder's own verdict when Elixar has no written one for this place
                    if (thing == null && item == null && st.Verdict.Length > 0) l.Add(he ? Lang.HeOf(st.Verdict) : st.Verdict);
                    if (st.Kind == GrowKind.Unusual && st.Reason.Length > 0) l.Insert(0, H(he, "⚠ ", "⚠ ") + (he ? Lang.HeOf(st.Reason) : st.Reason));
                }
            }
            else if (kind != "link" && (real == null || kind == "fixed"))
                l.Add(H(he, "This folder isn't on this PC (or Windows won't let Elixar look inside).", "התיקייה הזו לא נמצאת במחשב הזה (או ש-Windows לא נותן ל-Elixar להסתכל בה)."));

            if (thing == null && item == null && !isDir && !isFile)
                l.Add(H(he, "Elixar has no written answer for this place. Tools > Space map shows every folder on the drive and what's in it.", "ל-Elixar אין תשובה כתובה למקום הזה. כלים > מפת מקום מראה כל תיקייה בכונן ומה יש בה."));
            l.Add(H(he, "(Potionseller only looked: nothing was changed.)", "(Potionseller רק הסתכל: שום דבר לא שונה.)"));
            r.Text = string.Join("\n", l);
            r.Refs.Add(new HelpRef("folder", r.Title, "", path));
            return r;
        }

        // the first folder on the way that is a link (null: none). Windows reads a link's own attributes without following it.
        static string LinkOnTheWay(string real)
        {
            try
            {
                string root = Path.GetPathRoot(real) ?? "";
                var parts = real.Substring(root.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                string cur = root;
                foreach (var part in parts)
                {
                    cur = Path.Combine(cur, part);
                    if (!Directory.Exists(cur) && !File.Exists(cur)) return null;   // nothing more to walk
                    if ((File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0) return cur;
                }
            }
            catch { return real; }   // couldn't tell: treated as a link (nothing is opened)
            return null;
        }

        static string DriveKind(string path)
        {
            try
            {
                var d = new DriveInfo(path.Substring(0, 3));
                switch (d.DriveType)
                {
                    case DriveType.Fixed: return "fixed";
                    case DriveType.Network: return "network";
                    case DriveType.Removable: return "removable";
                    case DriveType.CDRom: return "CD/DVD";
                    case DriveType.Ram: return "RAM";
                    default: return "unknown";
                }
            }
            catch { return "unknown"; }
        }
    }
}
