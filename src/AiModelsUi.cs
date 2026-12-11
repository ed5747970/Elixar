// Tools > System space > Local AI models: the box, and the window to choose what to remove.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CDriveCleaner
{
    public partial class MainForm
    {
        Label lblAi;
        GroupBox BuildAiModelsBox()
        {
            var g = Box("Local AI models", out lblAi, "Ollama, LM Studio and Hugging Face keep every model you downloaded (often 5-40 GB each), and the same model is often downloaded by more than one of them. A removed model goes to Undo on its own drive and is downloaded again in its tool when needed. Close the tool first.");
            SysButton(g, "Find", false, say =>
            {
                var l = AiModels.All();
                foreach (var m in l.Take(15)) say("  " + m.Tool + "  " + m.Name + "  " + Fs.Fmt(m.Bytes) + (m.SameAs.Length > 0 ? "  (also in " + m.SameAs + ")" : ""));
                string d = AiModelsForm.Summary(l);
                string ov = AiModels.OllamaVersion();
                if (AiModels.OllamaOutdated(ov))
                {
                    string warn = Lang.Hebrew ? " Ollama " + ov + " ישן מ-0.35.0, שתיקן פרצות אבטחה ידועות: עדכנו אותו." : " Ollama " + ov + " is older than 0.35.0, which fixed known security holes: update it.";
                    say("  " + warn.Trim()); d += warn;
                }
                UI(() => lblAi.Text = d);
            });
            var row = ((FlowLayoutPanel)g.Tag).Controls.OfType<FlowLayoutPanel>().First();
            var b = MakeButton("Choose what to remove...");
            b.Enabled = !testMode;
            b.Click += (o, e) =>
            {
                using (var f = new AiModelsForm(Font, Icon, Log))
                {
                    f.Shown += (o2, e2) => { Theme.Apply(f); Lang.Apply(f); };
                    f.ShowDialog(this);
                }
                RefreshUndo();
            };
            row.Controls.Add(b);
            return g;
        }
    }

    public class AiModelsForm : Form
    {
        readonly ListView list;
        readonly Label status;
        readonly Button btnRemove, btnOpen;
        readonly Action<string> log;
        List<AiModel> models = new List<AiModel>();

        public static string Summary(List<AiModel> l)
        {
            if (l.Count == 0) return Lang.Hebrew ? "לא נמצאו מודלים מקומיים של AI." : "No local AI models found.";
            int twice = l.Count(m => m.SameAs.Length > 0);
            return Lang.Hebrew
                ? l.Count + " מודלים, " + Fs.Fmt(l.Sum(m => m.Bytes)) + " בסך הכול" + (twice > 0 ? ", " + twice + " הורדו פעמיים (באפליקציות שונות)" : "") + "."
                : l.Count + (l.Count == 1 ? " model, " : " models, ") + Fs.Fmt(l.Sum(m => m.Bytes)) + " in total" + (twice > 0 ? ", " + twice + " downloaded twice (in different tools)" : "") + ".";
        }

        public AiModelsForm(Font font, Icon icon, Action<string> log)
        {
            this.log = log;
            Text = "Local AI models"; Font = font; Icon = icon; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(980, 560); MinimumSize = new Size(720, 400);
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            status = new Label { AutoSize = true, MaximumSize = new Size(940, 0), Text = "Looking for models...", Margin = new Padding(0, 0, 0, 6) };
            list = new ListView { View = View.Details, CheckBoxes = true, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill, ShowItemToolTips = true };
            list.Columns.Add("Model", 300); list.Columns.Add("Tool", 100); list.Columns.Add("Size", 85, HorizontalAlignment.Right);
            list.Columns.Add("Frees", 85, HorizontalAlignment.Right); list.Columns.Add("Downloaded", 100); list.Columns.Add("Note", 260);
            var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
            btnRemove = new Button { Text = "Move ticked to Undo", AutoSize = true, Enabled = false };
            btnOpen = new Button { Text = "Open folder", AutoSize = true, Enabled = false };
            var btnClose = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
            row.Controls.AddRange(new Control[] { btnRemove, btnOpen, btnClose });
            t.Controls.Add(status, 0, 0); t.Controls.Add(list, 0, 1); t.Controls.Add(row, 0, 2);
            Controls.Add(t); CancelButton = btnClose;
            list.ItemChecked += (o, e) => btnRemove.Enabled = list.CheckedItems.Count > 0;
            list.SelectedIndexChanged += (o, e) => btnOpen.Enabled = list.SelectedItems.Count == 1;
            btnOpen.Click += (o, e) =>
            {
                if (list.SelectedItems.Count != 1) return;
                var m = (AiModel)list.SelectedItems[0].Tag;
                string f = m.Folder.Length > 0 ? m.Folder : (m.Blobs.Count > 0 ? m.Blobs[0] : m.Manifest);
                try { if (m.Folder.Length > 0) Shell.OpenFolder(f); else Shell.Select(f); } catch { }
            };
            btnRemove.Click += (o, e) => RemoveTicked();
            Shown += (o, e) => Reload();
            // while models are being moved the window stays open, so the result (and what failed) is always shown
            FormClosing += (o, e) => { if (busy) e.Cancel = true; };
        }
        bool busy;
        void Post(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch (InvalidOperationException) { }   // (ObjectDisposedException is one)
        }

        void Reload()
        {
            UseWaitCursor = true;
            Task.Factory.StartNew(() => AiModels.All()).ContinueWith(t => Post(() =>
            {
                UseWaitCursor = false;
                models = t.IsFaulted ? new List<AiModel>() : t.Result;
                list.BeginUpdate(); list.Items.Clear();
                foreach (var m in models)
                {
                    var it = new ListViewItem(m.Name) { Tag = m, ToolTipText = m.Folder.Length > 0 ? m.Folder : m.Manifest };
                    it.SubItems.Add(m.Tool); it.SubItems.Add(Fs.Fmt(m.Bytes)); it.SubItems.Add(Fs.Fmt(m.OwnBytes));
                    it.SubItems.Add(m.Added == DateTime.MinValue ? "" : m.Added.ToString("d MMM yyyy"));
                    it.SubItems.Add(m.SameAs.Length > 0 ? (Lang.Hebrew ? "כנראה אותו מודל כמו " : "Probably the same model as ") + m.SameAs
                                    : m.OwnBytes < m.Bytes ? (Lang.Hebrew ? "חלק מהקבצים משותפים למודל אחר" : "Shares files with another model") : "");
                    list.Items.Add(it);
                }
                list.EndUpdate();
                status.Text = Summary(models) + " " + (Lang.Hebrew ? "\"משחרר\" הוא מה שהסרת המודל משחררת. סגרו את Ollama ו-LM Studio לפני ההסרה."
                                                                    : "\"Frees\" is what removing it frees. Close Ollama and LM Studio before removing.");
            }));
        }

        void RemoveTicked()
        {
            var pick = list.CheckedItems.Cast<ListViewItem>().Select(i => (AiModel)i.Tag).ToList();
            if (pick.Count == 0) return;
            long bytes = pick.Sum(m => m.OwnBytes);
            string q = Lang.Hebrew
                ? "להעביר " + pick.Count + " מודלים (" + Fs.Fmt(bytes) + ") לביטול?\n\nהם נשמרים בביטול לפי הימים שנקבעו, ואז נמחקים לגמרי. כדי לפנות את המקום מיד, מחקו אותם בכלים > ביטול. מודל שהוסר יורד שוב באפליקציה שלו כשצריך."
                : "Move " + pick.Count + (pick.Count == 1 ? " model (" : " models (") + Fs.Fmt(bytes) + ") to Undo?\n\nThey are kept in Undo for its days, then deleted for good. To free the space at once, delete them in Tools > Undo. A removed model is downloaded again in its tool when needed.";
            if (NiceBox.Show(this, q, "Elixar", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, 1) != DialogResult.OK) return;
            btnRemove.Enabled = false; UseWaitCursor = true; busy = true;
            Task.Factory.StartNew(() =>
            {
                var problems = new List<string>(); long moved = 0;
                foreach (var m in pick)
                    try { using (ChangeLog.In("AI models")) moved += AiModels.Remove(m, log); if (log != null) log("AI models: moved " + m.Tool + " " + m.Name + " to Undo."); }
                    catch (Exception ex) { problems.Add(m.Name + ": " + ex.Message); }
                return Tuple.Create(moved, problems);
            }).ContinueWith(t => Post(() =>
            {
                UseWaitCursor = false; busy = false;
                var r = t.IsFaulted ? Tuple.Create(0L, new List<string> { t.Exception.GetBaseException().Message }) : t.Result;
                string msg = (Lang.Hebrew ? "הועברו לביטול: " : "Moved to Undo: ") + Fs.Fmt(r.Item1) + "." + (r.Item2.Count > 0 ? "\n\n" + string.Join("\n", r.Item2.Take(8)) : "");
                NiceBox.Show(this, msg, "Elixar", MessageBoxButtons.OK, r.Item2.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information, 1);
                Reload();
            }));
        }
    }
}
