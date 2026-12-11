// Local AI models (Ollama, LM Studio, Hugging Face): often the biggest things on a PC (5-40 GB each), and the same model is
// often downloaded by several tools. Listed by size; removed the tools' own way (Ollama: its manifest and the files no other
// model of it uses), to Undo on the model's own drive. The tools must be closed.
// Everything read here is in your folders, which any program you run can change: names are shown as plain text, an Ollama
// file name is built only from a checked fingerprint (64 hex digits - never a path), folders are taken only where they sit
// under the tool's own folder with no link on the way.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CDriveCleaner
{
    public class AiModel
    {
        public string Tool = "", Name = "", Folder = "", Manifest = "";   // Folder: LM Studio / Hugging Face; Manifest: Ollama
        public long Bytes;                  // its whole size
        public long OwnBytes;               // what removing it frees (Ollama: files no other model uses)
        public DateTime Added;
        public List<string> Blobs = new List<string>();   // Ollama: its files
        public long BiggestFile;            // to spot the same model in two tools
        public string SameAs = "";
    }

    public static class AiModels
    {
        public static Func<string> HomeOverride;   // self-test
        public static Func<string, string> EnvOverride;   // self-test
        static string Home { get { return HomeOverride != null ? HomeOverride() : UserDirs.Home; } }
        static string Env(string n)
        {
            if (EnvOverride != null) return EnvOverride(n);
            try { return Environment.GetEnvironmentVariable(n) ?? Environment.GetEnvironmentVariable(n, EnvironmentVariableTarget.User); } catch { return null; }
        }

        public static readonly string[] OllamaProcs = { "ollama", "ollama app" };
        public static readonly string[] LmStudioProcs = { "LM Studio", "lms" };

        // a folder from a setting or a variable (any program you run can change those): real, not a drive's top, not
        // Windows' own, not in another account's folders, no link anywhere on the way
        static bool UsableRoot(string d)
        {
            try
            {
                if (string.IsNullOrEmpty(d) || !Path.IsPathRooted(d)) return false;
                d = Path.GetFullPath(d).TrimEnd('\\', '/');
                string top = (Path.GetPathRoot(d) ?? "").TrimEnd('\\', '/');
                if (d.Length <= top.Length + 1) return false;   // C:\ or D:\ itself
                if (OtherAccount(d)) return false;
                if (!Directory.Exists(d) || Protect.IsProtected(d)) return false;
                if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) return false;
                return SafeDelete.RealPathMatches(d);
            }
            catch { return false; }
        }
        // inside the Users folder, but not in this account's own
        static bool OtherAccount(string d)
        {
            try
            {
                string home = Path.GetFullPath(Home).TrimEnd('\\', '/');
                string users = Path.GetDirectoryName(home);
                if (string.IsNullOrEmpty(users)) return false;
                bool inUsers = d.StartsWith(users + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                bool mine = d.Equals(home, StringComparison.OrdinalIgnoreCase) || d.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                return inUsers && !mine;
            }
            catch { return true; }
        }

        // a folder counts as a model only when model files are in it (a folder of photos is never shown as one)
        static readonly string[] ModelFiles = { ".gguf", ".safetensors", ".bin", ".onnx", ".ggml", ".mlx", ".npz" };
        static bool HasModelFiles(string d)
        {
            try { return Directory.EnumerateFiles(d).Take(200).Any(f => ModelFiles.Any(x => f.EndsWith(x, StringComparison.OrdinalIgnoreCase))); } catch { return false; }
        }

        static bool RealDir(string d) { try { return Directory.Exists(d) && (new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) == 0; } catch { return false; } }

        public static string OllamaRoot()
        {
            string custom = Env("OLLAMA_MODELS");
            if (!string.IsNullOrEmpty(custom) && UsableRoot(custom)) return Path.GetFullPath(custom);
            string d = Path.Combine(Home, ".ollama", "models");
            return UsableRoot(d) ? d : null;
        }
        public static List<string> LmStudioRoots()
        {
            var l = new List<string>();
            foreach (var d in new[] { Path.Combine(Home, ".lmstudio", "models"), Path.Combine(Home, ".cache", "lm-studio", "models") })
                if (UsableRoot(d)) l.Add(d);
            // a folder chosen in LM Studio (its settings file: "downloadsFolder")
            try
            {
                string set = Path.Combine(Home, ".lmstudio", "settings.json");
                if (File.Exists(set) && new FileInfo(set).Length < (1 << 20))
                {
                    var j = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(set)) as Dictionary<string, object>;
                    object v; if (j != null && j.TryGetValue("downloadsFolder", out v) && v is string && UsableRoot((string)v)) l.Add(Path.GetFullPath((string)v));
                }
            }
            catch { }
            return l.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static string HuggingFaceRoot()
        {
            string hub = Env("HF_HUB_CACHE");
            if (string.IsNullOrEmpty(hub)) { string home = Env("HF_HOME"); if (!string.IsNullOrEmpty(home)) hub = Path.Combine(home, "hub"); }
            if (!string.IsNullOrEmpty(hub) && UsableRoot(hub)) return Path.GetFullPath(hub);
            string d = Path.Combine(Home, ".cache", "huggingface", "hub");
            return UsableRoot(d) ? d : null;
        }

        static readonly Regex Digest = new Regex(@"^sha256[:-]([0-9a-f]{64})$", RegexOptions.CultureInvariant);
        public static string BlobName(string digest)
        {
            var m = Digest.Match(digest ?? "");
            return m.Success ? "sha256-" + m.Groups[1].Value : null;   // never anything but 64 hex digits
        }

        // Ollama: manifests\<host>\<namespace>\<model>\<tag> (JSON) list the files (blobs\sha256-...) a model is made of
        public static List<AiModel> Ollama()
        {
            var list = new List<AiModel>();
            string root = OllamaRoot(); if (root == null) return list;
            string man = Path.Combine(root, "manifests"), blobs = Path.Combine(root, "blobs");
            if (!RealDir(man) || !RealDir(blobs)) return list;
            var files = new List<string>();
            try { Walk(man, 0, 4, files); } catch { }
            foreach (var f in files.Take(2000))
            {
                try
                {
                    if (new FileInfo(f).Length > (1 << 20)) continue;
                    var j = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(f)) as Dictionary<string, object>;
                    if (j == null) continue;
                    var digests = new List<string>();
                    object layers; if (j.TryGetValue("layers", out layers) && layers is object[])
                        foreach (var o in (object[])layers) { var d = o as Dictionary<string, object>; object g; if (d != null && d.TryGetValue("digest", out g)) digests.Add(g as string); }
                    object cfg; if (j.TryGetValue("config", out cfg) && cfg is Dictionary<string, object>) { object g; if (((Dictionary<string, object>)cfg).TryGetValue("digest", out g)) digests.Add(g as string); }
                    var m = new AiModel { Tool = "Ollama", Manifest = f, Name = OllamaName(man, f) };
                    foreach (var d in digests)
                    {
                        string b = BlobName(d); if (b == null) continue;
                        string full = Path.Combine(blobs, b);
                        long len = 0; try { var fi = new FileInfo(full); if (fi.Exists && (fi.Attributes & FileAttributes.ReparsePoint) == 0) len = fi.Length; } catch { }
                        if (len == 0) continue;
                        if (!m.Blobs.Contains(full, StringComparer.OrdinalIgnoreCase)) { m.Blobs.Add(full); m.Bytes += len; m.BiggestFile = Math.Max(m.BiggestFile, len); }
                    }
                    try { m.Added = File.GetLastWriteTime(f); } catch { }
                    list.Add(m);
                }
                catch { }
            }
            // what removing one frees: its files that no other model uses
            // (counted once: 2000 models sharing files would otherwise take minutes)
            var users = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in list) foreach (var b in m.Blobs) { int n; users.TryGetValue(b, out n); users[b] = n + 1; }
            foreach (var m in list)
                m.OwnBytes = m.Blobs.Where(b => users[b] == 1).Sum(b => { try { return new FileInfo(b).Length; } catch { return 0L; } });
            return list;
        }
        static void Walk(string d, int depth, int want, List<string> into)
        {
            if (depth == want) return;
            foreach (var s in Directory.GetDirectories(d))
                if (RealDir(s)) Walk(s, depth + 1, want, into);
            if (depth == want - 1)
                foreach (var f in Directory.GetFiles(d))
                    try { if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0) into.Add(f); } catch { }
        }
        static string OllamaName(string man, string f)
        {
            string rel = f.Substring(man.Length).TrimStart('\\', '/');
            var p = rel.Split('\\', '/');
            if (p.Length != 4) return NameText.Plain(rel);
            string name = (p[0] == "registry.ollama.ai" && p[1] == "library") ? p[2] : p[0] == "registry.ollama.ai" ? p[1] + "/" + p[2] : p[0] + "/" + p[1] + "/" + p[2];
            return NameText.Plain(name + ":" + p[3]);
        }

        // LM Studio: <publisher>\<model>\ (model files .gguf etc.)
        public static List<AiModel> LmStudio()
        {
            var list = new List<AiModel>();
            foreach (var root in LmStudioRoots())
                try
                {
                    foreach (var pub in Directory.GetDirectories(root).Where(RealDir))
                        foreach (var mod in Directory.GetDirectories(pub).Where(RealDir))
                        {
                            if (!HasModelFiles(mod)) continue;
                            var m = new AiModel { Tool = "LM Studio", Folder = mod, Name = NameText.Plain(Path.GetFileName(pub) + "/" + Path.GetFileName(mod)) };
                            m.Bytes = m.OwnBytes = Math.Max(0, Fs.SizeOf(mod));
                            try { m.BiggestFile = new DirectoryInfo(mod).GetFiles("*", SearchOption.TopDirectoryOnly).Select(x => x.Length).DefaultIfEmpty(0).Max(); } catch { }
                            try { m.Added = Directory.GetLastWriteTime(mod); } catch { }
                            if (m.Bytes > 0) list.Add(m);
                        }
                }
                catch { }
            return list;
        }

        // Hugging Face: hub\models--<org>--<name> (and datasets--...)
        public static List<AiModel> HuggingFace()
        {
            var list = new List<AiModel>();
            string root = HuggingFaceRoot(); if (root == null) return list;
            try
            {
                foreach (var d in Directory.GetDirectories(root).Where(RealDir))
                {
                    string n = Path.GetFileName(d);
                    bool model = n.StartsWith("models--"), data = n.StartsWith("datasets--");
                    if (!model && !data) continue;
                    var m = new AiModel { Tool = "Hugging Face", Folder = d, Name = NameText.Plain((data ? "dataset: " : "") + n.Substring(model ? 8 : 10).Replace("--", "/")) };
                    m.Bytes = m.OwnBytes = Math.Max(0, Fs.SizeOf(d));
                    string bl = Path.Combine(d, "blobs");
                    try { if (RealDir(bl)) m.BiggestFile = new DirectoryInfo(bl).GetFiles().Select(x => x.Length).DefaultIfEmpty(0).Max(); } catch { }
                    try { m.Added = Directory.GetLastWriteTime(d); } catch { }
                    if (m.Bytes > 0) list.Add(m);
                }
            }
            catch { }
            return list;
        }

        // Ollama for Windows before 0.35.0 has known security holes (2026: its updater could be made to run other programs,
        // and a crafted model download could write outside its folder). Its version is read from the program's file (never run).
        public static readonly Version OllamaSafe = new Version(0, 35, 0);
        public static Func<string> OllamaExeOverride;   // self-test
        public static string OllamaVersion()
        {
            try
            {
                string exe = OllamaExeOverride != null ? OllamaExeOverride() : Path.Combine(UserDirs.Local, "Programs", "Ollama", "ollama.exe");
                if (!File.Exists(exe) || (File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0) return null;
                var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                string v = (vi.ProductVersion ?? vi.FileVersion ?? "").Trim();
                return v.Length == 0 ? null : v;
            }
            catch { return null; }
        }
        public static bool OllamaOutdated(string version)
        {
            if (string.IsNullOrEmpty(version)) return false;
            var m = Regex.Match(version, @"^v?([0-9]{1,4})\.([0-9]{1,4})(?:\.([0-9]{1,6}))?");
            if (!m.Success) return false;
            var v = new Version(Num.I(m.Groups[1].Value), Num.I(m.Groups[2].Value), m.Groups[3].Success ? Num.I(m.Groups[3].Value) : 0);
            return v < OllamaSafe;
        }

        public static long TwinMin = 100L << 20;   // a file this big, the same size in two tools: the same model (self-test: smaller)
        public static List<AiModel> All()
        {
            var l = Ollama().Concat(LmStudio()).Concat(HuggingFace()).OrderByDescending(m => m.Bytes).ToList();
            // the same big file in two tools (to the byte): almost surely the same model downloaded twice
            foreach (var m in l)
            {
                if (m.BiggestFile < TwinMin) continue;
                var twin = l.FirstOrDefault(o => o != m && o.Tool != m.Tool && o.BiggestFile == m.BiggestFile);
                if (twin != null) m.SameAs = twin.Tool + ": " + twin.Name;
            }
            return l;
        }

        // To Undo (on the model's own drive). Ollama: the manifest, and its files no other model uses - checked again now.
        public static long Remove(AiModel m, Action<string> log)
        {
            string[] procs = m.Tool == "Ollama" ? OllamaProcs : m.Tool == "LM Studio" ? LmStudioProcs : new string[0];
            if (procs.Length > 0 && Sys.FindProcesses(procs).Count > 0) throw new IOException(m.Tool + " is open. Close it first.");
            var paths = new List<string>();
            if (m.Tool == "Ollama")
            {
                string root = OllamaRoot();
                if (root == null || string.IsNullOrEmpty(m.Manifest) || !Under(m.Manifest, Path.Combine(root, "manifests"))) throw new IOException("This model isn't where Ollama keeps its models.");
                var now = Ollama();
                var me = now.FirstOrDefault(x => string.Equals(x.Manifest, m.Manifest, StringComparison.OrdinalIgnoreCase));
                if (me == null) throw new IOException("This model is no longer there.");
                paths.Add(me.Manifest);
                string blobs = Path.Combine(root, "blobs");
                var others = new HashSet<string>(now.Where(o => o != me).SelectMany(o => o.Blobs), StringComparer.OrdinalIgnoreCase);
                foreach (var b in me.Blobs)
                    if (Under(b, blobs) && !others.Contains(b)) paths.Add(b);
            }
            else
            {
                var roots = m.Tool == "LM Studio" ? LmStudioRoots() : new[] { HuggingFaceRoot() }.Where(r => r != null).ToList();
                // LM Studio: <root>\<publisher>\<model>; Hugging Face: <root>\models--... - exactly there, nothing else
                bool ok = roots.Any(r => m.Tool == "LM Studio" ? Parent(Parent(m.Folder)) == Norm(r) : Parent(m.Folder) == Norm(r));
                if (!ok || !RealDir(m.Folder) || !SafeDelete.RealPathMatches(m.Folder) || (m.Tool == "LM Studio" && !HasModelFiles(m.Folder)))
                    throw new IOException("This model isn't where " + m.Tool + " keeps its models.");
                paths.Add(m.Folder);
            }
            var batch = Quarantine.BeginFor("AI model: " + m.Tool + " " + m.Name, "ai-model", paths);
            long moved = 0;
            try { foreach (var p in paths) moved += Quarantine.MoveIn(batch, p, log); }
            finally { if (batch.Items.Count > 0) Quarantine.Commit(batch); else Quarantine.Discard(batch); }
            // an Ollama model folder left empty (manifests\host\ns\model) goes too
            if (m.Tool == "Ollama") try { SafeDelete.RemoveEmptyDir(Path.GetDirectoryName(m.Manifest)); } catch { }
            return moved;
        }
        static string Norm(string p) { try { return Path.GetFullPath(p).TrimEnd('\\', '/').ToLowerInvariant(); } catch { return ""; } }
        static string Parent(string p) { try { return Norm(Path.GetDirectoryName(Path.GetFullPath(p).TrimEnd('\\', '/'))); } catch { return ""; } }
        static bool Under(string p, string root)
        {
            string a = Norm(p), r = Norm(root);
            return r.Length > 0 && a.StartsWith(r + Path.DirectorySeparatorChar) && !a.Contains("..");
        }
    }
}
