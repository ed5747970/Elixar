// Health > Security: a Windows version that no longer gets security updates. Windows Update keeps "working" on such a PC
// (it still installs virus definitions), so the Windows Update check alone doesn't show it. Dates are Microsoft's
// published end of servicing; versions not listed here (25H2, 26H1, 26H2 and later) are still supported.
// LTSC editions and Windows Server have their own, much longer support, so they are never reported.
using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace CDriveCleaner
{
    public static class WindowsSupport
    {
        public class Info { public int Build; public string Edition = "", Kind = ""; }   // Kind: InstallationType (Client, Server)

        // build: { version name, end for Home/Pro (and Pro Education, Pro for Workstations), end for Enterprise/Education }
        static readonly Dictionary<int, Tuple<string, DateTime, DateTime>> Ends = new Dictionary<int, Tuple<string, DateTime, DateTime>>
        {
            { 22000, Tuple.Create("Windows 11 21H2", new DateTime(2023, 10, 10), new DateTime(2024, 10, 8)) },
            { 22621, Tuple.Create("Windows 11 22H2", new DateTime(2024, 10, 8), new DateTime(2025, 10, 14)) },
            { 22631, Tuple.Create("Windows 11 23H2", new DateTime(2025, 11, 11), new DateTime(2026, 11, 10)) },
            { 26100, Tuple.Create("Windows 11 24H2", new DateTime(2026, 10, 13), new DateTime(2027, 10, 12)) },
        };
        // Windows 10 (22H2, the last): ended 14 October 2025; the Extended Security Updates year for homes (free or paid)
        // ended 13 October 2026. Organizations can still buy more years (Pro, Enterprise, Education), so there it's said,
        // not assumed.
        static readonly DateTime Win10End = new DateTime(2025, 10, 14), Win10HomeEsuEnd = new DateTime(2026, 10, 13);

        public static Info Read()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k == null) return null;
                    return new Info { Build = Num.I(k.GetValue("CurrentBuild") as string ?? ""), Edition = (k.GetValue("EditionID") as string ?? "").Trim(), Kind = (k.GetValue("InstallationType") as string ?? "").Trim() };
                }
            }
            catch { return null; }
        }

        // EnterpriseS, EnterpriseSN, IoTEnterpriseS, IoTEnterpriseSK: the LTSC editions
        static bool Ltsc(string ed) { return ed.IndexOf("EnterpriseS", StringComparison.Ordinal) >= 0 || ed.IndexOf("LTSC", StringComparison.OrdinalIgnoreCase) >= 0; }
        static bool EnterpriseLike(string ed)
        {
            return ed.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) || ed.StartsWith("Education", StringComparison.OrdinalIgnoreCase)
                || ed.StartsWith("IoTEnterprise", StringComparison.OrdinalIgnoreCase) || ed.StartsWith("ServerRdsh", StringComparison.OrdinalIgnoreCase);
        }

        public class Verdict { public string Name = ""; public DateTime End; public bool Ended, MaybeEsu; public int DaysLeft; }

        // null: supported, unknown, LTSC or Server
        public static Verdict Check(Info i, DateTime now)
        {
            if (i == null || i.Build <= 0) return null;
            if (i.Kind.Equals("Server", StringComparison.OrdinalIgnoreCase) || i.Edition.StartsWith("Server", StringComparison.OrdinalIgnoreCase) && !i.Edition.StartsWith("ServerRdsh", StringComparison.OrdinalIgnoreCase)) return null;
            if (Ltsc(i.Edition)) return null;
            bool ent = EnterpriseLike(i.Edition);
            var v = new Verdict();
            if (i.Build >= 10240 && i.Build < 22000)
            {
                v.Name = "Windows 10";
                bool home = i.Edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase);   // Core, CoreN, CoreSingleLanguage...
                v.End = ent ? Win10End : Win10HomeEsuEnd;
                v.MaybeEsu = !home;   // Pro, Enterprise and Education can be on an organization's paid Extended Security Updates
            }
            else
            {
                Tuple<string, DateTime, DateTime> e;
                if (!Ends.TryGetValue(i.Build, out e)) return null;
                v.Name = e.Item1; v.End = ent ? e.Item3 : e.Item2;
            }
            v.DaysLeft = (int)Math.Ceiling((v.End - now.Date).TotalDays);
            v.Ended = now.Date >= v.End;
            return v.Ended || v.DaysLeft <= 60 ? v : null;
        }
    }
}
