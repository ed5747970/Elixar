// Self-test for 1.2.79: Windows 11's new space hogs (Recall, Point-in-time restore, the permissions-log bug), local AI
// models, "Show files", Undo search, AI code editors' caches - and fuzzing: every parser of text from outside Elixar gets
// thousands of broken, crafted and random inputs and must neither crash nor stall.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CDriveCleaner
{
    public static class SelfTest1279
    {
        static void Run(Action<bool, string> check, string name, Func<string> test)
        {
            string why;
            try { why = test(); }
            catch (Exception ex)
            {
                var at = (ex.StackTrace ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Contains("CDriveCleaner.")).Take(4);
                why = "ERROR " + ex.GetType().Name + ": " + ex.Message + " @ " + string.Join(" < ", at);
            }
            check(why == null, name + (why == null ? "" : "  (" + why + ")"));
        }

        static readonly DateTime Now = new DateTime(2026, 12, 11, 10, 0, 0);

        public static void All(string root, Action<bool, string> check)
        {
            string R = Path.Combine(root, "t1279"); Directory.CreateDirectory(R);

            Run(check, "Windows' permissions-log bug: a huge log is found, the advice depends on whether Windows' fix is installed, and it is never deleted", () =>
            {
                PermissionsLogBug.SizeOverride = () => 66L << 30;
                try
                {
                    PermissionsLogBug.BuildOverride = () => new[] { 26100, 8000 };
                    if (PermissionsLogBug.FixInstalled()) return "26100.8000 has no fix";
                    if (!PermissionsLogBug.Describe(66L << 30).Contains("Install Windows updates")) return "advice without the fix: " + PermissionsLogBug.Describe(66L << 30);
                    var rep = Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, PermissionsLog = 66L << 30, PermissionsFix = false }, Now, null);
                    var f = rep.Items.FirstOrDefault(i => i.Key == "permlog");
                    if (f == null || f.Act != HAct.WindowsUpdate || f.Level != HLevel.Warn) return "health finding without the fix";
                    foreach (var b in new[] { new[] { 26100, 8737 }, new[] { 26200, 9100 }, new[] { 26300, 10248 } })
                    {
                        var bb = b; PermissionsLogBug.BuildOverride = () => bb;
                        if (!PermissionsLogBug.FixInstalled()) return b[0] + "." + b[1] + " has the fix";
                    }
                    // 26H2 before the fix, and 26H1 (build 28000) or an unknown build, where Microsoft never said: not assumed
                    foreach (var b in new[] { new[] { 26300, 8000 }, new[] { 28000, 3779 }, new[] { 29500, 1 } })
                    {
                        var bb = b; PermissionsLogBug.BuildOverride = () => bb;
                        if (PermissionsLogBug.FixInstalled()) return b[0] + "." + b[1] + " isn't known to have the fix";
                    }
                    PermissionsLogBug.BuildOverride = () => new[] { 22631, 6000 };
                    if (PermissionsLogBug.FixInstalled()) return "Windows 11 23H2: the fix isn't known there";
                    rep = Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, PermissionsLog = 66L << 30, PermissionsFix = true }, Now, null);
                    f = rep.Items.FirstOrDefault(i => i.Key == "permlog");
                    if (f == null || f.Act != HAct.None || !f.Detail.Contains("shrinks it by itself")) return "health finding with the fix";
                    if (Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, PermissionsLog = 5L << 20 }, Now, null).Items.Any(i => i.Key == "permlog")) return "a normal log was reported";
                    if (!PermissionsLogBug.File.EndsWith(Path.Combine("CapabilityAccessManager", "CapabilityAccessManager.db-wal"))) return "path";
                    // nothing in Elixar can delete it: no Cleaner item points there
                    if (Catalog.Build().Any(i => (i.Where ?? "").IndexOf("CapabilityAccessManager", StringComparison.OrdinalIgnoreCase) >= 0)) return "a Cleaner item points at it";
                    if (Win.IsWindows) { PermissionsLogBug.SizeOverride = null; if (PermissionsLogBug.Size() < -1) return "real size"; }
                    return null;
                }
                finally { PermissionsLogBug.SizeOverride = null; PermissionsLogBug.BuildOverride = null; }
            });

            Run(check, "Recall snapshots: shown when they take over 10 GB (your decision; opens Windows' own settings), never deleted by Elixar; the space map explains Recall, restore points, the log bug and AI models", () =>
            {
                var rep = Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, Recall = 40L << 30 }, Now, null);
                var f = rep.Items.FirstOrDefault(i => i.Key == "recall");
                if (f == null || f.Act != HAct.RecallSettings || !f.CanIgnore || f.Penalty != 0) return "Recall finding";
                if (Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, Recall = 3L << 30 }, Now, null).Items.Any(i => i.Key == "recall")) return "a small Recall store was reported";
                if (Catalog.Build().Any(i => (i.Where ?? "").IndexOf("CoreAIPlatform", StringComparison.OrdinalIgnoreCase) >= 0)) return "a Cleaner item points at Recall";
                RecallSpace.SizeOverride = () => 0;
                try { if (!RecallSpace.Describe(RecallSpace.Size()).Contains("No Recall")) return "no Recall"; } finally { RecallSpace.SizeOverride = null; }
                var want = new Dictionary<string, string>
                {
                    { @"C:\ProgramData\Microsoft\Windows\CapabilityAccessManager\CapabilityAccessManager.db-wal", "critical" },
                    { @"C:\Users\dana\AppData\Local\CoreAIPlatform.00\UKP\{A1}\ImageStore\x", "critical" },
                    { @"C:\System Volume Information\{3808876b-c176-4e48-b7ae-04046e6cc752}", "critical" },
                    { @"C:\Users\dana\.ollama\models\blobs\sha256-00", "review" },
                    { @"C:\Users\dana\.lmstudio\models\pub\m\m.gguf", "review" },
                    { @"C:\Users\dana\.cache\lm-studio\models\pub\m\m.gguf", "review" },
                    { @"C:\Users\dana\.cache\huggingface\hub\models--a--b\blobs\x", "review" },
                };
                foreach (var kv in want)
                {
                    string tier, reason; Scanner.Classify(kv.Key, out tier, out reason);
                    if (tier != kv.Value) return kv.Key + ": " + tier + " (" + reason + ")";
                }
                return null;
            });

            Run(check, "Local AI models: Ollama, LM Studio and Hugging Face models are listed with their sizes, the same model in two tools is spotted, and a crafted Ollama file can't point outside its folder", () =>
            {
                string home = Fake(R, "ai-home");
                AiModels.HomeOverride = () => home; AiModels.EnvOverride = n => null; AiModels.TwinMin = 1000;
                try
                {
                    var l = AiModels.All();
                    var ol = l.Where(m => m.Tool == "Ollama").ToList();
                    if (ol.Count != 3) return "Ollama models: " + string.Join(", ", ol.Select(m => m.Name));
                    var a = ol.FirstOrDefault(m => m.Name == "llama3:latest"); var b = ol.FirstOrDefault(m => m.Name == "llama3:8b"); var evil = ol.FirstOrDefault(m => m.Name == "evil:latest");
                    if (a == null || b == null || evil == null) return "names: " + string.Join(", ", ol.Select(m => m.Name));
                    if (a.Bytes != 5000 + 300 || b.Bytes != 7000 + 300) return "sizes " + a.Bytes + " " + b.Bytes;
                    if (a.OwnBytes != 5000 || b.OwnBytes != 7000) return "what removing frees: " + a.OwnBytes + " " + b.OwnBytes;
                    // the crafted one: its "../" and odd fingerprints were never turned into paths
                    if (evil.Blobs.Count != 0 || evil.Bytes != 0) return "a crafted fingerprint was followed: " + string.Join(", ", evil.Blobs);
                    var lm = l.FirstOrDefault(m => m.Tool == "LM Studio"); var hf = l.FirstOrDefault(m => m.Tool == "Hugging Face");
                    if (lm == null || lm.Name != "pub/model-x" || lm.Bytes < 5000) return "LM Studio: " + (lm == null ? "none" : lm.Name + " " + lm.Bytes);
                    if (hf == null || hf.Name != "org/name" || hf.Bytes < 4000) return "Hugging Face: " + (hf == null ? "none" : hf.Name);
                    if (!lm.SameAs.Contains("llama3:latest") || !a.SameAs.Contains("model-x")) return "the same model in two tools: " + lm.SameAs + " | " + a.SameAs;
                    if (AiModels.BlobName("sha256:" + new string('a', 64)) != "sha256-" + new string('a', 64)) return "a real fingerprint";
                    foreach (var bad in new[] { "sha256:../../../windows/system32/x", "sha256:" + new string('a', 63), "sha256:" + new string('A', 64), "sha512:" + new string('a', 64), "sha256:" + new string('a', 64) + "\\..", null, "" })
                        if (AiModels.BlobName(bad) != null) return "a crafted fingerprint became a file name: " + bad;
                    return null;
                }
                finally { AiModels.HomeOverride = null; AiModels.EnvOverride = null; AiModels.TwinMin = 100L << 20; }
            });

            Run(check, "Local AI models, removing: an Ollama model's own files go to Undo and a file another model still uses stays; an LM Studio model folder goes to Undo and comes back; a model outside the tools' folders is refused", () =>
            {
                string home = Fake(R, "ai-home-2");
                string undo = Path.Combine(R, "ai-undo"); if (Directory.Exists(undo)) Directory.Delete(undo, true); Directory.CreateDirectory(undo);
                AiModels.HomeOverride = () => home; AiModels.EnvOverride = n => null; Quarantine.OverrideRoot = undo;
                try
                {
                    var a = AiModels.Ollama().First(m => m.Name == "llama3:latest");
                    string own = a.Blobs.First(x => new FileInfo(x).Length == 5000), shared = a.Blobs.First(x => new FileInfo(x).Length == 300);
                    long moved = AiModels.Remove(a, null);
                    if (File.Exists(a.Manifest) || File.Exists(own)) return "the model is still there";
                    if (!File.Exists(shared)) return "a file the other model uses was removed";
                    if (moved < 5000) return "moved " + moved;
                    if (!AiModels.Ollama().Any(m => m.Name == "llama3:8b")) return "the other model is gone";
                    var lm = AiModels.LmStudio().First();
                    AiModels.Remove(lm, null);
                    if (Directory.Exists(lm.Folder)) return "LM Studio model still there";
                    var batch = Quarantine.List().FirstOrDefault(x => x.Kind == "ai-model" && x.Label.Contains("model-x"));
                    if (batch == null) return "not in Undo";
                    Quarantine.Restore(batch, null);
                    if (!Directory.Exists(lm.Folder)) return "Undo didn't bring it back";
                    // a made-up model somewhere else: refused
                    string outside = Path.Combine(R, "not-a-model"); Directory.CreateDirectory(outside); File.WriteAllText(Path.Combine(outside, "keep.txt"), "x");
                    foreach (var fake in new[] { new AiModel { Tool = "LM Studio", Name = "x", Folder = outside }, new AiModel { Tool = "Hugging Face", Name = "x", Folder = outside },
                                                 new AiModel { Tool = "Ollama", Name = "x", Manifest = Path.Combine(outside, "keep.txt") } })
                    {
                        try { AiModels.Remove(fake, null); return "a " + fake.Tool + " model outside its folder was removed"; } catch (IOException) { }
                    }
                    if (!File.Exists(Path.Combine(outside, "keep.txt"))) return "the outside file is gone";
                    return null;
                }
                finally { AiModels.HomeOverride = null; AiModels.EnvOverride = null; Quarantine.OverrideRoot = null; }
            });

            Run(check, "Local AI models, Windows: a model folder that is a link, or a custom models folder that leads into Windows, is never listed or removed", () =>
            {
                if (!Win.IsWindows) return null;
                string home = Fake(R, "ai-home-3");
                string victim = Path.Combine(R, "ai-victim"); Directory.CreateDirectory(Path.Combine(victim, "inner")); File.WriteAllText(Path.Combine(victim, "inner", "w.gguf"), new string('v', 9000));
                string link = Path.Combine(home, ".lmstudio", "models", "pub", "linked");
                Sys.Run("cmd.exe", "/c mklink /J \"" + link + "\" \"" + victim + "\"", 15000);
                if (!Directory.Exists(link)) return null;
                AiModels.HomeOverride = () => home;
                AiModels.EnvOverride = n => n == "OLLAMA_MODELS" ? Environment.GetFolderPath(Environment.SpecialFolder.Windows) : null;
                try
                {
                    if (AiModels.LmStudio().Any(m => m.Name.Contains("linked"))) return "a linked model folder was listed";
                    if (AiModels.OllamaRoot() != Path.Combine(home, ".ollama", "models")) return "a models folder in Windows was used: " + AiModels.OllamaRoot();
                    try { AiModels.Remove(new AiModel { Tool = "LM Studio", Name = "x", Folder = link }, null); return "removed through a link"; } catch (IOException) { }
                    if (!File.Exists(Path.Combine(victim, "inner", "w.gguf"))) return "the folder behind the link was touched";
                    return null;
                }
                finally { AiModels.HomeOverride = null; AiModels.EnvOverride = null; try { Directory.Delete(link, false); } catch { } }
            });

            Run(check, "Local AI models: a models folder set (by any program) to a drive's top, to another account's folders or to a folder of photos shows nothing to remove", () =>
            {
                string users = Path.Combine(R, "Users"), me = Path.Combine(users, "dana"), other = Path.Combine(users, "eli");
                if (Directory.Exists(users)) Directory.Delete(users, true);
                string theirs = Path.Combine(other, ".ollama", "models"); Directory.CreateDirectory(Path.Combine(theirs, "blobs")); Directory.CreateDirectory(Path.Combine(theirs, "manifests"));
                string photos = Path.Combine(R, "Pictures-root"); Directory.CreateDirectory(Path.Combine(photos, "2024", "Summer")); File.WriteAllText(Path.Combine(photos, "2024", "Summer", "beach.jpg"), new string('p', 9000));
                Directory.CreateDirectory(Path.Combine(me, ".lmstudio"));
                File.WriteAllText(Path.Combine(me, ".lmstudio", "settings.json"), "{\"downloadsFolder\": " + new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(photos) + "}");
                AiModels.HomeOverride = () => me;
                AiModels.EnvOverride = n => n == "OLLAMA_MODELS" ? theirs : n == "HF_HUB_CACHE" ? Path.GetPathRoot(R) : null;
                try
                {
                    if (AiModels.OllamaRoot() != null) return "another account's models folder was used: " + AiModels.OllamaRoot();
                    if (AiModels.HuggingFaceRoot() != null) return "a drive's top was used: " + AiModels.HuggingFaceRoot();
                    if (AiModels.LmStudio().Count != 0) return "a folder of photos was shown as a model: " + string.Join(", ", AiModels.LmStudio().Select(m => m.Name));
                    try { AiModels.Remove(new AiModel { Tool = "LM Studio", Name = "2024/Summer", Folder = Path.Combine(photos, "2024", "Summer") }, null); return "photos removed"; } catch (IOException) { }
                    if (!File.Exists(Path.Combine(photos, "2024", "Summer", "beach.jpg"))) return "a photo is gone";
                    return null;
                }
                finally { AiModels.HomeOverride = null; AiModels.EnvOverride = null; }
            });

            Run(check, "Show files: an item lists its biggest files (from its own list or its Where folder), read only, links never followed, at most 500", () =>
            {
                string d = Path.Combine(R, "show"); if (Directory.Exists(d)) Directory.Delete(d, true);
                Directory.CreateDirectory(Path.Combine(d, "sub"));
                for (int i = 0; i < 600; i++) File.WriteAllBytes(Path.Combine(d, i % 2 == 0 ? "sub" : "", "f" + i + ".tmp"), new byte[i]);
                var it = new CleanItem { Name = "x", Where = d };
                var p = FilesView.PathsOf(it);
                if (p.Count != 1 || p[0] != d) return "Where folder: " + string.Join(", ", p);
                int looked; var l = FilesView.Biggest(p, out looked);
                if (looked != 600 || l.Count != 500 || l[0].Size != 599) return "biggest: " + looked + " " + l.Count + " " + (l.Count > 0 ? l[0].Size : -1);
                if (File.ReadAllBytes(Path.Combine(d, "sub", "f598.tmp")).Length != 598) return "a file was changed";
                var it2 = new CleanItem { Name = "y", Where = "Browser profiles", Paths = () => new[] { Path.Combine(d, "f1.tmp"), Path.Combine(d, "nope") } };
                if (FilesView.PathsOf(it2).Count != 2 || FilesView.Biggest(FilesView.PathsOf(it2), out looked).Count != 1) return "own list";
                if (FilesView.PathsOf(new CleanItem { Name = "z", Where = "Browser profiles" }).Count != 0) return "a Where that isn't a folder";
                // every Cleaner item's list can be read without an error
                bool was = Catalog.WindowsOnLinux; Catalog.WindowsOnLinux = true;
                try { foreach (var c in Catalog.Build().Where(c => c.Paths != null)) { try { c.Paths().Take(5).ToList(); } catch (Exception ex) { return c.Name + ": " + ex.Message; } } }
                finally { Catalog.WindowsOnLinux = was; }
                if (Win.IsWindows)
                {
                    string victim = Path.Combine(R, "show-victim"); Directory.CreateDirectory(victim); File.WriteAllBytes(Path.Combine(victim, "secret.bin"), new byte[9999]);
                    Sys.Run("cmd.exe", "/c mklink /J \"" + Path.Combine(d, "lnk") + "\" \"" + victim + "\"", 15000);
                    if (FilesView.Biggest(new[] { d }, out looked).Any(e => e.Path.Contains("secret"))) return "followed a link";
                }
                return null;
            });

            Run(check, "Undo: Find matches what was removed or any file in it (any letter case); AI code editors' caches are a Safe, per-account item that waits for the editor to close", () =>
            {
                var b = new UndoBatch { Label = "Old installers", Items = new List<string[]> { new[] { "1-x", @"C:\Users\dana\Downloads\Report-2026.pdf", "10" } } };
                if (!Quarantine.Matches(b, "") || !Quarantine.Matches(b, "installers") || !Quarantine.Matches(b, "report-2026") || Quarantine.Matches(b, "vacation")) return "matches";
                var ed = Caches.Items().FirstOrDefault(i => i.Name.StartsWith("AI code editors' caches"));
                if (ed == null || ed.Tier != Tier.Safe || !ed.PerAccount || !ed.Procs.Contains("Cursor") || ed.Paths == null) return "AI editors item";
                if (ed.DefaultOn) return "the weekly clean set must stay the same";
                return null;
            });

            Run(check, "Databases from your folders: a write-ahead log with another page size (the SQLite memory-read hole, CVE-2026-119375) or a database with an impossible page size is refused before SQLite reads it; Ollama before 0.35.0 is flagged as outdated", () =>
            {
                string dir = Path.Combine(R, "dbhdr"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "History");
                using (var db = new SqliteDb(f, true)) { db.Exec("CREATE TABLE t (id INTEGER PRIMARY KEY, b BLOB)"); db.Exec("INSERT INTO t VALUES (1, randomblob(100))"); }
                CookieKeep.CheckHeaders(f);   // a normal one passes
                var wal = new byte[32 + 24 + 512];
                new byte[] { 0x37, 0x7f, 0x06, 0x82, 0x00, 0x2d, 0xe2, 0x18, 0x00, 0x00, 0x02, 0x00 }.CopyTo(wal, 0);   // magic, 3007000, page 512
                File.WriteAllBytes(f + "-wal", wal);
                try { CookieKeep.CheckHeaders(f); return "a log with another page size was accepted"; } catch (IOException) { }
                string undo = Path.Combine(dir, "undo"); Directory.CreateDirectory(undo);
                CookieKeep.WorkOverride = Path.Combine(dir, "work"); Quarantine.OverrideRoot = undo; CookieKeep.FreeOverride = () => 100L << 30;
                try
                {
                    long len = new FileInfo(f).Length; var log = new List<string>();
                    CookieKeep.Shrink(new[] { f }, null, log.Add);
                    if (new FileInfo(f).Length != len || !File.Exists(f + "-wal")) return "packed with a crafted log";
                    if (!string.Join(" ", log).Contains("log isn't a normal one") && !string.Join(" ", log).Contains("already tight")) return "log: " + string.Join(" | ", log);
                }
                finally { CookieKeep.WorkOverride = null; Quarantine.OverrideRoot = null; CookieKeep.FreeOverride = null; }
                File.Delete(f + "-wal");
                var bytes = File.ReadAllBytes(f); bytes[16] = 0x03; bytes[17] = 0xE8; File.WriteAllBytes(f, bytes);   // page size 1000
                try { CookieKeep.CheckHeaders(f); return "an impossible page size was accepted"; } catch (IOException) { }
                foreach (var v in new[] { "0.22.0", "0.34.9", "v0.12.10", "0.6" }) if (!AiModels.OllamaOutdated(v)) return v + " isn't flagged";
                foreach (var v in new[] { "0.35.0", "0.36.1", "1.0", "", null, "abc", "99999999999.1" }) if (AiModels.OllamaOutdated(v)) return (v ?? "null") + " is flagged";
                AiModels.OllamaExeOverride = () => Path.Combine(dir, "nope.exe");
                try { if (AiModels.OllamaVersion() != null) return "a missing program has a version"; } finally { AiModels.OllamaExeOverride = null; }
                return null;
            });

            Run(check, "Windows support: a version that no longer gets security updates is reported (Windows 10, 24H2 Home and Pro since 13 October 2026), with a heads-up 60 days before; supported versions, LTSC and Server never are", () =>
            {
                Func<int, string, WindowsSupport.Verdict> v = (b, ed) => WindowsSupport.Check(new WindowsSupport.Info { Build = b, Edition = ed, Kind = "Client" }, Now);
                var w = v(26100, "Professional");
                if (w == null || !w.Ended || w.Name != "Windows 11 24H2") return "24H2 Pro";
                if (v(26100, "Core") == null || v(26100, "ProfessionalWorkstation") == null || v(26100, "ProfessionalEducation") == null) return "24H2 Home, Pro for Workstations, Pro Education";
                if (v(26100, "Enterprise") != null || v(26100, "Education") != null) return "24H2 Enterprise and Education have until October 2027";
                w = v(22631, "Enterprise"); if (w == null || !w.Ended) return "23H2 Enterprise ended 10 November 2026";
                w = v(19045, "Core"); if (w == null || !w.Ended || w.MaybeEsu || w.Name != "Windows 10") return "Windows 10 Home";
                w = v(19045, "Enterprise"); if (w == null || !w.MaybeEsu) return "Windows 10 Enterprise: organizations can still buy updates";
                w = v(19045, "Professional"); if (w == null || !w.MaybeEsu || !w.Ended) return "Windows 10 Pro: an organization can still buy updates for it too";
                w = v(19045, "CoreSingleLanguage"); if (w == null || w.MaybeEsu) return "Windows 10 Home (single language) can't get more updates";
                foreach (var ok in new[] { 26200, 26300, 28000, 30000 }) if (v(ok, "Professional") != null) return ok + " is supported";
                foreach (var ed in new[] { "EnterpriseS", "IoTEnterpriseS", "EnterpriseSN", "IoTEnterpriseSK" }) if (v(19044, ed) != null || v(26100, ed) != null) return ed + " is LTSC";
                if (WindowsSupport.Check(new WindowsSupport.Info { Build = 26100, Edition = "ServerDatacenter", Kind = "Server" }, Now) != null) return "Server";
                if (WindowsSupport.Check(null, Now) != null || v(0, "") != null) return "unknown";
                // 60 days before: a heads-up, not an alarm
                w = WindowsSupport.Check(new WindowsSupport.Info { Build = 26100, Edition = "Professional", Kind = "Client" }, new DateTime(2026, 9, 1));
                if (w == null || w.Ended || w.DaysLeft != 42) return "heads-up: " + (w == null ? "none" : w.DaysLeft.ToString());
                if (WindowsSupport.Check(new WindowsSupport.Info { Build = 26100, Edition = "Professional", Kind = "Client" }, new DateTime(2026, 6, 1)) != null) return "too early for a heads-up";
                var rep = Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, Uac = true, Windows = new WindowsSupport.Info { Build = 26100, Edition = "Core", Kind = "Client" } }, Now, null);
                var f = rep.Items.FirstOrDefault(i => i.Key == "winsupport");
                if (f == null || f.Level != HLevel.Bad || f.Act != HAct.WindowsUpdate || !f.Detail.Contains("13 October 2026")) return "health finding: " + (f == null ? "none" : f.Level + " " + f.Detail);
                rep = Health.Evaluate(new HealthFacts { Free = 100L << 30, Total = 500L << 30, Uac = true, Windows = new WindowsSupport.Info { Build = 26200, Edition = "Core", Kind = "Client" } }, Now, null);
                if (rep.Items.Any(i => i.Key == "winsupport")) return "25H2 reported";
                if (!Privacy.ClipboardHistoryScript.Contains("'refused'")) return "a refused clipboard clear would be reported as cleared";
                // the bad escape the Windows fuzz run found (seed 865812): one kind of error, whatever the runtime throws
                foreach (var bad in new[] { "{\"tag_name\":\"v1.2.79\",\"html_\\url\":\"x\"}", "{\"a\":\"\\u12\"}", "{\"a\":\"\\uZZZZ\"}", "{\"a\":1e999999}", "[1,2" })
                    try { Updates.ParseRelease(bad); return "broken JSON was read: " + bad; }
                    catch (InvalidOperationException) { }
                    catch (Exception e) { return "broken JSON threw " + e.GetType().Name + ": " + bad; }
                if (Win.IsWindows && WindowsSupport.Read() == null) return "this Windows' own version couldn't be read";
                return null;
            });

            Run(check, "New windows, sturdier: closed before their list is ready (no crash), the AI models window can't close while models are moving, Show files stops in a tree of empty folders, and 2000 Ollama models are counted quickly", () =>
            {
                // closed before the list was ready
                using (var fv = new FilesViewForm(new CleanItem { Name = "x", Where = R }, new System.Drawing.Font("Arial", 9), null)) { fv.Dispose(); var post = typeof(FilesViewForm).GetMethod("Post", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); post.Invoke(fv, new object[] { (Action)(() => { throw new Exception("ran on a closed window"); }) }); }
                using (var am = new AiModelsForm(new System.Drawing.Font("Arial", 9), null, null))
                {
                    var bf = typeof(AiModelsForm).GetField("busy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    bf.SetValue(am, true);
                    var e = new System.Windows.Forms.FormClosingEventArgs(System.Windows.Forms.CloseReason.UserClosing, false);
                    typeof(System.Windows.Forms.Form).GetMethod("OnFormClosing", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(am, new object[] { e });
                    if (!e.Cancel) return "the AI models window closed while models were moving";
                    bf.SetValue(am, false);
                    e = new System.Windows.Forms.FormClosingEventArgs(System.Windows.Forms.CloseReason.UserClosing, false);
                    typeof(System.Windows.Forms.Form).GetMethod("OnFormClosing", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(am, new object[] { e });
                    if (e.Cancel) return "the AI models window can't close";
                }
                // a tree of empty folders
                string deep = Path.Combine(R, "emptytree"); if (Directory.Exists(deep)) Directory.Delete(deep, true);
                for (int i = 0; i < FilesView.MaxFolders + 300; i++) Directory.CreateDirectory(Path.Combine(deep, (i / 100).ToString(), (i % 100).ToString()));
                Directory.CreateDirectory(Path.Combine(deep, "zz")); File.WriteAllText(Path.Combine(deep, "zz", "a.txt"), "x");
                int looked; var sw = System.Diagnostics.Stopwatch.StartNew();
                FilesView.Biggest(new[] { deep }, out looked);
                if (sw.Elapsed.TotalSeconds > 20) return "empty folders took " + sw.Elapsed.TotalSeconds + " s";
                Directory.Delete(deep, true);
                // 2000 Ollama models sharing one file
                string home = Path.Combine(R, "ai-many"); if (Directory.Exists(home)) Directory.Delete(home, true);
                string mroot = Path.Combine(home, ".ollama", "models"), blobs = Path.Combine(mroot, "blobs"); Directory.CreateDirectory(blobs);
                string shared = new string('c', 64); File.WriteAllBytes(Path.Combine(blobs, "sha256-" + shared), new byte[10]);
                for (int i = 0; i < 2000; i++)
                {
                    string own = i.ToString("x64").Substring(0, 64).Replace(' ', '0');
                    own = own.PadLeft(64, '0'); own = own.Length > 64 ? own.Substring(own.Length - 64) : own;
                    File.WriteAllBytes(Path.Combine(blobs, "sha256-" + own), new byte[3]);
                    string md = Path.Combine(mroot, "manifests", "registry.ollama.ai", "library", "m" + i); Directory.CreateDirectory(md);
                    File.WriteAllText(Path.Combine(md, "latest"), "{\"layers\":[{\"digest\":\"sha256:" + own + "\"},{\"digest\":\"sha256:" + shared + "\"}]}");
                }
                AiModels.HomeOverride = () => home; AiModels.EnvOverride = n => null;
                try
                {
                    sw = System.Diagnostics.Stopwatch.StartNew();
                    var l = AiModels.Ollama();
                    if (l.Count != 2000) return "models: " + l.Count;
                    if (l.Any(m => m.OwnBytes != 3 || m.Bytes != 13)) return "what removing frees: " + l[0].OwnBytes + " of " + l[0].Bytes;
                    if (sw.Elapsed.TotalSeconds > 30) return "2000 models took " + sw.Elapsed.TotalSeconds + " s";
                }
                finally { AiModels.HomeOverride = null; AiModels.EnvOverride = null; Directory.Delete(home, true); }
                return null;
            });

            Run(check, "Undo puts back only from inside its own batch (a stored name that's a path or \"..\" is left out), and old update downloads are cleaned (older than a day, only Elixar's own folders, never the running one)", () =>
            {
                foreach (var good in new[] { "1-cache", "12-Cookies", "1-hosts", "oem12.inf", "3-a-b-c" }) if (!Quarantine.PlainStored(good)) return "refused " + good;
                foreach (var bad in new[] { "", ".", "..", "..\\x", "../x", "a\\b", "a/b", "C:x", "C:\\Windows\\x", "\\\\server\\s", " 1-x", "1-x ", "a\0b", new string('a', 256) })
                    if (Quarantine.PlainStored(bad)) return "allowed " + bad.Replace("\0", "\\0");
                // a batch whose list points outside it: those entries are left out and nothing moves
                Quarantine.OverrideRoot = Path.Combine(R, "undo-plain");
                try
                {
                    string outside = Path.Combine(R, "plain-outside.txt"), back = Path.Combine(R, "plain-back.txt");
                    File.WriteAllText(outside, "keep"); if (File.Exists(back)) File.Delete(back);
                    var b = Quarantine.Begin("plain test", "cache", 10);
                    b.Items.Add(new[] { Path.Combine("..", "..", Path.GetFileName(R), "plain-outside.txt"), back, "4" });
                    b.Items.Add(new[] { outside, back, "4" });
                    Quarantine.Restore(b, null);
                    if (!File.Exists(outside) || File.Exists(back)) return "something outside the batch was put back";
                }
                finally { Quarantine.OverrideRoot = null; }
                // update downloads
                string up = Path.Combine(R, "update-clean"); if (Directory.Exists(up)) Directory.Delete(up, true);
                string oldOne = Path.Combine(up, new string('a', 32)), newOne = Path.Combine(up, new string('b', 32)), other = Path.Combine(up, "keep-me");
                foreach (var d in new[] { oldOne, newOne, other }) { Directory.CreateDirectory(Path.Combine(d, "x")); File.WriteAllText(Path.Combine(d, "x", "f"), "1"); }
                Directory.SetLastWriteTimeUtc(oldOne, DateTime.UtcNow.AddDays(-3)); Directory.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-3));
                int gone = Updates.CleanOld(up);
                if (gone != 1 || Directory.Exists(oldOne) || !Directory.Exists(newOne) || !Directory.Exists(other)) return "cleaned " + gone;
                Directory.Delete(up, true);
                return null;
            });

            Run(check, "Deleting a read-only file never changes its attributes first: a second name (hard link) of a read-only, hidden, system file goes without the other name losing them; on Windows too old to skip read-only, such a file is left alone", () =>
            {
                if (!Win.IsWindows) return null;   // hard links and attributes: Windows only
                string d = Path.Combine(R, "ro-links"); if (Directory.Exists(d)) { foreach (var f in Directory.GetFiles(d)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(d, true); }
                Directory.CreateDirectory(d);
                string victim = Path.Combine(d, "victim.txt"); File.WriteAllText(victim, "keep");
                var attrs = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System;
                File.SetAttributes(victim, attrs);
                try
                {
                    foreach (bool old in new[] { false, true })
                    {
                        string hl = Path.Combine(d, "second-" + old + ".txt");
                        try { Sys.Run("cmd.exe", "/c mklink /H \"" + hl + "\" \"" + victim + "\"", 15000); } catch { }
                        if (!File.Exists(hl)) return null;   // can't make hard links here
                        SafeDelete.DispositionExForTest = old;
                        bool gone;
                        try { gone = SafeDelete.Delete(hl); } finally { SafeDelete.DispositionExForTest = false; }
                        // (making a second name sets the Archive flag: Windows' own doing, not the delete's)
                        if ((File.GetAttributes(victim) & attrs) != attrs) return (old ? "old Windows: " : "") + "the other name's file lost its attributes: " + File.GetAttributes(victim);
                        if (!File.Exists(victim) || File.ReadAllText(victim) != "keep") return "the other name's file is gone";
                        if (!old && (!gone || File.Exists(hl))) return "the second name wasn't deleted";
                        if (old && (gone || !File.Exists(hl))) return "old Windows: deleted by clearing the shared attributes";
                    }
                    // a plain read-only file still goes, both ways
                    foreach (bool old in new[] { false, true })
                    {
                        string ro = Path.Combine(d, "plain-" + old + ".txt"); File.WriteAllText(ro, "x"); File.SetAttributes(ro, FileAttributes.ReadOnly | FileAttributes.Hidden);
                        SafeDelete.DispositionExForTest = old;
                        try { if (!SafeDelete.Delete(ro) || File.Exists(ro)) return (old ? "old Windows: " : "") + "a plain read-only file wasn't deleted"; }
                        finally { SafeDelete.DispositionExForTest = false; }
                    }
                }
                finally { foreach (var f in Directory.GetFiles(d)) try { File.SetAttributes(f, FileAttributes.Normal); } catch { } try { Directory.Delete(d, true); } catch { } }
                return null;
            });

            Run(check, "Uninstall's last step (removing Elixar's folder by name, after it closes) runs only on a real folder: not a link, and on Windows only one that only administrators can change", () =>
            {
                string d = Path.Combine(R, "rm-by-name"); Directory.CreateDirectory(d);
                if (Win.IsWindows) { if (Setup.RemoveByNameOk(d) && !Locked.IsLocked(d)) return "a folder others can change"; }
                else if (!Setup.RemoveByNameOk(d)) return "a plain folder refused";
                if (Setup.RemoveByNameOk(Path.Combine(R, "no-such-folder"))) return "a folder that isn't there";
                if (!Win.IsWindows)
                {
                    string ln = Path.Combine(R, "rm-by-name-link"); if (File.Exists(ln) || Directory.Exists(ln)) File.Delete(ln);
                    try { Sys.Run("ln", "-s \"" + d + "\" \"" + ln + "\"", 5000); } catch { }
                    if (Directory.Exists(ln) && Setup.RemoveByNameOk(ln)) return "a link";
                    try { File.Delete(ln); } catch { }
                }
                Directory.Delete(d);
                return null;
            });

            Run(check, "Dashboard measures its places several folders at a time, with the same totals as one at a time (files on top and deep down, a link not followed, a missing place)", () =>
            {
                string top = Path.Combine(R, "dash-par"); if (Directory.Exists(top)) Directory.Delete(top, true);
                var rnd = new Random(7);
                for (int i = 0; i < 12; i++)
                {
                    string d = Path.Combine(top, "d" + i, "x" + (i % 3), "y");
                    Directory.CreateDirectory(d);
                    File.WriteAllBytes(Path.Combine(d, "f.bin"), new byte[rnd.Next(1, 5000)]);
                    File.WriteAllBytes(Path.Combine(top, "d" + i, "g.bin"), new byte[rnd.Next(1, 3000)]);
                }
                File.WriteAllBytes(Path.Combine(top, "top.bin"), new byte[1234]);
                string outside = Path.Combine(R, "dash-par-outside"); Directory.CreateDirectory(outside); File.WriteAllBytes(Path.Combine(outside, "big.bin"), new byte[2000000]);
                string link = Path.Combine(top, "link");
                try
                {
                    if (Win.IsWindows) Sys.Run("cmd.exe", "/c mklink /J \"" + link + "\" \"" + outside + "\"", 10000);
                    else Sys.Run("ln", "-s \"" + outside + "\" \"" + link + "\"", 5000);
                }
                catch { }
                long expect = Fs.SizeOf(top);
                if (expect >= 1000000) return "the plain way followed the link";
                var locs = new List<DashLoc> {
                    new DashLoc { Name = "a", Path = top }, new DashLoc { Name = "b", Path = Path.Combine(top, "d3") },
                    new DashLoc { Name = "c", Path = Path.Combine(top, "top.bin") }, new DashLoc { Name = "d", Path = Path.Combine(R, "dash-nothing-here") } };
                int was = DashData.Parallelism;
                foreach (int par in new[] { 1, 6 })
                {
                    DashData.Parallelism = par;
                    try { DashData.MeasureAll(locs, null, null); } finally { DashData.Parallelism = was; }
                    if (locs[0].Bytes != expect) return par + " at a time: " + locs[0].Bytes + " instead of " + expect;
                    if (locs[1].Bytes != Fs.SizeOf(Path.Combine(top, "d3"))) return par + " at a time: a place inside another";
                    if (locs[2].Bytes != 1234) return "a file place: " + locs[2].Bytes;
                    if (locs[3].Bytes != null) return "a missing place has a size";
                }
                try { if (Directory.Exists(link)) { if (Win.IsWindows) Directory.Delete(link); else File.Delete(link); } } catch { }
                Directory.Delete(top, true); Directory.Delete(outside, true);
                return null;
            });

            Run(check, "Round 8: the parallel size count matches the plain one at any depth (and falls back cleanly); every text pattern has a time limit; a policy time with other scripts' digits is refused, not an error", () =>
            {
                // the parallel count, against the plain one, on a deep and wide tree
                string top = Path.Combine(R, "par-deep"); if (Directory.Exists(top)) Directory.Delete(top, true);
                long want = 0; var rnd = new Random(11);
                for (int i = 0; i < 40; i++)
                {
                    string d = top; for (int k = 0; k <= i % 7; k++) d = Path.Combine(d, "l" + k + "-" + (i % 5));
                    Directory.CreateDirectory(d);
                    int n = rnd.Next(1, 9000); File.WriteAllBytes(Path.Combine(d, "f" + i + ".bin"), new byte[n]); want += n;
                }
                foreach (int w in new[] { 1, 2, 8, 32 })
                {
                    long got = Fs.SizeOfParallel(top, w);
                    if (got != want) return w + " workers: " + got + " instead of " + want;
                }
                if (Fs.SizeOfParallel(Path.Combine(R, "par-none"), 8) != 0) return "a missing folder";
                string one = Path.Combine(top, "one.bin"); File.WriteAllBytes(one, new byte[77]);
                if (Fs.SizeOfParallel(one, 8) != 77) return "a file";
                Directory.Delete(top, true);
                // the net under every text pattern (Windows: .NET reads it; Mono ignores it)
                if (Win.IsWindows && System.Text.RegularExpressions.Regex.InfiniteMatchTimeout == new System.Text.RegularExpressions.Regex("a").MatchTimeout) return "text patterns have no default time limit";
                // policy times
                if (ItemRule.TryParse("auto|Sunday|20:00|7") == null) return "a good policy time refused";
                foreach (var bad in new[] { "auto|Sunday|\u0662\u0660:00|7", "auto|Sunday|20:\u0663\u0660|7", "auto|Sunday|\uff12\uff10:00|7" })
                    try { if (ItemRule.TryParse(bad) != null) return "accepted " + bad; }
                    catch (Exception e) { return "a policy time with other digits threw " + e.GetType().Name; }
                return null;
            });

            Run(check, "Round 9: a folder is made with every folder above it held, so swapping one for a link at that moment fails and nothing is made elsewhere; a backup copy gets its time through its own handle", () =>
            {
                string top = Path.Combine(R, "mk-race"), target = Path.Combine(R, "mk-race-target");
                foreach (var d in new[] { top, target }) if (Directory.Exists(d)) Directory.Delete(d, true);
                Directory.CreateDirectory(Path.Combine(top, "a")); Directory.CreateDirectory(target);
                string want = Path.Combine(top, "a", "b", "c.local");
                string swapError = null;
                SafeFile.MakeDirRaceForTest = next =>
                {
                    if (!next.EndsWith("c.local")) return;
                    // the attack: move "a" away and put a link to another folder in its place
                    try { Directory.Move(Path.Combine(top, "a"), Path.Combine(top, "a-moved")); }
                    catch (Exception e) { swapError = e.GetType().Name; return; }
                    try
                    {
                        if (Win.IsWindows) Sys.Run("cmd.exe", "/c mklink /J \"" + Path.Combine(top, "a") + "\" \"" + target + "\"", 10000);
                        else Sys.Run("ln", "-s \"" + target + "\" \"" + Path.Combine(top, "a") + "\"", 5000);
                    }
                    catch { }
                };
                bool threw = false;
                try { SafeFile.MakeDir(want); } catch (IOException) { threw = true; }
                finally { SafeFile.MakeDirRaceForTest = null; }
                bool leaked = Directory.Exists(Path.Combine(target, "b")) || Directory.Exists(Path.Combine(target, "b", "c.local"));
                if (Win.IsWindows)
                {
                    if (swapError == null) return "the folder above could be swapped while it was held";
                    if (threw || !Directory.Exists(want)) return "the folder wasn't made in its real place";
                }
                if (leaked && Win.IsWindows) return "a folder was made through the link";
                // clean up (a link is removed as a link)
                try { var l = Path.Combine(top, "a"); if (!Win.IsWindows && (File.GetAttributes(l) & FileAttributes.ReparsePoint) != 0) File.Delete(l); } catch { }
                try { Directory.Delete(top, true); } catch { } try { Directory.Delete(target, true); } catch { }
                // a copy's time, through its handle
                string src = Path.Combine(R, "time-src.txt"), dst = Path.Combine(R, "time-dst.txt");
                File.WriteAllText(src, "x"); if (File.Exists(dst)) File.Delete(dst);
                var when = new DateTime(2020, 5, 6, 7, 8, 10, DateTimeKind.Utc);
                SafeFile.Copy(src, dst, when);
                if (Math.Abs((File.GetLastWriteTimeUtc(dst) - when).TotalSeconds) > 2) return "the copy's time: " + File.GetLastWriteTimeUtc(dst).ToString("s");
                File.Delete(src); File.Delete(dst);
                // a locked folder is still made and locked (and an existing one re-locked)
                if (Win.IsWindows)
                {
                    string lk = Path.Combine(R, "lock-new", "inner");
                    if (Directory.Exists(Path.Combine(R, "lock-new"))) Directory.Delete(Path.Combine(R, "lock-new"), true);
                    if (!Locked.Lock(lk) || !Locked.IsLocked(lk)) return "a new folder wasn't locked: " + Locked.LockProblem(lk);
                    // an existing folder that isn't locked yet (made by an administrator): locked in place, under the hold
                    string ex = Path.Combine(R, "lock-existing");
                    if (Directory.Exists(ex)) Directory.Delete(ex, true);
                    Directory.CreateDirectory(ex); File.WriteAllText(Path.Combine(ex, "f.txt"), "x");
                    if (Locked.IsLocked(ex)) return "a plain new folder already counts as locked";
                    if (!Locked.Lock(ex) || !Locked.IsLocked(ex) || !File.Exists(Path.Combine(ex, "f.txt"))) return "an existing folder wasn't locked in place: " + Locked.LockProblem(ex);
                }
                return null;
            });

            Fuzz(R, check);
        }

        // a home folder with Ollama (two models sharing a file, one crafted), LM Studio and Hugging Face models
        static string Fake(string R, string name)
        {
            string home = Path.Combine(R, name); if (Directory.Exists(home)) Directory.Delete(home, true);
            string om = Path.Combine(home, ".ollama", "models"), blobs = Path.Combine(om, "blobs");
            Directory.CreateDirectory(blobs);
            Func<char, string> dg = c => new string(c, 64);
            File.WriteAllText(Path.Combine(blobs, "sha256-" + dg('a')), new string('a', 5000));   // llama3:latest's own (same size as the LM Studio model)
            File.WriteAllText(Path.Combine(blobs, "sha256-" + dg('b')), new string('b', 7000));   // llama3:8b's own
            File.WriteAllText(Path.Combine(blobs, "sha256-" + dg('c')), new string('c', 300));    // shared
            Action<string, string> man = (rel, json) => { string f = Path.Combine(om, "manifests", rel); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, json); };
            man(Path.Combine("registry.ollama.ai", "library", "llama3", "latest"), "{\"layers\":[{\"digest\":\"sha256:" + dg('a') + "\"}],\"config\":{\"digest\":\"sha256:" + dg('c') + "\"}}");
            man(Path.Combine("registry.ollama.ai", "library", "llama3", "8b"), "{\"layers\":[{\"digest\":\"sha256:" + dg('b') + "\"},{\"digest\":\"sha256:" + dg('c') + "\"}]}");
            man(Path.Combine("registry.ollama.ai", "library", "evil", "latest"), "{\"layers\":[{\"digest\":\"sha256:../../../../outside\"},{\"digest\":\"sha256:" + dg('d') + "/../x\"},{\"digest\":\"sha256:" + dg('e') + "\"}]}");
            string lm = Path.Combine(home, ".lmstudio", "models", "pub", "model-x"); Directory.CreateDirectory(lm);
            File.WriteAllText(Path.Combine(lm, "model-x.Q4.gguf"), new string('m', 5000));
            string hf = Path.Combine(home, ".cache", "huggingface", "hub", "models--org--name", "blobs"); Directory.CreateDirectory(hf);
            File.WriteAllText(Path.Combine(hf, "abc"), new string('h', 4000));
            Directory.CreateDirectory(Path.Combine(home, ".cache", "huggingface", "hub", ".locks"));
            return home;
        }

        // ---------------- fuzzing ----------------
        // Each parser of outside text gets real-looking inputs broken in random ways (cut, doubled, nasty characters added,
        // made huge). None may throw, and none may take more than 2 seconds for one input. The seed is printed, so a failure
        // can be repeated.
        static readonly string Nasty = "\"'\\/{}[]()<>|*?:;,=%$#@!~`^&\u0000\u202E\u200F\u2028\r\n\t  ..\u00A0é中\uFFFD";
        static string Mutate(Random r, string s)
        {
            var sb = new StringBuilder(s);
            int ops = r.Next(1, 6);
            for (int k = 0; k < ops; k++)
            {
                int at = sb.Length == 0 ? 0 : r.Next(sb.Length + 1);
                switch (r.Next(7))
                {
                    case 0: sb.Insert(at, Nasty[r.Next(Nasty.Length)]); break;
                    case 1: if (sb.Length > 0) sb.Remove(Math.Min(at, sb.Length - 1), Math.Min(sb.Length - Math.Min(at, sb.Length - 1), r.Next(1, 20))); break;
                    case 2: if (sb.Length > 0 && at < sb.Length) sb.Insert(at, sb.ToString(at, Math.Min(sb.Length - at, r.Next(1, 40)))); break;
                    case 3: sb.Insert(at, new string(Nasty[r.Next(Nasty.Length)], r.Next(1, r.Next(10) == 0 ? 20000 : 50))); break;
                    case 4: if (sb.Length > 0) sb.Length = r.Next(sb.Length); break;
                    case 5: { var b = new char[r.Next(1, 30)]; for (int i = 0; i < b.Length; i++) b[i] = (char)r.Next(1, 0x3000); sb.Insert(at, b); break; }
                    case 6: if (r.Next(20) == 0) { string x = sb.ToString(); for (int i = 0; i < 6 && sb.Length < 200000; i++) sb.Append(x); } break;
                }
            }
            return sb.ToString();
        }

        static void Fuzz(string R, Action<bool, string> check)
        {
            int seed = Environment.TickCount & 0x7fffffff;
            int rounds = 400;   // a deep run (by hand): ELIXAR_FUZZ_ROUNDS=5000, ELIXAR_FUZZ_SEED to repeat one
            int deep; if (int.TryParse(Environment.GetEnvironmentVariable("ELIXAR_FUZZ_ROUNDS") ?? "", out deep) && deep > 0 && deep <= 100000) rounds = deep;
            int fixedSeed; if (int.TryParse(Environment.GetEnvironmentVariable("ELIXAR_FUZZ_SEED") ?? "", out fixedSeed)) seed = fixedSeed;
            string bad = null;
            var seeds = new Dictionary<string, string[]>
            {
                { "vdf", new[] { "\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Steam\" \"apps\" { \"228980\" \"0\" } } }", "\"AppState\" { \"appid\" \"300\" \"name\" \"Game\" \"installdir\" \"Game\" \"SizeOnDisk\" \"123\" }" } },
                { "cmd", new[] { "\"C:\\Program Files\\App\\unins000.exe\" /S", "MsiExec.exe /X{12345678-1234-1234-1234-123456789012}", "C:\\Users\\a\\AppData\\Local\\x\\Update.exe --uninstall -s", "rundll32.exe shell32.dll,Control_RunDLL" } },
                { "name", new[] { "7-Zip 23.01 (x64)", "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.38.33130", "Zoom Workplace v6.2.0" } },
                { "phone", new[] { "==T\npackage=com.a.b lastTimeUsed=\"2026-01-01 10:00:00\" totalTimeInForeground=\"+1h\"\npackage=x lastTimeUsed=\"bad\"\n==S\nPackage Names: [\"com.a\",\"com.b\"]\nApp Sizes: [1,2]\nApp Data Sizes: [3,4]\nCache Sizes: [5,6]\n" } },
                { "err", new[] { "Access denied: 'C:\\Users\\dana\\AppData\\x.tmp' (in use)", "\\\\server\\share\\file; C:\\a\\b, D:\\c", "/home/dana/x" } },
                { "mail", new[] { "From: Dana <dana.k@example.co.il> to: x+y@a-b.c.d", "a@b" } },
                { "json", new[] { "{\"Id\":\"abc\",\"Computer\":\"PC1\",\"Free\":1,\"Total\":2,\"Items\":[{\"Name\":\"Temp\",\"Bytes\":5,\"Tier\":\"safe\"}],\"Errors\":[\"x\"]}", "{\"layers\":[{\"digest\":\"sha256:" + new string('a', 64) + "\"}]}" } },
                { "path", new[] { @"C:\Users\dana\AppData\Local\Temp\x.tmp", @"C:\Windows\System32\drivers\etc\hosts", @"\\?\C:\x\..\y", @"C:\Users\dana\.ollama\models\blobs\sha256-00", "" } },
                { "digest", new[] { "sha256:" + new string('a', 64), "sha256-" + new string('0', 64) } },
                { "xml", new[] { "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><Author>x</Author></RegistrationInfo><Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers><Principals><Principal id=\"Author\"><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Settings><Enabled>true</Enabled></Settings><Actions Context=\"Author\"><Exec><Command>C:\\Users\\a\\x.exe</Command><Arguments>-y</Arguments></Exec></Actions></Task>",
                                 "<BatteryReport><Batteries><Battery><DesignCapacity>50000</DesignCapacity><FullChargeCapacity>40000</FullChargeCapacity><CycleCount>120</CycleCount></Battery></Batteries></BatteryReport>",
                                 "<unattend xmlns=\"urn:schemas-microsoft-com:unattend\"><settings pass=\"oobeSystem\"><component name=\"Microsoft-Windows-Shell-Setup\"><UserAccounts><LocalAccounts><LocalAccount><Name>a</Name></LocalAccount></LocalAccounts></UserAccounts></component></settings></unattend>" } },
                { "tool", new[] { "Published Name: oem12.inf\r\nOriginal Name: nvlddmkm.inf\r\nProvider Name: NVIDIA\r\nClass Name: Display\r\nDriver Version: 05/01/2026 32.0.15.6094\r\n\r\n",
                                  "Name               Id                    Version      Available    Source\r\n-------------------------------------------------------------\r\n7-Zip              7zip.7zip             23.01        24.08        winget\r\n",
                                  "List of devices attached\nR58M123 device product:a model:SM_A52 device:a52q transport_id:1\n",
                                  "1024\t1700000000\t/sdcard/DCIM/a.jpg\n", "Total reclaimed space: 1.2GB", "Package Names: [\"a\",\"b\"]\nApp Sizes: [1,2]\n",
                                  "Component Store (WinSxS) information:\r\nNumber of Reclaimable Packages : 3\r\nComponent Store Cleanup Recommended : Yes\r\n",
                                  "C:\t1000\t2000\t3000\n", "2026-12-01 10:00:00, Error  SYSPRP Package Microsoft.X_1.0 was installed for a user, but not provisioned for all users.",
                                  "TYPE TOTAL ACTIVE SIZE RECLAIMABLE\nImages 5 2 10.5GB 3.2GB (30%)\n", "S-1-5-21-1\tC:\\Users\\old\t2020-01-01\t123\n",
                                  "AV\tWindows Defender\t397568\nWU\t2026-12-01\t0\tKB5095093\n", "Name\tPublisher\tVersion\nMicrosoft.App\tCN=Microsoft\t1.0\n" } },
                { "http", new[] { "GET /?code=4/abc&state=xyz&scope=email HTTP/1.1", "GET /?error=access_denied HTTP/1.1" } },
                { "netjson", new[] { "{\"tag_name\":\"v1.2.79\",\"html_url\":\"https://github.com/ed5747970/Elixar/releases/tag/v1.2.79\",\"assets\":[{\"name\":\"Elixar.zip\",\"browser_download_url\":\"https://github.com/x\",\"size\":5}]}",
                                     "{\"installed\":{\"client_id\":\"1.apps.googleusercontent.com\",\"client_secret\":\"x\",\"redirect_uris\":[\"http://localhost\"]}}" } },
                { "kv", new[] { "# Elixar policy\r\nclean.maxtier=review\r\nitem:Temporary files=auto|Sunday|20:00|7\r\nfingerprint=0123abcd\r\n", "pin.open=required\nupdates=off\nitem:x=never|Sunday|09:30|0" } },
                { "manifest", new[] { "version=1.2.79\nedition=private\nzip=Elixar.zip\nzip-sha256=" + new string('a', 64) + "\nexe-sha256=" + new string('b', 64) + "\n" } },
            };
            var targets = new List<Tuple<string, string, Action<string>>>
            {
                Tuple.Create("Steam files (Vdf)", "vdf", (Action<string>)(s => Games.Vdf(s))),
                Tuple.Create("Steam game file", "vdf", (Action<string>)(s => Mover.ParseManifest(s, @"C:\Steam"))),
                Tuple.Create("Steam folder name", "name", (Action<string>)(s => Mover.PlainFolderName(s))),
                Tuple.Create("uninstall command", "cmd", (Action<string>)(s => { AppsData.ProgramsIn(s); AppsData.RiskyPrograms(s, p => false); })),
                Tuple.Create("app name", "name", (Action<string>)(s => Leftovers.StripVersion(s))),
                Tuple.Create("phone app list", "phone", (Action<string>)(s => { List<StorageSplit> sp; Android.ParseApps(s, out sp); })),
                Tuple.Create("e-mail redaction", "mail", (Action<string>)(s => Redact.Emails(s))),
                Tuple.Create("plain names", "name", (Action<string>)(s => NameText.Plain(s))),
                Tuple.Create("space map explanation", "path", (Action<string>)(s => { string t, r; Scanner.Classify(s, out t, out r); })),
                Tuple.Create("search link", "path", (Action<string>)(s => Explain.SearchUrl(s))),
                Tuple.Create("startup entry", "cmd", (Action<string>)(s => StartupApps.Judge(new StartupEntry { Name = "x", Command = s }))),
                Tuple.Create("menu entry", "cmd", (Action<string>)(s => { var e = new MenuEntry { Name = "x", Command = s, Program = s }; ContextMenus.RunsUserFile(e); ContextMenus.Judge(e); })),
                Tuple.Create("Ollama fingerprint", "digest", (Action<string>)(s => { string b = AiModels.BlobName(s); if (b != null && (b.Length != 71 || b.IndexOfAny(new[] { '\\', '/', '.' }) >= 0)) throw new Exception("made a path: " + b); })),
                Tuple.Create("fleet status", "json", (Action<string>)(s => { try { Fleet.Parse(s); } catch (ArgumentException) { } catch (InvalidOperationException) { } })),
                // more parsers of outside text: Windows tools' output carries names other programs chose; a phone's output
                // comes from the phone; the e-mail sign-in's local page can be called by any program; answer files are yours
                Tuple.Create("scheduled task file", "xml", (Action<string>)(x => { try { Autostarts.ParseTask(x, @"\\x"); } catch (System.Xml.XmlException) { } })),   // an unreadable file: every caller skips it
                Tuple.Create("battery report", "xml", (Action<string>)(x => { try { Battery.Parse(x); } catch (System.Xml.XmlException) { } })),   // an unreadable file: every caller skips it
                Tuple.Create("answer file", "xml", (Action<string>)(x => { try { Unattend.Read(x); } catch (System.Xml.XmlException) { } })),   // an unreadable file: every caller skips it
                Tuple.Create("task settings", "xml", (Action<string>)(x => { try { Automation.ParseTaskXml(x); } catch (System.Xml.XmlException) { } })),   // an unreadable file: every caller skips it
                Tuple.Create("disk health", "tool", (Action<string>)(x => DiskHealth.Parse(x))),
                Tuple.Create("driver list", "tool", (Action<string>)(x => { Drivers.Parse(x); Drivers.ParseHardware(x); })),
                Tuple.Create("phone list", "tool", (Action<string>)(x => Adb.ParseDevices(x))),
                Tuple.Create("phone storage", "tool", (Action<string>)(x => Android.ParseDiskStats(x, new Dictionary<string, long[]>()))),
                Tuple.Create("phone files", "tool", (Action<string>)(x => Android.ParseStat(x))),
                Tuple.Create("startup impact", "tool", (Action<string>)(x => StartupImpact.Parse(x))),
                Tuple.Create("Store apps", "tool", (Action<string>)(x => StoreData.ParseList(x))),
                Tuple.Create("app updates (winget)", "tool", (Action<string>)(x => WinGet.Parse(x))),
                Tuple.Create("Docker space", "tool", (Action<string>)(x => Docker.ParseReclaimed(x))),
                Tuple.Create("old accounts", "tool", (Action<string>)(x => OldAccounts.Parse(x))),
                Tuple.Create("Sysprep log", "tool", (Action<string>)(x => Sysprep.ParseLog(x))),
                Tuple.Create("component store", "tool", (Action<string>)(x => { int n; bool? r; SystemSpace.ParseAnalyze(x, out n, out r); SystemSpace.ParseShadow(x); })),
                Tuple.Create("health facts", "tool", (Action<string>)(x => Health.Parse(x, new HealthFacts()))),
                Tuple.Create("policy item rule", "name", (Action<string>)(x => ItemRule.Parse(x))),
                Tuple.Create("policy file", "kv", (Action<string>)(x => Policy.Import(x))),   // a .elixarpolicy someone hands to Elixar
                // Potionseller chat: what someone types, what Ollama answers, the guide's own HTML
                Tuple.Create("Potionseller question", "name", (Action<string>)(x => { HelpKb.Answer(x, false); HelpKb.Answer(x, true); HelpAi.NotInGuide(x); })),
                Tuple.Create("Potionseller: Ollama answer", "netjson", (Action<string>)(x => { HelpAi.ParseChat(x); HelpAi.ParseModels(x); HelpAi.NotInGuide(x); HelpAi.SecurityNote(HelpAi.ParseVersion(x), x.Length % 2 == 0, x.Length % 3 == 0); HelpAi.SecurityNote(x, true, false); })),
                Tuple.Create("Potionseller: guide sections", "xml", (Action<string>)(x => HelpKb.GuideSections(x))),
                // the smart chat: any question, with this PC's facts holding the same odd text (an app's name, a log line)
                Tuple.Create("Potionseller: thinking", "name", (Action<string>)(x =>
                {
                    Func<string, HelpFacts> f = n => SelfTest1285.OddFacts(x);
                    var ctx = new HelpContext();
                    HelpSmart.Think(x, false, f, ctx); HelpSmart.Think("what did elixar delete " + x, false, f, ctx); HelpSmart.Think("and " + x + "?", true, f, ctx);
                    HelpSmart.Split(x); HelpSmart.Intent(x.ToLowerInvariant()); HelpKb.Distance(x, "uninstall", 2);
                    HelpSmart.Think("why is my pc slow " + x, false, f, ctx); HelpSmart.Think("what starts with windows " + x, true, f, ctx); HelpSmart.Tip(f("tip"), false);
                    HelpWin.Find(x); HelpWin.FindItem(x); HelpSmart.Think("what is " + x, false, f, ctx);
                    HelpSmart.GoalBytes(x); HelpSmart.GoalBytes("i need " + x + " gb"); HelpSmart.Ahead(x, false, 4); HelpSmart.Ahead(x, true, 4);
                    HelpSmart.Think("i need 20 gb " + x, false, f, ctx); HelpSmart.Think("when will c: be full " + x, false, f, ctx); HelpSmart.Think("what does " + x + " mean", false, f, ctx);
                })),
                // 1.2.89: follow-ups on a list, vague questions, a pasted folder path, the wordings learned from your picks
                Tuple.Create("Potionseller: follow-ups and paths", "name", (Action<string>)(x =>
                {
                    Func<string, HelpFacts> f = n => SelfTest1285.OddFacts(x);
                    var ctx = new HelpContext();
                    HelpSmart.Think("what are the biggest items", false, f, ctx); HelpSmart.Think("is the first one " + x, false, f, ctx); HelpSmart.Think("what about " + x, true, f, ctx);
                    HelpSmart.Think("which apps take the most space", false, f, ctx); HelpSmart.Think(x + " the second one", false, f, ctx); HelpSmart.Think("can i delete it " + x, false, f, ctx);
                    HelpSmart.Think("what starts with windows", false, f, ctx); HelpSmart.Think("the last one " + x, false, f, ctx); HelpSmart.Vague(x); HelpSmart.Nearest(x, false, 3); HelpSmart.Nearest(x, true, 3);
                    HelpPath.FindPath(x); HelpPath.FindPath("what is C:\\" + x); HelpPath.FindPath("%" + x); string prob; HelpPath.Normalize(x, out prob); HelpPath.Normalize("C:\\" + x, out prob);
                    HelpPath.Explain(x, false, f("grew")); HelpPath.Explain("C:\\" + x, true, f("grew")); HelpSmart.Think("what is C:\\Windows\\" + x, false, f, ctx); HelpSmart.Think("\"C:\\" + x + "\"", true, f, ctx);
                    HelpLearn.Key(x);
                })),
                Tuple.Create("Potionseller: learned wordings file", "kv", (Action<string>)(x =>
                {
                    string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "elixar-fuzz-learned-" + System.Threading.Thread.CurrentThread.ManagedThreadId + ".txt");
                    var keepF = HelpLearn.OverrideFile;
                    try
                    {
                        System.IO.File.WriteAllText(file, x.Replace("=", "\t"));
                        HelpLearn.OverrideFile = file; HelpLearn.ResetForTest();
                        int n = HelpLearn.Count; HelpLearn.Lookup(x); HelpLearn.Lookup("my pc is bad");
                        if (n > HelpLearn.Max) throw new Exception("more than the cap");
                    }
                    finally { HelpLearn.OverrideFile = keepF; HelpLearn.ResetForTest(); try { System.IO.File.Delete(file); } catch { } }
                })),
                Tuple.Create("Linux Docker", "tool", (Action<string>)(x => LxSystem.ParseDf(x))),
                Tuple.Create("e-mail sign-in request", "http", (Action<string>)(x => GoogleAuth.ParseQuery(x))),
                Tuple.Create("e-mail client file", "netjson", (Action<string>)(x => { string e; GoogleAuth.ParseClientFile(x, out e); })),
                Tuple.Create("update: release", "netjson", (Action<string>)(x => { try { Updates.ParseRelease(x); } catch (InvalidOperationException) { } })),   // unreadable: "Could not check for updates"
                Tuple.Create("update: tag", "name", (Action<string>)(x => Updates.ParseTag(x))),
                Tuple.Create("update: manifest", "manifest", (Action<string>)(x => Updates.ParseManifest(x))),
#if BUSINESS
                Tuple.Create("Cure: error text", "err", (Action<string>)(s => CureProtocol.NoPaths(s))),
                // what the server does with a PC's report: reading may fail (then "Not a report."), cleaning it never may
                Tuple.Create("Cure: a PC's report", "json", (Action<string>)(s => { CureReport r = null; try { r = CureProtocol.Json().Deserialize<CureReport>(s); } catch { } if (r != null) CureProtocol.Clean(r); })),   // the server answers any reading error with "Not a report."
#endif
            };
            // a typed path is only read as text while fuzzing (reading C:\Windows for real would only measure the disk)
            var keepPath = HelpPath.ResolveOverride; HelpPath.ResolveOverride = p => null;
            try {
            foreach (var t in targets)
            {
                var rnd = new Random(seed ^ t.Item1.GetHashCode());
                var basis = seeds[t.Item2];
                long worst = 0; string worstIn = null;
                for (int i = 0; i < rounds && bad == null; i++)
                {
                    string input = i < basis.Length ? basis[i] : Mutate(rnd, basis[rnd.Next(basis.Length)]);
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    try { t.Item3(input); }
                    catch (Exception ex) { bad = t.Item1 + ": " + ex.GetType().Name + " " + ex.Message + " on " + Show(input); break; }
                    if (w.ElapsedMilliseconds > worst) { worst = w.ElapsedMilliseconds; worstIn = input; }
                }
                if (bad == null && worst > 2000) bad = t.Item1 + ": " + worst + " ms on " + Show(worstIn);
                if (bad != null) break;
            }
            } finally { HelpPath.ResolveOverride = keepPath; }
            // database headers: random first pages never break the estimate (and it never exceeds the file)
            if (bad == null)
            {
                string f = Path.Combine(R, "fuzz.db"); var rnd = new Random(seed);
                for (int i = 0; i < 200 && bad == null; i++)
                {
                    var b = new byte[rnd.Next(0, 300)]; rnd.NextBytes(b);
                    if (b.Length >= 16 && rnd.Next(2) == 0) Encoding.ASCII.GetBytes("SQLite format 3\0").CopyTo(b, 0);
                    File.WriteAllBytes(f, b);
                    long n = CookieKeep.FreeBytes(f);
                    if (n < 0 || n > b.Length) bad = "database header: " + n + " for a " + b.Length + "-byte file";
                }
            }
            check(bad == null, "Fuzzing: " + targets.Count + " parsers of outside text got " + rounds + " broken and crafted inputs each (seed " + seed + "): no crash, none over 2 seconds" + (bad == null ? "" : "  (" + bad + ")"));
        }
        static string Show(string s)
        {
            if (s == null) return "(null)";
            string x = s.Length > 120 ? s.Substring(0, 120) + "... (" + s.Length + " chars)" : s;
            return "\"" + new string(x.Select(c => c < 32 || (c >= 0x200E && c <= 0x202E) ? '?' : c).ToArray()) + "\"";
        }
    }
}
