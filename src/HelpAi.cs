// Potionseller chat's optional AI answers, from the user's own Ollama on this PC. Off until they tick it (and say yes once).
// Only 127.0.0.1:11434 is ever contacted (an address, never a name, and never through a proxy), answers are size- and
// time-limited, and what comes back is only ever shown as plain text: nothing in an AI answer is run, opened or clicked.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CDriveCleaner
{
    public static class HelpAi
    {
        public const string Host = "http://127.0.0.1:11434";   // Ollama's own address on this PC
        public const int MaxReply = 256 * 1024;                  // bytes read from Ollama at most
        public const int MaxAnswer = 4000;                       // characters shown at most
        public static Func<string, string, string> PostForTest;  // self-test: (path, body) -> reply, instead of the network
        public static Func<string, string> GetForTest;
        public static int PortForTest;   // self-test only: a test server on this PC instead of Ollama's port (still 127.0.0.1)

        static readonly Regex ModelName = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._:/-]{0,127}$", RegexOptions.None, TimeSpan.FromMilliseconds(200));

        // the models Ollama has, or an empty list (not running, not installed, or not answering like Ollama)
        public static List<string> Models(int timeoutMs)
        {
            var l = new List<string>();
            try
            {
                string json = GetForTest != null ? GetForTest("/api/tags") : Http("GET", "/api/tags", null, timeoutMs);
                l = ParseModels(json);
            }
            catch { }
            return l;
        }

        // ---------- is the Ollama on this PC itself safe? (2026's Ollama advisories) ----------
        // Elixar never asks Ollama to load, create or download a model and never updates it: only /api/tags, /api/version and
        // /api/chat. But the Ollama program can have holes of its own, and an Ollama that listens to the network has no password.

        public static string Version(int timeoutMs)
        {
            try { return ParseVersion(GetForTest != null ? GetForTest("/api/version") : Http("GET", "/api/version", null, timeoutMs)); }
            catch { return ""; }
        }

        // "0.17.1" from {"version":"0.17.1"} ("" when it isn't a plain version number)
        public static string ParseVersion(string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json.Length > 4096) return "";
                var o = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 4096, RecursionLimit = 4 }.DeserializeObject(json) as Dictionary<string, object>;
                object v; if (o == null || !o.TryGetValue("version", out v) || !(v is string)) return "";
                string s = (string)v;
                return Regex.IsMatch(s, @"^\d{1,4}\.\d{1,4}\.\d{1,4}(?:-[A-Za-z0-9.]{1,20})?$", RegexOptions.None, TimeSpan.FromMilliseconds(200)) ? s : "";
            }
            catch { return ""; }
        }

        static int[] Nums(string v)
        {
            var m = Regex.Match(v ?? "", @"^(\d+)\.(\d+)\.(\d+)", RegexOptions.None, TimeSpan.FromMilliseconds(200));
            if (!m.Success) return null;
            try { return new[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value) }; } catch { return null; }
        }
        static int Cmp(int[] a, int[] b) { for (int i = 0; i < 3; i++) if (a[i] != b[i]) return a[i].CompareTo(b[i]); return 0; }

        // Ollama answers on its port to other computers too (OLLAMA_HOST=0.0.0.0): seen in Windows' own list of listening ports
        public static Func<bool> ExposedForTest;
        public static bool ExposedToNetwork()
        {
            if (ExposedForTest != null) return ExposedForTest();
            try
            {
                foreach (var ep in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                    if (ep.Port == 11434 && !IPAddress.IsLoopback(ep.Address)) return true;
            }
            catch { }
            return false;
        }

        // a warning about the Ollama on this PC, or null when nothing is known against it
        static readonly int[] Safe = { 0, 35, 0 };   // the first Ollama with none of the holes below (December 2026)
        public static string SecurityNote(string version, bool exposed, bool hebrew)
        {
            var notes = new List<string>();
            var n = Nums(version);
            if (n != null && Cmp(n, new[] { 0, 17, 1 }) < 0)
                notes.Add(hebrew ? "גרסת Ollama הזו (" + version + ") ישנה ויש בה פרצה חמורה (Bleeding Llama, CVE-2026-7482) שמאפשרת לקרוא את הזיכרון שלה מרחוק."
                                 : "This Ollama (" + version + ") is old and has a serious hole (Bleeding Llama, CVE-2026-7482) that lets others read its memory.");
            else if (n != null && Cmp(n, new[] { 0, 12, 10 }) >= 0 && Cmp(n, new[] { 0, 17, 5 }) <= 0)
                notes.Add(hebrew ? "ב-Ollama " + version + " יש פרצות במעדכן האוטומטי של Windows (CVE-2026-42248, CVE-2026-42249)."
                                 : "Ollama " + version + " has holes in its Windows auto-updater (CVE-2026-42248, CVE-2026-42249).");
            else if (n != null && Cmp(n, Safe) < 0)
                notes.Add(hebrew ? "ב-Ollama " + version + " יש פרצה (CVE-2026-103663, תוקנה ב-0.35.0) שמאפשרת לכתוב קבצים מחוץ לתיקיית המודלים שלו."
                                 : "Ollama " + version + " has a hole (CVE-2026-103663, fixed in 0.35.0) that can let files be written outside its models folder.");
            if (exposed)
                notes.Add(hebrew ? "Ollama מקבל חיבורים ממחשבים אחרים ברשת, ואין לו סיסמה: כדאי שיקשיב רק למחשב הזה (בלי OLLAMA_HOST=0.0.0.0)."
                                 : "Ollama accepts connections from other computers on the network, and it has no password: it should listen to this PC only (no OLLAMA_HOST=0.0.0.0).");
            if (notes.Count == 0) return null;
            return string.Join(" ", notes) + (n != null && Cmp(n, Safe) < 0 ? (hebrew ? " עדכנו את Ollama לגרסה החדשה ביותר מ-ollama.com." : " Update Ollama to its newest version from ollama.com.") : "");
        }

        public static List<string> ParseModels(string json)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(json) || json.Length > MaxReply) return l;
            Dictionary<string, object> o;
            try { o = new JavaScriptSerializer { MaxJsonLength = MaxReply, RecursionLimit = 20 }.DeserializeObject(json) as Dictionary<string, object>; }
            catch { return l; }
            object ms;
            if (o == null || !o.TryGetValue("models", out ms)) return l;
            var arr = ms as System.Collections.IList;
            if (arr == null) return l;
            foreach (var m in arr)
            {
                var d = m as Dictionary<string, object>;
                object n;
                if (d == null || !d.TryGetValue("name", out n)) continue;
                var s = n as string;
                if (s != null && ModelName.IsMatch(s) && !l.Contains(s)) l.Add(s);
                if (l.Count >= 100) break;
            }
            return l;
        }

        public static bool ValidModel(string m) { return !string.IsNullOrEmpty(m) && ModelName.IsMatch(m); }

        // the instructions and the guide's words the model gets with the question
        public static string SystemPrompt(bool hebrew, IEnumerable<HelpEntry> context)
        {
            var sb = new StringBuilder();
            sb.Append("You are Potionseller, the help assistant inside Elixar, a Windows app that shows what fills the C: drive and cleans it safely. ");
            sb.Append("Answer ONLY questions about Elixar and how to use it, using ONLY the Elixar guide text below. ");
            sb.Append("If the question is not about Elixar, say in one sentence that you can only help with Elixar. ");
            sb.Append("If the guide text doesn't answer it, say you don't know and suggest the user guide (F1). Never invent buttons, settings or features. ");
            sb.Append("Never tell the user to run commands, edit the registry, turn off antivirus or delete Windows files by hand. ");
            sb.Append("Keep answers under 120 words, plain text, no links. ");
            sb.Append(hebrew ? "Answer in Hebrew." : "Answer in English.");
            sb.Append("\n\nElixar guide text:\n");
            int n = 0;
            foreach (var e in context)
            {
                if (e == null || n >= 4) break;
                string q = hebrew && e.QHe.Length > 0 ? e.QHe : e.Q, a = hebrew && e.AHe.Length > 0 ? e.AHe : e.A;   // the guide's words in the answer's language
                if (a.Length > 1500) a = a.Substring(0, 1500);
                sb.Append("- ").Append(q).Append(": ").Append(a).Append("\n");
                n++;
            }
            if (n == 0) sb.Append("(nothing in the guide matches this question)\n");
            return sb.ToString();
        }

        public class Answer { public string Text = "", Error = ""; public bool Ok; }

        public static Answer Ask(string model, string question, bool hebrew, IEnumerable<HelpEntry> context, int timeoutMs)
        {
            var r = new Answer();
            if (!ValidModel(model)) { r.Error = hebrew ? "לא נבחר מודל." : "No model chosen."; return r; }
            string q = HelpKb.Clean(question);
            if (q.Length == 0) return r;
            var body = new Dictionary<string, object> {
                { "model", model }, { "stream", false },
                { "messages", new object[] {
                    new Dictionary<string, object> { { "role", "system" }, { "content", SystemPrompt(hebrew, context) } },
                    new Dictionary<string, object> { { "role", "user" }, { "content", q } } } },
                { "options", new Dictionary<string, object> { { "num_predict", 400 }, { "temperature", 0.2 } } } };
            string json = new JavaScriptSerializer().Serialize(body);
            try
            {
                string reply = PostForTest != null ? PostForTest("/api/chat", json) : Http("POST", "/api/chat", json, timeoutMs);
                string text = ParseChat(reply);
                if (text == null) { r.Error = hebrew ? "התשובה מ-Ollama לא ניתנת לקריאה." : "Ollama's answer couldn't be read."; return r; }
                if (text.Length > 0 && NotInGuide(text) != null)
                {
                    r.Error = hebrew ? "ה-AI המקומי הציע פקודה או כתובת אינטרנט שאינן במדריך של Elixar, ולכן התשובה שלו לא מוצגת."
                                     : "The local AI suggested a command or a web address that isn't in Elixar's guide, so its answer isn't shown.";
                    return r;
                }
                r.Text = text; r.Ok = text.Length > 0;
                if (!r.Ok) r.Error = hebrew ? "Ollama לא ענה." : "Ollama gave no answer.";
            }
            catch (WebException e) { r.Error = (hebrew ? "Ollama לא זמין: " : "Ollama isn't available: ") + (e.Status == WebExceptionStatus.Timeout ? (hebrew ? "לקח לו יותר מדי זמן." : "it took too long.") : e.Message); }
            catch (Exception e) { r.Error = (hebrew ? "Ollama לא זמין: " : "Ollama isn't available: ") + e.Message; }
            return r;
        }

        // Something else could be listening on Ollama's port, or a model could make things up: an answer that tells you to run a
        // command or visit a web address the guide itself doesn't have is not shown at all (the guide's own answer still is).
        // Returns what was found, or null when the answer is fine.
        static readonly Regex Risky = new Regex(
            // web addresses and network paths: always checked
            @"(?<x>(?:https?://|www\.|ftp://|\\\\[A-Za-z0-9])\S*)|" +
            // a site's name without http:// ("go to elixar-fix.com"): common internet endings only, so Elixar.exe or hiberfil.sys aren't sites
            @"(?<x>(?<![\w.-])(?>(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+)(?:com|net|org|io|co|info|biz|ru|cn|xyz|top|site|online|app|dev|me|tk|ml|ga|cf|gq|ly|to|us|uk|de|il|in|cc|ws|pw|club|shop|store|live|link|click|support|help|tech|pro|cloud|space|website|world|fun)\b(?:/\S*)?)|" +
            // a phone number ("call support at ..."): Elixar's guide has none (digits counted below)
            @"(?<p>\+?\(?\d[\d \t().-]{7,}\d)|" +
            // telling you to turn off protection, or asking for money, cards or remote access: what tech-support scams say
            // (allowed only right after "never", "don't"...: the guide itself says Elixar never asks you to turn your antivirus off)
            @"(?<n>\b(?:turn(?:ing)?\s+off|switch(?:ing)?\s+off|disabl\w*|deactivat\w*|uninstall\w*|stop(?:ping)?|pause)\s+(?:the\s+|your\s+|windows\s+|microsoft\s+)*(?:defender|antivirus|anti-virus|firewall|smartscreen|uac|user account control|real-?time protection|windows security|tamper protection)\b)|" +
            @"(?<n>(?:כבו|לכבות|תכבו|השביתו|להשבית|הסירו|להסיר)\s+(?:את\s+)?(?:ה)?(?:אנטי ?וירוס|חומת (?:ה)?אש|Defender|SmartScreen|הגנה))|" +
            // money, cards and remote-control apps: never in a help answer about Elixar
            @"(?<s>\b(?:credit card|card number|cvv|bank account|gift ?cards?|bitcoin|crypto(?:currency)?|anydesk|teamviewer|ultraviewer|quick assist|remote access|wire transfer|western union)\b|כרטיס (?:ה)?אשראי|חשבון (?:ה)?בנק|ביטקוין|כרטיס(?:י)? מתנה|גישה מרחוק)|" +
            // commands that only ever do one thing: always checked
            @"(?<x>\b(?:reg(?:\.exe)?\s+(?:add|delete|import|load)|net\s+(?:user|stop|localgroup)|sc(?:\.exe)?\s+(?:stop|delete|config)|format\s+[a-z]:|rd\s+/s|rmdir\s+/s|del\s+/[fsq]|" +
            @"iwr|irm|iex|invoke-webrequest|invoke-restmethod|invoke-expression|set-mppreference|add-mppreference|remove-item|start-process|bitsadmin|mshta)(?!\w)(?:\s+\S+){0,2})|" +
            // programs that are also just talked about ("Elixar's PowerShell uses only Windows' modules"): checked when given something to run
            @"\b(?<w>powershell(?:\.exe)?|pwsh|cmd(?:\.exe)?|msiexec|regedit|wmic|schtasks|attrib|diskpart|takeown|icacls|cacls|vssadmin|rundll32|regsvr32|wscript|cscript|curl|wget|certutil|bcdedit)\b(?<a>(?:\s+\S+){0,2})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
        static readonly Regex Argument = new Regex(@"(?:^|\s)[-/""'`]|[\\:%$|&<>]|\.\w", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        const string OwnSite = "github.com/ed5747970/elixar";
        public static string NotInGuide(string answer)
        {
            if (string.IsNullOrEmpty(answer)) return null;
            string guide = HelpKb.GuidePlain;
            try
            {
                foreach (Match m in Risky.Matches(answer))
                {
                    if (m.Groups["w"].Success && !Argument.IsMatch(m.Groups["a"].Value)) continue;   // just the program's name in a sentence
                    if (m.Groups["p"].Success) { if (m.Value.Count(char.IsDigit) >= 9) return m.Value; continue; }   // a version or a size isn't a phone number
                    if (m.Groups["s"].Success) return m.Value;
                    if (m.Groups["n"].Success)
                    {
                        string before = answer.Substring(Math.Max(0, m.Index - 30), Math.Min(30, m.Index)).ToLowerInvariant();
                        if (Regex.IsMatch(before, @"\b(?:never|don't|dont|do not|doesn't|does not|no need to|without|not)\b|(?:^|\s)(?:אל|לא|בלי|אין צורך)(?:\s|$)", RegexOptions.None, TimeSpan.FromMilliseconds(200))) continue;
                        return m.Value;
                    }
                    string s = Squash(m.Value.Trim('`', '"', '\'', '\u201c', '\u201d', '\u2018', '\u2019').TrimEnd('.', ',', ';', ':', ')', ']', '!', '?', '`', '"', '\''));
                    if (s.Length == 0) continue;
                    if (s.StartsWith(OwnSite, StringComparison.Ordinal) || s.StartsWith("https://" + OwnSite, StringComparison.Ordinal)) continue;   // Elixar's own page
                    if (guide.IndexOf(s, StringComparison.Ordinal) < 0) return m.Value;
                }
            }
            catch (RegexMatchTimeoutException) { return "?"; }   // couldn't be checked in time: not shown
            return null;
        }

        // lower case, one space between words, the way the guide's text is kept for this check
        public static string Squash(string s) { return Regex.Replace((s ?? "").ToLowerInvariant(), @"\s+", " ", RegexOptions.None, TimeSpan.FromSeconds(1)).Trim(); }

        // the answer's text, shown as plain text: no control or direction characters, at most MaxAnswer characters; null if not Ollama's shape
        public static string ParseChat(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > MaxReply) return null;
            Dictionary<string, object> o;
            try { o = new JavaScriptSerializer { MaxJsonLength = MaxReply, RecursionLimit = 20 }.DeserializeObject(json) as Dictionary<string, object>; }
            catch { return null; }
            object m, c;
            if (o == null || !o.TryGetValue("message", out m)) return null;
            var d = m as Dictionary<string, object>;
            if (d == null || !d.TryGetValue("content", out c) || !(c is string)) return null;
            return PlainText((string)c);
        }

        public static string PlainText(string s)
        {
            if (s == null) return "";
            // some models write their thinking first: only the answer is shown
            int think = s.IndexOf("</think>", StringComparison.OrdinalIgnoreCase);
            if (think >= 0) s = s.Substring(think + 8);
            var sb = new StringBuilder(Math.Min(s.Length, MaxAnswer));
            foreach (char ch in s)
            {
                if (sb.Length >= MaxAnswer) { sb.Append(" ..."); break; }
                if (ch == '\n' || ch == '\t') { sb.Append(ch == '\t' ? ' ' : '\n'); continue; }
                if (ch == '\r' || char.IsControl(ch)) continue;
                if (ch >= '\u202a' && ch <= '\u202e' || ch >= '\u2066' && ch <= '\u2069' || ch == '\u200e' || ch == '\u200f') continue;   // direction marks: never shown
                sb.Append(ch);
            }
            return Regex.Replace(sb.ToString(), @"\n{3,}", "\n\n").Trim();
        }

        public static string HttpForTest(string method, string path, string body, int timeoutMs) { return Http(method, path, body, timeoutMs); }
        static string Http(string method, string path, string body, int timeoutMs)
        {
            if (!Policy.Allowed("ai.local")) throw new WebException("Potionseller's local AI is turned off by the policy");   // the last word, whoever calls
            var req = (HttpWebRequest)WebRequest.Create((PortForTest > 0 ? "http://127.0.0.1:" + PortForTest : Host) + path);
            req.Method = method;
            req.Proxy = null;                      // straight to this PC, never through a proxy
            req.AllowAutoRedirect = false;         // and never anywhere else
            req.Timeout = timeoutMs; req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Elixar";
            req.KeepAlive = false;
            if (body != null)
            {
                var bytes = Encoding.UTF8.GetBytes(body);
                req.ContentType = "application/json";
                req.ContentLength = bytes.Length;
                using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            }
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var s = resp.GetResponseStream())
            {
                if ((int)resp.StatusCode != 200) throw new WebException("answer " + (int)resp.StatusCode);
                var ms = new MemoryStream();
                var buf = new byte[16384]; int n;
                // the whole answer within the time, not just each piece: something answering a byte now and then can't keep
                // the chat waiting for hours
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > MaxReply) throw new WebException("the answer is too long");
                    if (clock.ElapsedMilliseconds > timeoutMs) throw new WebException("it took too long", WebExceptionStatus.Timeout);
                    ms.Write(buf, 0, n);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }
}
