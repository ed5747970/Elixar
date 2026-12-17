// Potionseller's thinking: what kind of question it is, and the answer from this PC's own facts when the question is about
// them ("how much space can I free?", "what did Elixar delete yesterday?"). It splits a question with two parts, follows
// up on the last topic ("...and how do I undo it?"), and asks back when two answers fit equally well.
// It only READS: Elixar's own records (the last scan, the change log, Undo, the results) and the drive's free space.
// It never cleans, deletes or changes anything, and none of it is sent anywhere (it isn't given to the local AI either).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CDriveCleaner
{
    // what Elixar knows about this PC, read only when a question needs it
    public class HelpFacts
    {
        public string Drive = "C:";
        public long Free = -1, Total = -1;
        public DateTime? ScanTime;                          // the last scan (this session's, or the saved one)
        public bool ScanHasGroups;                         // this session's scan: each item's group (Safe, Review, Caution) is known
        public List<HelpScanItem> Items = new List<HelpScanItem>();
        public ResultsSummary Results;
        public List<ChangeLog.Entry> Changes = new List<ChangeLog.Entry>();
        public List<UndoBatch> Undo = new List<UndoBatch>();
        public int Health = -1; public DateTime? HealthAt;
        public string Version = "";
        public DateTime Now = DateTime.Now;

        // what a question needs ("" or null: everything); each part on its own, so one that can't be read leaves the rest
        public static HelpFacts Gather(IEnumerable<CleanItem> scanned, DateTime? scannedAt, ScanSnapshot saved, string need)
        {
            var f = new HelpFacts();
            Func<string[], bool> wants = ns => string.IsNullOrEmpty(need) || ns.Contains(need);
            try
            {
                var d = new DriveInfo(Win.IsWindows ? "C" : "/");
                f.Drive = Win.IsWindows ? "C:" : "/"; f.Free = d.AvailableFreeSpace; f.Total = d.TotalSize;
            }
            catch { }
            if (wants(new[] { "space", "can-free", "biggest", "last-scan" })) try
            {
                if (scannedAt.HasValue && scanned != null)
                {
                    f.ScanTime = scannedAt; f.ScanHasGroups = true;
                    foreach (var it in scanned)
                        if (!it.SizeUnknown && it.Size > 0 && !it.Privacy) f.Items.Add(new HelpScanItem { Name = it.Name, Size = it.Size, Tier = it.Tier, TierKnown = true });
                }
                else if (saved != null)
                {
                    f.ScanTime = saved.Time;
                    foreach (var kv in saved.Sizes) if (kv.Value > 0) f.Items.Add(new HelpScanItem { Name = kv.Key, Size = kv.Value });
                }
            }
            catch { }
            if (wants(new[] { "freed", "faster", "health" })) try { f.Results = CDriveCleaner.Results.Read(); } catch { }
            if (wants(new[] { "changes", "last-scan" })) try { f.Changes = ChangeLog.Read() ?? new List<ChangeLog.Entry>(); } catch { }
            if (wants(new[] { "undo" })) try { f.Undo = Quarantine.List() ?? new List<UndoBatch>(); } catch { }
            if (wants(new[] { "health" })) try { var h = CDriveCleaner.Results.ReadHealth().OrderBy(x => x.Item1).LastOrDefault(); if (h != null) { f.Health = h.Item2; f.HealthAt = h.Item1; } } catch { }
            try { f.Version = typeof(HelpFacts).Assembly.GetName().Version.ToString(3); } catch { }
            return f;
        }
    }

    public class HelpScanItem { public string Name = ""; public long Size; public Tier Tier; public bool TierKnown; }

    // the conversation so far, as far as the next question needs it
    public class HelpContext
    {
        public HelpEntry Topic;          // the last written answer given
        public string Intent = "";       // the last question about this PC's facts ("changes", "space"...)
    }

    // one turn: one or more answers (a question with two parts gets two), or a question back
    public class HelpTurn
    {
        public List<HelpReply> Parts = new List<HelpReply>();
        public List<string> Choices = new List<string>();   // "Do you mean...": questions to pick from
        public string Note = "";                              // how the question was read ("unistal" read as "uninstall")
        public bool Live { get { return Parts.Any(p => p.Live); } }
        public bool Simple { get { return Parts.Count == 1 && Choices.Count == 0 && !Parts[0].Live && !Parts[0].Action; } }
    }

    public static class HelpSmart
    {
        [ThreadStatic] static bool He;
        static string H(string en, string he) { return He ? he : en; }
        static readonly TimeSpan T = TimeSpan.FromMilliseconds(250);
        // a pattern that takes too long (a slow PC, an odd question) just doesn't match
        static bool M(string s, string pattern)
        {
            try { return Regex.IsMatch(s, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, T); }
            catch (RegexMatchTimeoutException) { return false; }
        }

        public const int MaxParts = 3;

        public static HelpTurn Think(string question, bool hebrew, Func<HelpFacts> facts, HelpContext ctx) { return Think(question, hebrew, facts == null ? (Func<string, HelpFacts>)null : n => facts(), ctx); }
        public static HelpTurn Think(string question, bool hebrew, Func<string, HelpFacts> facts, HelpContext ctx)
        {
            try { return ThinkIn(question, hebrew, facts, ctx); }
            catch (Exception)
            {
                // whatever went wrong while thinking, the plain written answer still comes (and a crash never reaches the window)
                var turn = new HelpTurn();
                try { turn.Parts.Add(HelpKb.Answer(question, hebrew)); }
                catch (Exception) { turn.Parts.Add(new HelpReply { Text = hebrew ? "לא הצלחתי להבין את השאלה. נסו לנסח אחרת." : "I couldn't work that question out. Try putting it another way." }); }
                return turn;
            }
        }

        static HelpTurn ThinkIn(string question, bool hebrew, Func<string, HelpFacts> facts, HelpContext ctx)
        {
            He = hebrew;
            var turn = new HelpTurn();
            if (ctx == null) ctx = new HelpContext();
            string q = HelpKb.Clean(question);
            if (q.Length == 0) { turn.Parts.Add(HelpKb.Answer(q, hebrew)); return turn; }
            // read once per question, and only what the question needs
            var known = new Dictionary<string, HelpFacts>();
            Func<string, HelpFacts> once = need =>
            {
                HelpFacts f;
                if (!known.TryGetValue(need, out f)) { try { f = facts == null ? null : facts(need); } catch { f = null; } known[need] = f = f ?? new HelpFacts(); }
                return f;
            };

            var parts = Split(q);
            var notes = new List<string>();
            foreach (var p in parts)
            {
                var r = One(p, hebrew, once, ctx, parts.Count == 1 ? turn : null);
                if (r.Fixed.Length > 0 && r.Found) notes.Add(r.Fixed);
                turn.Parts.Add(r);
                if (r.Entry != null) ctx.Topic = r.Entry;
            }
            if (turn.Parts.Count > 1)
            {
                // two parts with one answer: given once
                var seen = new HashSet<string>();
                turn.Parts = turn.Parts.Where(r => !r.Found || seen.Add(r.Entry != null ? "e:" + r.Entry.Id : "t:" + r.Title)).ToList();
                // a part left unanswered: the question taken whole, if that has an answer; if not, the parts that do
                if (turn.Parts.Any(r => !r.Found))
                {
                    var keep = turn.Parts.Where(r => r.Found).ToList();
                    var w = new HelpTurn();
                    var r1 = One(q, hebrew, once, ctx, w);
                    if (r1.Found || keep.Count == 0)
                    {
                        turn.Parts = new List<HelpReply> { r1 }; turn.Choices = w.Choices; notes.Clear();
                        if (r1.Fixed.Length > 0 && r1.Found) notes.Add(r1.Fixed);
                        if (r1.Entry != null) ctx.Topic = r1.Entry;
                    }
                    else turn.Parts = keep;
                }
            }
            if (notes.Count > 0) turn.Note = H("(I read ", "(קראתי ") + string.Join(", ", notes.Distinct()) + ")";
            return turn;
        }

        // one question (or one part of one)
        static HelpReply One(string q, bool hebrew, Func<string, HelpFacts> facts, HelpContext ctx, HelpTurn whole)
        {
            string low = q.ToLowerInvariant();
            bool follow = FollowUp(low);

            // a question about this PC's own facts
            string intent = Intent(low);
            if (intent.Length == 0 && follow && ctx.Intent.Length > 0 && Range(low) != null) intent = ctx.Intent;   // "...and yesterday?"
            if (intent.Length > 0)
            {
                var live = Live(intent, low, facts(intent));
                if (live != null) { ctx.Intent = intent; return live; }
            }

            // asked to do something: the chat only explains, so the way to do it
            bool action = Action(low);

            var r = HelpKb.Answer(q, hebrew);
            // a follow-up ("is it safe?", "how do I undo it?") is read with the last topic
            if (follow && ctx.Topic != null && !r.Greeting && (!r.Found || HelpKb.Words(q).Count <= 2))   // a full question stands on its own
            {
                string topic = hebrew && ctx.Topic.QHe.Length > 0 ? ctx.Topic.QHe : ctx.Topic.Q;
                var r2 = HelpKb.Answer(q + " " + topic, hebrew);
                if (r2.Found && (!r.Found || r2.Entry == ctx.Topic && r.Entry != ctx.Topic && r2.Score >= r.Score * 0.8 || r2.Score > r.Score))
                {
                    r2.Fixed = r.Fixed; r = r2;   // its title says what it's about
                }
            }
            // two answers fit about as well: ask which one (a short question only: a long one says enough to pick)
            if (whole != null && r.Found && r.Runner != null && r.Runner != r.Entry && !r.Runner.FromGuide && !r.Entry.FromGuide
                && r.RunnerScore >= r.Score * 0.95 && HelpKb.Words(q).Count <= 3 && !follow && !IsWrittenQuestion(q))
            {
                whole.Choices.Add(hebrew && r.Entry.QHe.Length > 0 ? r.Entry.QHe : r.Entry.Q);
                whole.Choices.Add(hebrew && r.Runner.QHe.Length > 0 ? r.Runner.QHe : r.Runner.Q);
                var ask = new HelpReply { Found = true, Clarify = true, Fixed = r.Fixed, Text = H("Do you mean one of these?", "התכוונתם לאחת מאלה?") };
                return ask;
            }
            if (r.Found && !r.Greeting) ctx.Intent = "";   // "...and today?" after this is not about the earlier facts question
            if (action && r.Found)
            {
                r.Action = true;
                r.Lead = H("I can't do that from the chat: I only read and explain, so nothing changes without you seeing it first. Here's how:\n",
                           "את זה אני לא יכול לעשות מהצ'אט: אני רק קורא ומסביר, כדי ששום דבר לא ישתנה בלי שתראו קודם. ככה עושים את זה:\n");
            }
            return r;
        }

        // will answering this read this PC's facts? (Then the window thinks in the background: a big change log takes a moment.)
        public static bool MayNeedFacts(string question, HelpContext ctx)
        {
            try
            {
                string q = HelpKb.Clean(question);
                foreach (var p in Split(q))
                {
                    string low = p.ToLowerInvariant();
                    if (Intent(low).Length > 0) return true;
                    if (ctx != null && ctx.Intent.Length > 0 && FollowUp(low) && Range(low) != null) return true;
                }
                return Intent(q.ToLowerInvariant()).Length > 0;
            }
            catch (Exception) { return true; }
        }

        // ---------- reading the question ----------

        // "How do I free space, and is it safe?" -> two questions. Only at a question word, so "files and folders" stays whole.
        static readonly Regex SplitEn = new Regex(@"\?\s+|\s*(?:,\s*)?\b(?:and(?:\s+also)?|also|plus)\s+(?=(?:how|what|is|are|can|could|does|do|where|why|when|which|should|will)\b)",
                                                   RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
        static readonly Regex SplitHe = new Regex(@"\?\s+|\s*,?\s+(?:וגם\s+|ו(?=(?:איך|מה|האם|למה|איפה|מתי|כמה|אפשר)))", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        // the question as the chat takes it: at most HelpKb.MaxQuestion characters (these are public, and patterns over a huge
        // text take long)
        static string Limit(string s, bool lower) { s = s ?? ""; if (s.Length > HelpKb.MaxQuestion) s = s.Substring(0, HelpKb.MaxQuestion); return lower ? s.ToLowerInvariant() : s; }

        public static List<string> Split(string q)
        {
            q = Limit(q, false);
            var l = new List<string>();
            try
            {
                foreach (var part in SplitHe.Split(string.Join(" ", SplitEn.Split(q).Select(s => s.Trim()).Where(s => s.Length > 0).Select(s => s.EndsWith("?") ? s : s + "?"))))
                {
                    string s = part.Trim().Trim(',', ' ');
                    if (s.Length == 0) continue;
                    if (!s.EndsWith("?")) s += "?";
                    l.Add(s);
                }
            }
            catch (RegexMatchTimeoutException) { l.Clear(); }
            // each part has to be a question of its own (two words or more), and only a few
            if (l.Count < 2 || l.Count > MaxParts || l.Any(s => HelpKb.Words(s).Count < 1 || s.Split(' ').Length < 2)) return new List<string> { q };
            return l;
        }

        public static bool FollowUp(string low)
        {
            low = Limit(low, true);
            int n = low.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
            if (n > 9) return false;
            return M(low, @"^(?:and|also|so|then|what about|how about|and what about)\b|\b(?:it|that|this|them|those|these|there)\b")
                || M(low, @"^(?:ו|וגם|ומה|ואיך|ואם|ואפשר)|(?:^|\s)(?:זה|את זה|אותו|אותם|אותה|שם|בזה)(?:\s|\?|$)")
                || Range(low) != null && n <= 3;
        }

        static bool Action(string low)
        {
            return M(low, @"^(?:please\s+)?(?:clean|delete|remove|uninstall|wipe|free up|empty|turn off|disable|kill|erase|clear)\b")
                || M(low, @"\b(?:can|could|will) you (?:please )?(?:clean|delete|remove|uninstall|wipe|free|empty|turn off|disable|erase|clear)\b|\bdo it for me\b")
                || M(low, @"^(?:בבקשה\s+)?(?:תנקה|תמחק|תסיר|תפנה|תכבה|נקה|מחק|הסר|פנה|כבה|תרוקן|רוקן)(?:\s|$)|תוכל ל(?:נקות|מחוק|הסיר|פנות|כבות)");
        }

        // which of this PC's facts the question is about ("" when none)
        public static string Intent(string low)
        {
            low = Limit(low, true);
            if (M(low, @"^how (?:do|can|should) i\b|^how to\b|^איך\s")) { if (!M(low, @"how (?:do|can) i (?:know|tell|see) how much|איך אני יודע כמה")) return ""; }
            if (M(low, @"\bhow much\b.*\b(?:can|could|should) (?:i|you|elixar|we)\b.*\b(?:free|clean|get back|save|remove|delete|recover)|\bhow much (?:space |room |storage )?(?:is )?(?:there )?to (?:free|clean)|\bwhat can (?:i|elixar|you) (?:free|clean)\b|\bhow much (?:junk|garbage|clutter)\b")
                || M(low, @"כמה\s+(?:מקום\s+)?(?:אפשר|אני יכול|ניתן|אפשרי)\s+(?:לפנות|לנקות|לחסוך)|כמה זבל|מה אפשר לנקות אצלי|מה אפשר לפנות"))
                return "can-free";
            if (M(low, @"\bhow much (?:free )?(?:space|room|storage|disk)\b(?!.*\b(?:freed|cleaned|saved)\b)|\b(?:space|room|storage) (?:left|remaining)\b|\bfree space (?:do i have|is there|left)\b|\b(?:my )?(?:disk|drive|c:?) (?:is )?(?:almost |nearly )?full\b|\brunning out of (?:space|room|storage)\b|\bhow full is\b")
                || M(low, @"כמה\s+מקום\s+(?:פנוי|נשאר|יש)|כמה פנוי|הכונן (?:שלי )?(?:כמעט )?מלא|נגמר (?:לי )?המקום|כמה מקום נשאר"))
                return "space";
            if (M(low, @"^(?:what|which)\b.*\b(?:takes?|taking|uses?|using|eats?|eating|fills?|filling|hogs?|hogging)\b.*\b(?:space|room|storage|drive|disk|c:?)\b|\bwhat(?:'s| is) (?:the )?biggest\b|\bbiggest (?:things?|items?|files?|folders?)\b")
                || M(low, @"^מה\s+(?:תופס|לוקח|ממלא|אוכל)|מה הכי גדול|הדברים הכי גדולים"))
                return "biggest";
            if (M(low, @"\bhow much (?:space |room |storage |gb )?(?:has|have|did) (?:elixar|it|you|i|we) (?:free|clean|sav|recover)|\bhow much (?:have|has) (?:been )?(?:freed|cleaned|saved)\b|\btotal (?:freed|saved|cleaned)\b|\bwhat (?:has|did) elixar (?:achieve|accomplish|save)")
                || M(low, @"כמה\s+(?:מקום\s+)?(?:פיניתי|פינה|פונה|פינינו|ניקיתי|ניקה|חסכתי|חסך)|כמה Elixar (?:פינה|חסך)"))
                return "freed";
            if (M(low, @"\bwhat (?:did|has|have) (?:elixar|it|you) (?:do|done|delete|deleted|change|changed|clean|cleaned|remove|removed|turn off|turned off)\b|\bwhat (?:was|got|has been|have been|were) (?:deleted|removed|cleaned|changed)\b|\bwhat changed\b|\b(?:recent|latest|last) (?:changes|cleans?|activity)\b|\bshow (?:me )?(?:the )?(?:changes|history|activity)\b")
                || M(low, @"מה\s+(?:Elixar\s+|הוא\s+|התוכנה\s+)?(?:מחק|שינה|ניקה|הסיר|עשה|כיבה)|מה נמחק|מה השתנה|מה נוקה|שינויים אחרונים"))
                return "changes";
            if (M(low, @"\bwhat(?:'s| is) in (?:the )?undo\b|\bwhat can i (?:still )?(?:get back|restore|undo|bring back)\b|\bcan i still (?:get|bring) .*back\b|\bhow long (?:until|before|till)\b.*\b(?:gone|deleted|permanent|for good)\b|\bhow many days\b.*\bundo\b")
                || M(low, @"מה יש ב(?:ביטול|שחזור|undo)|מה (?:אני יכול|אפשר) (?:עוד )?(?:לשחזר|להחזיר)|אפשר עוד להחזיר|עוד כמה ימים"))
                return "undo";
            if (M(low, @"\b(?:what(?:'s| is)|how(?:'s| is)) (?:my|the) (?:pc|computer|laptop)(?:'s)? health\b|\bmy (?:pc|computer)(?:'s)? health\b|\bhealth score\b|\bis my (?:pc|computer|laptop) (?:healthy|ok|okay|fine|in good shape)\b")
                || M(low, @"(?:מה|איך)\s+(?:ה)?(?:מצב|בריאות|ציון)\s+(?:של\s+)?(?:ה)?מחשב|ציון הבריאות|המחשב (?:שלי )?(?:תקין|בריא|בסדר)"))
                return "health";
            if (M(low, @"\bwhen did (?:i|you|elixar|we) (?:last )?(?:scan|clean|check)\b|\b(?:last|latest) (?:scan|clean)\b|\bwhen was the last (?:scan|clean)\b")
                || M(low, @"מתי\s+(?:ה)?(?:סרקתי|ניקיתי|סריקה|ניקוי)|הסריקה האחרונה|הניקוי האחרון"))
                return "last-scan";
            if (M(low, @"\bis (?:my )?(?:pc|computer|windows|laptop) (?:starting |booting )?faster\b|\bhow much faster\b|\bdid (?:it|that|elixar) (?:help|make (?:it|my pc) faster)\b")
                || M(low, @"(?:המחשב|Windows) (?:עולה )?מהר יותר|כמה מהר יותר|זה עזר"))
                return "faster";
            if (M(low, @"\bwhat version\b|\bwhich version\b|\bversion (?:of elixar|do i have|is this)\b|\bam i up to date\b|\bis (?:elixar|this|it) up to date\b")
                || M(low, @"איזו גרסה|מה הגרסה|הגרסה (?:של|שלי)|האם (?:אני|Elixar) מעודכן"))
                return "version";
            return "";
        }

        // "today", "yesterday", "this week"... : the days asked about (null: not said)
        public static Tuple<DateTime, DateTime, string> Range(string low)
        {
            low = Limit(low, true);
            var today = DateTime.Now.Date;
            if (M(low, @"\btoday\b|היום")) return Tuple.Create(today, today.AddDays(1), H("today", "היום"));
            if (M(low, @"\byesterday\b|אתמול")) return Tuple.Create(today.AddDays(-1), today, H("yesterday", "אתמול"));
            if (M(low, @"\b(?:this|last|past) week\b|\blast 7 days\b|השבוע|בשבוע האחרון")) return Tuple.Create(today.AddDays(-6), today.AddDays(1), H("in the last 7 days", "בשבוע האחרון"));
            if (M(low, @"\b(?:this|last|past) month\b|\blast 30 days\b|החודש|בחודש האחרון")) return Tuple.Create(today.AddDays(-29), today.AddDays(1), H("in the last 30 days", "בחודש האחרון"));
            return null;
        }

        // one of the written answers' own questions, word for word (the starters and the Questions menu): answered, never asked back
        static bool IsWrittenQuestion(string q)
        {
            string k = Squash(q);
            return HelpKb.Entries.Any(e => !e.FromGuide && (Squash(e.Q) == k || e.QHe.Length > 0 && Squash(e.QHe) == k));
        }
        static string Squash(string s) { return new string((s ?? "").ToLowerInvariant().Where(c => char.IsLetterOrDigit(c)).ToArray()); }

        static string Short(string s) { s = (s ?? "").TrimEnd('?'); return s.Length > 60 ? s.Substring(0, 57) + "..." : s; }
        // a name from this PC (an app, an item) as plain text, not too long
        static string N(string name) { return Cut(NameText.Plain(Lang.T(name ?? ""))); }
        static string Cut(string s) { s = (s ?? "").Trim(); return s.Length > 60 ? s.Substring(0, 57) + "..." : s; }

        // ---------- answers from this PC's facts ----------

        static HelpReply Live(string intent, string low, HelpFacts f)
        {
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1 };
            switch (intent)
            {
                case "space":
                    if (f.Free < 0 || f.Total <= 0) return null;
                    {
                        double pct = 100.0 * f.Free / f.Total;
                        r.Title = H("Space on " + f.Drive, "מקום ב-" + f.Drive);
                        r.Text = H(f.Drive + " has " + Fs.Fmt(f.Free) + " free of " + Fs.Fmt(f.Total) + " (" + pct.ToString("0", CultureInfo.InvariantCulture) + "% free).",
                                   "ב-" + f.Drive + " פנויים " + Fs.Fmt(f.Free) + " מתוך " + Fs.Fmt(f.Total) + " (" + pct.ToString("0", CultureInfo.InvariantCulture) + "% פנוי).");
                        if (pct < 10) r.Text += " " + H("That's low: Windows needs room for updates. A scan in the Cleaner shows what can go.", "זה מעט: Windows צריך מקום לעדכונים. סריקה במנקה תראה מה אפשר לפנות.");
                        else if (pct < 20) r.Text += " " + H("That's getting tight; a clean now and then keeps it comfortable.", "זה מתחיל להיות צפוף; ניקוי מדי פעם ישמור על מרווח.");
                        else r.Text += " " + H("That's plenty for now.", "זה מספיק בינתיים.");
                        string can = CanFreeLine(f);
                        if (can.Length > 0) r.Text += "\n" + can;
                        r.Page = "cleaner";
                    }
                    return r;

                case "can-free":
                    r.Title = H("What you can free", "מה אפשר לפנות");
                    if (!f.ScanTime.HasValue || f.Items.Count == 0)
                    {
                        r.Text = H("I don't know yet: there's no scan on this PC. Open the Cleaner and click Scan; then ask me again.",
                                   "עוד לא ידוע: לא נעשתה סריקה במחשב הזה. פתחו את המנקה ולחצו על סריקה, ואז שאלו אותי שוב.");
                        if (f.Free >= 0 && f.Total > 0) r.Text += "\n" + H(f.Drive + " has " + Fs.Fmt(f.Free) + " free now.", "ב-" + f.Drive + " פנויים עכשיו " + Fs.Fmt(f.Free) + ".");
                    }
                    else r.Text = CanFreeLine(f) + "\n" + H("Nothing is removed until you tick it and click \"Clean selected\"; files go to Undo first.",
                                                           "שום דבר לא נמחק עד שתסמנו ותלחצו \"נקה את המסומנים\"; קבצים עוברים קודם לביטול (Undo).");
                    r.Page = "cleaner";
                    return r;

                case "biggest":
                    if (!f.ScanTime.HasValue || f.Items.Count == 0) return null;   // the written answer (the Space map) says how to see it
                    {
                        var top = f.Items.OrderByDescending(i => i.Size).Take(5).ToList();
                        r.Title = H("The biggest items in your last scan", "הפריטים הגדולים בסריקה האחרונה");
                        r.Text = H("From the scan of " + When(f.ScanTime.Value, f.Now) + ":", "מהסריקה של " + When(f.ScanTime.Value, f.Now) + ":") + "\n"
                               + string.Join("\n", top.Select(i => "• " + N(i.Name) + ": " + Fs.Fmt(i.Size) + (i.TierKnown ? " (" + TierName(i.Tier) + ")" : "")))
                               + "\n" + H("For every folder on the drive, open Tools > Space map.", "כדי לראות כל תיקייה בכונן, פתחו כלים > מפת מקום.");
                        r.Page = "tools";
                    }
                    return r;

                case "freed":
                    {
                        var s = f.Results;
                        r.Title = H("What Elixar has done for this PC", "מה Elixar עשה בשביל המחשב הזה");
                        if (s == null || !s.Any) r.Text = H("Nothing measured yet: after your first clean, I'll know how much was freed.", "עוד לא נמדד כלום: אחרי הניקוי הראשון אדע כמה פונה.");
                        else
                        {
                            var l = new List<string> { Results.Headline(s, f.Now) + (s.Cleans > 0 ? H(" in " + s.Cleans + (s.Cleans == 1 ? " clean" : " cleans"), " ב-" + s.Cleans + " ניקויים") : "") + "." };
                            l.AddRange(Results.Details(s).Select(x => x + "."));
                            r.Text = string.Join("\n", l);
                        }
                        r.Page = "dashboard";
                    }
                    return r;

                case "changes":
                    {
                        var range = Range(low);
                        var all = (f.Changes ?? new List<ChangeLog.Entry>()).Where(e => !e.Failed && e.When != DateTime.MinValue).ToList();
                        List<ChangeLog.Entry> pick; string when;
                        if (range != null) { pick = all.Where(e => e.When >= range.Item1 && e.When < range.Item2).ToList(); when = range.Item3; }
                        else
                        {
                            // "last time": the most recent day Elixar changed something
                            var lastDay = all.Count == 0 ? (DateTime?)null : all.Max(e => e.When).Date;
                            pick = lastDay.HasValue ? all.Where(e => e.When.Date == lastDay.Value).ToList() : new List<ChangeLog.Entry>();
                            when = lastDay.HasValue ? DayWord(lastDay.Value, f.Now) : "";
                        }
                        r.Title = H("What Elixar changed", "מה Elixar שינה");
                        if (pick.Count == 0)
                            r.Text = all.Count == 0 ? H("Elixar hasn't changed anything on this PC yet.", "Elixar עוד לא שינה שום דבר במחשב הזה.")
                                                    : H("Nothing " + when + ". ", "שום דבר " + when + ". ") + H("The last change was " + When(all.Max(e => e.When), f.Now) + ".", "השינוי האחרון היה ב-" + When(all.Max(e => e.When), f.Now) + ".");
                        else
                        {
                            var bySection = pick.GroupBy(e => string.IsNullOrEmpty(e.Section) ? ChangeLog.SectionOf(e) : e.Section).OrderByDescending(g => g.Count()).ToList();
                            var lines = bySection.Take(6).Select(g => "• " + N(g.Key) + ": " + Count(g.Count())).ToList();
                            if (bySection.Count > 6) lines.Add("• " + H("and " + (bySection.Count - 6) + " more parts", "ועוד " + (bySection.Count - 6) + " חלקים"));
                            var offs = pick.Where(e => e.Detail != null && e.Detail.StartsWith("Startup: turned off ")).Select(e => Cut(NameText.Plain(e.Detail.Substring("Startup: turned off ".Length)))).Where(x => x.Length > 0).Distinct().Take(5).ToList();
                            r.Text = H(Cap(when) + " Elixar made " + Count(pick.Count) + ":", Cap(when) + " Elixar ביצע " + Count(pick.Count) + ":") + "\n" + string.Join("\n", lines);
                            if (offs.Count > 0) r.Text += "\n" + H("Start-up apps turned off: ", "אפליקציות הפעלה שכובו: ") + string.Join(", ", offs) + ".";
                            r.Text += "\n" + H("Every change, with how to undo it, is in Logs.", "כל שינוי, ואיך לבטל אותו, נמצא ביומנים.");
                        }
                        r.Page = "logs";
                    }
                    return r;

                case "undo":
                    {
                        var b = (f.Undo ?? new List<UndoBatch>()).Where(x => x.DaysLeft() > 0).OrderByDescending(x => x.Time).ToList();
                        r.Title = H("What you can still get back", "מה אפשר עוד להחזיר");
                        if (b.Count == 0) r.Text = H("Undo is empty: there's nothing waiting to be put back.", "הביטול (Undo) ריק: אין שום דבר שמחכה להחזרה.");
                        else
                        {
                            r.Text = H("Undo keeps " + Fs.Fmt(b.Sum(x => x.Bytes)) + " in " + b.Count + (b.Count == 1 ? " clean" : " cleans") + ":",
                                       "בביטול (Undo) שמורים " + Fs.Fmt(b.Sum(x => x.Bytes)) + " מ-" + b.Count + " ניקויים:") + "\n"
                                   + string.Join("\n", b.Take(5).Select(x => "• " + N(x.Label) + ", " + When(x.Time, f.Now) + ": " + Fs.Fmt(x.Bytes) + ", "
                                                                         + H(x.DaysLeft() + (x.DaysLeft() == 1 ? " day left" : " days left"), "עוד " + x.DaysLeft() + " ימים")))
                                   + "\n" + H("To put files back: Tools > Undo, pick the clean, then \"Put back\".", "כדי להחזיר: כלים > ביטול, בחרו את הניקוי ואז \"החזר\".");
                        }
                        r.Page = "tools";
                    }
                    return r;

                case "health":
                    r.Title = H("This PC's health", "בריאות המחשב הזה");
                    if (f.Health < 0) r.Text = H("I don't have a score yet: the Dashboard works it out (under the drive picture). Open it and it'll be there next time.",
                                                 "עוד אין ציון: לוח הבקרה מחשב אותו (מתחת לתמונת הכונן). פתחו אותו ובפעם הבאה הוא יהיה כאן.");
                    else
                    {
                        string word = f.Health >= 85 ? H("good", "טוב") : f.Health >= 65 ? H("OK, with a few things to look at", "בסדר, עם כמה דברים לבדוק") : H("worth a look", "שווה בדיקה");
                        r.Text = H("PC health is " + f.Health + " of 100 (" + word + "), checked " + DayWord(f.HealthAt.Value, f.Now) + ".",
                                   "בריאות המחשב היא " + f.Health + " מתוך 100 (" + word + "), נבדק " + DayWord(f.HealthAt.Value, f.Now) + ".");
                        var s = f.Results;
                        if (s != null && s.HealthGain >= 3) r.Text += " " + H("Up from " + s.HealthFirst + ".", "עלה מ-" + s.HealthFirst + ".");
                        r.Text += "\n" + H("The Dashboard shows the six areas and what would raise it.", "לוח הבקרה מראה את שישה התחומים ומה יעלה אותו.");
                    }
                    r.Page = "dashboard";
                    return r;

                case "last-scan":
                    {
                        r.Title = H("Last scan and clean", "הסריקה והניקוי האחרונים");
                        var cleans = (f.Changes ?? new List<ChangeLog.Entry>()).Where(e => !e.Failed && e.Kind == "Cleaning" && e.When != DateTime.MinValue).ToList();
                        string scan = f.ScanTime.HasValue ? H("Last scan: " + When(f.ScanTime.Value, f.Now) + ".", "סריקה אחרונה: " + When(f.ScanTime.Value, f.Now) + ".")
                                                          : H("No scan yet on this PC.", "עוד לא נעשתה סריקה במחשב הזה.");
                        string clean = cleans.Count > 0 ? H("Last clean: " + When(cleans.Max(e => e.When), f.Now) + ".", "ניקוי אחרון: " + When(cleans.Max(e => e.When), f.Now) + ".")
                                                        : H("No clean yet.", "עוד לא היה ניקוי.");
                        r.Text = scan + "\n" + clean;
                        r.Page = "cleaner";
                    }
                    return r;

                case "faster":
                    {
                        var s = f.Results;
                        r.Title = H("Is Windows starting faster?", "האם Windows עולה מהר יותר?");
                        if (s == null || s.StartupOff == 0) r.Text = H("You haven't turned off any start-up apps with Elixar yet, so there's nothing to compare. Tools > Startup shows what starts with Windows.",
                                                                     "עוד לא כיביתם אפליקציות הפעלה עם Elixar, אז אין למה להשוות. כלים > הפעלה מראה מה עולה עם Windows.");
                        else if (s.ShowFaster) r.Text = Results.Details(s).FirstOrDefault(x => x.Contains("faster") || x.Contains("מהר")) + ".";
                        else if (s.BootBefore > 0) r.Text = H("Not by much yet: starts take about " + s.BootAfter.ToString("0", CultureInfo.InvariantCulture) + " s now, " + s.BootBefore.ToString("0", CultureInfo.InvariantCulture) + " s before.",
                                                              "עדיין לא בהרבה: עלייה לוקחת עכשיו כ-" + s.BootAfter.ToString("0", CultureInfo.InvariantCulture) + " שניות, לעומת " + s.BootBefore.ToString("0", CultureInfo.InvariantCulture) + " לפני.");
                        else r.Text = H("Too early to tell: I need a few more starts of Windows to compare.", "מוקדם מדי לדעת: צריך עוד כמה הפעלות של Windows כדי להשוות.");
                        r.Page = "tools";
                    }
                    return r;

                case "version":
                    if (f.Version.Length == 0) return null;
                    r.Title = H("Elixar's version", "הגרסה של Elixar");
                    r.Text = H("This is Elixar " + f.Version + ". Elixar checks for a new version once a week; Settings > Check for updates checks now, and only a signed update is installed.",
                               "זה Elixar " + f.Version + ". Elixar בודק פעם בשבוע אם יש גרסה חדשה; הגדרות > בדוק עדכונים בודק עכשיו, ורק עדכון חתום מותקן.");
                    r.Page = "settings";
                    return r;
            }
            return null;
        }

        static string CanFreeLine(HelpFacts f)
        {
            if (!f.ScanTime.HasValue || f.Items.Count == 0) return "";
            string when = When(f.ScanTime.Value, f.Now);
            if (f.ScanHasGroups)
            {
                var safe = f.Items.Where(i => i.Tier == Tier.Safe).OrderByDescending(i => i.Size).ToList();
                var review = f.Items.Where(i => i.Tier == Tier.Review).ToList();
                string s = H("Your scan of " + when + " found " + Fs.Fmt(safe.Sum(i => i.Size)) + " safe to clean",
                             "הסריקה מ-" + when + " מצאה " + Fs.Fmt(safe.Sum(i => i.Size)) + " שבטוח לנקות");
                if (safe.Count > 0) s += H(", mostly ", ", בעיקר ") + string.Join(", ", safe.Take(3).Select(i => N(i.Name) + " (" + Fs.Fmt(i.Size) + ")"));
                s += ".";
                if (review.Count > 0) s += " " + H("Another " + Fs.Fmt(review.Sum(i => i.Size)) + " is worth a look first (Review).", "עוד " + Fs.Fmt(review.Sum(i => i.Size)) + " כדאי לבדוק קודם (לסקירה).");
                return s;
            }
            var top = f.Items.OrderByDescending(i => i.Size).Take(3).ToList();
            return H("Your last scan (" + when + ") found " + Fs.Fmt(f.Items.Sum(i => i.Size)) + " in the Cleaner's items, biggest: ", "הסריקה האחרונה (" + when + ") מצאה " + Fs.Fmt(f.Items.Sum(i => i.Size)) + " בפריטי המנקה, הגדולים: ")
                 + string.Join(", ", top.Select(i => N(i.Name) + " (" + Fs.Fmt(i.Size) + ")")) + ". "
                 + H("Scan again to see which of it is safe.", "סרקו שוב כדי לראות מה מזה בטוח.");
        }

        static string TierName(Tier t) { return t == Tier.Safe ? H("Safe", "בטוח") : t == Tier.Review ? H("Review", "לסקירה") : H("Caution", "זהירות"); }
        static string Count(int n) { return n == 1 ? H("1 change", "שינוי אחד") : H(n + " changes", n + " שינויים"); }
        static string Cap(string s) { return s.Length == 0 || He ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        static string DayWord(DateTime d, DateTime now)
        {
            if (d.Date == now.Date) return H("today", "היום");
            if (d.Date == now.Date.AddDays(-1)) return H("yesterday", "אתמול");
            return H("on ", "ב-") + d.ToString("d MMM", He ? new CultureInfo("he-IL") : CultureInfo.InvariantCulture);
        }
        static string When(DateTime d, DateTime now) { return DayWord(d, now) + " " + d.ToString("HH:mm", CultureInfo.InvariantCulture); }
    }
}
