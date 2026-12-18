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
        public HealthReport Report;                                  // the Dashboard's last full check (its findings), null when none yet
        public List<AppEntry> Apps = new List<AppEntry>();           // installed programs
        public List<StartupEntry> Startup = new List<StartupEntry>(); // what starts with Windows
        public bool StartupKnown;

        // what a question needs ("" or null: everything); each part on its own, so one that can't be read leaves the rest
        public static HelpFacts Gather(IEnumerable<CleanItem> scanned, DateTime? scannedAt, ScanSnapshot saved, string need) { return Gather(scanned, scannedAt, saved, need, null); }
        public static HelpFacts Gather(IEnumerable<CleanItem> scanned, DateTime? scannedAt, ScanSnapshot saved, string need, HealthReport health)
        {
            var f = new HelpFacts();
            f.Report = health;
            Func<string[], bool> wants = ns => string.IsNullOrEmpty(need) || ns.Contains(need);
            try
            {
                var d = new DriveInfo(Win.IsWindows ? "C" : "/");
                f.Drive = Win.IsWindows ? "C:" : "/"; f.Free = d.AvailableFreeSpace; f.Total = d.TotalSize;
            }
            catch { }
            if (wants(new[] { "space", "can-free", "biggest", "last-scan", "advice", "slow", "item", "tip" })) try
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
            if (wants(new[] { "apps" }) && Win.IsWindows) try { f.Apps = AppsData.ReadInstalled() ?? new List<AppEntry>(); } catch { }
            if (wants(new[] { "startup-now", "advice", "slow" }) && Win.IsWindows) try { f.Startup = StartupApps.Read(false) ?? new List<StartupEntry>(); f.StartupKnown = true; } catch { }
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
            string doLead = H("I can't do that from the chat: I only read and explain, so nothing changes without you seeing it first. Here's how:\n",
                              "את זה אני לא יכול לעשות מהצ'אט: אני רק קורא ומסביר, כדי ששום דבר לא ישתנה בלי שתראו קודם. ככה עושים את זה:\n");

            // a Windows file or folder ("What is hiberfil.sys?"), unless a written answer covers it
            var thing = HelpWin.Find(low);
            if (thing != null && thing.Curated.Length == 0)
            {
                ctx.Intent = "";
                var w = new HelpReply { Found = true, Score = 1, Coverage = 1, Page = thing.Page,
                                        Title = (hebrew ? thing.NameHe : thing.Name) + ": " + HelpWin.VerdictWords(thing.Verdict, hebrew),
                                        Text = hebrew ? thing.TextHe : thing.Text };
                if (action) { w.Action = true; w.Lead = doLead; }
                return w;
            }
            // one of the Cleaner's items ("Are Delivery Optimization files safe to delete?")
            if (thing == null && (ItemAsk(low) || action || HelpKb.Words(q).Count <= 3 && !M(low, @"^how\b|^איך\s")))
            {
                var it = HelpWin.FindItem(q);
                if (it != null && it.Curated.Length == 0)
                {
                    ctx.Intent = "";
                    var ir = ItemReply(it, facts("item"));
                    if (action) { ir.Action = true; ir.Lead = doLead; }
                    return ir;
                }
            }

            // everyday questions that only share a word with Elixar's answers ("what's the weather?" vs the Weather app)
            if (M(low, @"\b(?:weather|forecast|news today|today's news|stock price|recipe|joke|poem|lyrics|football|soccer|basketball|president|capital of|horoscope)\b|מזג (?:ה)?אוויר|תחזית|חדשות היום|בדיחה|מתכון|כדורגל|שיר על")
                && !M(low, @"\b(?:app|apps|remove|uninstall|delete|elixar|widget|copilot)\b|אפליקצי|להסיר|למחוק|הסרה"))
                return new HelpReply { OffTopic = true, Text = HelpKb.OffTopicText(hebrew) };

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
            if (action && r.Found) { r.Action = true; r.Lead = doLead; }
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
                    if (HelpWin.Find(low) == null && (ItemAsk(low) || Action(low) || HelpKb.Words(p).Count <= 3 && !M(low, @"^how\b|^איך\s")) && HelpWin.FindItem(p) != null) return true;   // its size in the last scan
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
            if (M(low, @"^how (?:do|can|should) i\b|^how to\b|^איך\s"))
            {
                // "how do I speed up my PC?" is asking for advice about this PC; other how-to questions are about Elixar
                if (M(low, @"\bfree (?:up )?(?:some )?(?:memory|ram)\b|\b(?:speed up|make) (?:my |this |the )?(?:pc|computer|laptop)\b|\bmake (?:my |this |the )?(?:pc|computer|laptop) (?:run |work )?faster\b|(?:להאיץ|לזרז|לשפר) את (?:ה)?מחשב|שהמחשב (?:יהיה|יעבוד|ירוץ) מהר")) return "slow";
                if (!M(low, @"how (?:do|can) i (?:know|tell|see) how much|איך אני יודע כמה")) return "";
            }
            if (M(low, @"\bwhy is (?:my |this |the )?(?:pc|computer|laptop|windows)\b.*\b(?:slow|laggy|sluggish|stuck|freez\w*|hang\w*|lag\w*|crawl\w*)|\b(?:pc|computer|laptop|windows) (?:is |runs |feels |got |gets |getting |keeps )?(?:so |very |really |too |super )?(?:slow|laggy|sluggish|stuck|freez\w*|hang\w*|lagging|crawling)\b|\bspeed up (?:my |this |the )?(?:pc|computer|laptop)\b|\b(?:memory|ram) (?:is |usage is )?(?:full|so high|too high|always full|maxed)\b|\bfree (?:up )?(?:some )?(?:memory|ram)\b")
                || M(low, @"למה (?:ה)?מחשב (?:שלי )?(?:כל כך |ממש )?(?:איטי|תקוע|נתקע|כבד)|(?:ה)?מחשב (?:שלי )?(?:איטי|תקוע|נתקע|כבד|נתקע כל הזמן)|(?:להאיץ|לזרז) את (?:ה)?מחשב|(?:ה)?זיכרון (?:מלא|תמיד מלא)|לפנות (?:את )?(?:ה)?זיכרון"))
                return "slow";
            if (M(low, @"\bwhat should i (?:do|clean|fix|check|start with)\b|\b(?:any|got any|give me|some) (?:tips|advice|suggestions|recommendations)\b|\bwhat (?:do|would) you (?:recommend|suggest)\b|\bwhat (?:needs|need) (?:fixing|attention|to be fixed)\b|\bis (?:everything|my (?:pc|computer|laptop)) (?:ok|okay|alright|all right|fine)\b|\bcheck (?:my |this )?(?:pc|computer|laptop)\b|\bwhere (?:do|should) i start\b|\bwhat(?:'s| is) wrong with (?:my |this )?(?:pc|computer|laptop)\b")
                || M(low, @"מה (?:כדאי|צריך|מומלץ)(?: לי)? (?:לעשות|לנקות|לתקן|לבדוק)|מה (?:אתה |את )?ממליצ|יש (?:לך )?(?:המלצות|טיפים|עצות)|הכל (?:בסדר|תקין)(?: עם)? (?:ה)?מחשב|(?:תבדוק|בדוק) את (?:ה)?מחשב|מאיפה (?:להתחיל|מתחילים)|מה לא בסדר (?:עם )?(?:ה)?מחשב"))
                return "advice";
            if (M(low, @"\b(?:which|what) (?:apps|programs|software|applications)\b.*\b(?:space|room|storage|most|biggest|largest)\b|\b(?:biggest|largest|heaviest) (?:apps|programs|applications|software)\b|\bhow many (?:apps|programs) (?:do i have|are installed|have i got)\b")
                || M(low, @"(?:אילו|איזה|אלו) (?:אפליקציות|תוכנות)\b.*(?:מקום|הכי)|(?:ה)?(?:אפליקציות|תוכנות) (?:ה)?הכי (?:גדולות|כבדות)|כמה (?:אפליקציות|תוכנות) (?:יש לי|מותקנות)"))
                return "apps";
            if (M(low, @"\bwhat (?:slows|is slowing|makes) (?:down )?(?:my |the )?(?:startup|start-?up|boot)\b|\bwhat slows (?:my |the )?(?:pc|computer) (?:down )?(?:at|on|when) (?:startup|start|boot)|\b(?:which|what) (?:apps|programs) (?:start|run|open|launch|load) (?:with|at|when|on) (?:windows|startup|boot|start)|\bhow many (?:apps|programs) (?:start|run|open|launch|load)\b|\bslowest (?:startup|start-?up|boot) (?:apps|programs|items)\b|\bhow long (?:does|did) (?:my |the )?(?:pc|computer|laptop|windows|it) take to (?:start|boot)|\bwhat starts (?:with|when) windows\b|\bwhat(?:'s| is) in (?:my )?startup\b")
                || M(low, @"מה מאט את (?:ה)?(?:הפעלה|עלייה|אתחול)|(?:אילו|איזה|אלו) (?:אפליקציות|תוכנות) עולות|כמה (?:אפליקציות|תוכנות) עולות|כמה זמן (?:לוקח )?(?:ל)?(?:מחשב|Windows) (?:לעלות|עולה)|מה עולה עם Windows"))
                return "startup-now";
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
            if (M(low, @"\b(?:what(?:'s| is)|how(?:'s| is)) (?:my|the) (?:pc|computer|laptop)(?:'s)? health\b|\bmy (?:pc|computer)(?:'s)? health\b|\bhealth score\b|\bis my (?:pc|computer|laptop) (?:healthy|in good shape)\b")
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

        // a question about what something is, or whether it's safe ("what are...", "is it safe to...", "can I delete...")
        static bool ItemAsk(string low)
        {
            return M(low, @"^(?:what|whats|what's)\b|\bis (?:it |this |that )?(?:safe|ok|okay|alright)\b|\bsafe to\b|\b(?:can|should|may|could) i (?:delete|clean|remove|empty|clear|erase|get rid of|wipe)\b|\bwhat happens (?:if|when)\b|\bwhy (?:is|are|does|do)\b|\bdo i need\b|\bwhat (?:does|do)\b|\bwhat for\b|\bwhat(?:'s| is) in\b")
                || M(low, @"^מה\s|בטוח (?:למחוק|לנקות|להסיר)|(?:אפשר|מותר|כדאי) (?:למחוק|לנקות|להסיר|לרוקן)|מה (?:יקרה|קורה) אם|(?:אני )?צריך את|למה (?:זה|הם|הן)");
        }

        static HelpReply ItemReply(HelpWin.ItemInfo it, HelpFacts f)
        {
            string name = He && it.NameHe.Length > 0 ? it.NameHe : it.Name, info = He && it.InfoHe.Length > 0 ? it.InfoHe : it.Info;
            string tier = it.Tier == Tier.Safe ? H("Safe to clean", "בטוח לנקות") : it.Tier == Tier.Review ? H("Worth a look first (Review)", "כדאי לבדוק קודם (לסקירה)") : H("Careful (Caution)", "בזהירות (זהירות)");
            var r = new HelpReply { Found = true, Score = 1, Coverage = 1, Page = "cleaner", Title = name + ": " + tier, Text = info };
            var size = f == null ? null : f.Items.FirstOrDefault(i => i.Name == it.Name);
            if (size != null && size.Size > 0 && f.ScanTime.HasValue)
                r.Text += "\n" + H("Your last scan (" + When(f.ScanTime.Value, f.Now) + ") found " + Fs.Fmt(size.Size) + " of it.", "הסריקה האחרונה (" + When(f.ScanTime.Value, f.Now) + ") מצאה ממנו " + Fs.Fmt(size.Size) + ".");
            r.Text += "\n" + H("To clean it, tick it in the Cleaner and click \"Clean selected\".", "כדי לנקות, סמנו אותו במנקה ולחצו \"נקה את המסומנים\".");
            return r;
        }

        // ---------- the advisor: what to do first on this PC ----------

        class Step { public int Weight; public string Text, Page = ""; }

        static HelpReply Advise(HelpFacts f, bool slow)
        {
            var steps = new List<Step>();
            double pct = f.Total > 0 && f.Free >= 0 ? 100.0 * f.Free / f.Total : -1;
            string safeLine = SafeFound(f);
            if (pct >= 0 && pct < 10)
                steps.Add(new Step { Weight = 100, Page = "cleaner", Text = H(f.Drive + " is almost full: only " + Fs.Fmt(f.Free) + " free. ", "ב-" + f.Drive + " כמעט אין מקום: רק " + Fs.Fmt(f.Free) + " פנויים. ")
                    + (safeLine.Length > 0 ? safeLine : H("Scan in the Cleaner to see what can go.", "סרקו במנקה כדי לראות מה אפשר לפנות.")) });
            else if (pct >= 0 && pct < 20)
                steps.Add(new Step { Weight = slow ? 45 : 55, Page = "cleaner", Text = H(f.Drive + " is getting full (" + Fs.Fmt(f.Free) + " free). ", "ב-" + f.Drive + " מתחיל להיגמר המקום (" + Fs.Fmt(f.Free) + " פנויים). ")
                    + (safeLine.Length > 0 ? safeLine : H("A scan in the Cleaner shows what can go.", "סריקה במנקה תראה מה אפשר לפנות.")) });

            var hr = f.Report;
            if (hr != null)
            {
                var speedAreas = new[] { "Speed", "Space", "Stability" };
                foreach (var x in hr.Items.Where(i => !i.Ignored && (i.Level == HLevel.Warn || i.Level == HLevel.Bad) && (!slow || speedAreas.Contains(i.Area)))
                                          .OrderByDescending(i => (i.Level == HLevel.Bad ? 1000 : 0) + i.Penalty).Take(4))
                {
                    string t = NameText.Plain(Lang.T(x.Title ?? ""));
                    if (t.Length == 0) continue;
                    string d = NameText.Plain(Lang.T(x.Detail ?? "")); if (d.Length > 160) d = d.Substring(0, 157) + "...";
                    steps.Add(new Step { Weight = (x.Level == HLevel.Bad ? 80 : 40) + Math.Min(20, x.Penalty), Page = x.Area == "Speed" && x.Act == HAct.Startup ? "tools" : "dashboard",
                                         Text = t + (d.Length > 0 ? ": " + d : "") });
                }
                if (slow && hr.Facts != null && hr.Facts.RamLoad >= 85 && !hr.Items.Any(i => i.Act == HAct.Memory && !i.Ignored && i.Level >= HLevel.Warn))
                {
                    var top = hr.Facts.TopMemory.Take(2).Select(m => Cut(NameText.Plain(m.Item1)) + " (" + Fs.Fmt(m.Item2) + ")").ToList();
                    steps.Add(new Step { Weight = 70, Text = H("Memory is " + hr.Facts.RamLoad + "% used" + (top.Count > 0 ? ", mostly " + string.Join(" and ", top) : "") + ". Closing apps you aren't using helps; if it's always this full, more memory is the real fix.",
                                                               "הזיכרון בשימוש של " + hr.Facts.RamLoad + "%" + (top.Count > 0 ? ", בעיקר " + string.Join(" ו-", top) : "") + ". סגירת אפליקציות שלא בשימוש עוזרת; אם הוא תמיד מלא כך, יותר זיכרון הוא הפתרון האמיתי.") });
                }
                if (hr.Facts != null && hr.Facts.RestartPending && !hr.Items.Any(i => i.Act == HAct.Restart))
                    steps.Add(new Step { Weight = 45, Text = H("Windows is waiting for a restart to finish updates: restart when you can.", "Windows מחכה להפעלה מחדש כדי לסיים עדכונים: הפעילו מחדש כשנוח.") });
            }

            var on = f.Startup.Where(s => s.Enabled && !s.Missing).ToList();
            if (on.Count >= 8 || slow && on.Count >= 5)
            {
                string slowest = StartupSlowest(f, 2);
                steps.Add(new Step { Weight = slow ? 65 : 35, Page = "tools", Text = H(on.Count + " apps start with Windows" + (slowest.Length > 0 ? " (slowest: " + slowest + ")" : "") + ". Turning off the ones you don't need makes Windows start faster: Tools > Startup.",
                                                                                     on.Count + " אפליקציות עולות עם Windows" + (slowest.Length > 0 ? " (האיטיות: " + slowest + ")" : "") + ". כיבוי מה שלא צריך מזרז את עליית Windows: כלים > הפעלה.") });
            }
            if (!f.ScanTime.HasValue || (f.Now - f.ScanTime.Value).TotalDays > 30)
                steps.Add(new Step { Weight = 20, Page = "cleaner", Text = f.ScanTime.HasValue ? H("Your last scan was " + (int)(f.Now - f.ScanTime.Value).TotalDays + " days ago: scan again to see what's built up.", "הסריקה האחרונה הייתה לפני " + (int)(f.Now - f.ScanTime.Value).TotalDays + " ימים: סרקו שוב כדי לראות מה הצטבר.")
                                                                                               : H("Run a first scan in the Cleaner: it shows what can go, and nothing is removed until you choose.", "הריצו סריקה ראשונה במנקה: היא מראה מה אפשר לפנות, ושום דבר לא נמחק עד שתבחרו.") });

            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1 };
            r.Title = slow ? H("Why it may be slow, and what to do", "למה הוא עשוי להיות איטי, ומה לעשות") : H("What I'd do first on this PC", "מה הייתי עושה קודם במחשב הזה");
            var pick = steps.OrderByDescending(s => s.Weight).Take(3).ToList();
            if (pick.Count == 0)
            {
                r.Text = H("Nothing needs your attention right now", "שום דבר לא דורש טיפול כרגע")
                       + (pct >= 0 ? H(": " + f.Drive + " has " + Fs.Fmt(f.Free) + " free", ": ב-" + f.Drive + " פנויים " + Fs.Fmt(f.Free)) : "")
                       + (hr != null && hr.Total >= 0 ? H(" and PC health is " + hr.Total + " of 100", " ובריאות המחשב היא " + hr.Total + " מתוך 100") : "") + ".";
                if (slow) r.Text += "\n" + H("If it still feels slow, Tools > Startup shows what starts with Windows, and the Dashboard's PC health shows memory and crashes.", "אם הוא עדיין מרגיש איטי, כלים > הפעלה מראה מה עולה עם Windows, ובריאות המחשב בלוח הבקרה מראה זיכרון וקריסות.");
            }
            else r.Text = string.Join("\n", pick.Select((s, i) => (i + 1) + ". " + s.Text));
            if (hr == null) r.Text += "\n" + H("(PC health hasn't checked this PC yet in this session: the Dashboard does, and then I can say more.)", "(בריאות המחשב עוד לא בדקה את המחשב בהפעלה הזו: לוח הבקרה עושה את זה, ואז אוכל לומר יותר.)");
            var pages = pick.Select(s => s.Page).Where(p => p.Length > 0).Distinct().ToList();
            if (pages.Count == 0) pages.Add("dashboard");
            r.Page = pages[0]; r.MorePages = pages.Skip(1).ToList();
            return r;
        }

        // "9.4 GB is safe to clean, mostly ..." from the last scan ("" when there's no scan with groups)
        static string SafeFound(HelpFacts f)
        {
            if (!f.ScanTime.HasValue || f.Items.Count == 0 || !f.ScanHasGroups) return "";
            var safe = f.Items.Where(i => i.Tier == Tier.Safe).OrderByDescending(i => i.Size).ToList();
            if (safe.Count == 0) return "";
            return H("Your scan found " + Fs.Fmt(safe.Sum(i => i.Size)) + " safe to clean, mostly " + N(safe[0].Name) + ".", "הסריקה מצאה " + Fs.Fmt(safe.Sum(i => i.Size)) + " שבטוח לנקות, בעיקר " + N(safe[0].Name) + ".");
        }

        // the start-up apps that add the most time, from PC health's reading of Windows' own measurements
        static string StartupSlowest(HelpFacts f, int n)
        {
            var d = f.Report == null || f.Report.Facts == null ? null : f.Report.Facts.Startup;
            if (d == null || d.Apps.Count == 0) return "";
            return string.Join(", ", d.Apps.Values.Where(a => a.Times > 0 && a.AvgMs >= 500).OrderByDescending(a => a.AvgMs).Take(n)
                                       .Select(a => Cut(NameText.Plain(a.Friendly.Length > 0 ? a.Friendly : a.File)) + " +" + (a.AvgMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + H(" s", " שנ'")));
        }

        // ---------- speaking up first: one tip when the chat opens, only for a real problem ----------
        public static Tuple<string, string> Tip(HelpFacts f, bool hebrew)
        {
            He = hebrew;
            if (f == null) return null;
            double pct = f.Total > 0 && f.Free >= 0 ? 100.0 * f.Free / f.Total : -1;
            if (pct >= 0 && pct < 10)
                return Tuple.Create(H(f.Drive + " is " + (100 - pct).ToString("0", CultureInfo.InvariantCulture) + "% full (" + Fs.Fmt(f.Free) + " free). Want to see what can go?",
                                      "הכונן " + f.Drive + " מלא ב-" + (100 - pct).ToString("0", CultureInfo.InvariantCulture) + "% (" + Fs.Fmt(f.Free) + " פנויים). רוצים לראות מה אפשר לפנות?"),
                                    H("How much space can I free?", "כמה מקום אפשר לפנות?"));
            var bad = f.Report == null ? 0 : f.Report.Items.Count(i => !i.Ignored && i.Level == HLevel.Bad);
            if (bad > 0)
                return Tuple.Create(H("PC health found " + (bad == 1 ? "1 thing" : bad + " things") + " that need attention.", "בריאות המחשב מצאה " + (bad == 1 ? "דבר אחד" : bad + " דברים") + " שדורשים טיפול."),
                                    H("What should I do?", "מה כדאי לי לעשות?"));
            if (pct >= 0 && pct < 15)
                return Tuple.Create(H(f.Drive + " is getting full (" + Fs.Fmt(f.Free) + " free). Want to see what can go?", "ב-" + f.Drive + " מתחיל להיגמר המקום (" + Fs.Fmt(f.Free) + " פנויים). רוצים לראות מה אפשר לפנות?"),
                                    H("How much space can I free?", "כמה מקום אפשר לפנות?"));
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

                case "advice": return Advise(f, false);
                case "slow": return Advise(f, true);

                case "apps":
                    {
                        var apps = (f.Apps ?? new List<AppEntry>()).Where(a => a.Size > 0 && !string.IsNullOrEmpty(a.Name)).OrderByDescending(a => a.Size).ToList();
                        if (apps.Count == 0)
                        {
                            r.Title = H("Your programs", "התוכנות שלכם");
                            r.Text = H("Apps lists every program on this PC with its size and when you last used it; sort by size to see the biggest. Uninstall runs the program's own uninstaller.",
                                       "'אפליקציות' מציג כל תוכנה במחשב עם הגודל שלה ומתי השתמשתם בה לאחרונה; מיינו לפי גודל כדי לראות את הגדולות. הסרה מריצה את מסיר ההתקנה של התוכנה עצמה.");
                            r.Page = "apps"; return r;
                        }
                        r.Title = H("Your biggest programs", "התוכנות הגדולות שלכם");
                        r.Text = H(f.Apps.Count + " programs are installed. The biggest:", "מותקנות " + f.Apps.Count + " תוכנות. הגדולות:") + "\n"
                               + string.Join("\n", apps.Take(5).Select(a => "• " + Cut(NameText.Plain(a.Name)) + ": " + Fs.Fmt(a.Size)))
                               + "\n" + H("Apps shows them all, with when you last used each one; Uninstall runs the program's own uninstaller.", "'אפליקציות' מציג את כולן, עם מתי השתמשתם בכל אחת לאחרונה; הסרה מריצה את מסיר ההתקנה של התוכנה עצמה.");
                        r.Page = "apps";
                    }
                    return r;

                case "startup-now":
                    {
                        if (!f.StartupKnown)
                        {
                            r.Title = H("What starts with Windows", "מה עולה עם Windows");
                            r.Text = H("Tools > Startup lists every app that starts with Windows, how much time each one adds, and how long the last start took. Turn off the ones you don't need (they can be turned back on).",
                                       "כלים > הפעלה מציג כל אפליקציה שעולה עם Windows, כמה זמן כל אחת מוסיפה, וכמה זמן לקחה העלייה האחרונה. כבו את מה שלא צריך (אפשר להדליק שוב).");
                            r.Page = "tools"; return r;
                        }
                        var on = f.Startup.Where(s => s.Enabled && !s.Missing).ToList();
                        r.Title = H("What starts with Windows", "מה עולה עם Windows");
                        r.Text = on.Count == 0 ? H("Nothing extra starts with Windows: that's as quick as it gets.", "שום דבר נוסף לא עולה עם Windows: זה הכי מהיר שאפשר.")
                                               : H(on.Count + (on.Count == 1 ? " app starts" : " apps start") + " with Windows: ", on.Count + " אפליקציות עולות עם Windows: ")
                                                 + string.Join(", ", on.Take(8).Select(s => Cut(NameText.Plain(s.Name)))) + (on.Count > 8 ? H(" and " + (on.Count - 8) + " more", " ועוד " + (on.Count - 8)) : "") + ".";
                        string slowest = StartupSlowest(f, 3);
                        if (slowest.Length > 0) r.Text += "\n" + H("The ones that add the most time: ", "אלה שמוסיפות הכי הרבה זמן: ") + slowest + ".";
                        var boots = f.Report == null || f.Report.Facts == null || f.Report.Facts.Startup == null ? null : f.Report.Facts.Startup.Boots;
                        if (boots != null && boots.Count > 0)
                            r.Text += "\n" + H("The last start took " + (boots[0].Ms / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " s.", "העלייה האחרונה לקחה " + (boots[0].Ms / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " שניות.");
                        if (on.Count > 0) r.Text += "\n" + H("Tools > Startup turns off the ones you don't need (and can turn them back on).", "כלים > הפעלה מכבה את מה שלא צריך (ואפשר להדליק שוב).");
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
