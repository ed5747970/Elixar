// Potionseller learns from your clicks: when it asks "Did you mean...?" and you pick one, it keeps your wording and the
// question you picked, so the same wording gets that answer straight away next time. Kept in your own account's folder
// (%LOCALAPPDATA%\Elixar), never in the shared data folder (others on this PC could read it there). Every line is checked
// when it's read back: only one of Potionseller's own questions can come out of it. The policy rule "chat.learn" can turn
// it off; "Forget" in the Questions menu deletes it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CDriveCleaner
{
    public static class HelpLearn
    {
        public static string OverrideFile;            // self-test
        public static Func<string, bool> KnownOverride;
        public const int Max = 200, MaxKey = 200;
        const long MaxBytes = 512 * 1024;   // 200 lines of 2 x 200 letters, at up to 3 bytes a letter, always fit (a file too big to read back would be lost)
        static readonly object gate = new object();
        static List<KeyValuePair<string, string>> list;   // oldest first

        static string FilePath
        {
            get
            {
                if (OverrideFile != null) return OverrideFile;
                if (!Win.IsWindows) return Path.Combine(Lx.DataDir, "potionseller-learned.txt");
                return Path.Combine(UserDirs.Local, "Elixar", "potionseller-learned.txt");
            }
        }

        public static bool Allowed { get { try { return Policy.Allowed("chat.learn"); } catch { return false; } } }

        // the wording as a key: small letters and digits, one space between words
        public static string Key(string q)
        {
            q = (q ?? "").ToLowerInvariant();
            if (q.Length > HelpKb.MaxQuestion) q = q.Substring(0, HelpKb.MaxQuestion);
            var sb = new StringBuilder();
            bool space = false;
            foreach (char c in q)
            {
                if (char.IsLetterOrDigit(c)) { if (space && sb.Length > 0) sb.Append(' '); sb.Append(c); space = false; }
                else space = true;
                if (sb.Length >= MaxKey) break;
            }
            return sb.ToString();
        }

        static bool Known(string choice) { return KnownOverride != null ? KnownOverride(choice) : HelpSmart.KnownQuestion(choice); }

        static List<KeyValuePair<string, string>> Load()
        {
            if (list != null) return list;
            var l = new List<KeyValuePair<string, string>>();
            try
            {
                string p = FilePath;
                if (File.Exists(p) && new FileInfo(p).Length <= MaxBytes)
                {
                    string text;
                    using (var fs = Win.IsWindows && OverrideFile == null ? SafeFile.OpenRead(p) : File.OpenRead(p))
                    using (var rd = new StreamReader(fs, Encoding.UTF8)) text = rd.ReadToEnd();
                    foreach (var line in text.Split('\n'))
                    {
                        var parts = line.TrimEnd('\r').Split('\t');
                        if (parts.Length != 2) continue;
                        string k = Key(parts[0]), c = parts[1].Trim();
                        if (k.Length == 0 || k != parts[0] || c.Length == 0 || c.Length > 200 || !Known(c)) continue;   // anything else is dropped
                        l.RemoveAll(x => x.Key == k);
                        l.Add(new KeyValuePair<string, string>(k, c));
                    }
                }
            }
            catch { l.Clear(); }
            if (l.Count > Max) l = l.Skip(l.Count - Max).ToList();
            list = l;
            return list;
        }

        static void Save()
        {
            try
            {
                string p = FilePath, dir = Path.GetDirectoryName(p);
                // Elixar runs as administrator and this is your own folder, which any program you run can change: no folder is
                // made, and nothing is written, through a link put in the way (MakeDir holds the folders above while it makes it)
                if (Win.IsWindows && OverrideFile == null) SafeFile.MakeDir(dir); else Directory.CreateDirectory(dir);
                var sb = new StringBuilder();
                foreach (var kv in list) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
                if (Win.IsWindows && OverrideFile == null) SafeFile.Save(p, sb.ToString()); else File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        // the question picked for this wording before (null: none, or learning is off)
        public static string Lookup(string q)
        {
            if (!Allowed) return null;
            string k = Key(q);
            if (k.Length == 0) return null;
            lock (gate) { var hit = Load().LastOrDefault(x => x.Key == k); return hit.Key == null ? null : hit.Value; }
        }

        // you picked choice after asking q
        public static bool Remember(string q, string choice)
        {
            if (!Allowed) return false;
            string k = Key(q), c = (choice ?? "").Trim();
            if (k.Length < 2 || c.Length == 0 || c.Length > 200 || k == Key(c) || !Known(c)) return false;
            lock (gate)
            {
                Load();
                list.RemoveAll(x => x.Key == k);
                list.Add(new KeyValuePair<string, string>(k, c));
                if (list.Count > Max) list.RemoveRange(0, list.Count - Max);
                Save();
            }
            return true;
        }

        public static int Count { get { lock (gate) return Load().Count; } }

        public static void Forget()
        {
            lock (gate)
            {
                list = new List<KeyValuePair<string, string>>();
                try { string p = FilePath; if (File.Exists(p)) { if (Win.IsWindows && OverrideFile == null) SafeDelete.Delete(p); else File.Delete(p); } } catch { }
            }
        }

        public static void ResetForTest() { lock (gate) list = null; }
    }
}
