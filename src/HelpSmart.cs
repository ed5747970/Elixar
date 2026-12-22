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
        public List<SpaceHistory.Point> History = new List<SpaceHistory.Point>();   // free space, one reading a day
        public List<Growth.Change> Grew = new List<Growth.Change>();                // places that grew in about a week
        public List<FastFolder> Fast = new List<FastFolder>();                      // folders growing fast
        public List<Tuple<DateTime, int>> HealthHistory = new List<Tuple<DateTime, int>>();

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
            if (wants(new[] { "trend", "grew" }))
            {
                try { f.History = SpaceHistory.Read() ?? new List<SpaceHistory.Point>(); } catch { }
                try { f.Grew = Growth.Grew(DateTime.Today, 7, 100L << 20) ?? new List<Growth.Change>(); } catch { }
                try
                {
                    var snaps = FolderGrowth.ReadSnaps();
                    if (snaps != null && snaps.Count > 0) f.Fast = FolderGrowth.Detect(snaps, snaps.Keys.Max(), FolderGrowth.ReadDone()) ?? new List<FastFolder>();
                }
                catch { }
            }
            if (wants(new[] { "health-why", "health-explain" })) try { f.HealthHistory = CDriveCleaner.Results.ReadHealth().OrderBy(x => x.Item1).ToList(); } catch { }
            if (wants(new[] { "space", "can-free", "biggest", "last-scan", "advice", "slow", "item", "tip", "goal" })) try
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
            if (wants(new[] { "apps", "goal" }) && Win.IsWindows) try { f.Apps = AppsData.ReadInstalled() ?? new List<AppEntry>(); } catch { }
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
        public List<HelpRef> Refs = new List<HelpRef>();   // what the last list answer listed ("is the first one safe?")
        public HelpRef LastRef;          // the one thing the last answer was about ("can I delete it?")
        public bool RefsFresh;           // the last answer was that list, or about one of its things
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
                    if (r1.Found && !r1.Clarify || keep.Count == 0)   // a "did you mean" for the whole question doesn't replace answered parts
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
            bool action = Action(low);
            // a folder or file path ("what is C:\\ProgramData\\Package Cache?")
            string typedPath = HelpPath.FindPath(q);
            if (typedPath != null)
            {
                var pr = HelpPath.Explain(typedPath, hebrew, facts("grew"));
                if (pr != null)
                {
                    ctx.Refs = pr.Refs; ctx.LastRef = pr.Refs.Count > 0 ? pr.Refs[0] : null; ctx.RefsFresh = true; ctx.Intent = "";
                    if (action) { pr.Action = true; pr.Lead = H("I can't do that from the chat: I only read and explain. Here's what it is:\n", "את זה אני לא יכול לעשות מהצ'אט: אני רק קורא ומסביר. הנה מה זה:\n"); }
                    return pr;
                }
            }
            // "can I delete my photos?", "my temp folder in Documents", "should I turn off my antivirus?": plain answers, before
            // anything that only shares a word with them (a cache, Windows' Temp folder)
            var care = Care(low);
            if (care != null) { ctx.Intent = ""; ctx.RefsFresh = false; return care; }

            // about one of the things the last answer listed ("is the first one safe?", "what about Chrome cache?", "can I delete it?")
            if (!WrittenQuestion(q) && (intent.Length == 0 || Ordinal(low) >= 0 && M(low, @"\b(?:one|it|that|this)\b|^(?:the|is|what|tell|how|and|can|should|why|who)\b|^ה|^מה|^האם|^ו")))
            {
                var refd = Refer(low, ctx);
                if (refd != null)
                {
                    var about = AboutRef(refd, low, facts);
                    if (about != null) { ctx.LastRef = refd; ctx.RefsFresh = true; ctx.Intent = ""; return about; }
                }
            }
            if (intent.Length > 0)
            {
                var live = Live(intent, low, facts(intent));
                if (live != null)
                {
                    ctx.Intent = intent;
                    if (live.Refs.Count > 0) { ctx.Refs = live.Refs; ctx.LastRef = null; ctx.RefsFresh = true; } else ctx.RefsFresh = false;
                    return live;
                }
            }
            ctx.RefsFresh = false;

            // asked to do something: the chat only explains, so the way to do it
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
            if (M(low, @"\b(?:weather|forecast|news today|today's news|stock price|recipe|joke|poem|lyrics|football|soccer|basketball|president|capital of|horoscope)\b|\bwhat time is it\b|\bwhat(?:'s| is) the (?:time|date)\b|\bhow old are you\b|^what is (?:love|life|happiness|god)\b|\bmeaning of life\b|מזג (?:ה)?אוויר|תחזית|חדשות היום|בדיחה|מתכון|כדורגל|שיר על|מה השעה|(?:בן|בת) כמה (?:אתה|את)|מה זה אהבה")
                && !M(low, @"\b(?:app|apps|remove|uninstall|delete|elixar|widget|copilot)\b|אפליקצי|להסיר|למחוק|הסרה"))
                return new HelpReply { OffTopic = true, Text = HelpKb.OffTopicText(hebrew) };

            // a wording you picked an answer for before ("Did you mean...?"): that answer, straight away
            if (nearDepth == 0)
            {
                string learned = HelpLearn.Lookup(q);
                if (learned != null)
                {
                    nearDepth++;
                    try
                    {
                        var r5 = One(learned, hebrew, facts, ctx, null);
                        if (r5.Found && !r5.Clarify)
                        {
                            r5.Lead = H("I took this as \u201C" + learned + "\u201D (you picked it last time):\n", "הבנתי את זה כ\u201C" + learned + "\u201D (בחרתם בזה בפעם הקודמת):\n") + r5.Lead;
                            r5.Near = true; r5.Learned = true;
                            return r5;
                        }
                    }
                    finally { nearDepth--; }
                }
            }

            // "my PC is bad", "something's wrong": too little to go on, so ask what it is (with the closest questions to click)
            if (whole != null && Vague(low))
            {
                foreach (var e in VagueChoices) whole.Choices.Add(hebrew ? e[1] : e[0]);
                ctx.Intent = ""; ctx.RefsFresh = false;
                return new HelpReply { Found = true, Clarify = true, Text = H("What's going on with it? Pick the closest one, or tell me in a few words (like \"it's slow\" or \"C: is full\"):",
                                                                              "מה קורה איתו? בחרו את הכי קרוב, או ספרו לי בכמה מילים (למשל \"הוא איטי\" או \"הכונן מלא\"):") };
            }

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
            // a written answer about a feature, when the question is almost one about this PC ("whats my computers helth"):
            // this PC's answer
            if (r.Found && !r.Greeting && !follow && intent.Length == 0 && nearDepth == 0 && r.Entry != null && whole != null)
            {
                var near = Nearest(q, hebrew, 2);
                if (near.Count > 0 && near[0].Value >= 0.8 && Intent(near[0].Key.Item2.ToLowerInvariant()).Length > 0)
                {
                    string own = (hebrew && r.Entry.QHe.Length > 0 ? r.Entry.QHe : r.Entry.Q);
                    double ownScore = Nearest(q, hebrew, 8).Where(x => x.Key.Item1 == own).Select(x => x.Value).FirstOrDefault();
                    if (ownScore < near[0].Value - 0.05)
                    {
                        nearDepth++;
                        try
                        {
                            var r4 = One(near[0].Key.Item2, hebrew, facts, ctx, null);
                            if (r4.Found && r4.Live)
                            {
                                r4.Lead = H("I took this as \u201C" + near[0].Key.Item1 + "\u201D:\n", "הבנתי את זה כ\u201C" + near[0].Key.Item1 + "\u201D:\n") + r4.Lead;
                                r4.Near = true; return r4;
                            }
                        }
                        finally { nearDepth--; }
                    }
                }
            }
            // no answer: a question Potionseller knows that is almost the same ("whcih foldr grew fastest", other words for it)
            if (!r.Found && !r.Greeting && nearDepth == 0)
            {
                var near = Nearest(q, hebrew, 3);
                // close ones that give the same answer about this PC ("which program..." and "which apps..."): one
                var seenIntent = new HashSet<string>();
                near = near.Where(c => { string i = Intent(c.Key.Item2.ToLowerInvariant()); return i.Length == 0 || seenIntent.Add(i); }).ToList();
                bool oneMeaning = near.Count > 0 && near[0].Value >= 0.6 && Intent(near[0].Key.Item2.ToLowerInvariant()).Length > 0
                                  && near.Skip(1).All(c => c.Value < near[0].Value - 0.06);
                if (near.Count > 0 && (near[0].Value >= NearSure || oneMeaning) && (near.Count < 2 || near[0].Value - near[1].Value >= 0.06))
                {
                    nearDepth++;
                    try
                    {
                        var r3 = One(near[0].Key.Item2, hebrew, facts, ctx, null);
                        if (r3.Found && !r3.Clarify)
                        {
                            r3.Lead = H("I took this as \u201C" + near[0].Key.Item1 + "\u201D:\n", "הבנתי את זה כ\u201C" + near[0].Key.Item1 + "\u201D:\n") + r3.Lead;
                            r3.Near = true;
                            return r3;
                        }
                    }
                    finally { nearDepth--; }
                }
                if (whole != null && near.Count > 0 && near[0].Value >= NearMaybe)
                {
                    foreach (var c in near.Where(c => c.Value >= NearMaybe && c.Value >= near[0].Value - 0.15).Take(3)) whole.Choices.Add(c.Key.Item1);
                    return new HelpReply { Found = true, Clarify = true, Fixed = r.Fixed, Near = true, Text = H("I'm not sure I understood. Did you mean one of these?", "לא בטוח שהבנתי. התכוונתם לאחת מאלה?") };
                }
            }
            if (r.Found && !r.Greeting) ctx.Intent = "";   // "...and today?" after this is not about the earlier facts question
            if (action && r.Found) { r.Action = true; r.Lead = doLead; }
            return r;
        }

        // ---------- a question too vague to answer ----------

        static readonly string[][] VagueChoices = {
            new[] { "Why is my PC slow?", "למה המחשב שלי איטי?" }, new[] { "How much space can I free?", "כמה מקום אפשר לפנות?" },
            new[] { "Why did my PC health drop?", "למה ציון הבריאות של המחשב ירד?" }, new[] { "What should I do?", "מה כדאי לי לעשות?" } };

        public static bool Vague(string low)
        {
            low = Limit(low, true).Trim().TrimEnd('?', '!', '.', ' ');
            if (low.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length > 12) return false;
            return M(low, @"^(?:my |the |this )?(?:pc|computer|laptop|machine|windows|system)(?: is| has| feels| seems| looks| keeps| got| has been| is being| does| acts| is acting)? ?(?:so |really |very |kinda |kind of |a bit |super )?(?:bad|weird|strange|broken|acting (?:up|weird|strange)|messed up|wrong|terrible|awful|garbage|trash|crap|a mess|not (?:right|ok|okay|good|great|working(?: right| well| properly)?)|not working|problems?|issues?|(?:a |some )?(?:problems?|issues?|trouble)|annoying|sick|dying|old)$")
                || M(low, @"^(?:something(?:'s| is) (?:wrong|off|not right)(?: with (?:my |the |this )?(?:pc|computer|laptop|it))?|(?:i (?:have|got|need help with) )?(?:a |some )?(?:problem|issue|trouble)s?(?: with (?:my |the |this )?(?:pc|computer|laptop))?|help(?: me)?|(?:please |can you )?(?:help|fix) (?:me|my (?:pc|computer|laptop)|it)(?: please)?|it(?:'s| is)? (?:doesn't|does not|don't|isn't|is not) work(?:ing)?(?: (?:right|well|properly))?|my (?:pc|computer|laptop) sucks|(?:my )?(?:pc|computer|laptop) (?:help|problem|issue|trouble)s?|what(?:'s| is) (?:going on|happening)(?: with (?:my |the )?(?:pc|computer|laptop))?)$")
                || M(low, @"^(?:ה)?מחשב (?:שלי )?(?:לא טוב|גרוע|דפוק|לא עובד(?: טוב)?|עושה (?:לי )?בעיות|משוגע|מעצבן|מת|הרוס|זבל|לא בסדר)$|^יש (?:לי )?(?:בעיה|בעיות)(?: (?:עם |ב)(?:ה)?מחשב(?: שלי)?)?$|^(?:עזרה|תעזור לי|תעזרי לי|עזור לי|תתקן (?:לי )?את (?:ה)?מחשב)$|^משהו (?:לא בסדר|לא תקין|מוזר)(?: (?:עם|ב)(?:ה)?מחשב)?$|^מה קורה (?:עם|ל)(?:ה)?מחשב(?: שלי)?$");
        }

        // ---------- follow-ups on what the last answer listed ----------

        // "the first one", "the 2nd", "the last folder", "#3", "הראשון": its place in the list (-1 none, -2 the last)
        static int Ordinal(string low)
        {
            if (M(low, @"\bthe (?:first|1st|top)(?: one| item| folder| app| program| thing)?\b(?! (?:time|thing to do|step|of all))|\b(?:first|1st|top) (?:one|item|folder|app|program)\b|#1\b|\bnumber (?:one|1)\b|(?:^|\s)(?:ה)?ראשון|(?:^|\s)(?:ה)?ראשונה")) return 0;
            if (M(low, @"\bthe (?:second|2nd)\b|\b(?:second|2nd) (?:one|item|folder|app|program)\b|#2\b|\bnumber (?:two|2)\b|(?:^|\s)(?:ה)?שני(?:יה|ה)?(?=\s|\?|$)")) return 1;
            if (M(low, @"\bthe (?:third|3rd)\b|\b(?:third|3rd) (?:one|item|folder|app|program)\b|#3\b|\bnumber (?:three|3)\b|(?:^|\s)(?:ה)?שלישי(?:ת)?(?=\s|\?|$)")) return 2;
            if (M(low, @"\bthe (?:fourth|4th)\b|\b(?:fourth|4th) (?:one|item|folder|app|program)\b|#4\b|\bnumber (?:four|4)\b|(?:^|\s)(?:ה)?רביעי(?:ת)?(?=\s|\?|$)")) return 3;
            if (M(low, @"\bthe (?:fifth|5th)\b|\b(?:fifth|5th) (?:one|item|folder|app|program)\b|#5\b|\bnumber (?:five|5)\b|(?:^|\s)(?:ה)?חמישי(?:ת)?(?=\s|\?|$)")) return 4;
            if (M(low, @"\bthe (?:last|bottom) (?:one|item|folder|app|program|thing)\b|\bthe last\??$|(?:^|\s)האחרו(?:ן|נה)(?=\s|\?|$)")) return -2;
            return -1;
        }

        static readonly HashSet<string> RefCommon = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "cache","caches","files","file","folder","folders","temp","temporary","data","logs","log","windows","microsoft","the","and","for","app","apps","update",
            "studio","visual","office","game","games","player","media","browser","web","service","manager","tool","tools","driver","drivers","launcher","desktop","helper" };

        // one of the written questions, as it is: its own answer, whatever was listed before
        static bool WrittenQuestion(string q)
        {
            string k = HelpLearn.Key(q);
            return k.Length > 0 && HelpKb.Entries.Any(e => !e.FromGuide && (HelpLearn.Key(e.Q) == k || e.QHe.Length > 0 && HelpLearn.Key(e.QHe) == k));
        }

        // may I delete my own things? may I turn my protection off? Never answered with a cache's or a Windows folder's "safe to clean".
        static HelpReply Care(string low)
        {
            bool mayI = M(low, @"^(?:so |and |but |ok |please )*(?:(?:can|could|should|may|do|must) i\b|(?:is it|would it be|it's|its) (?:safe|ok|okay|fine|bad)\b|(?:delete|erase|remove|wipe|clean) (?:all )?(?:my|the)\b|what (?:happens )?if i\b)|^(?:האם )?(?:אפשר|מותר|כדאי|בטוח|אני יכול|אני יכולה)(?=\s)|^(?:תמחק|למחוק|מחק)(?=\s)");
            if (!mayI) return null;
            if (M(low, @"\b(?:turn(?:ing)? off|turn(?:ing)? (?:my |the )?[\w ]{0,30} off|disable|disabling|uninstall|remove|delete|stop) ?(?:my |the |windows )*(?:anti-?virus|defender|firewall|windows security|real-?time protection|uac)\b|\bturn(?:ing)? (?:my |the |windows )*(?:anti-?virus|defender|firewall|windows security) off\b|(?:לכבות|להשבית|להסיר|לבטל) (?:את )?(?:ה)?(?:אנטי ?-?וירוס|דיפנדר|defender|חומת האש|firewall)"))
                return new HelpReply { Found = true, Score = 1, Coverage = 1, Page = "dashboard", Title = H("No: keep your protection on", "לא: השאירו את ההגנה פועלת"),
                    Text = H("Your antivirus and firewall are what keep viruses and break-ins out, and turning them off doesn't free space. If your antivirus blocks Elixar, that's a false alarm: allow that one file, and leave the protection on. Swapping to another antivirus? Install the new one first.",
                             "האנטי-וירוס וחומת האש הם מה ששומר מפני וירוסים ופריצות, וכיבוי שלהם לא מפנה מקום. אם האנטי-וירוס חוסם את Elixar, זו אזעקת שווא: אשרו רק את הקובץ הזה, והשאירו את ההגנה פועלת. מחליפים אנטי-וירוס? התקינו קודם את החדש.") };
            if (!M(low, @"\b(?:delete|deleting|erase|erasing|remove|removing|wipe|wiping|clean|cleaning|empty|get rid of)\b|למחוק|לנקות|להסיר|מחק")) return null;
            if (M(low, @"\b(?:phone|iphone|ipad|android|duplicates?|cookies|history|cache of|recycle bin|apps?|programs?|software|emails?|e-mails?|windows update|undo)\b|טלפון|אייפון|אנדרואיד|כפולים|עוגיות|היסטוריה|סל המיחזור")) return null;   // those have their own answers
            const string mine = @"(?:documents?|photos?|pictures?|images|videos?|movies|music|songs|personal files?|own files?|(?:school|work|home) ?(?:work|files?|folder)?|projects?|thesis|homework|saved games?|game saves?|contacts|notes|desktop|users? folder|backups?|passwords?|bookmarks|favou?rites|logins?)";
            bool personal = M(low, @"\b(?:my|our|the) (?:[\w']+ ){0,2}?" + mine + @"\b") || M(low, @"\b(?:passwords?|bookmarks|saved games?)\b")
                || M(low, @"\b(?:temp|tmp|cache|logs?|old|backup) folder (?:in|on|inside|under|from) (?:my |the )?(?:documents?|desktop|pictures|music|videos|onedrive|project|work)\b")
                || M(low, @"(?:את )?(?:ה)?(?:תמונות|מסמכים|סרטונים|סרטים|מוזיקה|שירים|קבצים שלי|פרויקטים|פרויקט|עבודות|סיסמאות|סימניות|גיבוי|גיבויים|שולחן העבודה|אנשי קשר|תמונה|מסמך)(?=\s|\?|$)");
            if (!personal) return null;
            bool secrets = M(low, @"\b(?:passwords?|bookmarks|logins?)\b|סיסמאות|סימניות"), backup = M(low, @"\bbackups?\b|גיבוי");
            string t = secrets ? H("Elixar never removes saved passwords or bookmarks, and cleaning a browser's cache keeps them. If you delete them in the browser yourself, make sure you know them first: they may be the only copy.",
                                   "Elixar לעולם לא מוחק סיסמאות שמורות או סימניות, וניקוי המטמון של הדפדפן שומר עליהן. אם אתם מוחקים אותן בעצמכם בדפדפן, ודאו קודם שאתם יודעים אותן: ייתכן שזה העותק היחיד.")
                     : backup ? H("Keep it until you have a newer one that works: a backup is the only way back after a dead drive, theft or ransomware. If it takes too much room, move it to an external drive.",
                                  "שמרו אותו עד שיש לכם חדש יותר שעובד: גיבוי הוא הדרך היחידה לחזור אחרי כונן שמת, גניבה או כופרה. אם הוא תופס יותר מדי מקום, העבירו אותו לכונן חיצוני.")
                     : H("Only you can tell: these are your own files, they may be the only copy, and Elixar never deletes them by itself. Open the folder and look first, whatever it's called. To make room without losing anything, move them to another drive or OneDrive (Tools > Move off C:), or let Tools > Duplicates find extra copies.",
                         "רק אתם יכולים לדעת: אלה הקבצים שלכם, ייתכן שזה העותק היחיד, ו-Elixar לעולם לא מוחק אותם בעצמו. פתחו את התיקייה ובדקו קודם, לא משנה איך היא נקראת. כדי לפנות מקום בלי לאבד כלום, העבירו אותם לכונן אחר או ל-OneDrive (כלים > העברה מ-C:), או תנו לכלים > כפילויות למצוא עותקים מיותרים.");
            return new HelpReply { Found = true, Score = 1, Coverage = 1, Page = "tools", Title = H("Your own files: look before you delete", "הקבצים שלכם: בדקו לפני שמוחקים"), Text = t };
        }

        // which of the last answer's things the question is about
        static HelpRef Refer(string low, HelpContext ctx)
        {
            if (ctx == null || ctx.Refs == null || ctx.Refs.Count == 0) return null;
            int n = low.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
            int o = Ordinal(low);
            if (o != -1 && n <= 12 && ctx.RefsFresh)
            {
                if (o == -2) return ctx.Refs[ctx.Refs.Count - 1];
                return o < ctx.Refs.Count ? ctx.Refs[o] : null;
            }
            // by name: every word of its name, or its own words beyond the common ones ("captures" for Videos\Captures)
            var qt = Tokens(low).ToList();
            HelpRef best = null; int bestHit = 0;
            foreach (var r in ctx.Refs)
            {
                var nt = Tokens(r.Name).Where(t => t.Length >= 3).ToList();
                if (nt.Count == 0) continue;
                Func<string, bool> has = t => qt.Any(q => WordMatch(q, t) >= 0.85);
                int hit = nt.Count(has);
                bool all = hit == nt.Count, own = hit >= 2 || nt.Where(t => !RefCommon.Contains(t)).Any(has);
                if ((all || own) && hit > bestHit) { best = r; bestHit = hit; }
            }
            if (best != null && n <= 14) return best;
            // "can I delete it?", "is that safe?": the one the last answer was about, or the only one listed
            // (not "this chat" or "מה זה Elixar?", where the word belongs to something else, and not about a quoted message)
            if (ctx.RefsFresh && n <= 9 && low.IndexOfAny(new[] { '"', '\u201c', '\u201d' }) < 0 && !M(low, @"^מה זה\s+[^\s?]")
                && M(low, @"\bit\b|\b(?:this|that)\b(?=\s*(?:$|[?.!,]|(?:one|folder|file|app|program|item|thing|safe|ok|okay|be|is|do|does|go|away|by|now|too|instead|for|from|off|on)\b))|(?:^|\s)(?:אותו|אותה|את זה|זה)(?=\s|\?|$)"))
                return ctx.LastRef ?? (ctx.Refs.Count == 1 ? ctx.Refs[0] : null);
            return null;
        }

        static HelpReply AboutRef(HelpRef rf, string low, Func<string, HelpFacts> facts)
        {
            bool safeAsk = M(low, @"\b(?:safe|ok|okay|delete|remove|clean|uninstall|turn (?:it |that )?off|disable|get rid)\b|בטוח|למחוק|להסיר|לנקות|לכבות");
            switch (rf.Kind)
            {
                case "cleaner":
                case "grew":
                    {
                        var it = HelpWin.FindItem(rf.Id.Length > 0 ? rf.Id : rf.Name) ?? HelpWin.FindItem(rf.Name);
                        HelpReply r;
                        if (it != null) r = ItemReply(it, facts("item"));
                        else
                        {
                            var w = HelpWin.Find((rf.Id + " " + rf.Name).ToLowerInvariant());
                            if (w != null) r = new HelpReply { Found = true, Score = 1, Coverage = 1, Page = w.Page, Title = (He ? w.NameHe : w.Name) + ": " + HelpWin.VerdictWords(w.Verdict, He), Text = He ? w.TextHe : w.Text };
                            else
                            {
                                // not one Elixar has a written answer for: what the last scan said about it
                                var fi = facts("item"); var si = fi == null ? null : fi.Items.FirstOrDefault(x => x.Name == rf.Id || x.Name == rf.Name);
                                r = new HelpReply { Found = true, Score = 1, Coverage = 1, Page = rf.Kind == "grew" ? "dashboard" : "cleaner", Title = rf.Name + (si != null && si.TierKnown ? ": " + TierName(si.Tier) : "") };
                                r.Text = si != null ? H("Your last scan found " + Fs.Fmt(si.Size) + " of it. The Cleaner shows exactly what it removes when you click its row; nothing goes until you tick it and click \"Clean selected\".",
                                                        "הסריקה האחרונה מצאה ממנו " + Fs.Fmt(si.Size) + ". המנקה מראה בדיוק מה הוא מוחק כשלוחצים על השורה שלו; שום דבר לא נמחק עד שמסמנים ולוחצים \"נקה את המסומנים\".")
                                                    : H("The Dashboard's \"Growing fast\" shows who writes there and what's safe to do with it.", "\"גדל מהר\" בלוח הבקרה מראה מי כותב שם ומה בטוח לעשות עם זה.");
                            }
                        }
                        if (rf.Kind == "grew")
                        {
                            var f = facts("grew"); var c = f == null ? null : f.Grew.FirstOrDefault(x => x.Id == rf.Id);
                            if (c != null) r.Text = H(N(c.Name) + " grew " + Fs.Fmt(c.Bytes) + " in about a week (now " + Fs.Fmt(c.Now) + ").", N(c.Name) + " גדל ב-" + Fs.Fmt(c.Bytes) + " בערך בשבוע (עכשיו " + Fs.Fmt(c.Now) + ").") + "\n" + r.Text;
                        }
                        r.Live = true;
                        return r;
                    }
                case "folder":
                    {
                        var r = HelpPath.Explain(rf.Path, He, facts("grew"));
                        if (r == null) return null;
                        r.Live = true; return r;
                    }
                case "app":
                    {
                        var f = facts("apps");
                        var a = f == null ? null : f.Apps.FirstOrDefault(x => x.Name == rf.Id) ?? f.Apps.FirstOrDefault(x => string.Equals(x.Name, rf.Name, StringComparison.OrdinalIgnoreCase));
                        if (a == null) return null;
                        var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "apps", Title = Cut(NameText.Plain(a.Name)) };
                        var l = new List<string>();
                        l.Add(H("Size: " + Fs.Fmt(a.Size) + (string.IsNullOrEmpty(a.Publisher) ? "" : " · by " + Cut(NameText.Plain(a.Publisher))) + (string.IsNullOrEmpty(a.Version) ? "" : " · version " + Cut(NameText.Plain(a.Version))) + ".",
                                "גודל: " + Fs.Fmt(a.Size) + (string.IsNullOrEmpty(a.Publisher) ? "" : " · של " + Cut(NameText.Plain(a.Publisher))) + (string.IsNullOrEmpty(a.Version) ? "" : " · גרסה " + Cut(NameText.Plain(a.Version))) + "."));
                        if (a.LastUsed.HasValue) l.Add(H("Last used " + When(a.LastUsed.Value, f.Now) + ".", "שימוש אחרון: " + When(a.LastUsed.Value, f.Now) + "."));
                        else if (a.HasExe) l.Add(H("Windows has no record of it being used lately.", "ל-Windows אין תיעוד שהשתמשו בה לאחרונה."));
                        if (a.Installed.HasValue) l.Add(H("Installed " + a.Installed.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + ".", "הותקנה ב-" + a.Installed.Value.ToString("d.M.yyyy", CultureInfo.InvariantCulture) + "."));
                        l.Add(safeAsk ? H("To remove it, use Uninstall in Apps: it runs the program's own uninstaller. Don't delete its folder by hand (that leaves it half installed). If you still use it, keep it.",
                                          "כדי להסיר אותה, השתמשו ב'הסר' באפליקציות: זה מריץ את מסיר ההתקנה של התוכנה עצמה. אל תמחקו את התיקייה שלה ידנית (זה משאיר אותה מותקנת חלקית). אם אתם עדיין משתמשים בה, השאירו אותה.")
                                      : H("Apps shows it with the rest; Uninstall runs the program's own uninstaller.", "'אפליקציות' מציג אותה עם השאר; הסרה מריצה את מסיר ההתקנה של התוכנה עצמה."));
                        r.Text = string.Join("\n", l);
                        return r;
                    }
                case "startup":
                    {
                        var f = facts("startup-now");
                        var e = f == null ? null : f.Startup.FirstOrDefault(x => x.Name == rf.Id);
                        if (e == null) return null;
                        var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "tools", Title = Cut(NameText.Plain(e.Name)) };
                        var l = new List<string> { H("It starts with Windows" + (e.Enabled ? "" : " (turned off now)") + ".", "היא עולה עם Windows" + (e.Enabled ? "" : " (כבויה עכשיו)") + ".") };
                        var d = f.Report == null || f.Report.Facts == null ? null : f.Report.Facts.Startup;
                        if (d != null)
                        {
                            string file = System.IO.Path.GetFileName(e.File ?? "");
                            var imp = d.Apps.Values.FirstOrDefault(x => file.Length > 0 && string.Equals(x.File, file, StringComparison.OrdinalIgnoreCase) || x.Friendly.Length > 0 && x.Friendly.IndexOf(e.Name, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (imp != null && imp.Times > 0) l.Add(H("It adds about " + (imp.AvgMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s to each start.", "היא מוסיפה בערך " + (imp.AvgMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " שניות לכל עלייה."));
                        }
                        if (!string.IsNullOrEmpty(e.Signer)) l.Add(H("Signed by " + Cut(NameText.Plain(e.Signer)) + ".", "חתומה על ידי " + Cut(NameText.Plain(e.Signer)) + "."));
                        if (e.Flag != StartupFlag.Ok && !string.IsNullOrEmpty(e.Why)) l.Add(H("Elixar noticed: ", "Elixar שם לב: ") + Cut(NameText.Plain(e.Why)));
                        l.Add(H("Turning it off only stops it starting with Windows: the app still works when you open it, and Tools > Startup can turn it back on.",
                                "כיבוי רק מונע ממנה לעלות עם Windows: האפליקציה עדיין עובדת כשפותחים אותה, ובכלים > הפעלה אפשר להדליק אותה שוב."));
                        r.Text = string.Join("\n", l);
                        return r;
                    }
            }
            return null;
        }

        // ---------- suggestions while typing ----------

        // questions about this PC that aren't written answers (the written answers' own questions are offered too)
        static readonly string[][] Examples = {
            new[] { "How much space can I free?", "כמה מקום אפשר לפנות?" }, new[] { "What's taking up my space?", "מה תופס לי את המקום?" },
            new[] { "Why is my PC slow?", "למה המחשב שלי איטי?" }, new[] { "What should I do?", "מה כדאי לי לעשות?" },
            new[] { "What did Elixar delete yesterday?", "מה Elixar מחק אתמול?" }, new[] { "What's in Undo?", "מה יש בביטול?" },
            new[] { "How much has Elixar freed?", "כמה Elixar פינה?" }, new[] { "What's my PC health?", "מה מצב הבריאות של המחשב?" },
            new[] { "Why did my PC health drop?", "למה ציון הבריאות של המחשב ירד?" }, new[] { "When will C: be full?", "מתי הכונן יתמלא?" },
            new[] { "Is my drive filling up?", "האם הכונן מתמלא?" }, new[] { "What grew this week?", "מה גדל השבוע?" },
            new[] { "I need 20 GB for a game", "אני צריך 20 GB למשחק" }, new[] { "Which apps take the most space?", "אילו אפליקציות תופסות הכי הרבה מקום?" },
            new[] { "What starts with Windows?", "מה עולה עם Windows?" }, new[] { "What is hiberfil.sys?", "מה זה hiberfil.sys?" },
            new[] { "What is WinSxS?", "מה זה WinSxS?" }, new[] { "Can I delete the AppData folder?", "אפשר למחוק את תיקיית AppData?" },
            new[] { "When did I last scan?", "מתי סרקתי לאחרונה?" }, new[] { "What version is this?", "איזו גרסה זו?" } };

        // ---------- a question almost like one Potionseller knows ----------

        [ThreadStatic] static int nearDepth;
        public const double NearSure = 0.74, NearMaybe = 0.5;

        // more ways people ask about this PC (matched, never shown as suggestions); each with its question in Hebrew
        static readonly string[][] Known = {
            new[] { "Which folder grew the fastest?", "איזו תיקייה גדלה הכי מהר?" }, new[] { "Which folders got bigger?", "אילו תיקיות גדלו?" },
            new[] { "Why do I have less space than before?", "למה יש לי פחות מקום מקודם?" }, new[] { "Where did my space go?", "לאן נעלם המקום?" },
            new[] { "Which folder is the biggest?", "איזו תיקייה הכי גדולה?" }, new[] { "What are the largest files?", "מה הקבצים הכי גדולים?" },
            new[] { "Which program takes the most space?", "איזו תוכנה תופסת הכי הרבה מקום?" }, new[] { "How much free space do I have?", "כמה מקום פנוי יש לי?" },
            new[] { "How long until my drive is full?", "עוד כמה זמן הכונן יתמלא?" }, new[] { "Why is my PC slow to start?", "למה המחשב עולה לאט?" },
            new[] { "How long does my PC take to start?", "כמה זמן לוקח למחשב לעלות?" }, new[] { "Why is my computer freezing?", "למה המחשב נתקע?" },
            new[] { "Is my computer healthy?", "האם המחשב שלי תקין?" }, new[] { "What can I still get back?", "מה אני יכול עוד לשחזר?" },
            new[] { "What changed on my PC?", "מה השתנה במחשב?" }, new[] { "When was the last clean?", "מתי היה הניקוי האחרון?" },
            new[] { "How much can I clean right now?", "כמה אפשר לנקות עכשיו?" }, new[] { "Is my PC faster now?", "המחשב מהיר יותר עכשיו?" },
            new[] { "What do you recommend?", "מה אתה ממליץ?" }, new[] { "Am I up to date?", "האם אני מעודכן?" } };

        // the known questions (shown text, text to answer, its words); their words as typed; how rare each word is among them
        static List<Tuple<string, string, List<string>>> nearWords; static bool nearPoolHe;
        static List<string> nearVocab;
        static Dictionary<string, double> nearWeight;
        static readonly object nearGate = new object();

        // little words that say nothing about what's asked (question words count, a little: see NearW)
        static readonly HashSet<string> NearStop = new HashSet<string>(StringComparer.Ordinal) {
            "a","an","the","is","are","am","was","were","be","been","being","do","does","did","doing","i","im","me","you","your","it","its",
            "of","to","in","on","at","for","and","or","but","can","could","would","should","will","this","that","these","those","there","here","have","has","had",
            "so","please","just","about","with","from","by","as","if","then","than","also","any","some","s","t","ll","ve","re","d","m","us","we","our","elixar","tell",
            "של","את","זה","זו","יש","לי","אני","האם","על","עם","גם","הוא","היא","כל","אם","או","אבל","שלי","בבקשה" };
        static readonly HashSet<string> NearAsk = new HashSet<string>(StringComparer.Ordinal) {
            "what","which","why","how","when","where","who","whats","מה","למה","איך","מתי","איפה","כמה","איזה","איזו","אילו" };

        static IEnumerable<string> Tokens(string t)
        {
            return Regex.Split(Limit(t, true).Replace("\u2019", "'").Replace("'s ", " ").Replace("'", ""), @"[^\p{L}\p{N}]+", RegexOptions.None, TimeSpan.FromMilliseconds(200)).Where(x => x.Length > 0);
        }

        // words that ask the same thing here
        static readonly Dictionary<string, string> NearSame = new Dictionary<string, string>(StringComparer.Ordinal) {
            {"largest","biggest"},{"heaviest","biggest"},{"hugest","biggest"},{"bigest","biggest"},{"most","biggest"},
            {"grow","grew"},{"grows","grew"},{"growing","grew"},{"grown","grew"},{"bigger","grew"},{"increased","grew"},{"increasing","grew"},
            {"blowing","grew"},{"ballooning","grew"},{"exploding","grew"},{"expanded","grew"},{"expanding","grew"},
            {"program","app"},{"programs","app"},{"apps","app"},{"software","app"},{"application","app"},{"applications","app"},{"games","app"},{"game","app"},
            {"folders","folder"},{"directory","folder"},{"directories","folder"},{"files","file"},
            {"computer","pc"},{"laptop","pc"},{"computers","pc"},{"machine","pc"},
            {"room","space"},{"storage","space"},{"laggy","slow"},{"lag","slow"},{"lagging","slow"},{"sluggish","slow"},{"slw","slow"},
            {"boot","start"},{"startup","start"},{"booting","start"},{"starting","start"},
            {"גדלה","גדל"},{"גדלו","גדל"},{"תיקיות","תיקייה"},{"תוכנות","תוכנה"},{"אפליקציה","תוכנה"},{"אפליקציות","תוכנה"} };

        static List<string> NearTokens(IEnumerable<string> tokens)
        {
            var l = new List<string>();
            foreach (var t0 in tokens)
            {
                string t = t0, same;
                if (NearStop.Contains(t)) continue;
                if (NearSame.TryGetValue(t, out same)) t = same;
                string st = NearAsk.Contains(t) || NearSame.ContainsValue(t) ? t : HelpKb.Stem(t);
                if (st.Length == 0 || NearStop.Contains(st)) continue;
                if (!l.Contains(st)) l.Add(st);
            }
            return l;
        }

        static List<Tuple<string, string, List<string>>> NearPool(bool hebrew)
        {
            lock (nearGate)
            {
                if (nearWords != null && nearPoolHe == hebrew) return nearWords;
                var l = new List<Tuple<string, string, List<string>>>();
                Action<string, string> add = (en, he) =>
                {
                    string shown = hebrew && !string.IsNullOrEmpty(he) ? he : en;
                    foreach (var t in new[] { en, he }) if (!string.IsNullOrEmpty(t)) l.Add(Tuple.Create(shown, t, NearTokens(Tokens(t))));
                };
                foreach (var e in HelpKb.Entries.Where(e => !e.FromGuide)) add(e.Q, e.QHe);
                foreach (var e in Examples.Concat(Known)) add(e[0], e[1]);
                l = l.Where(x => x.Item3.Count > 0).ToList();
                var df = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var x in l) foreach (var w in x.Item3) { int n; df.TryGetValue(w, out n); df[w] = n + 1; }
                var wt = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var kv in df) wt[kv.Key] = NearAsk.Contains(kv.Key) ? 0.4 : Math.Log(1.0 + l.Count / (double)kv.Value);
                nearVocab = l.SelectMany(x => Tokens(x.Item2)).Where(t => t.Length >= 3 && !NearStop.Contains(t)).Distinct().ToList();
                nearWeight = wt; nearWords = l; nearPoolHe = hebrew;
                return nearWords;
            }
        }

        static double NearW(string w)
        {
            double d; if (nearWeight != null && nearWeight.TryGetValue(w, out d)) return d;
            return NearAsk.Contains(w) ? 0.4 : Math.Log(1.0 + (nearWords == null ? 50 : nearWords.Count));   // a word no known question has: it counts fully
        }

        // the question's words, each typo corrected to a word the known questions use; a misspelt little word is left out
        static List<string> NearQuestionWords(string q, bool hebrew)
        {
            NearPool(hebrew);
            var keep = new List<string>();
            foreach (var t in Tokens(q).Take(30))
            {
                if (NearStop.Contains(t) || NearAsk.Contains(t)) { keep.Add(t); continue; }
                string w = t;
                if (t.Length >= 3 && !nearVocab.Contains(t))
                {
                    int lim = t.Length >= 7 ? 2 : 1; string best = null; int bd = lim + 1;
                    foreach (var v in nearVocab)
                    {
                        if (v[0] != t[0] || Math.Abs(v.Length - t.Length) > lim || Math.Max(v.Length, t.Length) < 4) continue;
                        int d = HelpKb.Distance(t, v, lim);
                        if (d < bd) { bd = d; best = v; }
                    }
                    if (best != null) w = best;
                    else if (HelpKb.LikeStopword(t) || NearStop.Any(x => x.Length >= 3 && x[0] == t[0] && Math.Abs(x.Length - t.Length) <= 1 && HelpKb.Distance(t, x, 1) <= 1)) continue;
                    else
                    {
                        var ask = NearAsk.FirstOrDefault(x => x.Length >= 3 && Math.Abs(x.Length - t.Length) <= 1 && HelpKb.Distance(t, x, 1) <= 1);
                        if (ask != null) w = ask;
                    }
                }
                keep.Add(w);
            }
            return NearTokens(keep).Take(20).ToList();
        }

        static List<string> Pairs(List<string> w) { var l = new List<string>(); for (int i = 0; i + 1 < w.Count; i++) l.Add(w[i] + " " + w[i + 1]); return l; }

        // one of Potionseller's own questions (a written answer's, an example, a known way to ask, a "what's going on?" choice)
        public static bool KnownQuestion(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                foreach (bool he in new[] { false, true })
                    if (NearPool(he).Any(x => x.Item1 == text || x.Item2 == text)) return true;
                return VagueChoices.Any(v => v[0] == text || v[1] == text);
            }
            catch { return false; }
        }

        // how well one word matches another: the same, a typo away, or one starts the other
        static double WordMatch(string a, string b)
        {
            if (a == b) return 1;
            int la = a.Length, lb = b.Length, m = Math.Max(la, lb);
            if (Math.Min(la, lb) >= 4 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal))) return 0.8;
            if (m >= 5 && Math.Abs(la - lb) <= 1 && HelpKb.Distance(a, b, 1) <= 1) return 0.85;
            if (m >= 8 && Math.Abs(la - lb) <= 2 && HelpKb.Distance(a, b, 2) <= 2) return 0.7;
            return 0;
        }

        // the known questions closest to q, best first, with how close (0..1: both questions' words matched both ways,
        // rare words counting more than common ones)
        public static List<KeyValuePair<Tuple<string, string>, double>> Nearest(string q, bool hebrew, int max)
        {
            var res = new List<KeyValuePair<Tuple<string, string>, double>>();
            try
            {
                var qw = NearQuestionWords(q, hebrew);
                int qContent = qw.Count(w => !NearAsk.Contains(w));
                if (qContent == 0) return res;
                var best = new Dictionary<string, KeyValuePair<Tuple<string, string>, double>>();
                foreach (var c in NearPool(hebrew))
                {
                    var cw = c.Item3;
                    int hits = qw.Count(w => !NearAsk.Contains(w) && cw.Any(x => WordMatch(w, x) > 0));
                    if (hits == 0 || qContent >= 2 && hits < 2) continue;   // one shared word isn't the same question
                    double a = qw.Sum(w => NearW(w) * cw.Max(x => WordMatch(w, x))), b = cw.Sum(x => NearW(x) * qw.Max(w => WordMatch(w, x)));
                    double score = (a + b) / (qw.Sum(w => NearW(w)) + cw.Sum(x => NearW(x)));
                    // the words in the same order count a little ("how much free space" is not "how much space can I free")
                    var qb = Pairs(qw); var cb = Pairs(cw);
                    if (qb.Count > 0 && cb.Count > 0) score = 0.85 * score + 0.15 * (2.0 * qb.Count(x => cb.Contains(x)) / (qb.Count + cb.Count));
                    KeyValuePair<Tuple<string, string>, double> old;
                    if (!best.TryGetValue(c.Item1, out old) || score > old.Value)
                        best[c.Item1] = new KeyValuePair<Tuple<string, string>, double>(Tuple.Create(c.Item1, c.Item2), score);
                }
                res = best.Values.OrderByDescending(x => x.Value).ThenBy(x => x.Key.Item1, StringComparer.Ordinal).Take(max).ToList();
            }
            catch (Exception) { res.Clear(); }
            return res;
        }

        public static List<string> Ahead(string typed, bool hebrew, int max)
        {
            var res = new List<string>();
            try
            {
                string t = HelpKb.Clean(typed).ToLowerInvariant();
                if (t.Length < 3 || max <= 0) return res;
                var toks = Regex.Split(t, @"[^\p{L}\p{N}.]+", RegexOptions.None, TimeSpan.FromMilliseconds(200)).Where(x => x.Length > 0).ToList();
                if (toks.Count == 0) return res;
                var pool = HelpKb.Entries.Where(e => !e.FromGuide).Select(e => hebrew && e.QHe.Length > 0 ? e.QHe : e.Q)
                                  .Concat(Examples.Select(e => hebrew ? e[1] : e[0])).Distinct().ToList();
                var scored = new List<KeyValuePair<string, int>>();
                foreach (var c in pool)
                {
                    string lc = c.ToLowerInvariant();
                    if (lc.TrimEnd('?') == t.TrimEnd('?')) continue;
                    var words = Regex.Split(lc, @"[^\p{L}\p{N}.]+", RegexOptions.None, TimeSpan.FromMilliseconds(200)).Where(x => x.Length > 0).ToList();
                    int hit = 0; bool all = true;
                    for (int i = 0; i < toks.Count; i++)
                    {
                        string k = toks[i]; bool last = i == toks.Count - 1;
                        // a word starts with it (the last one may be half typed); in Hebrew also after a one-letter prefix (ה, ו, ב, ל, מ, ש, כ)
                        bool ok = words.Any(w => w.StartsWith(k, StringComparison.Ordinal) && (last || w.Length - k.Length <= 3)
                                                 || w.Length > 1 && "הובלמשכ".IndexOf(w[0]) >= 0 && w.Substring(1).StartsWith(k, StringComparison.Ordinal));
                        if (ok) hit++; else if (!HelpKb.Stopword(k)) all = false;
                    }
                    if (!all || hit == 0) continue;
                    scored.Add(new KeyValuePair<string, int>(c, hit * 10 + (lc.StartsWith(t, StringComparison.Ordinal) ? 5 : 0) - c.Length / 20));
                }
                res = scored.OrderByDescending(x => x.Value).Take(max).Select(x => x.Key).ToList();
            }
            catch (Exception) { res.Clear(); }
            return res;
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
                    if (HelpPath.FindPath(p) != null) return true;   // reads the folder
                    if (ctx != null && ctx.Refs.Count > 0 && Refer(low, ctx) != null) return true;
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
                // "how do I free 20 GB?" is a goal; "how do I fix <a PC health finding>?" asks about this PC
                if (GoalBytes(low) > 0) return "goal";
                if (M(low, @"^how (?:do|can) i fix\b|^איך (?:מתקנים|לתקן|אני מתקן)")) return "health-explain";
                // "how do I speed up my PC?" is asking for advice about this PC; other how-to questions are about Elixar
                if (M(low, @"\bfree (?:up )?(?:some )?(?:memory|ram)\b|\b(?:speed up|make) (?:my |this |the )?(?:pc|computer|laptop)\b|\bmake (?:my |this |the )?(?:pc|computer|laptop) (?:run |work )?faster\b|(?:להאיץ|לזרז|לשפר) את (?:ה)?מחשב|שהמחשב (?:יהיה|יעבוד|ירוץ) מהר")) return "slow";
                if (!M(low, @"how (?:do|can) i (?:know|tell|see) how much|איך אני יודע כמה")) return "";
            }
            if (GoalBytes(low) > 0) return "goal";
            if (M(low, @"\bwhy (?:did|has|is) (?:my |the )?(?:pc(?:'s)? |computer(?:'s)? )?health(?: score)? (?:drop|dropped|go down|gone down|went down|fall|fallen|fell|low|so low|lower)\b|\bwhy is my (?:pc(?:'s)? |computer(?:'s)? )?(?:health|score) (?:low|bad|lower|so low)\b|\bwhat lowered my (?:pc )?(?:health|score)\b")
                || M(low, @"למה (?:ה)?(?:ציון|בריאות)[^?]{0,40}?(?:ירד|נמוך|נמוכה|ירדה)"))
                return "health-why";
            string early = Early(low);
            if (early.Length > 0) return early;
            if (M(low, @"\bwhen will (?:my |the )?(?:drive|disk|c:?|it|storage|ssd|hard drive)\b.*\bfull\b|\b(?:is|are) (?:my |the )?(?:drive|disk|c:?|space|storage|hard drive|ssd)\b.*\bfill\w*|\bhow (?:fast|quickly) (?:is|does|am) (?:my |the |i )?(?:drive|disk|c:?|space|storage|losing)\b|\b(?:space|storage) (?:trend|over time|history)\b|\bhow much (?:space|room|storage) (?:did|have) i lost?\b|\bwill i run out\b|\bam i losing (?:space|storage)\b")
                || M(low, @"מתי (?:ה)?(?:כונן|דיסק|מקום)\b.*(?:יתמלא|ייגמר|מלא)|(?:ה)?(?:כונן|דיסק) (?:מתמלא|הולך ומתמלא)|כמה מהר (?:ה)?(?:כונן|מקום|דיסק)|(?:ה)?מקום (?:הולך ו)?(?:נגמר|יורד)"))
                return "trend";
            if (M(low, @"\bwhat (?:has |have )?(?:grew|grown|got bigger|gotten bigger|is growing|grows|keeps growing)\b|\bwhat(?:'s| is) growing\b|\bgrowing (?:fast|folders?)\b|\bwhere did (?:my |the |all )?(?:space|storage|room|gb|gigabytes)\b.*\bgo\b|\bwhy (?:is|did|does) (?:my |the )?(?:drive|disk|c:?|space)\b.*\b(?:fill\w*|shrink\w*|drop\w*|go down|went down|less|smaller)\b")
                || M(low, @"מה (?:גדל|תופח|הולך וגדל)|לאן (?:נעלם|הלך|נעלמו|הלכו) (?:ה)?(?:מקום|ג'יגה|GB)|למה (?:ה)?(?:כונן|מקום)\b.*(?:התמלא|ירד|קטן|נגמר)"))
                return "grew";
            if (M(low, @"\bwhat does\b.*\bmean\b|\bwhat(?:'s| is) wrong with my (?:pc(?:'s)? |computer(?:'s)? )?health\b|\bexplain (?:my |the )?(?:pc )?health\b")
                || M(low, @"מה (?:זה )?אומר|מה לא בסדר (?:ב|עם )(?:ה)?בריאות|תסביר את (?:ה)?בריאות"))
                return "health-explain";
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
            if (M(low, @"\bhow much (?:free )?(?:space|room|storage|disk)\b(?!.*\b(?:freed|cleaned|saved)\b)|\b(?:space|room|storage) (?:left|remaining)\b|\bfree space (?:do i have|is there|left)\b|\b(?:my )?(?:disk|drive|c:?|pc|computer|laptop|ssd|hard drive) (?:is )?(?:almost |nearly |completely |totally |so )?full\b|\brunning out of (?:space|room|storage)\b|\bhow full is\b")
                || M(low, @"כמה\s+מקום\s+(?:פנוי|נשאר|יש)|כמה פנוי|הכונן (?:שלי )?(?:כמעט )?מלא|נגמר (?:לי )?המקום|כמה מקום נשאר"))
                return "space";
            if (M(low, @"^(?:what|which)\b.*\b(?:takes?|taking|uses?|using|eats?|eating|fills?|filling|hogs?|hogging)\b.*\b(?:space|room|storage|drive|disk|c:?)\b|\bwhat(?:'s| is) (?:the )?biggest\b(?! (?:risk|problem|difference|issue|mistake|advantage|benefit|reason|danger|change|feature|downside|upside)s?\b)|\bbiggest (?:things?|items?|files?|folders?)\b")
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
            return Meaning(low);
        }

        // ---------- the meaning of a question, when the patterns above don't match its words ----------
        // "which folder grew the fastest?", "largest files on my computer", "why does my computer lag": a word for what's
        // asked (grew, biggest, slow...) together with a word for something on this PC (folder, drive, app, PC...).
        const string GrowEn = @"\b(?:grew|grow(?:s|ing|n)?|bigger|increas(?:e|ed|es|ing)|expand(?:ed|ing|s)?|swell(?:ed|ing|s)?|balloon(?:ed|ing|s)?)\b|\bmore (?:space|room|gb|storage) than\b|\bmore and more (?:space|room|storage)\b";
        const string GrowHe = @"(?:^|\s)(?:ה)?(?:גדל|גדלה|גדלו|גדלות|גדלים|תופח|תופחת|תפח|תפחה|תפחו|הולך וגדל|הולכת וגדלה)(?=\s|\?|$)|יותר מקום מ";
        const string LostEn = @"\bless (?:free )?(?:space|room|storage) than\b|\blost (?:\d+ ?)?(?:gb|gigabytes?|space|room|storage)\b|\b(?:free )?(?:space|room|storage) (?:go|goes|went|gone|is going|keeps going|going) down\b|\btook (?:my|all my|the) (?:space|room|storage)\b|\b(?:ate|eat|eating|eats) (?:my|all my) (?:space|room|storage)\b";
        const string LostHe = @"פחות מקום מ|(?:ה)?מקום (?:ירד|נעלם|הלך)|איבדתי (?:\d+ )?(?:ג'יגה|GB|מקום)";
        const string ThingEn = @"\b(?:folders?|files?|director(?:y|ies)|drive|disk|ssd|c:?|space|room|storage|apps?|programs?|software|applications?|games?|which|what|where|something|anything|pc|computer|laptop)\b";
        const string ThingHe = @"תיקי|קובץ|קבצים|כונן|דיסק|מקום|תוכנ|אפליקצי|משחק|מה |איזה|איזו|אילו|מחשב";
        const string AppEn = @"\b(?:apps?|programs?|software|applications?|games?)\b";
        const string AppHe = @"תוכנה|תוכנות|אפליקציה|אפליקציות|משחק|משחקים";
        const string BigEn = @"\b(?:biggest|largest|heaviest|hugest)\b|\b(?:the )?most (?:space|room|storage|gb|disk)\b|\bhog(?:s|ging)?\b|\b(?:takes?|taking|uses?|using) (?:up )?(?:so much|a lot of|all (?:my |the )?)(?:space|room|storage)\b";
        const string BigHe = @"הכי (?:גדול|גדולה|גדולים|גדולות|כבד|כבדה|כבדים|כבדות)|הכי הרבה מקום|(?:תופס|תופסת|תופסים|לוקח|לוקחת|לוקחים) (?:את )?(?:כל )?(?:ה)?מקום";
        const string PcEn = @"\b(?:pc|computer|laptop|windows|machine|system|it)\b";
        const string SlowEn = @"\b(?:slow(?:s|er|ly)?|lag(?:s|gy|ging)?|sluggish|freez\w*|froze|hang(?:s|ing)?|stutter\w*|crawl\w*|takes? (?:so |too )?long|takes? forever)\b";
        const string SlowHe = @"איטי|איטית|נתקע|נתקעת|תקוע|כבד|לאט|לוקח (?:המון|הרבה|יותר מדי) זמן";
        const string BootEn = @"\b(?:boot(?:s|ing|up)?|start(?:s|ing)?(?: ?up)?|startup|turn(?:s|ing)? on|log(?:s|ging)? ?in)\b";
        const string BootHe = @"עולה|לעלות|עלייה|אתחול|הפעלה|נדלק|להידלק";

        // checks that come before the patterns: a growth or time-to-full question would otherwise be read as "space" or "biggest"
        static string Early(string low)
        {
            bool why = M(low, @"^(?:why|how come|what happened)\b|\bwhat happened\b|^למה|^מה קרה|מה קרה");
            // "how long until my disk is full?", "is my free space going down?": the trend
            if (M(low, @"\b(?:until|till|before|when)\b.*\bfull\b|\b(?:days|weeks|months) (?:until|till|left before|before)\b|\b(?:is|are) (?:my |the )?(?:free )?(?:space|room|storage) (?:going|getting) (?:down|smaller|less)\b|\bkeep(?:s)? (?:losing|filling)\b")
                || M(low, @"עוד כמה (?:ימים|זמן) (?:עד ש)?(?:ה)?(?:כונן|דיסק|מקום)|(?:ה)?מקום (?:הולך ו)?(?:קטן|יורד)(?!.*למה)"))
                if (!why) return "trend";
            // "which folder grew the fastest?", "why do I have less space than yesterday?": what grew
            if ((M(low, GrowEn) || M(low, GrowHe)) && (M(low, ThingEn) || M(low, ThingHe)) && !M(low, @"\bhealth|score\b|ציון|בריאות")) return "grew";
            if (M(low, LostEn) || M(low, LostHe)) return "grew";
            // "why is my computer slow to start?": the startup, not the PC in general
            if (M(low, SlowEn) && M(low, @"\b(?:slow|long|forever|ages) (?:to|at|on|when|while) (?:start|boot|turn on|log ?in|load windows)|\b(?:boot(?:s|ing|up)?|startup|start-up)\b")) return "startup-now";
            // "when was the last clean?" is the last scan, not the list of changes
            if (M(low, @"^when (?:was|did|is)\b.*\b(?:last|latest|recent)\b|^when did (?:i|you|elixar|we) (?:last )?(?:scan|clean|check)") && M(low, @"\b(?:scan|clean|check)\w*")) return "last-scan";
            // "which app takes the most space?": the apps, not the biggest items
            if ((M(low, BigEn) || M(low, BigHe) || M(low, @"\b(?:takes?|taking|uses?|using|eats?|eating) (?:up )?(?:the )?most\b")) && (M(low, AppEn) || M(low, AppHe))) return "apps";
            return "";
        }

        // the last try, after every pattern: the meaning of the words
        static string Meaning(string low)
        {
            bool pc = M(low, PcEn) || M(low, @"מחשב|Windows|ווינדוס|לפטופ"), slow = M(low, SlowEn) || M(low, SlowHe);
            bool boot = M(low, BootEn) || M(low, BootHe);
            if (slow && boot && !M(low, @"\b(?:app|program)s? (?:starts?|opens?)\b")) return "startup-now";
            if (slow && (pc || M(low, @"^(?:why|how come)\b|^למה"))) return "slow";
            if ((M(low, BigEn) || M(low, BigHe)) && (M(low, ThingEn) || M(low, ThingHe)) && !M(low, @"\b(?:biggest|largest) (?:risk|problem|difference|issue|mistake|advantage|benefit|reason|danger|change|feature|downside|upside)s?\b")) return (M(low, AppEn) || M(low, AppHe)) ? "apps" : "biggest";
            if (M(low, @"\b(?:restore|get back|bring back|recover|undo)\b.*\b(?:clean(?:ed)?|delet(?:ed|e)|remov(?:ed|e)|wip(?:ed|e)|lost)\b|\bcan i (?:still )?(?:restore|recover|undo)\b")
                || M(low, @"(?:לשחזר|להחזיר|לשחזור)\b.*(?:ניקיתי|נמחק|מחקתי|נוקה|הוסר)")) return "undo";
            // "is my laptop healthy?" is about this PC; "what is PC health?" is about the feature (the guide answers it)
            if (M(low, @"\bhealthy\b.*\b(?:my|this) (?:pc|computer|laptop|machine)\b|\b(?:my|this) (?:pc|computer|laptop|machine)(?:'s)? health\b|\bhealth of (?:my|this)\b|\b(?:is|how(?:'s| is)?) (?:my|this) (?:pc|computer|laptop|machine)\b.*\bhealth")) return "health";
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

        // ---------- a goal: "I need 20 GB" ----------

        // the amount asked for, in bytes (0: none). A number with GB/MB/TB, with a word about needing or freeing room.
        public static long GoalBytes(string low)
        {
            try
            {
                low = Limit(low, true);
                var m = Regex.Match(low, @"(\d{1,5}(?:[.,]\d{1,2})?)\s*(tb|terabytes?|gb|gigs?|gigabytes?|g\b|mb|megabytes?|ג'יגה|ג׳יגה|גיגה|ג'יגה בייט|מגה)",
                                    RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));
                if (!m.Success) return 0;
                if (!M(low, @"\b(?:need|needs|want|free|freeing|room|space|clear|make|get|install|download|game|update|upgrade|for)\b|צריך|רוצה|לפנות|פנוי|מקום|להתקין|משחק|עדכון")) return 0;
                if (M(low, @"\b(?:what|which)\b.*\b(?:takes?|taking|uses?|using)\b|\bhave i freed\b|\bhas elixar freed\b|\bfreed\b|פיניתי|פינה")) return 0;   // not a goal: "what takes 5 GB?"
                double v; if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v <= 0) return 0;
                string u = m.Groups[2].Value;
                double mult = u.StartsWith("t") ? 1L << 40 : u.StartsWith("m") || u == "מגה" ? 1L << 20 : 1L << 30;
                double b = v * mult;
                return b < (1L << 20) || b > (64L << 40) ? 0 : (long)b;
            }
            catch (RegexMatchTimeoutException) { return 0; }
        }

        static HelpReply Goal(long want, HelpFacts f)
        {
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "cleaner", Title = H("A plan for " + Fs.Fmt(want), "תוכנית ל-" + Fs.Fmt(want)) };
            if (f.Free >= 0 && f.Free >= want)
            {
                r.Text = H(f.Drive + " already has " + Fs.Fmt(f.Free) + " free: that's enough for " + Fs.Fmt(want) + ".", "ב-" + f.Drive + " כבר פנויים " + Fs.Fmt(f.Free) + ": זה מספיק ל-" + Fs.Fmt(want) + ".");
                long after = f.Free - want;
                if (f.Total > 0 && after < f.Total / 10) r.Text += " " + H("Afterwards only " + Fs.Fmt(after) + " would be left, though; Windows needs room for updates, so freeing a little more is wise.", "אבל אחר כך יישארו רק " + Fs.Fmt(after) + "; Windows צריך מקום לעדכונים, אז כדאי לפנות עוד קצת.");
                return r;
            }
            long need = f.Free >= 0 ? want - f.Free : want;
            if (!f.ScanTime.HasValue || f.Items.Count == 0)
            {
                r.Text = H("You need " + Fs.Fmt(need) + " more" + (f.Free >= 0 ? " (" + Fs.Fmt(f.Free) + " is free now)" : "") + ". Scan in the Cleaner first, then ask me again and I'll pick what to tick.",
                           "צריך עוד " + Fs.Fmt(need) + (f.Free >= 0 ? " (פנויים עכשיו " + Fs.Fmt(f.Free) + ")" : "") + ". סרקו קודם במנקה, ואז שאלו שוב ואבחר מה לסמן.");
                return r;
            }
            var lines = new List<string>(); long got = 0;
            Func<IEnumerable<HelpScanItem>, string, bool> take = (list, tag) =>
            {
                foreach (var i in list.OrderByDescending(x => x.Size))
                {
                    if (got >= need) return true;
                    got += i.Size; lines.Add("\u2610 " + N(i.Name) + ": " + Fs.Fmt(i.Size) + tag);
                    if (lines.Count >= 8) return got >= need;
                }
                return got >= need;
            };
            bool groups = f.ScanHasGroups;
            bool enough = take(f.Items.Where(i => !groups || i.Tier == Tier.Safe), groups ? "" : "");
            if (!enough && groups) enough = take(f.Items.Where(i => i.Tier == Tier.Review), H(" (check it first)", " (בדקו קודם)"));
            string head = H("You need " + Fs.Fmt(need) + " more" + (f.Free >= 0 ? " (" + Fs.Fmt(f.Free) + " is free)" : "") + ". From your scan of " + When(f.ScanTime.Value, f.Now) + ", tick:",
                            "צריך עוד " + Fs.Fmt(need) + (f.Free >= 0 ? " (פנויים " + Fs.Fmt(f.Free) + ")" : "") + ". מהסריקה של " + When(f.ScanTime.Value, f.Now) + ", סמנו:");
            r.Text = head + "\n" + string.Join("\n", lines) + "\n"
                   + (enough ? H("Together: " + Fs.Fmt(got) + ", enough. Then click \"Clean selected\"; files go to Undo first.", "ביחד: " + Fs.Fmt(got) + ", מספיק. אז לחצו \"נקה את המסומנים\"; קבצים עוברים קודם לביטול.")
                             : H("Together: " + Fs.Fmt(got) + ", still " + Fs.Fmt(need - got) + " short.", "ביחד: " + Fs.Fmt(got) + ", עדיין חסרים " + Fs.Fmt(need - got) + "."));
            if (!enough)
            {
                var big = (f.Apps ?? new List<AppEntry>()).Where(a => a.Size >= (1L << 30)).OrderByDescending(a => a.Size).Take(3).ToList();
                r.Text += "\n" + H("More room: ", "עוד מקום: ")
                        + (big.Count > 0 ? H("uninstall a big program you don't use (" + string.Join(", ", big.Select(a => Cut(NameText.Plain(a.Name)) + " " + Fs.Fmt(a.Size))) + "), ", "הסירו תוכנה גדולה שלא בשימוש (" + string.Join(", ", big.Select(a => Cut(NameText.Plain(a.Name)) + " " + Fs.Fmt(a.Size))) + "), ") : "")
                        + H("or open Tools > Space map to find big folders of your own (videos, downloads).", "או פתחו כלים > מפת מקום כדי למצוא תיקיות גדולות שלכם (סרטונים, הורדות).");
                r.MorePages.Add("tools"); if (big.Count > 0) r.MorePages.Add("apps");
            }
            return r;
        }

        // ---------- trends: is C: filling up, and what grew ----------

        static string GrewLines(HelpFacts f, int n)
        {
            var l = new List<string>();
            foreach (var g in f.Grew.Take(n)) l.Add("\u2022 " + N(g.Name) + ": +" + Fs.Fmt(g.Bytes) + H(" (now " + Fs.Fmt(g.Now) + ")", " (עכשיו " + Fs.Fmt(g.Now) + ")"));
            foreach (var x in f.Fast.OrderByDescending(x => x.Grew).Take(Math.Max(0, n - l.Count)))
                l.Add("\u2022 " + Cut(NameText.Plain(FolderGrowth.ShortPath(x.Path))) + ": +" + Fs.Fmt(x.Grew) + H(" in " + x.Days + (x.Days == 1 ? " day" : " days"), " ב-" + x.Days + " ימים"));
            return string.Join("\n", l);
        }

        static HelpReply Trend(HelpFacts f)
        {
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "dashboard", Title = H("Is " + f.Drive + " filling up?", "האם " + f.Drive + " מתמלא?") };
            var fc = SpaceHistory.Predict(f.History ?? new List<SpaceHistory.Point>(), f.Now.Date);
            var pts = (f.History ?? new List<SpaceHistory.Point>()).OrderBy(p => p.Day).ToList();
            if (pts.Count < 3 || fc.Days < 3)
            {
                r.Text = H("Not enough history yet: Elixar writes down " + f.Drive + "'s free space once a day. Ask again in a few days.", "עוד אין מספיק היסטוריה: Elixar רושם את המקום הפנוי ב-" + f.Drive + " פעם ביום. שאלו שוב בעוד כמה ימים.")
                       + (f.Free >= 0 ? " " + H(Fs.Fmt(f.Free) + " is free now.", "פנויים עכשיו " + Fs.Fmt(f.Free) + ".") : "");
            }
            else
            {
                double gb = Math.Abs(fc.GbPerMonth);
                string pace = gb < 0.6 ? H("Free space is about steady", "המקום הפנוי בערך יציב")
                            : fc.GbPerMonth < 0 ? H(f.Drive + " loses about " + gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB a month", f.Drive + " מאבד בערך " + gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB בחודש")
                            : H("Free space is growing (about " + gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB a month)", "המקום הפנוי גדל (בערך " + gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB בחודש)");
                r.Text = pace + H(" (over the last " + fc.Days + " days).", " (ב-" + fc.Days + " הימים האחרונים).");
                if (fc.FullOn.HasValue && fc.GbPerMonth < 0 && gb >= 0.6)
                    r.Text += " " + H("At this pace it's full around " + fc.FullOn.Value.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + ".", "בקצב הזה הוא יתמלא בערך ב" + fc.FullOn.Value.ToString("MMMM yyyy", new CultureInfo("he-IL")) + ".");
                var week = pts.LastOrDefault(p => (pts.Last().Day - p.Day).TotalDays >= 6 && p.Total == pts.Last().Total);
                if (week != null && Math.Abs(week.Free - pts.Last().Free) >= (512L << 20))
                    r.Text += "\n" + (week.Free > pts.Last().Free ? H("In the last week: -" + Fs.Fmt(week.Free - pts.Last().Free) + ".", "בשבוע האחרון: -" + Fs.Fmt(week.Free - pts.Last().Free) + ".")
                                                                   : H("In the last week: +" + Fs.Fmt(pts.Last().Free - week.Free) + " (something was removed).", "בשבוע האחרון: +" + Fs.Fmt(pts.Last().Free - week.Free) + " (משהו נמחק)."));
            }
            string g = GrewLines(f, 3);
            if (g.Length > 0) r.Text += "\n" + H("What grew most lately:", "מה גדל הכי הרבה לאחרונה:") + "\n" + g;
            r.Text += "\n" + H("The Dashboard's space trend shows the whole picture.", "מגמת המקום בלוח הבקרה מראה את התמונה המלאה.");
            return r;
        }

        static HelpReply GrewReply(HelpFacts f, string low = "")
        {
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "dashboard", Title = H("What grew lately", "מה גדל לאחרונה") };
            string g = GrewLines(f, 6);
            foreach (var c in f.Grew.Take(6)) r.Refs.Add(new HelpRef("grew", N(c.Name), c.Id));
            foreach (var x in f.Fast.OrderByDescending(x => x.Grew).Take(Math.Max(0, 6 - r.Refs.Count))) r.Refs.Add(new HelpRef("folder", Cut(NameText.Plain(FolderGrowth.ShortPath(x.Path))), "", x.Path));
            // "which folder grew the fastest?": name the fastest first (by size a day: the week's growth over 7 days)
            if (g.Length > 0 && M(low ?? "", @"\b(?:fastest|most|quickest|biggest|largest|the fast)\b|הכי"))
            {
                var all = f.Grew.Select(c => Tuple.Create(N(c.Name), c.Bytes, 7))
                    .Concat(f.Fast.Select(x => Tuple.Create(Cut(NameText.Plain(FolderGrowth.ShortPath(x.Path))), x.Grew, Math.Max(1, x.Days))));
                var top = all.OrderByDescending(t => (double)t.Item2 / t.Item3).FirstOrDefault();
                if (top != null && top.Item2 > 0)
                    g = H("The fastest: " + top.Item1 + ", +" + Fs.Fmt(top.Item2) + " in " + top.Item3 + (top.Item3 == 1 ? " day." : " days."),
                          "הכי מהר: " + top.Item1 + ", +" + Fs.Fmt(top.Item2) + " ב-" + top.Item3 + " ימים.") + "\n" + g;
            }
            r.Text = g.Length > 0 ? g + "\n" + H("The Dashboard's \"Growing fast\" shows who made each folder, and what's safe to do with it.", "\"גדל מהר\" בלוח הבקרה מראה מי יצר כל תיקייה ומה בטוח לעשות איתה.")
                                  : H("Nothing grew by much in the last week (Elixar compares the sizes it writes down each day).", "שום דבר לא גדל בהרבה בשבוע האחרון (Elixar משווה את הגדלים שהוא רושם כל יום).");
            if (f.History.Count >= 2)
            {
                var pts = f.History.OrderBy(p => p.Day).ToList();
                var week = pts.LastOrDefault(p => (pts.Last().Day - p.Day).TotalDays >= 6 && p.Total == pts.Last().Total);
                if (week != null && week.Free > pts.Last().Free + (512L << 20)) r.Text = H(f.Drive + " lost " + Fs.Fmt(week.Free - pts.Last().Free) + " in the last week.", f.Drive + " איבד " + Fs.Fmt(week.Free - pts.Last().Free) + " בשבוע האחרון.") + "\n" + r.Text;
            }
            return r;
        }

        // ---------- PC health: what a finding means and how to fix it ----------

        static readonly Dictionary<HAct, string[]> ActWhy = new Dictionary<HAct, string[]>
        {
            { HAct.Defender, new[] { "Microsoft Defender protects the PC from viruses; when it's off or its definitions are old, new threats can get through.", "Microsoft Defender מגן על המחשב מווירוסים; כשהוא כבוי או שההגדרות שלו ישנות, איומים חדשים יכולים לעבור." } },
            { HAct.Firewall, new[] { "The firewall blocks connections nobody asked for; with it off, the PC is open to others on the network.", "חומת האש חוסמת חיבורים שאף אחד לא ביקש; כשהיא כבויה, המחשב פתוח לאחרים ברשת." } },
            { HAct.Uac, new[] { "User Account Control asks before a program changes Windows; with it off, programs can change things without asking.", "בקרת חשבון משתמש שואלת לפני שתוכנה משנה את Windows; כשהיא כבויה, תוכנות יכולות לשנות בלי לשאול." } },
            { HAct.Restart, new[] { "Windows finished installing something and needs a restart to complete it; until then updates aren't fully in place.", "Windows סיים להתקין משהו וצריך הפעלה מחדש כדי להשלים; עד אז העדכונים לא במקומם לגמרי." } },
            { HAct.UpdateApps, new[] { "Some apps have newer versions; old versions can have security holes that are already fixed.", "לחלק מהאפליקציות יש גרסאות חדשות; בגרסאות ישנות יכולות להיות פרצות אבטחה שכבר תוקנו." } },
            { HAct.RepairWindows, new[] { "Windows' own files or updates have problems; repairing them uses Windows' own tools (SFC and DISM).", "בקבצים או בעדכונים של Windows יש בעיות; התיקון משתמש בכלים של Windows עצמו (SFC ו-DISM)." } },
            { HAct.Drivers, new[] { "A device driver is failing or causing crashes; updating or rolling it back usually fixes it.", "מנהל התקן נכשל או גורם לקריסות; עדכון או החזרה לגרסה קודמת בדרך כלל פותרים את זה." } },
            { HAct.Startup, new[] { "Many apps start with Windows, so it takes longer to be ready; turning off the ones you don't need helps.", "הרבה אפליקציות עולות עם Windows, אז לוקח לו יותר זמן להיות מוכן; כיבוי מה שלא צריך עוזר." } },
            { HAct.Memory, new[] { "The memory is nearly full, so Windows uses the much slower disk instead; closing apps helps, and more memory is the real fix if it's always like this.", "הזיכרון כמעט מלא, אז Windows משתמש בדיסק האיטי בהרבה; סגירת אפליקציות עוזרת, ויותר זיכרון הוא הפתרון האמיתי אם זה תמיד כך." } },
            { HAct.RestorePoint, new[] { "There's no recent restore point, so a bad change would be harder to undo.", "אין נקודת שחזור עדכנית, אז קשה יותר לבטל שינוי רע." } },
            { HAct.SystemProtection, new[] { "System Protection is off, so Windows can't make restore points at all.", "הגנת המערכת כבויה, אז Windows לא יכול ליצור נקודות שחזור בכלל." } },
            { HAct.Backup, new[] { "There's no recent backup of your files; if the disk fails, they're gone.", "אין גיבוי עדכני של הקבצים שלכם; אם הדיסק ייכשל, הם יאבדו." } },
            { HAct.BitLocker, new[] { "The drive isn't encrypted, so anyone with the laptop could read its files.", "הכונן לא מוצפן, אז כל מי שיחזיק במחשב יוכל לקרוא את הקבצים." } },
            { HAct.DiskHealth, new[] { "The disk reports wear or errors; back up your files soon.", "הדיסק מדווח על שחיקה או שגיאות; גבו את הקבצים בקרוב." } },
            { HAct.Growing, new[] { "A folder is growing fast; it may be a cache, downloads, or something that needs a look.", "תיקייה גדלה מהר; זה יכול להיות מטמון, הורדות, או משהו שכדאי לבדוק." } },
            { HAct.SystemSpace, new[] { "Windows' own space (restore points, hibernation, reserved storage) is larger than it needs to be.", "המקום של Windows עצמו (נקודות שחזור, תרדמה, אחסון שמור) גדול ממה שצריך." } },
            { HAct.Battery, new[] { "The battery holds much less than when it was new.", "הסוללה מחזיקה הרבה פחות מאשר כשהייתה חדשה." } },
            { HAct.PowerBalanced, new[] { "The power plan isn't the usual one; Balanced is right for almost everyone.", "תוכנית צריכת החשמל אינה הרגילה; מאוזנת מתאימה כמעט לכולם." } },
        };

        static string Explain(HFind x)
        {
            string t = NameText.Plain(Lang.T(x.Title ?? "")), d = NameText.Plain(Lang.T(x.Detail ?? ""));
            if (d.Length > 240) d = d.Substring(0, 237) + "...";
            string[] why; string w = ActWhy.TryGetValue(x.Act, out why) ? (He ? why[1] : why[0]) : "";
            string fix = string.IsNullOrEmpty(x.Button) ? H("The Dashboard's PC health shows what to do.", "בריאות המחשב בלוח הבקרה מראה מה לעשות.")
                                                        : H("Fix: on the Dashboard, PC health's button \"" + NameText.Plain(Lang.T(x.Button)) + "\".", "תיקון: בלוח הבקרה, הכפתור \"" + NameText.Plain(Lang.T(x.Button)) + "\" בבריאות המחשב.");
            return t + (d.Length > 0 ? ": " + d : "") + (w.Length > 0 ? "\n" + w : "") + "\n" + fix;
        }

        static List<HFind> Open(HelpFacts f)
        {
            return f.Report == null ? new List<HFind>() : f.Report.Items.Where(i => !i.Ignored && (i.Level == HLevel.Warn || i.Level == HLevel.Bad))
                                                                        .OrderByDescending(i => (i.Level == HLevel.Bad ? 1000 : 0) + i.Penalty).ToList();
        }

        static HelpReply HealthExplain(string q, HelpFacts f, bool general)
        {
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "dashboard" };
            if (f.Report == null)
            {
                if (!general) return null;
                r.Title = H("PC health", "בריאות המחשב");
                r.Text = H("PC health hasn't checked this PC yet in this session: open the Dashboard, and it lists what it found with a button to fix each one.", "בריאות המחשב עוד לא בדקה את המחשב בהפעלה הזו: פתחו את לוח הבקרה, והוא יציג מה נמצא עם כפתור לתיקון כל דבר.");
                return r;
            }
            var open = Open(f);
            if (!general)
            {
                // the finding the question names: most of its title's words in the question
                var words = new HashSet<string>(HelpKb.Words(q));
                HFind best = null; double bestS = 0;
                foreach (var x in f.Report.Items)
                {
                    var tw = HelpKb.Words(Lang.T(x.Title ?? "") + " " + (x.Title ?? "")).Distinct().ToList();
                    if (tw.Count == 0) continue;
                    int hit = tw.Count(words.Contains);
                    double s = hit / (double)Math.Min(tw.Count, 6);
                    if (hit >= 2 && s > bestS) { best = x; bestS = s; }
                }
                if (best == null) return null;
                r.Title = H("About this PC health finding", "על הממצא הזה בבריאות המחשב");
                r.Text = Explain(best);
                return r;
            }
            r.Title = H("What PC health found", "מה בריאות המחשב מצאה");
            r.Text = open.Count == 0 ? H("Nothing to fix: PC health is " + f.Report.Total + " of 100.", "אין מה לתקן: בריאות המחשב היא " + f.Report.Total + " מתוך 100.")
                                     : H("PC health is " + f.Report.Total + " of 100. ", "בריאות המחשב היא " + f.Report.Total + " מתוך 100. ") + "\n" + string.Join("\n\n", open.Take(3).Select((x, i) => (i + 1) + ". " + Explain(x)));
            return r;
        }

        static HelpReply HealthWhy(HelpFacts f)
        {
            var r = new HelpReply { Found = true, Live = true, Score = 1, Coverage = 1, Page = "dashboard", Title = H("Why PC health is lower", "למה בריאות המחשב נמוכה יותר") };
            var h = f.HealthHistory ?? new List<Tuple<DateTime, int>>();
            string change = "";
            if (h.Count >= 2)
            {
                var last = h[h.Count - 1]; var prev = h.Take(h.Count - 1).LastOrDefault(x => x.Item1.Date < last.Item1.Date) ?? h[h.Count - 2];
                change = last.Item2 < prev.Item2 ? H("It went from " + prev.Item2 + " (" + DayWord(prev.Item1, f.Now) + ") to " + last.Item2 + ". ", "הוא ירד מ-" + prev.Item2 + " (" + DayWord(prev.Item1, f.Now) + ") ל-" + last.Item2 + ". ")
                                                 : H("It's " + last.Item2 + " now (" + prev.Item2 + " before). ", "הוא עכשיו " + last.Item2 + " (לפני כן " + prev.Item2 + "). ");
            }
            var open = Open(f);
            if (f.Report == null) r.Text = change + H("Open the Dashboard so PC health can check this PC; then I can say what lowered it.", "פתחו את לוח הבקרה כדי שבריאות המחשב תבדוק את המחשב; ואז אוכל לומר מה הוריד אותו.");
            else if (open.Count == 0) r.Text = change + H("Nothing is lowering it right now.", "שום דבר לא מוריד אותו כרגע.");
            else r.Text = change + H("What's lowering it most:", "מה מוריד אותו הכי הרבה:") + "\n" + string.Join("\n\n", open.Take(3).Select((x, i) => (i + 1) + ". " + Explain(x)));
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
                return Tuple.Create(H("PC health found " + (bad == 1 ? "1 thing that needs" : bad + " things that need") + " attention.", "בריאות המחשב מצאה " + (bad == 1 ? "דבר אחד" : bad + " דברים") + " שדורשים טיפול."),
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
                        foreach (var i in top) r.Refs.Add(new HelpRef("cleaner", N(i.Name), i.Name));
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

                case "goal": { long want = GoalBytes(low); return want > 0 ? Goal(want, f) : null; }
                case "trend": return Trend(f);
                case "grew": return GrewReply(f, low);
                case "health-explain": return HealthExplain(low, f, M(low, @"\bwhat(?:'s| is) wrong with my|\bexplain (?:my |the )?(?:pc )?health|מה לא בסדר|תסביר את"));
                case "health-why": return HealthWhy(f);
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
                        foreach (var a in apps.Take(5)) r.Refs.Add(new HelpRef("app", Cut(NameText.Plain(a.Name)), a.Name));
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
                        foreach (var x in on.Take(8)) r.Refs.Add(new HelpRef("startup", Cut(NameText.Plain(x.Name)), x.Name));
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
