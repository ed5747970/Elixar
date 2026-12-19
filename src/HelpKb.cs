// "Ask Elixar": answers questions about Elixar, and only about Elixar, from its own words - a list of common questions
// (English and Hebrew) and the built-in user guide. No network, no AI: it finds the closest written answer, or says it
// has none. HelpAi (HelpAi.cs) can add an answer from the user's own Ollama on this PC, only when they turn it on.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CDriveCleaner
{
    public class HelpEntry
    {
        public string Id = "", Q = "", A = "", QHe = "", AHe = "";
        public string Keys = "", KeysHe = "";   // extra words people use for it
        public string Page = "";                 // a tab to open (MainForm.GoToPage), or ""
        public string Guide = "";                // the user guide's section id, or ""
        public bool FromGuide;                   // a section of the user guide (English only)
    }

    // one thing an answer listed (a Cleaner item, a folder that grew, a program, a startup app, a folder path)
    public class HelpRef
    {
        public string Kind = "", Name = "", Id = "", Path = "";
        public HelpRef() { }
        public HelpRef(string kind, string name, string id = "", string path = "") { Kind = kind; Name = name ?? ""; Id = id ?? ""; Path = path ?? ""; }
    }

    public class HelpReply
    {
        public string Text = "", Title = "", Page = "", Guide = "";
        public bool Found, OffTopic, Greeting;
        public double Score, Coverage;
        public HelpEntry Entry;                                    // the answer given (null when none fits)
        public HelpEntry Runner; public double RunnerScore;        // the next best answer, and how well it fitted
        public string Fixed = "";                                  // misspelt words read as others: "\"unistal\" as \"uninstall\""
        public string Lead = "";                                   // said before the answer ("About ...: ")
        public List<HelpRef> Refs = new List<HelpRef>();          // the things this answer listed, for "is the first one safe?"
        public bool Live, Action, Clarify, Near, Learned;                   // from this PC's facts / asked to do something / a question back / read as a question almost like it
        public List<string> MorePages = new List<string>();        // more pages to open (the advisor's steps each have one)
        public List<HelpEntry> Related = new List<HelpEntry>();   // the next best, for "see also" and for the local AI's context
    }

    public static class HelpKb
    {
        public const int MaxQuestion = 500;

        static List<HelpEntry> entries;
        static readonly object gate = new object();

        public static List<HelpEntry> Entries
        {
            get
            {
                lock (gate)
                {
                    if (entries == null) { var l = Curated(); try { l.AddRange(GuideSections(Guide.Html())); } catch { } entries = l; }
                    return entries;
                }
            }
        }

        // the whole guide as plain text (lower case, one space between words): what the local AI's commands and links are checked against
        static string guidePlain;
        public static string GuidePlain
        {
            get
            {
                lock (gate)
                {
                    if (guidePlain == null)
                    {
                        string t = "";
                        try
                        {
                            string h = Guide.Html();
                            if (h.Length > 4 << 20) h = h.Substring(0, 4 << 20);
                            t = Regex.Replace(h, @"<[^>]{0,2000}>", " ", RegexOptions.None, TimeSpan.FromSeconds(2));
                            t = WebUtility.HtmlDecode(t);
                        }
                        catch { t = ""; }
                        // with Elixar's own written answers (in English and Hebrew): Hebrew AI answers are checked against those
                        try { t += " " + string.Join(" ", Entries.Where(e => !e.FromGuide).Select(e => e.A + " " + e.AHe)); } catch { }
                        try { guidePlain = HelpAi.Squash(t); } catch { guidePlain = ""; }   // then every command or address counts as not in the guide
                    }
                    return guidePlain;
                }
            }
        }

        // what someone typed, made safe to show and to match: no control characters, at most MaxQuestion characters
        public static string Clean(string q)
        {
            if (q == null) return "";
            var sb = new StringBuilder(Math.Min(q.Length, MaxQuestion));
            foreach (char c in q)
            {
                if (sb.Length >= MaxQuestion) break;
                if (char.IsControl(c)) { sb.Append(' '); continue; }
                if (c >= '\u202a' && c <= '\u202e' || c >= '\u2066' && c <= '\u2069') continue;   // direction overrides: never shown
                sb.Append(c);
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        // a word that says nothing by itself ("how", "the", "do"...)
        public static bool Stopword(string w) { return Stop.Contains(w ?? ""); }
        // a common word typed with a typo ("waht", "wich", "hav"): one letter away from one
        public static bool LikeStopword(string w)
        {
            w = w ?? "";
            if (Stop.Contains(w)) return true;
            if (w.Length < 3) return false;
            foreach (var x in Stop) if (x.Length >= 3 && x[0] == w[0] && Math.Abs(x.Length - w.Length) <= 1 && Distance(w, x, 1) <= 1) return true;
            return false;
        }

        // ---------- matching ----------

        static readonly HashSet<string> Stop = new HashSet<string>(StringComparer.Ordinal) {
            "a","an","the","is","are","was","be","to","of","in","on","for","and","or","it","its","i","me","my","you","your","do","does","did",
            "can","could","how","what","why","when","where","which","who","this","that","with","from","by","at","as","if","there","have","has",
            "will","would","should","please","elixar","about","get","use","using","any","some","so","not","no","yes","need","want","im","every","each","my","s","t","much","many","take","takes","pc","computer","what's","whats","ok","okay","also","just","really","almost","nearly","very","too","lot","lots","still","again","now","even","quite","up",
            "את","של","על","עם","זה","זו","מה","איך","למה","מתי","איפה","אני","אתה","יש","אין","או","גם","כל","לא","כן","אם","רוצה","צריך",
            "אפשר","אלקסר","אליקסר","שלי","האם","איזה","איזו","אילו","יכול","יכולה","לעשות","מחשב","המחשב","ממש","רק","הוא","היא","הם","לי","לך","מי","כמה","בבקשה","תודה" };

        // words that mean the same thing here, in both languages
        static readonly Dictionary<string, string> Same = new Dictionary<string, string>(StringComparer.Ordinal) {
            {"delete","clean"},{"remove","clean"},{"erase","clean"},{"wipe","clean"},{"cleanup","clean"},{"cleaning","clean"},{"cleaner","clean"},
            {"junk","clean"},{"clear","clean"},{"storage","space"},{"disk","space"},{"drive","space"},{"room","space"},{"full","space"},{"gb","space"},
            {"restore","undo"},{"recover","undo"},{"back","undo"},{"revert","undo"},{"program","app"},{"application","app"},{"software","app"},
            {"uninstall","uninstal"},{"uninstaller","uninstal"},{"update","updat"},{"upgrade","updat"},{"virus","antivirus"},{"defender","antivirus"},
            {"smartscreen","protected"},{"warning","protected"},{"mail","email"},{"gmail","email"},{"outlook","email"},{"schedule","automat"},
            {"weekly","automat"},{"automatic","automat"},{"automation","automat"},{"iphone","phone"},{"android","phone"},{"mobile","phone"},
            {"language","languag"},{"hebrew","languag"},{"english","languag"},{"theme","them"},{"dark","them"},{"light","them"},
            {"safe","safe"},{"dangerous","safe"},{"risk","safe"},{"secure","secur"},{"security","secur"},{"privacy","privat"},{"private","privat"},
            {"log","logs"},{"history","logs"},{"changes","logs"},{"shortcut","keyboard"},{"keys","keyboard"},{"hotkey","keyboard"},
            {"ollama","ai"},{"lmstudio","ai"},{"model","ai"},{"models","ai"},{"llm","ai"},
            {"boot","startup"},{"boots","startup"},{"slow","startup"},{"slowly","startup"},{"laggy","startup"},{"sluggish","startup"},{"lag","startup"},
            {"garbage","clean"},{"clutter","clean"},{"rubbish","clean"},{"trash","recycl"},{"bin","recycl"},{"pic","file"},{"pics","file"},
            {"video","file"},{"videos","file"},{"document","file"},{"documents","file"},{"uninstalling","uninstal"},{"getting","get"},
            {"תקוע","startup"},{"נתקע","startup"},{"איטיות","startup"},{"פח","recycl"},{"אשפה","recycl"},{"מסמכים","file"},{"סרטונים","file"},{"וידאו","file"},{"twice","duplicat"},{"same","duplicat"},
            {"identical","duplicat"},{"duplicate","duplicat"},{"duplicates","duplicat"},{"photo","file"},{"photos","file"},{"picture","file"},
            {"pictures","file"},{"collect","send"},{"collects","send"},{"share","send"},{"upload","send"},{"inbox","email"},{"mailbox","email"},
            {"איטי","startup"},{"איטית","startup"},{"כפולים","duplicat"},{"כפול","duplicat"},{"זהים","duplicat"},{"תמונות","file"},{"תמונה","file"},
            {"אוסף","send"},{"שולח","send"},{"שולחת","send"},{"week","automat"},{"daily","automat"},{"temporary","temp"},{"tmp","temp"},{"blocked","block"},{"blocking","block"},{"quarantine","block"},
            {"change","chang"},{"changed","chang"},{"modify","chang"},{"switch","chang"},{"files","file"},{"folder","file"},{"folders","file"},
            // Hebrew (after the prefix letters are taken off)
            {"מחק","clean"},{"מחיקה","clean"},{"למחוק","clean"},{"ניקוי","clean"},{"לנקות","clean"},{"נקה","clean"},{"זבל","clean"},
            {"מקום","space"},{"אחסון","space"},{"דיסק","space"},{"כונן","space"},{"מלא","space"},{"נפח","space"},
            {"שחזור","undo"},{"לשחזר","undo"},{"החזר","undo"},{"להחזיר","undo"},{"ביטול","undo"},
            {"תוכנה","app"},{"תוכנות","app"},{"אפליקציה","app"},{"אפליקציות","app"},{"יישום","app"},{"הסר","uninstal"},{"הסרה","uninstal"},{"להסיר","uninstal"},
            {"עדכון","updat"},{"עדכונים","updat"},{"לעדכן","updat"},{"וירוס","antivirus"},{"אנטיוירוס","antivirus"},
            {"מייל","email"},{"דואר","email"},{"אימייל","email"},{"תזמון","automat"},{"אוטומטי","automat"},{"שבועי","automat"},
            {"טלפון","phone"},{"אייפון","phone"},{"אנדרואיד","phone"},{"נייד","phone"},{"שפה","languag"},{"עברית","languag"},{"אנגלית","languag"},
            {"ערכה","them"},{"כהה","them"},{"בטוח","safe"},{"מסוכן","safe"},{"סיכון","safe"},{"אבטחה","secur"},{"פרטיות","privat"},
            {"מחקתי","clean"},{"נמחק","clean"},{"נמחקו","clean"},{"מוחק","clean"},{"מוחקים","clean"},{"מנקה","clean"},{"מנקים","clean"},
            {"מחזירים","undo"},{"מחזיר","undo"},{"החזרה","undo"},{"טעות","undo"},{"מסירים","uninstal"},{"מסיר","uninstal"},{"הסרת","uninstal"},
            {"משנים","chang"},{"לשנות","chang"},{"שינוי","chang"},{"משנה","chang"},{"חוסם","block"},{"חוסמת","block"},{"חסם","block"},
            {"קובץ","file"},{"קבצים","file"},{"תיקייה","file"},{"תיקיות","file"},{"זמניים","temp"},{"זמני","temp"},
            {"יומן","logs"},{"היסטוריה","logs"},{"שינויים","logs"},{"קיצור","keyboard"},{"מקלדת","keyboard"},{"בינה","ai"},{"מודל","ai"},{"מודלים","ai"} };

        static readonly Regex Word = new Regex(@"[\p{L}\p{N}]+", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));
        static readonly Regex Niqqud = new Regex(@"[\u0591-\u05C7]", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));

        // a word as it is matched: lower case, Hebrew without vowel marks and without one or two prefix letters
        // (ו ה ב ל מ ש כ), English without a plural or -ing/-ed ending, then the shared meaning if there is one
        public static string Stem(string w)
        {
            w = Niqqud.Replace(w.ToLowerInvariant(), "");
            string s;
            if (Same.TryGetValue(w, out s) || Canon.Contains(w)) return s ?? w;
            bool hebrew = w.Length > 0 && w[0] >= '\u05d0' && w[0] <= '\u05ea';
            if (hebrew)
            {
                for (int i = 0; i < 2 && w.Length > 3 && "והבלמשכ".IndexOf(w[0]) >= 0; i++)
                {
                    w = w.Substring(1);
                    if (Same.TryGetValue(w, out s)) return s;
                }
                return w;
            }
            string st = Suffixless(w);
            return SameStemmed.TryGetValue(st, out s) ? s : Canon.Contains(st) ? st : st;
        }

        // English endings off: changes, changed, changing and change are all "chang"
        static string Suffixless(string w)
        {
            if (w.Length > 5 && w.EndsWith("ing")) w = w.Substring(0, w.Length - 3);
            else if (w.Length > 4 && w.EndsWith("ed")) w = w.Substring(0, w.Length - 2);
            else if (w.Length > 4 && w.EndsWith("es")) w = w.Substring(0, w.Length - 2);
            else if (w.Length > 3 && w.EndsWith("s") && !w.EndsWith("ss")) w = w.Substring(0, w.Length - 1);
            if (w.Length > 4 && w.EndsWith("e")) w = w.Substring(0, w.Length - 1);
            return w;
        }

        // the shared meanings themselves, and the synonym list by stemmed word (so "deleted" finds "delete")
        static readonly HashSet<string> Canon = new HashSet<string>(Same.Values, StringComparer.Ordinal);
        static readonly Dictionary<string, string> SameStemmed = BuildStemmed();
        static Dictionary<string, string> BuildStemmed()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in Same) { string k = Suffixless(kv.Key); if (!d.ContainsKey(k)) d[k] = kv.Value; }
            return d;
        }

        public static List<string> Words(string text)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(text)) return l;
            try
            {
                foreach (Match m in Word.Matches(text))
                {
                    string raw = m.Value.ToLowerInvariant();
                    if (raw.Length < 2 || Stop.Contains(raw)) continue;
                    string st = Stem(raw);
                    if (st.Length < 2 || Stop.Contains(st)) continue;
                    l.Add(st);
                    if (l.Count >= 200) break;
                }
            }
            catch (RegexMatchTimeoutException) { }
            return l;
        }

        class Indexed { public HelpEntry E; public Dictionary<string, double> W = new Dictionary<string, double>(); }
        static List<Indexed> index;
        static Dictionary<string, double> idf;

        static void Build()
        {
            lock (gate)
            {
                if (index != null) return;
                var ix = new List<Indexed>();
                foreach (var e in Entries)
                {
                    var x = new Indexed { E = e };
                    Action<string, double> add = (t, wt) => { foreach (var w in Words(t)) { double o; x.W.TryGetValue(w, out o); if (wt > o) x.W[w] = wt; } };
                    add(e.A + " " + e.AHe, 1.0);
                    add(e.Q + " " + e.QHe, 2.0);
                    add(e.Keys + " " + e.KeysHe, 3.0);
                    ix.Add(x);
                }
                var df = new Dictionary<string, int>();
                foreach (var x in ix) foreach (var w in x.W.Keys) { int n; df.TryGetValue(w, out n); df[w] = n + 1; }
                var d = new Dictionary<string, double>();
                foreach (var kv in df) d[kv.Key] = Math.Log(1.0 + ix.Count / (double)kv.Value);
                // each stem as a word people read ("uninstal" -> "uninstall"), for "I read ... as ..."
                var shown = new Dictionary<string, string>();
                foreach (var e in Entries.Where(x => !x.FromGuide))
                    foreach (var t in Regex.Split((e.Q + " " + e.A + " " + e.QHe + " " + e.AHe + " " + e.Keys + " " + e.KeysHe).ToLowerInvariant(), @"[^\p{L}\p{N}']+", RegexOptions.None, TimeSpan.FromSeconds(2)))
                    {
                        if (t.Length < 3) continue;
                        var ws = Words(t); if (ws.Count != 1) continue;
                        // the word itself before a synonym ("duplicate", not "same"); then the shortest
                        string o; bool own = t.StartsWith(ws[0], StringComparison.Ordinal);
                        if (!shown.TryGetValue(ws[0], out o)) { shown[ws[0]] = t; continue; }
                        bool oOwn = o.StartsWith(ws[0], StringComparison.Ordinal);
                        if (own && !oOwn || own == oOwn && t.Length < o.Length) shown[ws[0]] = t;
                    }
                display = shown;
                idf = d; index = ix;
            }
        }
        static Dictionary<string, string> display;

        public const double Enough = 0.34;   // below this, no written answer fits well enough to give

        // the best answer for a question; Hebrew text when hebrew and the answer has it
        public static HelpReply Answer(string question, bool hebrew)
        {
            var r = new HelpReply();
            string q = Clean(question);
            if (q.Length == 0) { r.Text = hebrew ? "כתבו שאלה על Elixar." : "Type a question about Elixar."; return r; }
            if (IsGreeting(q))
            {
                r.Greeting = true; r.Found = true;
                r.Text = hebrew ? "שלום! אפשר לשאול אותי כל דבר על Elixar: איך לפנות מקום, מה בטוח לנקות, איך לשחזר קבצים ועוד."
                                : "Hi! Ask me anything about Elixar: how to free space, what's safe to clean, how to get files back and more.";
                return r;
            }
            Build();
            var words = Words(q).Distinct().ToList();
            words = Spell(words, q, r);
            bool self = Regex.IsMatch(q, @"elixar|אליקסר|אלקסר", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200));
            if (words.Count == 0 && self) return Give(r, Entries.First(e => e.Id == "what"), hebrew, 1.0, 1.0, new List<HelpEntry>());
            if (words.Count == 0) { r.OffTopic = true; r.Text = OffTopicText(hebrew); return r; }
            double total = words.Sum(w => Idf(w));
            var scored = new List<KeyValuePair<Indexed, double>>();
            var covered = new Dictionary<Indexed, double>();
            foreach (var x in index)
            {
                double s = 0; int hit = 0;
                foreach (var w in words) { double wt; if (x.W.TryGetValue(w, out wt)) { s += wt * Idf(w); hit++; } }
                if (s <= 0) continue;
                double score = s / (3.0 * total);           // 1.0: every word of the question is one of its key words
                if (x.E.FromGuide) score *= 0.85;           // the written answers come first when both fit
                if (self && x.W.ContainsKey(SelfWord)) score += 0.08;   // "Elixar" named: its answers about Elixar itself, by a little
                scored.Add(new KeyValuePair<Indexed, double>(x, score));
                covered[x] = hit / (double)words.Count;
            }
            // best first; equal scores keep the written answers' order (List.Sort isn't stable, and .NET and Mono broke ties
            // differently: "is it safe?" got a different answer on Windows)
            scored = scored.OrderByDescending(s => s.Value).ToList();
            // an answer must cover most of the question: "what's the weather tomorrow" shares one word with the Weather app
            // and is still not a question about Elixar
            double cover = scored.Count == 0 ? 0 : covered[scored[0].Key];
            r.Coverage = cover;
            // a short question whose every word fits one answer is answered even with a lower score ("my disk is almost full")
            bool fits = scored.Count > 0 && (scored[0].Value >= Enough && cover >= MinCover(words.Count) || cover >= 0.99 && scored[0].Value >= 0.22);
            if (!fits)
            {
                r.OffTopic = scored.Count == 0 || scored[0].Value < Enough / 2 || cover <= 0.5;
                r.Text = r.OffTopic ? OffTopicText(hebrew) : (hebrew ? "אין לי תשובה כתובה בדיוק לזה." : "I don't have a written answer for exactly that.");
                r.Score = scored.Count > 0 ? scored[0].Value : 0;
                // not about Elixar: nothing is suggested (a word in common isn't a reason to offer an answer)
                r.Related = r.OffTopic ? new List<HelpEntry>() : scored.Take(3).Select(s => s.Key.E).ToList();
                return r;
            }
            var next = scored.Skip(1).FirstOrDefault(s => s.Key.E != scored[0].Key.E);
            if (next.Key != null) { r.Runner = next.Key.E; r.RunnerScore = next.Value; }
            return Give(r, scored[0].Key.E, hebrew, scored[0].Value, cover, scored.Skip(1).Where(s => s.Value >= Enough / 2).Take(3).Select(s => s.Key.E).ToList());
        }

        // ---------- misspellings ----------
        // A word none of the answers use, one or two letters away from one they do ("unistal", "dupliates", "שחזרו"): read as
        // that word. Only words of 4 letters or more, starting with the same letter, and the closest (then the most common) wins.
        static List<string> Spell(List<string> words, string q, HelpReply r)
        {
            if (idf == null) return words;
            var fixedWords = new List<string>(); var said = new List<string>();
            foreach (var w in words)
            {
                if (w.Length < 4 || idf.ContainsKey(w) || w.Any(char.IsDigit)) { fixedWords.Add(w); continue; }
                int limit = w.Length >= 7 ? 2 : 1;
                string best = null; int bestD = limit + 1; double bestIdf = double.MaxValue;
                foreach (var kv in idf)
                {
                    string v = kv.Key;
                    if (v.Length < 3 || v[0] != w[0] || Math.Abs(v.Length - w.Length) > limit) continue;
                    int d = Distance(w, v, limit);
                    if (d < bestD || d == bestD && kv.Value < bestIdf) { best = v; bestD = d; bestIdf = kv.Value; }
                }
                if (best != null && bestD <= limit)
                {
                    fixedWords.Add(best);
                    string as_; if (display == null || !display.TryGetValue(best, out as_)) as_ = best;
                    said.Add("\u201c" + Shown(w, q) + "\u201d " + (Regex.IsMatch(q, @"\p{IsHebrew}", RegexOptions.None, TimeSpan.FromMilliseconds(200)) ? "\u05db" : "as ") + "\u201c" + as_ + "\u201d");
                }
                else fixedWords.Add(w);
            }
            if (said.Count > 0) r.Fixed = string.Join(", ", said.Take(3));
            return fixedWords.Distinct().ToList();
        }

        // the word as it was typed, for "I read ..." (the stem when it can't be found)
        static string Shown(string stem, string q)
        {
            foreach (var t in Regex.Split(q.ToLowerInvariant(), @"[^\p{L}\p{N}']+", RegexOptions.None, TimeSpan.FromMilliseconds(200)))
                if (t.Length > 0 && Words(t).Contains(stem)) return t;
            return stem;
        }

        // Damerau-Levenshtein (a swap of two letters counts once), giving up past max
        public static int Distance(string a, string b, int max)
        {
            int n = a.Length, m = b.Length;
            if (Math.Abs(n - m) > max) return max + 1;
            var d = new int[n + 1, m + 1];
            for (int i = 0; i <= n; i++) d[i, 0] = i;
            for (int j = 0; j <= m; j++) d[0, j] = j;
            for (int i = 1; i <= n; i++)
            {
                int rowMin = int.MaxValue;
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    int v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) v = Math.Min(v, d[i - 2, j - 2] + 1);
                    d[i, j] = v; if (v < rowMin) rowMin = v;
                }
                if (rowMin > max) return max + 1;
            }
            return d[n, m];
        }

        public const string SelfWord = "selfelixar";   // in Keys: an answer about Elixar itself (its updates, its safety...)

        static HelpReply Give(HelpReply r, HelpEntry best, bool hebrew, double score, double cover, List<HelpEntry> related)
        {
            r.Found = true; r.Score = score; r.Coverage = cover; r.Entry = best;
            r.Title = hebrew && best.QHe.Length > 0 ? best.QHe : best.Q;
            r.Text = hebrew && best.AHe.Length > 0 ? best.AHe : best.A;
            r.Page = best.Page; r.Guide = best.Guide;
            r.Related = related;
            return r;
        }

        // a word Elixar's answers never use counts more against a match than a common one: it's what the question is about
        static double Idf(string w) { double d; return idf != null && idf.TryGetValue(w, out d) ? d : 1.5 * Math.Log(1.0 + (index == null ? 1 : index.Count)); }

        // the share of the question's words the best answer must have: all of one or two, most of more
        static double MinCover(int words) { return words <= 2 ? 0.99 : words <= 4 ? 0.6 : 0.5; }

        static bool IsGreeting(string q)
        {
            string t = q.ToLowerInvariant().Trim(' ', '!', '.', '?', ',');
            return new[] { "hi", "hello", "hey", "thanks", "thank you", "שלום", "היי", "הי", "תודה", "תודה רבה", "בוקר טוב", "ערב טוב" }.Contains(t);
        }

        public static string OffTopicText(bool hebrew)
        {
            return hebrew ? "אני עונה רק על שאלות על Elixar ועל איך להשתמש בו. נסו למשל: \"איך מפנים מקום בכונן C?\""
                          : "I can only answer questions about Elixar and how to use it. Try, for example: \"How do I free up space on C:?\"";
        }

        // the questions people ask most, shown when the chat opens (each one is exactly a written answer's own question)
        public static readonly string[] StarterIds = { "free-space", "space-map", "safe", "undo", "startup", "privacy" };

        // every written answer, by topic: the "Questions" menu
        public static readonly string[][] Topics = {
            new[] { "Free up space", "פינוי מקום", "free-space", "space-map", "safe", "windows-old", "duplicates", "ai-models" },
            new[] { "Undo and safety", "ביטול ובטיחות", "undo", "restore-point", "logs", "security", "privacy", "verify", "antivirus", "smartscreen" },
            new[] { "Apps and startup", "אפליקציות והפעלה", "uninstall", "builtin-apps", "app-updates", "startup" },
            new[] { "Automation, phone and email", "אוטומציה, טלפון ומייל", "automation", "health", "phone", "email" },
            new[] { "Settings and updates", "הגדרות ועדכונים", "language", "updates", "pin", "keyboard", "install" },
            new[] { "About Elixar", "על Elixar", "what", "editions", "policy", "ai-chat" } };

        public static string[] Suggestions(bool hebrew) { return StarterIds.Select(id => QuestionOf(id, hebrew)).Where(q => q != null).ToArray(); }

        public static string QuestionOf(string id, bool hebrew)
        {
            var e = Entries.FirstOrDefault(x => x.Id == id && !x.FromGuide);
            return e == null ? null : hebrew && e.QHe.Length > 0 ? e.QHe : e.Q;
        }

        // ---------- the user guide's sections ----------

        static readonly Regex H2 = new Regex(@"<h2 id=""([A-Za-z0-9_-]{1,40})"">(.*?)</h2>", RegexOptions.Singleline, TimeSpan.FromSeconds(2));
        static readonly Regex Tag = new Regex(@"<[^>]{0,2000}>", RegexOptions.Singleline, TimeSpan.FromSeconds(2));
        static readonly Regex Space = new Regex(@"\s+", RegexOptions.None, TimeSpan.FromSeconds(2));

        // each <h2> section of the guide as one entry (its text is the answer, its first ~900 characters shown);
        // the version history is left out: it would answer everything a little
        public static List<HelpEntry> GuideSections(string html)
        {
            var l = new List<HelpEntry>();
            if (string.IsNullOrEmpty(html) || html.Length > 4 * 1024 * 1024) return l;
            var ms = H2.Matches(html).Cast<Match>().ToList();
            for (int i = 0; i < ms.Count && l.Count < 80; i++)
            {
                string id = ms[i].Groups[1].Value;
                if (id == "history") continue;
                int start = ms[i].Index + ms[i].Length, end = i + 1 < ms.Count ? ms[i + 1].Index : html.Length;
                string body = html.Substring(start, Math.Min(end - start, 200000));
                string text = Space.Replace(WebUtility.HtmlDecode(Tag.Replace(body, " ")), " ").Trim();
                string title = Space.Replace(WebUtility.HtmlDecode(Tag.Replace(ms[i].Groups[2].Value, " ")), " ").Trim();
                if (text.Length == 0) continue;
                l.Add(new HelpEntry { Id = "guide-" + id, Q = title, A = Shorten(text, 900), Keys = title, Guide = id, FromGuide = true, Page = PageForGuide(id) });
            }
            return l;
        }

        static string Shorten(string t, int max)
        {
            if (t.Length <= max) return t;
            int cut = t.LastIndexOf(". ", max, StringComparison.Ordinal);
            return (cut > max / 2 ? t.Substring(0, cut + 1) : t.Substring(0, max)) + " ...";
        }

        static string PageForGuide(string id)
        {
            switch (id)
            {
                case "dashboard": return "dashboard";
                case "cleaner": return "cleaner";
                case "apps": return "apps";
                case "tools": return "tools";
                case "phone": return "phone";
                case "automation": return "automation";
                case "settings": return "settings";
                case "logs": return "logs";
                case "policy": return "policy";
                case "email": case "emailclean": return "email";
                default: return "";
            }
        }

        // ---------- the written answers ----------

        static HelpEntry E(string id, string page, string guide, string keys, string keysHe, string q, string a, string qHe, string aHe)
        {
            return new HelpEntry { Id = id, Page = page, Guide = guide, Keys = keys, KeysHe = keysHe, Q = q, A = a, QHe = qHe, AHe = aHe };
        }

        static List<HelpEntry> Curated()
        {
            return new List<HelpEntry> {
E("free-space", "cleaner", "cleaner", "free space full drive low space make room gb", "לפנות מקום כונן מלא חסר מקום",
  "How do I free up space on C:?",
  "Start on the Dashboard to see what fills C:. Then open the Cleaner, click a row to read exactly what it removes, tick what you want and click \"Clean selected\". \"Free space for me...\" asks how many GB you want back and ticks the safest items that reach it. Nothing is deleted before you confirm, and a restore point is made first.",
  "איך מפנים מקום בכונן C?",
  "התחילו בלוח הבקרה (Dashboard) כדי לראות מה ממלא את C:. אחר כך פתחו את המנקה (Cleaner), לחצו על שורה כדי לקרוא בדיוק מה היא מוחקת, סמנו את מה שתרצו ולחצו \"נקה את המסומנים\". \"פנה לי מקום...\" שואל כמה GB תרצו לפנות ומסמן את הפריטים הבטוחים ביותר שמגיעים לזה. שום דבר לא נמחק לפני שתאשרו, ונקודת שחזור נוצרת קודם."),
E("safe", "cleaner", "cleaner", "safe dangerous risk groups caution review ticked temp temporary cache", "בטוח מסוכן קבוצות זהירות סקירה",
  "What is safe to clean?",
  "The Cleaner sorts every item into four groups. Safe items (temporary files, caches that rebuild themselves) are ticked for you. Review items (like the Recycle Bin or old installers) are never ticked for you: look first. Caution items (like the previous Windows installation) are never ticked, and Privacy items never by \"Free space for me\". Click any row to read what it removes and what you lose.",
  "מה בטוח לנקות?",
  "המנקה מחלק כל פריט לארבע קבוצות. פריטים בטוחים (Safe: קבצים זמניים ומטמונים שנבנים מחדש) מסומנים בשבילכם. פריטים לסקירה (Review: כמו סל המיחזור או מתקינים ישנים) אף פעם לא מסומנים בשבילכם: בדקו קודם. פריטי זהירות (Caution: כמו התקנת Windows הקודמת) אף פעם לא מסומנים, ופריטי פרטיות (Privacy) אף פעם לא דרך \"פנה לי מקום\". לחצו על שורה כדי לקרוא מה היא מוחקת ומה מאבדים."),
E("undo", "tools", "tools", "undo get back deleted files restore put back recover mistake", "להחזיר קבצים שנמחקו שחזור טעות",
  "How do I get deleted files back?",
  "Most things Elixar removes go to Undo first. Open Tools > Undo, pick the clean (use Find to search), and click \"Put back\". Anything Elixar changed is also in Logs, where \"Undo this change\" reverses it. Things removed by Windows' own tools (like Disk Cleanup for the previous Windows installation) can't be put back; the Cleaner says so before you clean them.",
  "איך מחזירים קבצים שנמחקו?",
  "רוב מה ש-Elixar מסיר עובר קודם ל-Undo. פתחו את כלים (Tools) > Undo, בחרו את הניקוי (אפשר לחפש עם Find) ולחצו \"החזר\". כל שינוי ש-Elixar עשה מופיע גם ביומן (Logs), ושם \"בטל את השינוי\" מחזיר אותו. מה שהוסר בכלים של Windows עצמה (כמו ניקוי הדיסק להתקנת Windows הקודמת) אי אפשר להחזיר; המנקה אומר זאת לפני הניקוי."),
E("restore-point", "", "cleaner", "restore point system restore before clean", "נקודת שחזור מערכת",
  "Does Elixar make a restore point?",
  "Yes. Before a clean, an app removal or a change to Windows, Elixar makes a Windows restore point first. Tools also lists restore points and has a button for Windows' own recovery options.",
  "האם Elixar יוצר נקודת שחזור?",
  "כן. לפני ניקוי, הסרת אפליקציה או שינוי ב-Windows, Elixar יוצר קודם נקודת שחזור של Windows. בכלים (Tools) יש גם רשימה של נקודות השחזור וכפתור לאפשרויות השחזור של Windows."),
E("uninstall", "apps", "apps", "uninstall unused programs apps last used size", "להסיר תוכנות לא בשימוש",
  "How do I uninstall programs I don't use?",
  "Open Apps. It lists every installed program with its size and when it was last used; orange means no use in 90 days. Click a column to sort, pick a program and click \"Uninstall...\". It runs the program's own uninstaller, the same one Windows uses. Afterwards Elixar can look for leftovers.",
  "איך מסירים תוכנות שלא משתמשים בהן?",
  "פתחו את אפליקציות (Apps). שם רשומה כל תוכנה מותקנת עם הגודל שלה ומתי השתמשו בה לאחרונה; כתום אומר שלא היה שימוש 90 יום. לחצו על עמודה כדי למיין, בחרו תוכנה ולחצו \"הסר...\". זה מפעיל את מסיר ההתקנה של התוכנה עצמה, אותו אחד ש-Windows משתמש בו. אחר כך Elixar יכול לחפש שאריות."),
E("builtin-apps", "apps", "apps", "copilot xbox news weather built-in store apps bloatware preinstalled", "קופיילוט אקס בוקס אפליקציות מובנות",
  "Can I remove Copilot, Xbox and other built-in apps?",
  "Yes, in Apps > Built-in and Store apps. Optional apps (Copilot, News, Weather, Tips, Solitaire...) are safe to remove; \"Your decision\" apps say what you lose; \"Keep\" apps (Microsoft Store, Windows Security...) can never be ticked. Nothing is ticked for you, a restore point is made first, and removed apps can be reinstalled from the Microsoft Store.",
  "אפשר להסיר את Copilot, Xbox ואפליקציות מובנות אחרות?",
  "כן, באפליקציות (Apps) > אפליקציות מובנות ומהחנות. אפליקציות \"רשות\" (Copilot, News, Weather, Tips, Solitaire...) בטוחות להסרה; ליד \"ההחלטה שלך\" כתוב מה מאבדים; אפליקציות \"השאר\" (Microsoft Store, Windows Security...) אי אפשר לסמן. שום דבר לא מסומן בשבילכם, נקודת שחזור נוצרת קודם, ואפשר להתקין מחדש מ-Microsoft Store."),
E("app-updates", "apps", "apps", "update apps winget newer version", "לעדכן אפליקציות גרסה חדשה",
  "Can Elixar update my apps?",
  "Yes. Apps > Updates lists apps with a newer version, using Windows' own package manager (winget). \"Update selected\" or \"Update all\" runs each app's own installer quietly; close the apps first. Each update is written in Logs.",
  "האם Elixar יכול לעדכן את האפליקציות שלי?",
  "כן. אפליקציות (Apps) > עדכונים מציג אפליקציות שיש להן גרסה חדשה, דרך מנהל החבילות של Windows עצמה (winget). \"עדכן את המסומנים\" או \"עדכן הכול\" מריצים בשקט את המתקין של כל אפליקציה; סגרו את האפליקציות קודם. כל עדכון נכתב ביומן (Logs)."),
E("startup", "tools", "tools", "startup slow boot programs start with windows faster quicker speed", "הפעלה איטית תוכנות שעולות עם Windows מהר יותר מהירות",
  "How do I stop programs from starting with Windows?",
  "Open Tools > Startup. It lists everything that starts with Windows; switch off what you don't need. Each switch is written in Logs and can be turned back on there or in the same list.",
  "איך מונעים מתוכנות לעלות עם Windows?",
  "פתחו את כלים (Tools) > הפעלה (Startup). שם רשום כל מה שעולה עם Windows; כבו את מה שלא צריך. כל שינוי נכתב ביומן (Logs) ואפשר להחזיר אותו שם או באותה רשימה."),
E("duplicates", "tools", "tools", "duplicates same files copies twice", "קבצים כפולים עותקים",
  "How do I find duplicate files?",
  "Open Tools > Duplicates and choose the folders to search. Elixar finds files that are exactly the same and lets you keep one; the others go to Undo, so you can put them back.",
  "איך מוצאים קבצים כפולים?",
  "פתחו את כלים (Tools) > כפולים (Duplicates) ובחרו תיקיות לחיפוש. Elixar מוצא קבצים זהים לגמרי ונותן לשמור אחד; האחרים עוברים ל-Undo, כך שאפשר להחזיר אותם."),
E("space-map", "tools", "tools", "space map biggest folders what fills big files largest", "מפת מקום תיקיות גדולות קבצים גדולים מה ממלא",
  "How do I see what takes the most space?",
  "The Dashboard shows what fills C:, from Critical to Safe, with the biggest files and folders. Tools > Space map draws the drive as a circle you can click into. Right-click a location, a big file or a folder and choose \"Is this safe to delete?\" for a plain answer.",
  "איך רואים מה תופס הכי הרבה מקום?",
  "לוח הבקרה (Dashboard) מראה מה ממלא את C:, מקריטי עד בטוח, עם הקבצים והתיקיות הגדולים ביותר. כלים (Tools) > מפת מקום מציירת את הכונן כעיגול שאפשר להיכנס לתוכו. לחצו לחיצה ימנית על מיקום, קובץ גדול או תיקייה ובחרו \"האם בטוח למחוק?\" לתשובה פשוטה."),
E("windows-old", "cleaner", "cleaner", "windows.old previous windows installation upgrade leftovers", "התקנת windows קודמת שאריות שדרוג",
  "Can I delete Windows.old (the previous Windows installation)?",
  "Yes, if you don't want to go back to the previous Windows version. It's in the Cleaner's Caution group, often 15-30 GB, and is removed with Windows' own Disk Cleanup. After that you can't roll back the Windows upgrade, and it can't be undone.",
  "אפשר למחוק את Windows.old (התקנת Windows הקודמת)?",
  "כן, אם לא תרצו לחזור לגרסת Windows הקודמת. זה בקבוצת הזהירות (Caution) במנקה, לרוב 15-30 GB, ונמחק בכלי ניקוי הדיסק של Windows עצמה. אחר כך אי אפשר לחזור לגרסה הקודמת, ואי אפשר לבטל את זה."),
E("ai-models", "tools", "tools", "ai models ollama lm studio hugging face gguf", "מודלים בינה מלאכותית",
  "How do I remove AI models (Ollama, LM Studio, Hugging Face)?",
  "Tools > System space has \"Local AI models\": it lists the models of Ollama, LM Studio and Hugging Face with their size, shows copies of the same model, and \"Move ticked to Undo\" removes them (close Ollama and LM Studio first). It also warns when your Ollama version is old.",
  "איך מסירים מודלים של בינה מלאכותית (Ollama, LM Studio, Hugging Face)?",
  "בכלים (Tools) > מקום של המערכת יש \"מודלים מקומיים של AI\": שם רשומים המודלים של Ollama, LM Studio ו-Hugging Face עם הגודל שלהם, עותקים של אותו מודל מסומנים, ו\"העבר את המסומנים ל-Undo\" מסיר אותם (סגרו קודם את Ollama ו-LM Studio). שם גם מופיעה אזהרה כשגרסת Ollama ישנה."),
E("phone", "phone", "phone", "phone android iphone usb clean photos videos", "טלפון אנדרואיד אייפון תמונות סרטונים",
  "Can Elixar clean my phone?",
  "Yes. The Phone tab cleans an Android phone over a USB cable (turn on USB debugging once) and moves big photos and videos off an iPhone (install \"Apple Devices\" from the Microsoft Store, then tap Trust). Copies go to a \"Phone backup\" folder on this PC before anything is deleted from the phone.",
  "האם Elixar יכול לנקות את הטלפון שלי?",
  "כן. הלשונית טלפון (Phone) מנקה טלפון אנדרואיד בכבל USB (מפעילים פעם אחת USB debugging) ומעבירה תמונות וסרטונים גדולים מאייפון (מתקינים את \"Apple Devices\" מ-Microsoft Store ומאשרים \"סמוך\"). העותקים נשמרים בתיקיית \"Phone backup\" במחשב לפני שמשהו נמחק מהטלפון."),
E("automation", "automation", "automation", "automatic weekly clean low space alert schedule", "ניקוי אוטומטי שבועי התראה על מקום",
  "Can Elixar clean automatically?",
  "Yes, in Automation. The low-space alert warns you when C: drops under your limit (15% at first). The weekly auto-clean cleans only Safe items. They run through Windows Task Scheduler even when Elixar is closed; when they run is set in Policy manager > Schedule.",
  "האם Elixar יכול לנקות אוטומטית?",
  "כן, באוטומציה (Automation). התראת המקום מזהירה כש-C: יורד מתחת לגבול שבחרתם (15% בהתחלה). הניקוי השבועי האוטומטי מנקה רק פריטים בטוחים. הם רצים דרך מתזמן המשימות של Windows גם כש-Elixar סגור; מתי הם רצים נקבע במנהל המדיניות > לוח זמנים."),
E("logs", "logs", "logs", "logs what changed history list of changes", "יומן מה השתנה רשימת שינויים",
  "How do I see what Elixar changed?",
  "Open Logs. It lists every change Elixar made to this PC, newest first and grouped by day, in plain words. Click a line for when, where, the value before and after, and how to undo it. Commands that only read are not listed.",
  "איך רואים מה Elixar שינה?",
  "פתחו את היומן (Logs). שם רשום כל שינוי ש-Elixar עשה במחשב, מהחדש לישן ולפי ימים, במילים פשוטות. לחצו על שורה כדי לראות מתי, איפה, הערך לפני ואחרי ואיך לבטל. פקודות שרק קוראות לא רשומות."),
E("language", "settings", "settings", "language hebrew english theme dark mode light look", "שפה עברית אנגלית ערכת נושא מצב כהה",
  "How do I change the language or the theme?",
  "Open Settings, pick English or Hebrew and a theme (follow Windows, light or dark), then click \"Apply and restart Elixar\". Hebrew is laid out right to left on every screen.",
  "איך משנים שפה או ערכת נושא?",
  "פתחו את ההגדרות (Settings), בחרו אנגלית או עברית וערכת נושא (לפי Windows, בהיר או כהה), ולחצו \"החל והפעל מחדש את Elixar\". העברית מוצגת מימין לשמאל בכל המסכים."),
E("updates", "settings", "settings", "selfelixar update elixar new version check for updates", "לעדכן את elixar גרסה חדשה",
  "How do I update Elixar?",
  "In Settings, click \"Check for updates\" (a link also appears in the footer when one is ready). Elixar installs only an update signed with its maker's key and of the same edition, so a changed file is refused.",
  "איך מעדכנים את Elixar?",
  "בהגדרות (Settings) לחצו \"בדוק עדכונים\" (קישור מופיע גם בתחתית החלון כשיש עדכון). Elixar מתקין רק עדכון שנחתם במפתח של היוצר ומאותה מהדורה, כך שקובץ ששונה נדחה."),
E("smartscreen", "", "trouble", "windows protected your pc smartscreen warning unknown publisher run anyway", "windows הגן על המחשב אזהרה מפרסם לא ידוע",
  "Windows says \"Windows protected your PC\". Is that OK?",
  "Yes. Elixar isn't code-signed yet, so Windows doesn't know it. Click \"More info\", then \"Run anyway\". If you want to be sure, check that the file's SHA-256 matches SHA256.txt from the GitHub release, or click \"Verify this copy\" in Elixar's footer.",
  "Windows אומר \"Windows הגן על המחשב שלך\". זה בסדר?",
  "כן. Elixar עדיין לא חתום בחתימת קוד, ולכן Windows לא מכיר אותו. לחצו \"מידע נוסף\" ואז \"הפעל בכל זאת\". כדי להיות בטוחים, בדקו שה-SHA-256 של הקובץ תואם ל-SHA256.txt ממהדורת GitHub, או לחצו \"אמת את העותק הזה\" בתחתית החלון של Elixar."),
E("antivirus", "", "trouble", "antivirus blocks false positive trojan defender quarantined", "אנטיוירוס חוסם התראת שווא סוס טרויאני",
  "My antivirus blocks Elixar. What do I do?",
  "It's a false alarm: Elixar cleans files and makes restore points, which antivirus programs watch for. Check that the file's SHA-256 matches SHA256.txt from the GitHub release, then report it as a false positive to your antivirus maker (they usually clear it in 1-3 days). Until then you can allow that one file. Never turn the antivirus off for it.",
  "האנטיוירוס חוסם את Elixar. מה עושים?",
  "זו התראת שווא: Elixar מנקה קבצים ויוצר נקודות שחזור, ותוכנות אנטיוירוס עוקבות אחרי זה. בדקו שה-SHA-256 של הקובץ תואם ל-SHA256.txt ממהדורת GitHub, ודווחו עליו כהתראת שווא ליצרן האנטיוירוס (בדרך כלל זה מתוקן תוך 1-3 ימים). עד אז אפשר לאשר את הקובץ הזה בלבד. לעולם אל תכבו את האנטיוירוס בשבילו."),
E("verify", "", "start", "selfelixar verify sha256 checksum genuine real copy fake", "לאמת עותק מקורי חתימה",
  "How do I check that my copy of Elixar is genuine?",
  "Click \"Verify this copy\" in the footer: it shows Elixar's SHA-256 fingerprint to compare with SHA256.txt from the GitHub release, and the state of its protected copy and Undo folder.",
  "איך בודקים שהעותק של Elixar מקורי?",
  "לחצו \"אמת את העותק הזה\" בתחתית החלון: מוצג טביעת האצבע SHA-256 של Elixar להשוואה עם SHA256.txt ממהדורת GitHub, ומצב העותק המוגן ותיקיית ה-Undo."),
E("privacy", "", "security", "selfelixar send data telemetry internet connect online tracking spy", "שולח מידע טלמטריה אינטרנט מעקב",
  "Does Elixar send my data anywhere?",
  "No. Elixar has no telemetry. It connects only when you use something that needs it: checking for updates (GitHub), your email account if you connect one (it asks first), Google's Android tools when you download them, and your own local AI on this PC if you turn that on here. This chat answers from Elixar's own guide and sends nothing.",
  "האם Elixar שולח את המידע שלי לאנשהו?",
  "לא. ל-Elixar אין טלמטריה. הוא מתחבר רק כשמשתמשים במשהו שצריך את זה: בדיקת עדכונים (GitHub), חשבון המייל שלכם אם חיברתם (הוא שואל קודם), כלי האנדרואיד של Google כשמורידים אותם, וה-AI המקומי במחשב הזה אם הפעלתם אותו כאן. הצ'אט הזה עונה מהמדריך של Elixar עצמו ולא שולח כלום."),
E("security", "", "security", "selfelixar is elixar safe secure administrator admin rights trust", "האם elixar בטוח הרשאות מנהל",
  "Is Elixar safe? Why does it need administrator rights?",
  "It needs administrator rights to clean Windows' own folders. Because of that it guards against other programs misusing it: every file is checked for its real location while held open before it is deleted, links are never followed, Windows' main folders and your main folders are never deleted, and Windows tools are always started by their full path. Its schedules run from a copy only administrators can change.",
  "האם Elixar בטוח? למה הוא צריך הרשאות מנהל?",
  "הוא צריך הרשאות מנהל כדי לנקות את התיקיות של Windows עצמה. לכן הוא מגן מפני תוכנות אחרות שינסו לנצל אותו: כל קובץ נבדק במיקום האמיתי שלו כשהוא פתוח לפני מחיקה, קישורים אף פעם לא נעקבים, התיקיות הראשיות של Windows ושלכם אף פעם לא נמחקות, וכלי Windows תמיד מופעלים לפי הנתיב המלא. המשימות המתוזמנות רצות מעותק שרק מנהלים יכולים לשנות."),
E("pin", "settings", "settings", "pin lock password protect who can open", "קוד pin נעילה סיסמה",
  "Can I lock Elixar with a PIN?",
  "Yes. Elixar can ask for a PIN (4, 6 or 8 digits) or a password every time it opens. Turn it on or off in Settings > Security and protection (\"Secure your data with a PIN or password\"). When you set it, Elixar shows a recovery code once: keep it, it's the only way to remove a forgotten PIN. After 5 wrong tries you wait, longer each time.",
  "אפשר לנעול את Elixar בקוד PIN?",
  "כן. Elixar יכול לבקש קוד PIN (4, 6 או 8 ספרות) או סיסמה בכל פעם שהוא נפתח. מפעילים או מכבים זאת בהגדרות (Settings) > אבטחה והגנה (\"אבטח את הנתונים שלך עם PIN או סיסמה\"). כשקובעים את הקוד, Elixar מציג פעם אחת קוד שחזור: שמרו אותו, זו הדרך היחידה להסיר PIN שנשכח. אחרי 5 ניסיונות שגויים מחכים, וכל פעם יותר זמן."),
E("email", "email", "email", "email account reports connect gmail outlook clean mailbox", "חשבון מייל דוחות לחבר תיבת דואר",
  "What does connecting my email do?",
  "With an email account connected (Settings > Email account), Elixar can send you reports and alerts by email. Email cleaning in the Email tab is optional and off until you turn it on: Elixar explains first what it will and won't do and asks you, then moves only the emails you pick (like old promotions, spam and emails over 10 MB older than a year) to the trash. Starred, flagged and important emails are never included, and it reads only senders, dates and sizes.",
  "מה עושה חיבור חשבון המייל?",
  "כשחשבון מייל מחובר (הגדרות > חשבון מייל), Elixar יכול לשלוח לכם דוחות והתראות במייל. ניקוי המייל בלשונית מייל (Email) הוא רשות וכבוי עד שתפעילו אותו: Elixar מסביר קודם מה יעשה ומה לא ושואל אתכם, ואז מעביר לאשפה רק את המיילים שבחרתם (כמו קידומי מכירות ישנים, ספאם ומיילים מעל 10 MB בני יותר משנה). מיילים מסומנים בכוכב, בדגל או כחשובים אף פעם לא נכללים, והוא קורא רק שולחים, תאריכים וגדלים."),
E("editions", "", "editions", "selfelixar private business edition license company work free price", "מהדורה פרטית עסקית רישיון חברה חינם",
  "What's the difference between Elixar for Private and Elixar for Business?",
  "Private is for home PCs, free for personal and other noncommercial use. Business is for companies and anyone using Elixar at work (business license), and adds the Domain PCs tab, the Cure Agent and the Cure Server. The header shows which one you have.",
  "מה ההבדל בין Elixar for Private ל-Elixar for Business?",
  "Private מיועד למחשבים ביתיים, חינם לשימוש אישי ולא מסחרי. Business מיועד לחברות ולכל מי שמשתמש ב-Elixar בעבודה (רישיון עסקי), ומוסיף את הלשונית Domain PCs, את Cure Agent ואת Cure Server. הכותרת מראה איזו מהדורה יש לכם."),
E("policy", "policy", "policy", "policy manager it rules group policy restrict", "מנהל מדיניות כללים",
  "What is the Policy manager?",
  "Policy manager sets the rules for Elixar on this PC: which items may be cleaned and when, the schedules, updates and more. IT can also set it through Group Policy. When a rule comes from the policy, Elixar shows it and doesn't let it be changed in the app.",
  "מה זה מנהל המדיניות?",
  "מנהל המדיניות (Policy manager) קובע את הכללים של Elixar במחשב הזה: אילו פריטים מותר לנקות ומתי, לוחות הזמנים, עדכונים ועוד. אנשי IT יכולים לקבוע אותו גם דרך Group Policy. כשכלל מגיע מהמדיניות, Elixar מציג זאת ולא מאפשר לשנות אותו באפליקציה."),
E("install", "settings", "settings", "selfelixar install start menu uninstall elixar remove elixar", "להתקין תפריט התחל להסיר את elixar",
  "How do I install or uninstall Elixar?",
  "Run Elixar.msi, or click \"Install Elixar on this PC\" in Settings: it goes to C:\\Program Files\\Elixar, the Start menu and Windows' installed apps list. To remove it, uninstall Elixar from Windows' installed apps like any program.",
  "איך מתקינים או מסירים את Elixar?",
  "הריצו את Elixar.msi, או לחצו \"התקן את Elixar במחשב הזה\" בהגדרות: הוא מותקן ב-C:\\Program Files\\Elixar, בתפריט התחל וברשימת האפליקציות המותקנות של Windows. כדי להסיר, הסירו את Elixar מרשימת האפליקציות של Windows כמו כל תוכנה."),
E("health", "dashboard", "dashboard", "pc health score check antivirus firewall security problems", "בריאות המחשב ציון בדיקה חומת אש",
  "What is PC health?",
  "PC health, under the drive picture on the Dashboard, gives this PC one score from 0 to 100 and a score for each of six areas (security, Windows updates, drives and more). It's worked out from what Windows already records, so checking changes nothing and sends nothing anywhere. Each finding says what it means and has a button to fix it or open the right Windows setting.",
  "מה זה בריאות המחשב?",
  "בריאות המחשב (PC health), מתחת לתמונת הכונן בלוח הבקרה, נותנת למחשב ציון אחד מ-0 עד 100 וציון לכל אחד משישה תחומים (אבטחה, עדכוני Windows, כוננים ועוד). הציון מחושב ממה ש-Windows כבר רושם, ולכן הבדיקה לא משנה כלום ולא שולחת כלום. כל ממצא מסביר מה הוא אומר ויש לו כפתור לתיקון או לפתיחת ההגדרה המתאימה ב-Windows."),
E("keyboard", "", "glance", "keyboard shortcuts keys f1 ctrl tab", "קיצורי מקלדת מקשים",
  "What keyboard shortcuts does Elixar have?",
  "F1 opens the user guide. Ctrl+Tab and Ctrl+Shift+Tab go to the next and previous page, and Ctrl+1 to Ctrl+9 open the pages in the order of the top bar. F5 refreshes. On Tools and Apps, Ctrl+Tab switches their own tabs.",
  "אילו קיצורי מקלדת יש ב-Elixar?",
  "F1 פותח את המדריך. Ctrl+Tab ו-Ctrl+Shift+Tab עוברים לעמוד הבא והקודם, ו-Ctrl+1 עד Ctrl+9 פותחים את העמודים לפי הסדר בסרגל העליון. F5 מרענן. בכלים ובאפליקציות, Ctrl+Tab עובר בין הלשוניות שלהם."),
E("what", "dashboard", "glance", "selfelixar what is elixar does who made", "מה זה elixar מה הוא עושה מי יצר",
  "What is Elixar?",
  "Elixar is a Windows app, made by Elisar, that shows what fills your C: drive and cleans it safely: temporary files and caches, unused apps, duplicates, phone photos and more. Everything it changes is listed in Logs and can usually be undone.",
  "מה זה Elixar?",
  "Elixar היא אפליקציה ל-Windows, שיצר Elisar, שמראה מה ממלא את כונן C: ומנקה אותו בבטחה: קבצים זמניים ומטמונים, אפליקציות שלא בשימוש, קבצים כפולים, תמונות מהטלפון ועוד. כל מה שהיא משנה רשום ביומן (Logs) ובדרך כלל אפשר לבטל אותו."),
E("ai-chat", "", "", "local ai ollama answer chat smarter", "בינה מלאכותית מקומית תשובה חכמה",
  "Can this chat use AI?",
  "Yes, if you have Ollama on this PC with a model. Tick \"Answer with my local AI (Ollama)\" below: your question and the matching parts of Elixar's guide go to Ollama on this PC only (127.0.0.1); nothing leaves the PC. AI answers can be wrong, so the guide's answer is shown with them.",
  "הצ'אט הזה יכול להשתמש בבינה מלאכותית?",
  "כן, אם יש במחשב Ollama עם מודל. סמנו למטה \"ענה עם ה-AI המקומי שלי (Ollama)\": השאלה והחלקים המתאימים מהמדריך של Elixar נשלחים רק ל-Ollama במחשב הזה (127.0.0.1); שום דבר לא יוצא מהמחשב. תשובות AI יכולות לטעות, לכן התשובה מהמדריך מוצגת איתן."),
            };
        }
    }
}
