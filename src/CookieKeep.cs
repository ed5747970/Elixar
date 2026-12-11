// Cookie keep-list: clearing cookies normally signs you out of every website. With a keep-list, Elixar removes the
// cookies of every other site (trackers, sites you visited once) and keeps the ones you chose, so you stay signed in there.
// How, safely: each browser's cookie file (closed browser) is copied into Elixar's protected folder through checked handles
// and edited there with Windows' own SQLite (built into Windows 10 and 11); the original goes to Undo for 7 days and the
// edited copy takes its place. Nothing is read or written through a link.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CDriveCleaner
{
    // ---------------- a very small SQLite (Windows' winsqlite3.dll; libsqlite3 on Linux for the self-test) ----------------
    public sealed class SqliteDb : IDisposable
    {
        static class W
        {
            const string L = "winsqlite3.dll"; const CallingConvention C = CallingConvention.StdCall;
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int flags, IntPtr vfs);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_close_v2(IntPtr db);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_step(IntPtr st);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_finalize(IntPtr st);
            [DllImport(L, CallingConvention = C)] public static extern IntPtr sqlite3_column_text(IntPtr st, int i);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_column_bytes(IntPtr st, int i);
            [DllImport(L, CallingConvention = C)] public static extern long sqlite3_column_int64(IntPtr st, int i);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_bind_int64(IntPtr st, int i, long v);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_reset(IntPtr st);
            [DllImport(L, CallingConvention = C)] public static extern IntPtr sqlite3_errmsg(IntPtr db);
        }
        static class X
        {
            const string L = "libsqlite3.so.0"; const CallingConvention C = CallingConvention.Cdecl;
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int flags, IntPtr vfs);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_close_v2(IntPtr db);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_step(IntPtr st);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_finalize(IntPtr st);
            [DllImport(L, CallingConvention = C)] public static extern IntPtr sqlite3_column_text(IntPtr st, int i);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_column_bytes(IntPtr st, int i);
            [DllImport(L, CallingConvention = C)] public static extern long sqlite3_column_int64(IntPtr st, int i);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_bind_int64(IntPtr st, int i, long v);
            [DllImport(L, CallingConvention = C)] public static extern int sqlite3_reset(IntPtr st);
            [DllImport(L, CallingConvention = C)] public static extern IntPtr sqlite3_errmsg(IntPtr db);
        }
        static readonly bool Win = CDriveCleaner.Win.IsWindows;
        IntPtr db;
        const int ROW = 100, DONE = 101, OPEN_READWRITE = 2, OPEN_CREATE = 4, OPEN_NOMUTEX = 0x8000;

        static byte[] Z(string s) { var b = Encoding.UTF8.GetBytes(s ?? ""); var z = new byte[b.Length + 1]; Array.Copy(b, z, b.Length); return z; }

        public SqliteDb(string file, bool create)
        {
            int flags = OPEN_READWRITE | OPEN_NOMUTEX | (create ? OPEN_CREATE : 0);
            int rc = Win ? W.sqlite3_open_v2(Z(file), out db, flags, IntPtr.Zero) : X.sqlite3_open_v2(Z(file), out db, flags, IntPtr.Zero);
            if (rc != 0) { string e = Err(); Dispose(); throw new IOException("SQLite couldn't open the file: " + e); }
        }
        string Err() { if (db == IntPtr.Zero) return "?"; return Utf8(Win ? W.sqlite3_errmsg(db) : X.sqlite3_errmsg(db), -1); }

        static string Utf8(IntPtr p, int len)
        {
            if (p == IntPtr.Zero) return "";
            if (len < 0) { len = 0; while (Marshal.ReadByte(p, len) != 0) len++; }
            var b = new byte[len]; Marshal.Copy(p, b, 0, len); return Encoding.UTF8.GetString(b);
        }

        IntPtr Prepare(string sql)
        {
            IntPtr st; byte[] s = Z(sql);
            int rc = Win ? W.sqlite3_prepare_v2(db, s, s.Length, out st, IntPtr.Zero) : X.sqlite3_prepare_v2(db, s, s.Length, out st, IntPtr.Zero);
            if (rc != 0) throw new IOException("SQLite: " + Err());
            return st;
        }
        int Step(IntPtr st) { return Win ? W.sqlite3_step(st) : X.sqlite3_step(st); }
        void Finalize(IntPtr st) { if (Win) W.sqlite3_finalize(st); else X.sqlite3_finalize(st); }

        public void Exec(string sql)
        {
            var st = Prepare(sql);
            try { int rc; while ((rc = Step(st)) == ROW) { } if (rc != DONE) throw new IOException("SQLite: " + Err()); }
            finally { Finalize(st); }
        }

        // rows of (rowid, text) from a query that returns those two columns
        public List<KeyValuePair<long, string>> Rows(string sql, int textColumns = 1)
        {
            var list = new List<KeyValuePair<long, string>>();
            var st = Prepare(sql);
            try
            {
                int rc;
                while ((rc = Step(st)) == ROW)
                {
                    long id = Win ? W.sqlite3_column_int64(st, 0) : X.sqlite3_column_int64(st, 0);
                    var parts = new List<string>();
                    for (int c = 1; c <= textColumns; c++)
                    {
                        IntPtr p = Win ? W.sqlite3_column_text(st, c) : X.sqlite3_column_text(st, c);
                        int n = Win ? W.sqlite3_column_bytes(st, c) : X.sqlite3_column_bytes(st, c);
                        parts.Add(Utf8(p, n));
                    }
                    list.Add(new KeyValuePair<long, string>(id, string.Join("\t", parts)));
                    if (list.Count > 500000) break;
                }
                if (rc != DONE && rc != ROW) throw new IOException("SQLite: " + Err());
            }
            finally { Finalize(st); }
            return list;
        }

        // DELETE ... WHERE rowid = ? for each id, in one transaction
        public int DeleteIds(string table, IEnumerable<long> ids)
        {
            if (!Regex.IsMatch(table, "^[a-z_]+$")) throw new ArgumentException("table");
            int n = 0;
            Exec("BEGIN");
            var st = Prepare("DELETE FROM " + table + " WHERE rowid = ?1");
            try
            {
                foreach (var id in ids)
                {
                    if (Win) { W.sqlite3_bind_int64(st, 1, id); } else { X.sqlite3_bind_int64(st, 1, id); }
                    if (Step(st) != DONE) throw new IOException("SQLite: " + Err());
                    if (Win) W.sqlite3_reset(st); else X.sqlite3_reset(st);
                    n++;
                }
            }
            catch { Finalize(st); st = IntPtr.Zero; try { Exec("ROLLBACK"); } catch { } throw; }
            finally { if (st != IntPtr.Zero) Finalize(st); }
            Exec("COMMIT");
            return n;
        }

        public void Dispose() { if (db != IntPtr.Zero) { if (Win) W.sqlite3_close_v2(db); else X.sqlite3_close_v2(db); db = IntPtr.Zero; } }
    }

    public class CookieSite { public string Site = ""; public int Count; public bool SignedIn, Tracker; public HashSet<string> Browsers = new HashSet<string>(); }

    public static class CookieKeep
    {
        public static string ListFileOverride, WorkOverride;   // self-test
        static string ListFile { get { return ListFileOverride ?? Paths.PrivateIn("cookie-keep.txt"); } }   // which sites you stay signed in to: administrators only
        static string Work { get { return WorkOverride ?? Path.Combine(Paths.Data, "cookie-work"); } }

        static readonly HashSet<string> TwoPart = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "co.uk", "org.uk", "ac.uk", "gov.uk", "co.il", "org.il", "ac.il", "gov.il", "net.il", "muni.il", "com.au", "net.au", "org.au", "co.nz", "co.jp", "ne.jp",
          "com.br", "com.mx", "com.tr", "co.in", "co.za", "com.cn", "com.tw", "com.hk", "com.sg", "co.kr", "com.ar", "com.ua", "com.pl" };
        static readonly string[] Trackers = { "doubleclick.net", "google-analytics.com", "googletagmanager.com", "googlesyndication.com", "googleadservices.com", "adnxs.com",
                                              "scorecardresearch.com", "criteo.com", "criteo.net", "taboola.com", "outbrain.com", "rubiconproject.com", "pubmatic.com",
                                              "casalemedia.com", "openx.net", "quantserve.com", "bing.com", "clarity.ms", "hotjar.com", "adsrvr.org", "demdex.net",
                                              "everesttech.net", "rlcdn.com", "bluekai.com", "mathtag.com", "yieldmo.com", "amazon-adsystem.com", "facebook.net", "tiktokw.us" };
        static readonly Regex SignIn = new Regex(@"(sess|sid\b|^sid|ssid|auth|token|login|logged|account|^user|__secure-|__host-|sapisid|estsauth|mspauth|rpssecauth|remember)", RegexOptions.IgnoreCase);
        static readonly Regex SiteOk = new Regex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$");

        // "accounts.google.com" / ".google.com" -> "google.com"; "x.bank.co.il" -> "bank.co.il"
        public static string SiteOf(string host)
        {
            string h = (host ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (h.Length == 0) return "";
            System.Net.IPAddress ip; if (System.Net.IPAddress.TryParse(h, out ip) || !h.Contains(".")) return h;
            var p = h.Split('.');
            int keep = p.Length >= 3 && TwoPart.Contains(p[p.Length - 2] + "." + p[p.Length - 1]) ? 3 : 2;
            return string.Join(".", p.Skip(Math.Max(0, p.Length - keep)));
        }
        public static bool Kept(string host, ICollection<string> keep) { return keep.Contains(SiteOf(host)); }

        // ---- the list (Elixar's protected folder) ----
        public static List<string> Load()
        {
            try { return File.Exists(ListFile) ? File.ReadAllLines(ListFile).Select(x => x.Trim().ToLowerInvariant()).Where(x => SiteOk.IsMatch(x)).Distinct().ToList() : new List<string>(); }
            catch { return new List<string>(); }
        }
        public static void Save(IEnumerable<string> sites)
        {
            var l = sites.Select(x => (x ?? "").Trim().ToLowerInvariant()).Where(x => SiteOk.IsMatch(x)).Distinct().OrderBy(x => x).Take(500).ToList();
            SafeFile.Save(ListFile, string.Join("\n", l));
        }

        // ---- cookie files: Chromium (table cookies, column host_key) and Firefox (moz_cookies, host) ----
        public class CookieDb { public string File = "", Browser = "", Table = "", Column = ""; }
        public static Func<List<CookieDb>> DbsOverride;
        public static List<CookieDb> Dbs()
        {
            if (DbsOverride != null) return DbsOverride();
            var l = new List<CookieDb>();
            var names = new[] { "Chrome", "Edge", "Brave" }; var roots = Privacy.BrowserRoots();
            for (int i = 0; i < roots.Count; i++)
                foreach (var f in Privacy.ProfileFiles(new[] { roots[i] }, new[] { Path.Combine("Network", "Cookies"), "Cookies" }))
                    l.Add(new CookieDb { File = f, Browser = i < names.Length ? names[i] : "Chromium", Table = "cookies", Column = "host_key" });
            string ff = Path.Combine(UserDirs.Roaming, "Mozilla", "Firefox", "Profiles");
            foreach (var f in Privacy.FirefoxCookies(ff).Where(x => x.EndsWith("cookies.sqlite", StringComparison.OrdinalIgnoreCase)))
                l.Add(new CookieDb { File = f, Browser = "Firefox", Table = "moz_cookies", Column = "host" });
            return l;
        }
        static readonly string[] Sidecars = { "-journal", "-wal", "-shm" };

        // a private copy (with its journal) in Elixar's folder, through checked handles; null if the browser holds it
        static string CopyIn(CookieDb d)
        {
            string dir = Path.Combine(Work, Guid.NewGuid().ToString("N"));
            if (Win.IsWindows) { if (!Locked.Lock(Work, false)) throw new IOException("Elixar's work folder isn't safe."); SafeFile.MakeDir(dir); }
            else Directory.CreateDirectory(dir);
            string copy = Path.Combine(dir, "c.sqlite");
            CopyFile(d.File, copy);
            foreach (var s in Sidecars) if (File.Exists(d.File + s)) CopyFile(d.File + s, copy + s);
            return copy;
        }
        static void CopyFile(string from, string to) { if (Win.IsWindows) SafeFile.Copy(from, to); else File.Copy(from, to); }
        static void DropWork(string copy) { try { string dir = Path.GetDirectoryName(copy); if (Win.IsWindows) SafeDelete.Delete(dir); else Directory.Delete(dir, true); } catch { } }

        static List<KeyValuePair<long, string>> Read(string copy, CookieDb d)
        {
            if (!Regex.IsMatch(d.Table + d.Column, "^[a-z_]+$")) throw new ArgumentException("table");
            using (var db = Open(copy, d)) return db.Rows("SELECT rowid, " + d.Column + ", name FROM " + d.Table, 2);
        }

        // The cookie file is in your folders, so any program you run could have replaced it. Elixar edits it with
        // administrator rights, so: no triggers or views (code that would run with those rights when rows are deleted),
        // the cookie table must be a plain table, and the schema is not trusted to call functions.
        static SqliteDb Open(string copy, CookieDb d)
        {
            var db = OpenUntrusted(copy);
            try
            {
                var odd = db.Rows("SELECT rowid, type || ' ' || name FROM sqlite_master WHERE type IN ('trigger', 'view')");
                if (odd.Count > 0) throw new IOException("the cookie file has code in it (" + odd[0].Value + "), so Elixar won't edit it");
                var t = db.Rows("SELECT rowid, type FROM sqlite_master WHERE name = '" + d.Table + "'");
                if (t.Count != 1 || t[0].Value != "table") throw new IOException("not a browser cookie file");
                return db;
            }
            catch { db.Dispose(); throw; }
        }

        // A file from your folders, opened with administrator rights: its schema must not be able to call functions (needs a
        // SQLite new enough to switch that off and say so - an older Windows' one is refused), and "virtual" tables (special
        // modules, where SQLite's worst bugs have been) are refused. Browsers' own files have none.
        // Before SQLite reads them: the file's page size must be a real one, and a write-ahead log must be a real one with the
        // same page size. SQLite before 3.54.0 (Windows' own copy may be older) read memory it shouldn't from a log with an
        // undersized page size (CVE-2026-119375) - that memory would have been written into the file put back in your folder.
        public static void CheckHeaders(string f)
        {
            var h = new byte[100];
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (fs.Read(h, 0, 100) != 100 || Encoding.ASCII.GetString(h, 0, 15) != "SQLite format 3") throw new IOException("it isn't a normal database, so Elixar won't open it");
            int page = (h[16] << 8) | h[17]; if (page == 1) page = 65536;
            if (page < 512 || page > 65536 || (page & (page - 1)) != 0) throw new IOException("its page size isn't a normal one, so Elixar won't open it");
            string wal = f + "-wal";
            if (!File.Exists(wal) || new FileInfo(wal).Length == 0) return;
            var w = new byte[32];
            using (var fs = new FileStream(wal, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (fs.Read(w, 0, 32) != 32) throw new IOException("its log isn't a normal one, so Elixar won't open it");
            uint magic = (uint)((w[0] << 24) | (w[1] << 16) | (w[2] << 8) | w[3]);
            uint ver = (uint)((w[4] << 24) | (w[5] << 16) | (w[6] << 8) | w[7]);
            long wpage = ((long)w[8] << 24) | ((long)w[9] << 16) | ((long)w[10] << 8) | w[11];
            if ((magic != 0x377f0682 && magic != 0x377f0683) || ver != 3007000 || wpage != page)
                throw new IOException("its log isn't a normal one, so Elixar won't open it");
        }

        public static SqliteDb OpenUntrusted(string copy)
        {
            CheckHeaders(copy);
            var db = new SqliteDb(copy, false);
            try
            {
                try { db.Exec("PRAGMA trusted_schema = OFF"); } catch { }
                // SQLite's own scratch files (VACUUM's) stay in memory: in your Temp folder any program you run could change
                // them while Elixar reads them back
                db.Exec("PRAGMA temp_store = MEMORY");
                var t = db.Rows("PRAGMA trusted_schema", 0);
                if (t.Count != 1 || t[0].Key != 0) throw new IOException("this Windows' own SQLite is too old to work on browser files safely (Windows Update brings a newer one)");
                var v = db.Rows("SELECT rowid, name FROM sqlite_master WHERE type = 'table' AND (rootpage = 0 OR sql LIKE '%VIRTUAL%TABLE%')");
                if (v.Count > 0) throw new IOException("it has a special table (" + v[0].Value + "), so Elixar won't open it");
                return db;
            }
            catch { db.Dispose(); throw; }
        }

        // Working copies need room: the file twice (the copy and SQLite's packing) and 512 MB to spare, so a full C: never
        // gets fuller while Elixar works.
        public static Func<long> FreeOverride;   // self-test
        static void RoomFor(string f)
        {
            long size = SafeLen(f) + (File.Exists(f + "-wal") ? SafeLen(f + "-wal") : 0);
            long free;
            try { free = FreeOverride != null ? FreeOverride() : new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Work))).AvailableFreeSpace; } catch { free = 0; }
            if (free < size * 2 + (512L << 20)) throw new IOException("not enough free space to work on it safely");
        }

        // The original (and its journal or write-ahead log) to Undo, then the new file in its place - all or nothing. A journal
        // left behind (in use) would be replayed by the browser into the new file and break it, so then everything moved is
        // put back and the file stays as it was.
        static bool Swap(UndoBatch batch, string f, string copy, Action<string> log)
        {
            int first = batch.Items.Count;
            var parts = new[] { f }.Concat(Sidecars.Select(sc => f + sc)).Where(File.Exists).ToList();
            bool ok = true;
            foreach (var p in parts)
            {
                Quarantine.MoveIn(batch, p, log);
                if (File.Exists(p)) { ok = false; break; }
            }
            if (ok)
            {
                try { CopyFile(copy, f); return true; }
                catch (Exception e) { if (log != null) log("  " + Path.GetFileName(f) + ": " + e.Message); }
            }
            // put back what was moved
            for (int i = batch.Items.Count - 1; i >= first; i--)
            {
                var it = batch.Items[i];
                string stored = Path.Combine(batch.Dir, it[0]);
                try { if (File.Exists(stored) && !File.Exists(it[1])) Quarantine.MoveTree(stored, it[1], log); } catch { }
                batch.Items.RemoveAt(i);
            }
            return false;
        }

        // every site with cookies, in every browser (closed or not: read from a copy)
        public static List<CookieSite> Sites(out List<string> problems)
        {
            problems = new List<string>();
            var map = new Dictionary<string, CookieSite>();
            foreach (var d in Dbs())
            {
                string copy = null;
                try
                {
                    copy = CopyIn(d);
                    foreach (var r in Read(copy, d))
                    {
                        var parts = r.Value.Split('\t'); string site = SiteOf(parts[0]); if (site.Length == 0) continue;
                        CookieSite s; if (!map.TryGetValue(site, out s)) map[site] = s = new CookieSite { Site = site, Tracker = Trackers.Any(t => site == t || site.EndsWith("." + t)) };
                        s.Count++; s.Browsers.Add(d.Browser);
                        if (parts.Length > 1 && SignIn.IsMatch(parts[1]) && !s.Tracker) s.SignedIn = true;
                    }
                }
                catch (Exception e) { problems.Add(d.Browser + ": " + e.Message); }
                finally { if (copy != null) DropWork(copy); }
            }
            return map.Values.OrderByDescending(s => s.SignedIn).ThenByDescending(s => s.Count).ThenBy(s => s.Site).ToList();
        }

        // ---- clean with the keep-list: the other sites' cookies go, the original file goes to Undo ----
        public static int Clean(IEnumerable<CookieDb> dbs, ICollection<string> keep, Action<string> log)
        {
            int removed = 0;
            var list = dbs.ToList();
            if (list.Count == 0) return 0;
            var batch = Quarantine.Begin("Cookies (kept " + keep.Count + " sites)", "cookies", list.Sum(d => SafeLen(d.File)));
            try
            {
                foreach (var d in list)
                {
                    string copy = null;
                    try
                    {
                        RoomFor(d.File);
                        copy = CopyIn(d);
                        var rows = Read(copy, d);
                        var drop = rows.Where(r => !Kept(r.Value.Split('\t')[0], keep)).Select(r => r.Key).ToList();
                        if (drop.Count == 0) { if (log != null) log("  " + d.Browser + ": only kept sites' cookies, nothing to remove"); continue; }
                        using (var db = Open(copy, d))
                        {
                            db.DeleteIds(d.Table, drop);
                            try { db.Exec("PRAGMA wal_checkpoint(TRUNCATE)"); } catch { }
                            db.Exec("VACUUM");   // the removed cookies' bytes leave the file
                        }
                        foreach (var s in Sidecars) if (File.Exists(copy + s)) { if (Win.IsWindows) SafeDelete.Delete(copy + s); else File.Delete(copy + s); }
                        // the original (and its journal) to Undo, then the edited copy in its place - all or nothing
                        if (!Swap(batch, d.File, copy, log)) { if (log != null) log("  " + d.Browser + ": not changed (the browser's files are in use)"); continue; }
                        removed += drop.Count;
                        if (log != null) log("  " + d.Browser + ": removed " + drop.Count + " cookies, kept " + (rows.Count - drop.Count));
                    }
                    catch (Exception e) { if (log != null) log("  " + d.Browser + ": not changed (" + e.Message + ")"); }
                    finally { if (copy != null) DropWork(copy); }
                }
            }
            finally { if (batch.Items.Count > 0) Quarantine.Commit(batch); else Quarantine.Discard(batch); }
            return removed;
        }
        static long SafeLen(string f) { try { return new FileInfo(f).Length; } catch { return 0; } }

        // ---- shrink the browsers' databases: what the browser itself does now and then (SQLite's VACUUM) ----
        // History, icons, autofill and the like keep the space of deleted rows. Packed tight on a private copy, checked whole,
        // and put in place only when the browser is closed and the copy is really smaller; the original goes to Undo.
        // Nothing in them is removed. Passwords (Login Data) and cookies are never opened here.
        public static readonly string[] ChromiumDbs = { "History", "Favicons", "Web Data", "Top Sites", "Shortcuts", "Network Action Predictor" };
        public static readonly string[] FirefoxDbs = { "places.sqlite", "favicons.sqlite", "formhistory.sqlite" };
        public static Func<bool, List<string>> ShrinkFilesOverride;   // self-test
        public static List<string> ShrinkFiles(bool firefox)
        {
            if (ShrinkFilesOverride != null) return ShrinkFilesOverride(firefox);
            if (!firefox) return Privacy.ProfileFiles(Privacy.BrowserRoots(), ChromiumDbs);
            string ff = Path.Combine(UserDirs.Roaming, "Mozilla", "Firefox", "Profiles");
            var l = new List<string>();
            try
            {
                if (Directory.Exists(ff))
                    foreach (var prof in Directory.GetDirectories(ff))
                    {
                        if ((new DirectoryInfo(prof).Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        foreach (var n in FirefoxDbs) { string f = Path.Combine(prof, n); if (File.Exists(f)) l.Add(f); }
                    }
            }
            catch { }
            return l;
        }

        // the space a database keeps for deleted rows, read from its header (no SQLite needed): free pages x page size,
        // plus a write-ahead log that hasn't been folded in yet
        public static long FreeBytes(string f)
        {
            try
            {
                if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) return 0;   // a link, not the browser's file
                var h = new byte[100];
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    if (fs.Read(h, 0, 100) != 100) return 0;
                if (Encoding.ASCII.GetString(h, 0, 15) != "SQLite format 3") return 0;
                long page = (h[16] << 8) | h[17]; if (page == 1) page = 65536;
                long free = ((long)h[36] << 24) | ((long)h[37] << 16) | ((long)h[38] << 8) | h[39];
                long wal = File.Exists(f + "-wal") ? SafeLen(f + "-wal") : 0;
                return Math.Min(free * page, SafeLen(f)) + wal;   // the header can't claim more than the file holds
            }
            catch { return 0; }
        }

        public static long Shrink(IEnumerable<string> files, string[] procs, Action<string> log)
        {
            long saved = 0;
            var list = files.Where(f => FreeBytes(f) > 0).ToList();
            if (list.Count == 0) return 0;
            var batch = Quarantine.Begin("Browser databases (packed tighter)", "browser-db", list.Sum(f => SafeLen(f)));
            try
            {
                foreach (var f in list)
                {
                    string copy = null, name = Path.GetFileName(f);
                    try
                    {
                        long before = SafeLen(f) + (File.Exists(f + "-wal") ? SafeLen(f + "-wal") : 0);
                        if (SafeLen(f) > (1L << 30)) { if (log != null) log("  " + name + ": over 1 GB, left as it was"); continue; }   // packed in memory
                        RoomFor(f);
                        copy = CopyIn(new CookieDb { File = f });
                        using (var db = OpenUntrusted(copy))
                        {
                            try { db.Exec("PRAGMA wal_checkpoint(TRUNCATE)"); } catch { }
                            db.Exec("VACUUM");
                            var ok = db.Rows("SELECT 0, quick_check FROM pragma_quick_check");
                            if (ok.Count != 1 || ok[0].Value != "ok") throw new IOException("it isn't whole (" + (ok.Count > 0 ? ok[0].Value : "?") + "), so it was left as it was");
                        }
                        foreach (var sc in Sidecars) if (File.Exists(copy + sc)) { if (Win.IsWindows) SafeDelete.Delete(copy + sc); else File.Delete(copy + sc); }
                        long after = SafeLen(copy);
                        if (before - after < Math.Max(256 * 1024, before / 33)) { if (log != null) log("  " + name + ": already tight"); continue; }
                        if (procs != null && procs.Length > 0 && Sys.FindProcesses(procs).Count > 0) { if (log != null) log("  " + name + ": the browser was opened, left as it was"); continue; }
                        if (!Swap(batch, f, copy, log)) { if (log != null) log("  " + name + ": not changed (the browser's files are in use)"); continue; }
                        saved += before - after;
                        if (log != null) log("  " + name + ": " + Fs.Fmt(before) + " -> " + Fs.Fmt(after));
                    }
                    catch (Exception e) { if (log != null) log("  " + name + ": not changed (" + e.Message + ")"); }
                    finally { if (copy != null) DropWork(copy); }
                }
            }
            finally { if (batch.Items.Count > 0) Quarantine.Commit(batch); else Quarantine.Discard(batch); }
            return saved;
        }
    }
}
