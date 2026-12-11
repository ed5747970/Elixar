// Cleaner > "Show files...": the biggest files an item works on, so you can see what goes before you clean. Read only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CDriveCleaner
{
    public static class FilesView
    {
        public const int MaxShown = 500, MaxLooked = 50000, MaxFolders = 20000;

        public static List<string> PathsOf(CleanItem it)
        {
            var l = new List<string>();
            try
            {
                if (it.Paths != null) l.AddRange(it.Paths().Where(p => !string.IsNullOrEmpty(p)));
                else if (!string.IsNullOrEmpty(it.Where) && Path.IsPathRooted(it.Where) && it.Where.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Directory.Exists(it.Where)) l.Add(it.Where);
            }
            catch { }
            return l.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public class Entry { public string Path; public long Size; public DateTime Modified; }

        // the biggest files: links are never followed, at most 50,000 files are looked at
        public static List<Entry> Biggest(IEnumerable<string> paths, out int looked)
        {
            var all = new List<Entry>(); looked = 0;
            var stack = new Stack<string>();
            foreach (var p in paths)
                try
                {
                    if (File.Exists(p)) { var fi = new FileInfo(p); if ((fi.Attributes & FileAttributes.ReparsePoint) == 0) { all.Add(new Entry { Path = p, Size = fi.Length, Modified = fi.LastWriteTime }); looked++; } }
                    else if (Directory.Exists(p) && (new DirectoryInfo(p).Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(p);
                }
                catch { }
            int folders = 0;
            while (stack.Count > 0 && looked < MaxLooked && folders++ < MaxFolders)   // a tree of empty folders can't make it run forever
            {
                var d = new DirectoryInfo(stack.Pop());
                try
                {
                    foreach (var f in d.EnumerateFileSystemInfos())
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if ((f.Attributes & FileAttributes.Directory) != 0) { stack.Push(f.FullName); continue; }
                        all.Add(new Entry { Path = f.FullName, Size = ((FileInfo)f).Length, Modified = f.LastWriteTime });
                        if (++looked >= MaxLooked) break;
                    }
                }
                catch { }
            }
            return all.OrderByDescending(e => e.Size).Take(MaxShown).ToList();
        }
    }

    public class FilesViewForm : Form
    {
        public FilesViewForm(CleanItem it, Font font, Icon icon)
        {
            Text = Lang.T(it.Name); Font = font; Icon = icon; StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1000, 600); MinimumSize = new Size(700, 380);
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(10) };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var status = new Label { AutoSize = true, MaximumSize = new Size(960, 0), Text = "Looking...", Margin = new Padding(0, 0, 0, 6) };
            var list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill, ShowItemToolTips = true };
            list.Columns.Add("File", 300); list.Columns.Add("Size", 90, HorizontalAlignment.Right); list.Columns.Add("Changed", 110); list.Columns.Add("Folder", 460);
            var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
            var btnShow = new Button { Text = "Show in folder", AutoSize = true, Enabled = false };
            var btnClose = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
            row.Controls.AddRange(new Control[] { btnShow, btnClose });
            t.Controls.Add(status, 0, 0); t.Controls.Add(list, 0, 1); t.Controls.Add(row, 0, 2);
            Controls.Add(t); CancelButton = btnClose;
            list.SelectedIndexChanged += (o, e) => btnShow.Enabled = list.SelectedItems.Count == 1;
            btnShow.Click += (o, e) => { if (list.SelectedItems.Count == 1) try { Shell.Select((string)list.SelectedItems[0].Tag); } catch { } };
            Shown += (o, e) =>
            {
                UseWaitCursor = true;
                // an item's own list can take a moment (it looks in every browser profile): never on the window's thread
                Task.Factory.StartNew(() => { int n; var l = FilesView.Biggest(FilesView.PathsOf(it), out n); return Tuple.Create(l, n); }).ContinueWith(tk => Post(() =>
                {
                    UseWaitCursor = false;
                    if (tk.IsFaulted) { status.Text = tk.Exception.GetBaseException().Message; return; }
                    var l = tk.Result.Item1; int looked = tk.Result.Item2;
                    list.BeginUpdate();
                    foreach (var e2 in l)
                    {
                        var lvi = new ListViewItem(NameText.Plain(Path.GetFileName(e2.Path))) { Tag = e2.Path, ToolTipText = NameText.Plain(e2.Path) };
                        lvi.SubItems.Add(Fs.Fmt(e2.Size)); lvi.SubItems.Add(e2.Modified.ToString("d MMM yyyy")); lvi.SubItems.Add(NameText.Plain(Path.GetDirectoryName(e2.Path) ?? ""));
                        list.Items.Add(lvi);
                    }
                    list.EndUpdate();
                    bool he = Lang.Hebrew;
                    status.Text = l.Count == 0 ? (he ? "אין כאן קבצים כרגע." : "No files here right now.")
                        : (he ? "הקבצים הגדולים ביותר (" + l.Count + " מתוך " + looked + (looked >= FilesView.MaxLooked ? "+" : "") + " שנבדקו). רק לצפייה: הניקוי עצמו נעשה בלשונית המנקה."
                              : "The biggest files (" + l.Count + " of " + looked + (looked >= FilesView.MaxLooked ? "+" : "") + " looked at). Just to look: cleaning is done in the Cleaner.");
                }));
            };
        }
        // closed before the list was ready: nothing to show it in
        void Post(Action a)
        {
            try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch (InvalidOperationException) { }   // (ObjectDisposedException is one)
        }
    }
}
