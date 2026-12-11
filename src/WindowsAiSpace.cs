// New space hogs in Windows 11 (2026): Recall snapshots, Point-in-time restore, and the camera/microphone permissions log
// bug. Elixar only measures and explains them and opens Windows' own settings: the files belong to Windows, are encrypted
// or in use, and Windows manages them itself - they are never deleted here.
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace CDriveCleaner
{
    // A Windows 11 bug (fixed in the June 23, 2026 preview update, KB5095093, and July 2026's update): the write-ahead log
    // of the camera/microphone/location permissions database should stay a few MB but grew to tens or hundreds of GB.
    // Deleting it by hand can break those permissions; Windows' fix shrinks it.
    public static class PermissionsLogBug
    {
        public static string File
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "CapabilityAccessManager", "CapabilityAccessManager.db-wal"); }
        }
        public const long TooBig = 1L << 30;   // 1 GB (normal: a few MB)
        public static Func<long> SizeOverride;   // self-test
        public static Func<int[]> BuildOverride; // self-test: { build, revision }

        // its folder can't be listed, even by an administrator: the size is read through a handle, with the backup right
        public static long Size()
        {
            if (SizeOverride != null) return SizeOverride();
            if (!Win.IsWindows) return -1;
            long len = -1;
            try { BackupRights.ReadWith(() => len = HandleSize(File)); } catch { }
            return len;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileSizeEx(SafeFileHandle h, out long size);
        internal static long HandleSize(string f)
        {
            // FILE_READ_ATTRIBUTES, share everything, OPEN_EXISTING, backup semantics + the entry itself (never a link's target)
            using (var h = CreateFileW(@"\\?\" + f, 0x80, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero))
            {
                if (h.IsInvalid) return Marshal.GetLastWin32Error() == 2 ? 0 : -1;   // not there: 0
                long n; return GetFileSizeEx(h, out n) ? n : -1;
            }
        }

        public static bool Worth(long size) { return size >= TooBig; }

        // builds 26100/26200/26300 (24H2/25H2/26H2 share one update) revision 8737 or later have the fix. Microsoft hasn't
        // said whether 26H1 (build 28000, a separate line for new PCs) or other builds have it, so there it isn't assumed.
        public static bool FixInstalled()
        {
            int[] b = BuildOverride != null ? BuildOverride() : Build();
            if (b == null) return false;
            if (b[0] == 26100 || b[0] == 26200 || b[0] == 26300) return b[1] >= 8737;
            return false;
        }
        static int[] Build()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    int build; int.TryParse(k.GetValue("CurrentBuild") as string ?? "", out build);
                    int ubr = k.GetValue("UBR") is int ? (int)k.GetValue("UBR") : 0;
                    return new[] { build, ubr };
                }
            }
            catch { return null; }
        }

        public static string Describe(long size)
        {
            bool he = Lang.Hebrew;
            if (size < 0) return he ? "לא ניתן היה למדוד את יומן ההרשאות של Windows." : "Windows' permissions log couldn't be measured.";
            if (!Worth(size)) return he ? "יומן ההרשאות של Windows (מצלמה, מיקרופון, מיקום): " + Fs.Fmt(size) + ". תקין." : "Windows' permissions log (camera, microphone, location): " + Fs.Fmt(size) + ". Normal.";
            if (!FixInstalled())
                return he ? "יומן ההרשאות של Windows תופס " + Fs.Fmt(size) + " בגלל באג של Windows מ-2026 (בדרך כלל כמה MB). התקינו את עדכוני Windows האחרונים: התיקון הגיע ביוני-יולי 2026. אל תמחקו אותו ביד."
                          : "Windows' permissions log takes " + Fs.Fmt(size) + " because of a 2026 Windows bug (it's normally a few MB). Install Windows updates (the latest): the fix came in June-July 2026. Don't delete it by hand.";
            return he ? "יומן ההרשאות של Windows תופס " + Fs.Fmt(size) + ". התיקון של Windows כבר מותקן; Windows מקטין אותו בעצמו (עד כחודש). אל תמחקו אותו ביד."
                      : "Windows' permissions log takes " + Fs.Fmt(size) + ". Windows' fix is already installed; Windows shrinks it by itself (within about a month). Don't delete it by hand.";
        }
    }

    // Recall (Copilot+ PCs): its snapshots are encrypted and only Windows can open them. Settings > Privacy & security >
    // Recall & snapshots limits their space or deletes them (it asks for Windows Hello).
    public static class RecallSpace
    {
        public static string Folder { get { return Path.Combine(UserDirs.Local, "CoreAIPlatform.00", "UKP"); } }
        public static Func<long> SizeOverride;   // self-test
        public static long Size()
        {
            if (SizeOverride != null) return SizeOverride();
            if (!Win.IsWindows) return -1;
            string f = Folder;
            try
            {
                if (!Directory.Exists(f)) return 0;
                if ((new DirectoryInfo(f).Attributes & FileAttributes.ReparsePoint) != 0 || !SafeDelete.RealPathMatches(f)) return -1;
                long n = -1;
                BackupRights.ReadWith(() => n = Fs.SizeOf(f));
                return n;
            }
            catch { return -1; }
        }
        // the limit a policy set (MB), or 0
        public static int PolicyLimitMb()
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
                try
                {
                    using (var k = hive.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsAI"))
                    {
                        object v = k == null ? null : k.GetValue("SetMaximumStorageSpaceForRecallSnapshots");
                        if (v is int && (int)v > 0) return (int)v;
                    }
                }
                catch { }
            return 0;
        }
        public static bool Worth(long size) { return size >= (10L << 30); }
        public static string Describe(long size)
        {
            bool he = Lang.Hebrew;
            if (size < 0) return he ? "לא ניתן היה למדוד את התמונות של Recall." : "Recall's snapshots couldn't be measured.";
            if (size == 0) return he ? "אין תמונות של Recall במחשב הזה." : "No Recall snapshots on this PC.";
            int mb = PolicyLimitMb();
            string lim = mb > 0 ? (he ? " (מדיניות מגבילה אותן ל-" + Fs.Fmt((long)mb << 20) + ")" : " (a policy limits them to " + Fs.Fmt((long)mb << 20) + ")") : "";
            return he ? "התמונות של Recall תופסות " + Fs.Fmt(size) + lim + ". אפשר להגביל או למחוק אותן בהגדרות > פרטיות ואבטחה > Recall ותמונות."
                      : "Recall's snapshots take " + Fs.Fmt(size) + lim + ". Limit or delete them in Settings > Privacy & security > Recall & snapshots.";
        }
    }
}
