// Potionseller chat: ask Elixar about Elixar. Answers come from HelpKb (written answers and the user guide); with the box
// ticked, the user's own Ollama on this PC answers too (HelpAi). Everything shown is plain text; the only buttons it
// offers come from Elixar's own written answers (open a page, open the guide), never from an AI answer.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CDriveCleaner
{
    public class HelpChatForm : Form
    {
        readonly RichTextBox talk;
        readonly TextBox input;
        readonly Button btnAsk;
        readonly FlowLayoutPanel suggest, actions;
        readonly CheckBox aiBox;
        readonly ComboBox aiModel;
        readonly Label aiNote;
        readonly Action<string> goToPage;
        bool busy, aiReady;
        public const int MaxTalk = 200000;     // characters kept in the conversation (the oldest go first)
        public static Func<List<string>> ModelsForTest;

        static bool He { get { return Lang.Hebrew; } }
        static string H(string en, string he) { return He ? he : en; }

        readonly Func<string, HelpFacts> facts;         // this PC's facts, read only when a question needs them (and only those)
        readonly HelpContext ctx = new HelpContext();   // what the conversation was about, for follow-ups

        public HelpChatForm(Font font, Icon icon, Action<string> goToPage) : this(font, icon, goToPage, null) { }
        public HelpChatForm(Font font, Icon icon, Action<string> goToPage, Func<string, HelpFacts> facts)
        {
            this.goToPage = goToPage; this.facts = facts;
            try { using (var g = CreateGraphics()) sc = Math.Max(1f, g.DpiX / 96f); } catch { }
            Text = "Potionseller chat"; Font = font; Icon = icon;
            StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Sc(580), Sc(640)); MinimumSize = new Size(Sc(440), Sc(460));
            if (He) { RightToLeft = RightToLeft.Yes; RightToLeftLayout = true; }

            var head = new Panel { Dock = DockStyle.Top, Height = Sc(56), Padding = new Padding(Sc(12), Sc(8), Sc(12), 0) };
            head.Controls.Add(new Label { Dock = DockStyle.Top, AutoSize = false, Height = Sc(20), ForeColor = Color.FromArgb(70, 52, 120), Font = new Font("Segoe UI", 9f),
                                          Text = H("Answers about Elixar, from Elixar's own guide. Nothing leaves this PC.",
                                                   "תשובות על Elixar, מהמדריך של Elixar עצמו. שום דבר לא יוצא מהמחשב הזה.") });
            head.Controls.Add(new Label { Dock = DockStyle.Top, AutoSize = false, Height = Sc(26), Text = "Potionseller",
                                          Font = new Font("Segoe UI Semibold", 13f), ForeColor = Color.FromArgb(91, 76, 196) });
            talk = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false, BorderStyle = BorderStyle.None,
                                     ScrollBars = RichTextBoxScrollBars.Vertical, Font = new Font("Segoe UI", 10f), BackColor = SystemColors.Window,
                                     ShortcutsEnabled = true, TabStop = false };
            if (He) talk.RightToLeft = RightToLeft.Yes;
            var talkWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Sc(12), Sc(6), Sc(12), Sc(6)) };
            talkWrap.Controls.Add(talk);

            actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
                                            Padding = new Padding(Sc(10), 0, Sc(10), 0) };
            suggest = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
                                            Padding = new Padding(Sc(10), Sc(2), Sc(10), Sc(2)) };
            foreach (var s in HelpKb.Suggestions(He))
            {
                var b = new Button { Text = s, AutoSize = true, FlatStyle = FlatStyle.System, Margin = new Padding(Sc(2)) };
                var q = s;
                b.Click += (o, e) => AskNow(q);
                suggest.Controls.Add(b);
            }
            var more = new LinkLabel { Text = H("More questions...", "עוד שאלות..."), AutoSize = true, Margin = new Padding(Sc(4), Sc(8), Sc(4), 0) };
            more.LinkClicked += (o, e) => ShowQuestions(more);
            suggest.Controls.Add(more);

            // suggestions while typing: questions that start the same way
            ahead = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
                                          Padding = new Padding(Sc(10), 0, Sc(10), 0), Visible = false };
            aheadTimer = new Timer { Interval = 180 };
            aheadTimer.Tick += (o, e) => { aheadTimer.Stop(); ShowAhead(); };
            var inputRow = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = Sc(40), ColumnCount = 3, Padding = new Padding(Sc(10), Sc(4), Sc(10), Sc(4)) };
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            input = new TextBox { Dock = DockStyle.Fill, MaxLength = HelpKb.MaxQuestion, Font = new Font("Segoe UI", 10f) };
            input.TextChanged += (o, e) => { aheadTimer.Stop(); if (input.TextLength < 3) { if (ahead.Visible) ShowAhead(); } else aheadTimer.Start(); };
            // a grey hint inside the empty box (Windows' own cue text): what to type
            input.HandleCreated += (o, e) => { if (Win.IsWindows) try { SendMessage(input.Handle, 0x1501 /*EM_SETCUEBANNER*/, (IntPtr)1, InputHint); } catch { } };
            btnAsk = new Button { Text = "Ask", AutoSize = true, Margin = new Padding(Sc(6), 0, 0, 0) };
            btnAsk.Click += (o, e) => AskNow(input.Text);
            var btnQuestions = new Button { Text = H("Questions \u25be", "שאלות \u25be"), AutoSize = true, Margin = new Padding(Sc(6), 0, 0, 0) };
            btnQuestions.Click += (o, e) => ShowQuestions(btnQuestions);
            inputRow.Controls.Add(input, 0, 0); inputRow.Controls.Add(btnQuestions, 1, 0); inputRow.Controls.Add(btnAsk, 2, 0);
            AcceptButton = btnAsk;

            var aiRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
                                              Padding = new Padding(Sc(10), 0, Sc(10), Sc(6)) };
            aiBox = new CheckBox { Text = "Answer with my local AI (Ollama)", AutoSize = true, Visible = false, Margin = new Padding(Sc(2), Sc(6), Sc(4), 0) };
            aiModel = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Sc(190), Visible = false };
            aiNote = new Label { Name = "aiNote", AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(Sc(2), Sc(8), 0, 0),
                                 Text = "Checking for Ollama on this PC..." };
            aiRow.Controls.AddRange(new Control[] { aiBox, aiModel, aiNote });
            aiBox.CheckedChanged += (o, e) => OnAiBox();
            aiModel.SelectedIndexChanged += (o, e) => { if (aiModel.SelectedItem != null) Settings.Set("PotionsellerModel", aiModel.SelectedItem.ToString()); };

            Controls.Add(talkWrap);
            Controls.Add(actions);
            Controls.Add(suggest);
            Controls.Add(ahead);
            Controls.Add(inputRow);
            Controls.Add(aiRow);
            Controls.Add(head);

            // the welcome is written once the window exists (before that the conversation can't take bold or colour)
            // (after every other Shown handler, so the theme's colours are in place first)
            Shown += (o, e) => BeginInvoke((Action)(() =>
            {
                if (IsDisposed) return;
                if (talk.TextLength == 0)
                    Say("Potionseller", H("Welcome, traveller! Ask me anything about Elixar: how to free space, what's safe to clean, how to get files back...",
                                          "ברוכים הבאים! שאלו אותי כל דבר על Elixar: איך לפנות מקום, מה בטוח לנקות, איך להחזיר קבצים..."), false);
                input.Focus(); ProbeOllama(); SpeakUp();
            }));
        }

        float sc = 1f;
        int Sc(int px) { return (int)Math.Round(px * sc); }

        // ---------- the local AI ----------

        void ProbeOllama()
        {
            // the policy (Policy manager, or the organization's) can turn the local AI off: then no connection at all, not even the check
            if (!Policy.Allowed("ai.local")) { aiNote.Text = Lang.T("The local AI is turned off by the policy; answers come from Elixar's guide."); return; }
            string ver = ""; bool exposed = false;
            Task.Factory.StartNew(() =>
            {
                var ms = ModelsForTest != null ? ModelsForTest() : HelpAi.Models(1500);
                if (ms != null && ms.Count > 0) { try { ver = HelpAi.Version(1500); exposed = HelpAi.ExposedToNetwork(); } catch { } }   // is that Ollama itself safe?
                return ms;
            }).ContinueWith(t => Seen(t, () =>
            {
                var models = t.IsFaulted || t.Result == null ? new List<string>() : t.Result;
                if (models.Count == 0) { aiNote.Text = Lang.T("Want smarter answers? Install Ollama with a model, then open this chat again."); return; }
                aiReady = true;
                aiModel.Items.Clear(); foreach (var m in models) aiModel.Items.Add(m);
                string saved = Settings.Get("PotionsellerModel", "");
                aiModel.SelectedIndex = Math.Max(0, models.IndexOf(saved));
                aiBox.Visible = true; aiModel.Visible = true;
                aiNote.Text = Lang.T("Only this PC (127.0.0.1); AI answers can be wrong.");
                ollamaWarning = HelpAi.SecurityNote(ver, exposed, He);
                if (ollamaWarning != null)
                {
                    aiNote.Text = ollamaWarning; aiNote.ForeColor = Theme.MapFore(Color.FromArgb(170, 60, 0));
                    Say("Potionseller", H("A word about the Ollama on this PC: ", "מילה על Ollama במחשב הזה: ") + ollamaWarning, false);
                }
                aiBox.Checked = Settings.Get("PotionsellerAi", "0") == "1";
            }));
        }

        string ollamaWarning;   // a known hole in the Ollama on this PC, or it listening to the network (null: none known)
        public string OllamaWarningForTest { get { return ollamaWarning; } }

        void OnAiBox()
        {
            if (!aiBox.Checked) { Settings.Set("PotionsellerAi", "0"); return; }
            if (Settings.Get("PotionsellerAiAsked", "0") != "1")
            {
                var r = Lang.Box(this, "Potionseller will send your questions, with the matching parts of Elixar's guide, to the Ollama program on this PC (127.0.0.1).\n\n" +
                                       "Nothing leaves this PC. AI answers can be wrong, so the guide's own answer is shown with them.\n\n" +
                                       (ollamaWarning != null ? ollamaWarning + "\n\n" : "") + "Turn it on?",
                                 "Potionseller chat", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) { aiBox.Checked = false; return; }
                Settings.Set("PotionsellerAiAsked", "1");
            }
            Settings.Set("PotionsellerAi", "1");
        }

        public bool AiOn { get { return aiReady && aiBox.Checked && aiModel.SelectedItem != null && Policy.Allowed("ai.local"); } }

        // ---------- asking ----------

        // the last "Did you mean...?": your question and the choices (picking one teaches Potionseller your wording)
        string pendingAsk; List<string> pendingChoices = new List<string>();
        public int LearnedForTest { get { return HelpLearn.Count; } }

        public void AskNow(string question)
        {
            if (busy) return;
            string q = HelpKb.Clean(question);
            if (q.Length == 0) return;
            if (pendingAsk != null && pendingChoices.Contains(q)) { try { HelpLearn.Remember(pendingAsk, q); } catch { } }
            pendingAsk = null; pendingChoices = new List<string>();
            input.Clear();
            suggest.Visible = false; asked = true;
            Say(H("You", "אתם"), q, true);
            if (facts != null && HelpSmart.MayNeedFacts(q, ctx))
            {
                // this PC's facts are read in the background (a long change log takes a moment); the window stays free meanwhile
                busy = true; btnAsk.Enabled = false; UseWaitCursor = true;
                bool he = He;
                Task.Factory.StartNew(() => HelpSmart.Think(q, he, facts, ctx)).ContinueWith(t => Seen(t, () =>
                {
                    busy = false; btnAsk.Enabled = true; UseWaitCursor = false;
                    var done = t.IsFaulted || t.Result == null ? new HelpTurn { Parts = { HelpKb.Answer(q, he) } } : t.Result;
                    Answer(q, done);
                    input.Focus();
                }));
                return;
            }
            Answer(q, HelpSmart.Think(q, He, facts, ctx));
        }

        void Answer(string q, HelpTurn turn)
        {
            var reply = turn.Parts[0];
            if (turn.Parts.Any(p => p.Clarify) && turn.Choices.Count > 0) { pendingAsk = q; pendingChoices = turn.Choices.ToList(); }
            // the local AI only for a plain question about how Elixar works: never for this PC's own facts (they stay out of it),
            // a question back, a greeting or something that isn't about Elixar
            if (!AiOn || !turn.Simple || reply.Greeting || reply.OffTopic) { ShowTurn(turn); return; }

            busy = true; btnAsk.Enabled = false; UseWaitCursor = true;
            string model = aiModel.SelectedItem.ToString();
            var context = new List<HelpEntry>();
            if (reply.Entry != null) context.Add(reply.Entry);
            context.AddRange(reply.Related);
            int mark = Say("Potionseller", H("Brewing an answer with " + model + "...", "מבשל תשובה עם " + model + "..."), false);
            bool he = He;
            Task.Factory.StartNew(() => HelpAi.Ask(model, q, he, context, 120000)).ContinueWith(t => Seen(t, () =>
            {
                busy = false; btnAsk.Enabled = true; UseWaitCursor = false;
                // the "brewing" line goes (only if it's still where it was: the conversation may have been trimmed meanwhile)
                try
                {
                    if (mark >= 0 && mark < talk.TextLength && talk.Text.Substring(mark).StartsWith("Potionseller"))
                    {
                        int from = mark > 0 && talk.Text[mark - 1] == '\n' ? mark - 1 : mark;   // with the line break before it: no empty gap
                        talk.ReadOnly = false; talk.Select(from, talk.TextLength - from); talk.SelectedText = ""; talk.ReadOnly = true;
                    }
                }
                catch { }
                var a = t.IsFaulted || t.Result == null ? new HelpAi.Answer { Error = t.Exception == null ? "?" : t.Exception.GetBaseException().Message } : t.Result;
                if (a.Ok) Say("Potionseller (" + H("local AI", "AI מקומי") + ", " + model + ")", a.Text + "\n" + H("(An AI answer: it can be wrong.)", "(תשובת AI: היא יכולה לטעות.)"), false);
                else Say("Potionseller", a.Error, false);
                if (reply.Found) ShowReply(reply, H("From the guide: ", "מהמדריך: "), turn.Note);
                else ShowActions(new List<HelpReply> { reply }, null);
                input.Focus();
            }));
        }

        void ShowTurn(HelpTurn t)
        {
            for (int i = 0; i < t.Parts.Count; i++)
            {
                var r = t.Parts[i];
                string text = r.Text, title = r.Found && !r.Greeting && r.Title.Length > 0 ? r.Title : null;
                if (r.Clarify && t.Choices.Count > 0) text += "\n" + string.Join("\n", t.Choices.Select(c => "\u2022 " + c));
                if (!r.Found && !r.OffTopic && r.Related.Count > 0)
                    text += "\n" + H("Maybe one of these:", "אולי אחת מאלה:") + "\n" + string.Join("\n", r.Related.Select(e => "\u2022 " + Title(e)));
                string before = ((i == 0 ? t.Note : "") + (t.Note.Length > 0 && i == 0 && r.Lead.Length > 0 ? "\n" : "") + r.Lead).TrimEnd('\n');
                Say("Potionseller", text, false, before, title);
            }
            ShowActions(t.Parts, t.Choices);
        }

        void ShowReply(HelpReply r, string prefix = "", string before = null)
        {
            string text = r.Text, title = r.Found && !r.Greeting && r.Title.Length > 0 ? prefix + r.Title : null;
            if (!r.Found && !r.OffTopic && r.Related.Count > 0)
                text += "\n" + H("Maybe one of these:", "אולי אחת מאלה:") + "\n" + string.Join("\n", r.Related.Select(e => "• " + Title(e)));
            Say("Potionseller", text, false, before, title);
            ShowActions(new List<HelpReply> { r }, null);
        }

        static string Title(HelpEntry e) { return He && e.QHe.Length > 0 ? e.QHe : e.Q; }

        // every written answer's question, by topic; picking one asks it
        public ContextMenuStrip QuestionsMenu()
        {
            var m = new ContextMenuStrip { RightToLeft = He ? RightToLeft.Yes : RightToLeft.No };
            foreach (var t in HelpKb.Topics)
            {
                var top = new ToolStripMenuItem(He ? t[1] : t[0]);
                foreach (var id in t.Skip(2))
                {
                    string q = HelpKb.QuestionOf(id, He);
                    if (q == null) continue;
                    top.DropDownItems.Add(q, null, (o, e) => AskNow(q));
                }
                if (top.DropDownItems.Count > 0) m.Items.Add(top);
            }
            // what Potionseller learned from your picks: it can be forgotten
            int learned = 0; try { learned = HelpLearn.Count; } catch { }
            if (learned > 0)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(H("Forget the wordings I learned (" + learned + ")", "לשכוח את הניסוחים שלמדתי (" + learned + ")"), null, (o, e) =>
                {
                    HelpLearn.Forget();
                    Say("Potionseller", H("Done: I forgot every wording I learned from your picks.", "בוצע: שכחתי את כל הניסוחים שלמדתי מהבחירות שלכם."), false);
                });
            }
            return m;
        }

        void ShowQuestions(Control under)
        {
            var m = QuestionsMenu();
            m.Closed += (o, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(under, new Point(0, -m.PreferredSize.Height));
        }

        // the buttons under an answer: only from Elixar's own written answers
        // the buttons under an answer: pages and the guide only from Elixar's own answers (written ones, or this PC's facts),
        // and the questions to pick from
        void ShowActions(List<HelpReply> parts, List<string> choices)
        {
            actions.SuspendLayout();
            foreach (Control c in actions.Controls.Cast<Control>().ToList()) { actions.Controls.Remove(c); c.Dispose(); }
            foreach (var page in parts.SelectMany(p => new[] { p.Page }.Concat(p.MorePages)).Where(p => !string.IsNullOrEmpty(p)).Distinct())
            {
                if (goToPage == null || PageName(page) == null) continue;
                var b = new Button { Text = H("Open ", "פתח את ") + PageName(page), AutoSize = true, Margin = new Padding(Sc(2)) };
                string pg = page;
                b.Click += (o, e) => { goToPage(pg); };
                actions.Controls.Add(b);
            }
            foreach (var c in choices ?? new List<string>())
            {
                var l = new LinkLabel { Text = c, AutoSize = true, Margin = new Padding(Sc(4), Sc(8), Sc(4), 0) };
                string q = c;
                l.LinkClicked += (o, ev) => AskNow(q);
                actions.Controls.Add(l);
            }
            var r = parts.Count == 1 ? parts[0] : new HelpReply { Guide = parts.Select(p => p.Guide).FirstOrDefault(g => g.Length > 0) ?? "" };
            if (r.Guide.Length > 0)
            {
                var b = new Button { Text = H("Open the user guide", "פתח את המדריך"), AutoSize = true, Margin = new Padding(Sc(2)) };
                b.Click += (o, e) => { try { Guide.Open(); } catch (Exception ex) { Lang.Box(this, "Could not open the user guide: " + ex.Message, "Elixar", MessageBoxButtons.OK, MessageBoxIcon.Warning); } };
                actions.Controls.Add(b);
            }
            foreach (var e in r.Related.Take(r.Found ? 2 : 3))
            {
                var l = new LinkLabel { Text = Title(e), AutoSize = true, Margin = new Padding(Sc(4), Sc(8), Sc(4), 0) };
                string q = Title(e);
                l.LinkClicked += (o, ev) => AskNow(q);
                actions.Controls.Add(l);
            }
            foreach (Control c in actions.Controls) Theme.Apply(c);   // made after the window was themed
            actions.Visible = actions.Controls.Count > 0;            // no empty gap above the question box
            actions.ResumeLayout();
        }

        public static string PageName(string page)
        {
            switch (page)
            {
                case "dashboard": return H("Dashboard", "לוח הבקרה");
                case "cleaner": return H("Cleaner", "המנקה");
                case "apps": return H("Apps", "אפליקציות");
                case "tools": return H("Tools", "כלים");
                case "phone": return H("Phone", "טלפון");
                case "email": return H("Email", "מייל");
                case "automation": return H("Automation", "אוטומציה");
                case "settings": return H("Settings", "הגדרות");
                case "logs": return H("Logs", "יומן");
                case "policy": return H("Policy manager", "מנהל המדיניות");
                default: return null;
            }
        }

        // a line of the conversation, as plain text; where it starts (-1: it couldn't be written)
        int Say(string who, string text, bool user) { return Say(who, text, user, null, null); }

        // before: said first (how the question was read); title: the answer's heading, in bold
        int Say(string who, string text, bool user, string before, string title)
        {
            try
            {
                if (talk.TextLength > MaxTalk) { talk.ReadOnly = false; talk.Select(0, talk.TextLength - MaxTalk / 2); talk.SelectedText = ""; talk.ReadOnly = true; }
                int start = talk.TextLength + (talk.TextLength > 0 ? 1 : 0);
                talk.SelectionStart = talk.TextLength; talk.SelectionLength = 0;
                talk.SelectionFont = Bold;
                talk.SelectionColor = Theme.MapFore(user ? Color.FromArgb(0, 102, 170) : Color.FromArgb(91, 76, 196));   // readable in the dark theme too
                talk.AppendText((talk.TextLength > 0 ? "\n" : "") + who + "\n");
                talk.SelectionFont = talk.Font;
                talk.SelectionColor = talk.ForeColor;
                if (!string.IsNullOrEmpty(before)) talk.AppendText(before + "\n");
                if (!string.IsNullOrEmpty(title))
                {
                    talk.SelectionFont = Bold;
                    talk.AppendText(title + "\n");
                    talk.SelectionFont = talk.Font;
                }
                talk.AppendText(text + "\n");
                talk.SelectionStart = talk.TextLength; talk.ScrollToCaret();
                return start;
            }
            catch { return -1; }
        }

        public string Conversation { get { return talk.Text; } }

        // one bold font for every name and heading (a new one each time used up a Windows font handle per answer)
        Font bold;
        Font Bold { get { return bold ?? (bold = new Font(talk.Font, FontStyle.Bold)); } }
        public int BoldFontsForTest { get { return bold == null ? 0 : 1; } }
        protected override void Dispose(bool disposing)
        {
            if (disposing && aheadTimer != null) aheadTimer.Dispose();
            base.Dispose(disposing);   // the conversation first, then its font
            if (disposing && bold != null) { bold.Dispose(); bold = null; }
        }

        public static string InputHint { get { return H("Ask about Elixar, e.g. \"How do I free up space on C:?\"", "שאלו על Elixar, למשל: \"איך מפנים מקום בכונן C?\""); } }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        public void PostForTest(Action a) { Post(a); }

        readonly FlowLayoutPanel ahead; readonly Timer aheadTimer;
        public IEnumerable<string> AheadForTest { get { return ahead.Visible ? ahead.Controls.OfType<LinkLabel>().Select(l => l.Text).ToList() : new List<string>(); } }
        public void TypeForTest(string s) { input.Text = s; ShowAhead(); }

        void ShowAhead()
        {
            try
            {
                var list = HelpSmart.Ahead(input.Text, He, 4);
                ahead.SuspendLayout();
                foreach (Control c in ahead.Controls.Cast<Control>().ToList()) { ahead.Controls.Remove(c); c.Dispose(); }
                if (list.Count > 0)
                {
                    var t = new Label { Text = H("Did you mean:", "אולי התכוונתם:"), AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, Sc(2), Sc(4), Sc(2)) };
                    ahead.Controls.Add(t); Theme.Apply(t);
                }
                foreach (var s in list)
                {
                    var l = new LinkLabel { Text = s, AutoSize = true, Margin = new Padding(Sc(4), Sc(2), Sc(8), Sc(2)) };
                    string q = s;
                    l.LinkClicked += (o, e) => AskNow(q);
                    ahead.Controls.Add(l); Theme.Apply(l);
                }
                ahead.Visible = list.Count > 0;
                suggest.Visible = !asked && !ahead.Visible;   // the starter questions make room while suggestions show
                ahead.ResumeLayout();
            }
            catch (Exception) { }
        }

        // one tip when the chat opens, only for a real problem (C: almost full, PC health found something bad); read in the
        // background, said only if nothing has been asked yet
        void SpeakUp()
        {
            if (facts == null) return;
            bool he = He;
            Task.Factory.StartNew(() =>
            {
                try { HelpWin.Items(); } catch { }   // the Cleaner's list, ready before the first question about an item
                try { return HelpSmart.Tip(facts("tip"), he); } catch { return null; }
            }).ContinueWith(t => Seen(t, () =>
            {
                var tip = t.IsFaulted ? null : t.Result;
                if (tip == null || busy || asked) return;
                Say("Potionseller", tip.Item1, false);
                ShowActions(new List<HelpReply>(), new List<string> { tip.Item2 });
            }));
        }
        bool asked;   // a question has been asked: a late tip isn't put after its answer
        // a background job's result goes to the window; its error is always looked at, even when the window has closed (a task
        // whose error nobody reads is reported by .NET later, out of nowhere)
        void Seen(Task t, Action a) { if (t.IsFaulted) { var e = t.Exception; } Post(a); }
        void Post(Action a)
        {
            // checked again when it runs: the window may have closed in between
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)(() => { if (!IsDisposed && !Disposing) a(); })); } catch (InvalidOperationException) { }
        }
    }
}
