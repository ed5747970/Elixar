// Potionseller's knowledge of Windows' own files and folders ("What is hiberfil.sys? Can I delete it?") and of every item in
// Elixar's Cleaner ("What are Delivery Optimization files? Are they safe?"). Written answers only: nothing here reads or
// changes the PC.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CDriveCleaner
{
    public class WinThing
    {
        public string Id, Pattern, Name, NameHe, Verdict, Text, TextHe, Page = "", Curated = "";
        public Regex Rx;
    }

    public static class HelpWin
    {
        // what to do with it: leave it / Elixar cleans it / Windows' own tool does
        public const string Leave = "leave", Elixar = "elixar", WindowsTool = "windows";

        static WinThing W(string id, string pattern, string name, string nameHe, string verdict, string text, string textHe, string page = "")
        {
            return new WinThing { Id = id, Pattern = pattern, Name = name, NameHe = nameHe, Verdict = verdict, Text = text, TextHe = textHe, Page = page,
                                  Rx = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)) };
        }

        public static readonly List<WinThing> Things = new List<WinThing>
        {
            W("hiberfil", @"\bhiberfil(?:\.sys)?\b|\bhibernat\w*\s+file\b|קובץ\s+(?:ה)?שינה|קובץ\s+(?:ה)?תרדמה",
              "Hibernation file (hiberfil.sys)", "קובץ התרדמה (hiberfil.sys)", Leave,
              "Windows keeps your PC's memory here for hibernate and Fast Startup, so it's often several GB (up to about 40% of the memory). Don't delete it: Windows manages it. It can only be removed by turning hibernation off, which also turns off Fast Startup, so most people should leave it.",
              "Windows שומר כאן את הזיכרון של המחשב למצב תרדמה ולהפעלה מהירה, ולכן הוא לרוב כמה GB (עד כ-40% מהזיכרון). אל תמחקו אותו: Windows מנהל אותו. אפשר להיפטר ממנו רק בכיבוי מצב תרדמה, וזה מכבה גם את ההפעלה המהירה, אז לרוב עדיף להשאיר."),
            W("pagefile", @"\bpage\s?file(?:\.sys)?\b|\bpaging\s+file\b|\bvirtual\s+memory\b|קובץ\s+(?:ה)?החלפה|זיכרון\s+וירטואלי",
              "Page file (pagefile.sys)", "קובץ ההחלפה (pagefile.sys)", Leave,
              "Windows' virtual memory: when the memory is full, Windows moves what isn't used right now here. Don't delete it or turn it off: apps can crash without it. Windows sets its size by itself, and that's the right setting for almost everyone.",
              "הזיכרון הווירטואלי של Windows: כשהזיכרון מלא, Windows מעביר לכאן את מה שלא בשימוש כרגע. אל תמחקו ואל תכבו אותו: בלעדיו אפליקציות עלולות לקרוס. Windows קובע את הגודל בעצמו, וזו ההגדרה הנכונה כמעט לכולם."),
            W("swapfile", @"\bswapfile(?:\.sys)?\b",
              "swapfile.sys", "swapfile.sys", Leave,
              "A small file Windows uses for Store apps, next to the page file. Leave it: Windows manages it, and it's usually only a few hundred MB.",
              "קובץ קטן ש-Windows משתמש בו לאפליקציות מהחנות, ליד קובץ ההחלפה. השאירו אותו: Windows מנהל אותו, ובדרך כלל הוא רק כמה מאות MB."),
            W("winsxs", @"\bwinsxs\b|\bcomponent\s+store\b",
              "WinSxS (component store)", "WinSxS (מאגר הרכיבים)", Elixar,
              "Windows' own parts, and older versions of them kept after updates. Never delete anything in it by hand: that breaks updates and repairs. It also looks bigger in File Explorer than it is, since most files are shared with Windows. To trim it safely, tick \"Windows component cleanup (DISM)\" in the Cleaner: it uses Microsoft's own tool.",
              "החלקים של Windows עצמו, וגרסאות ישנות שלהם שנשמרו אחרי עדכונים. לעולם אל תמחקו בו כלום ידנית: זה שובר עדכונים ותיקונים. בסייר הקבצים הוא גם נראה גדול ממה שהוא באמת, כי רוב הקבצים משותפים עם Windows. כדי לקצץ אותו בבטחה, סמנו \"Windows component cleanup (DISM)\" במנקה: הוא משתמש בכלי של Microsoft עצמה.", "cleaner"),
            W("system32", @"\bsystem32\b|\bsyswow64\b|\bc:\\windows\\?(?:\s|$|\?)",
              "Windows' system folders (System32, SysWOW64)", "תיקיות המערכת של Windows (System32, SysWOW64)", Leave,
              "This is Windows itself. Never delete or move anything here: Windows may stop starting. Elixar cleans only the parts of the Windows folder that are safe (temp files, update downloads, logs, crash dumps).",
              "זה Windows עצמו. לעולם אל תמחקו או תזיזו כאן כלום: Windows עלול להפסיק לעלות. Elixar מנקה רק את החלקים הבטוחים בתיקיית Windows (קבצים זמניים, הורדות עדכונים, יומנים, קבצי קריסה).", "cleaner"),
            W("appdata", @"\bapp\s?data\b|\broaming\b|\blocallow\b",
              "AppData", "AppData", Elixar,
              "Your apps' settings and data (Local, LocalLow and Roaming): browser profiles, chats, saved games and more. Don't delete the folder. The caches and temp files inside it are what grows, and Elixar's Cleaner removes those safely while keeping your settings.",
              "ההגדרות והנתונים של האפליקציות שלכם (Local, LocalLow ו-Roaming): פרופילי דפדפן, צ'אטים, משחקים שמורים ועוד. אל תמחקו את התיקייה. מה שגדל בתוכה הם קבצי מטמון וקבצים זמניים, והמנקה של Elixar מוחק אותם בבטחה ושומר על ההגדרות.", "cleaner"),
            W("temp", @"%temp%|\b(?:c:\\windows\\)?temp\s+folder\b|\bappdata\\local\\temp\b|\.tmp\b|תיקיית\s+(?:ה)?(?:temp|קבצים\s+הזמניים)",
              "Temp folders (%TEMP%, C:\\Windows\\Temp)", "תיקיות הקבצים הזמניים (%TEMP%, C:\\Windows\\Temp)", Elixar,
              "Temporary files apps, installers and Windows left behind. Safe to clean: tick \"Your temp files\" and \"Windows temp files\" in the Cleaner. Files still in use are skipped.",
              "קבצים זמניים שאפליקציות, מתקינים ו-Windows השאירו. בטוח לנקות: סמנו \"Your temp files\" ו-\"Windows temp files\" במנקה. קבצים שעדיין בשימוש מדולגים.", "cleaner"),
            W("softwaredistribution", @"\bsoftware\s?distribution\b",
              "SoftwareDistribution", "SoftwareDistribution", Elixar,
              "Windows Update's working folder. Don't delete the folder by hand while updates run. Its downloads of updates that are already installed are safe to clean: tick \"Windows Update downloads\" in the Cleaner (it pauses Windows Update for a moment).",
              "תיקיית העבודה של Windows Update. אל תמחקו אותה ידנית בזמן שעדכונים רצים. ההורדות של עדכונים שכבר הותקנו בטוחות לניקוי: סמנו \"Windows Update downloads\" במנקה (הוא משהה את Windows Update לרגע).", "cleaner"),
            W("prefetch", @"\bprefetch\b|\bsuperfetch\b|\bsysmain\b",
              "Prefetch", "Prefetch", Leave,
              "Small files that help your apps start faster. Windows fills it again by itself, so cleaning it only makes apps start slower for a while. Elixar leaves it alone (and reads it to show when you last used an app).",
              "קבצים קטנים שעוזרים לאפליקציות לעלות מהר יותר. Windows ממלא אותה שוב בעצמו, אז ניקוי רק מאט את הפעלת האפליקציות לזמן מה. Elixar לא נוגע בה (ומשתמש בה כדי להראות מתי השתמשתם באפליקציה לאחרונה)."),
            W("recyclebin-folder", @"\$recycle\.bin\b",
              "$Recycle.Bin", "$Recycle.Bin", Elixar,
              "The hidden folder that holds your Recycle Bin, on each drive. Don't delete it by hand. To empty it, use the Recycle Bin on the desktop, or tick \"Recycle Bin\" in the Cleaner (check it first: it deletes for good).",
              "התיקייה המוסתרת שמחזיקה את סל המיחזור, בכל כונן. אל תמחקו אותה ידנית. כדי לרוקן, השתמשו בסל המיחזור בשולחן העבודה, או סמנו \"Recycle Bin\" במנקה (בדקו אותו קודם: זה מוחק לתמיד).", "cleaner"),
            W("svi", @"\bsystem\s+volume\s+information\b|\bshadow\s+cop(?:y|ies)\b",
              "System Volume Information", "System Volume Information", WindowsTool,
              "Where Windows keeps restore points and shadow copies. Never delete it by hand. To give restore points less room, open Windows' System Protection, pick C: and Configure, and lower Max Usage.",
              "המקום שבו Windows שומר נקודות שחזור ועותקי צל. לעולם אל תמחקו אותה ידנית. כדי לתת לנקודות השחזור פחות מקום, פתחו את הגנת המערכת של Windows, בחרו C: ו'קביעת תצורה', והקטינו את השימוש המרבי."),
            Curated(W("windowsold", @"\bwindows\.old\b", "Windows.old", "Windows.old", WindowsTool, "", ""), "windows-old"),
            W("programdata", @"\bprogram\s?data\b",
              "ProgramData", "ProgramData", Leave,
              "Programs' shared data for every account on the PC (hidden by Windows). Don't delete it or folders in it: programs and their licences break. The caches inside it that are safe to remove are in Elixar's Cleaner.",
              "הנתונים המשותפים של תוכנות לכל החשבונות במחשב (Windows מסתיר אותה). אל תמחקו אותה או תיקיות בתוכה: תוכנות והרישיונות שלהן נשברים. קבצי המטמון שבטוח למחוק בתוכה נמצאים במנקה של Elixar.", "cleaner"),
            W("programfiles", @"\bprogram\s?files\b",
              "Program Files", "Program Files", Leave,
              "Where programs are installed. Don't delete program folders by hand: the program stays half-installed. Remove programs with Apps in Elixar (or Windows' Installed apps), which runs their own uninstaller.",
              "המקום שבו תוכנות מותקנות. אל תמחקו תיקיות של תוכנות ידנית: התוכנה נשארת מותקנת חלקית. הסירו תוכנות דרך 'אפליקציות' ב-Elixar (או 'אפליקציות מותקנות' של Windows), שמריץ את מסיר ההתקנה שלהן.", "apps"),
            W("installer", @"\bwindows\\installer\b|\binstaller\s+folder\b|\.msp\s+files?\b",
              "C:\\Windows\\Installer", "C:\\Windows\\Installer", Leave,
              "Installers Windows needs to repair, update or uninstall your programs. Deleting files here breaks updates and uninstalls, so Elixar never touches it. Leave it.",
              "מתקינים ש-Windows צריך כדי לתקן, לעדכן או להסיר את התוכנות שלכם. מחיקה כאן שוברת עדכונים והסרות, ולכן Elixar לא נוגע בה. השאירו אותה."),
            W("packagecache", @"\bpackage\s?cache\b",
              "Package Cache (C:\\ProgramData\\Package Cache)", "Package Cache (C:\\ProgramData\\Package Cache)", Leave,
              "Installers that Visual Studio, the Visual C++ runtimes, .NET and other programs keep so they can repair, update or uninstall themselves later. It can be a few GB, but deleting it breaks those repairs and uninstalls (they then ask for the original installer). Elixar doesn't clean it. Leave it.",
              "מתקינים ש-Visual Studio, רכיבי Visual C++, .NET ותוכנות אחרות שומרים כדי שיוכלו לתקן, לעדכן או להסיר את עצמם בהמשך. זה יכול להגיע לכמה GB, אבל מחיקה שוברת את התיקונים וההסרות האלה (הם יבקשו את המתקין המקורי). Elixar לא מנקה אותה. השאירו אותה."),
            W("driverstore", @"\bdriver\s?store\b|\bfilerepository\b",
              "DriverStore", "DriverStore", Leave,
              "Copies of your drivers, so Windows can reinstall them. Don't delete anything here by hand: a device may stop working. Old copies of the graphics driver installers elsewhere (C:\\NVIDIA, C:\\AMD) are in the Cleaner.",
              "עותקים של מנהלי ההתקן, כדי ש-Windows יוכל להתקין אותם שוב. אל תמחקו כאן כלום ידנית: התקן עלול להפסיק לעבוד. עותקים ישנים של מתקיני מנהלי גרפיקה במקום אחר (C:\\NVIDIA, C:\\AMD) נמצאים במנקה.", "cleaner"),
            W("dumps", @"\bmemory\.dmp\b|\bminidump\b|\blivekernelreports\b|\.dmp\s+files?\b|\bcrash\s+dumps?\b",
              "Crash dumps (MEMORY.DMP, Minidump, LiveKernelReports)", "קבצי קריסה (MEMORY.DMP, Minidump, LiveKernelReports)", Elixar,
              "Memory snapshots Windows saved after a crash or a driver that hung, often several GB. Only a technician fixing that crash needs them. Safe to clean: tick \"Crash dumps\" in the Cleaner.",
              "תמונות זיכרון ש-Windows שמר אחרי קריסה או מנהל התקן שנתקע, לרוב כמה GB. רק טכנאי שמתקן את הקריסה צריך אותן. בטוח לנקות: סמנו \"Crash dumps\" במנקה.", "cleaner"),
            W("upgradefolders", @"\$windows\.~(?:bt|ws)\b",
              "$WINDOWS.~BT and $WINDOWS.~WS", "$WINDOWS.~BT ו-$WINDOWS.~WS", WindowsTool,
              "Temporary folders of a Windows upgrade. Windows removes them after the upgrade; if they stay, Windows' Disk Cleanup removes them (\"Temporary Windows installation files\"). Don't delete them while an upgrade is in progress.",
              "תיקיות זמניות של שדרוג Windows. Windows מוחק אותן אחרי השדרוג; אם הן נשארות, ניקוי הדיסק של Windows מוחק אותן (\"קבצי התקנה זמניים של Windows\"). אל תמחקו אותן בזמן שדרוג."),
            W("thumbs", @"\bthumbs\.db\b|\bthumbcache\w*\b",
              "Thumbs.db and thumbcache", "Thumbs.db ו-thumbcache", Elixar,
              "Picture previews File Explorer saved. Safe to clean: Windows makes them again. Tick \"Thumbnail cache\" in the Cleaner.",
              "תצוגות מקדימות של תמונות שסייר הקבצים שמר. בטוח לנקות: Windows יוצר אותן שוב. סמנו \"Thumbnail cache\" במנקה.", "cleaner"),
            W("desktopini", @"\bdesktop\.ini\b",
              "desktop.ini", "desktop.ini", Leave,
              "A tiny hidden file that tells File Explorer how to show a folder (its icon or name). Harmless and only a few bytes: leave it.",
              "קובץ קטנטן ומוסתר שאומר לסייר הקבצים איך להציג תיקייה (הסמל או השם שלה). לא מזיק ושוקל כמה בתים: השאירו אותו."),
            W("downloads", @"\bdownloads\s+folder\b|\bmy\s+downloads\b|תיקיית\s+(?:ה)?הורדות",
              "Downloads", "הורדות", Elixar,
              "Your downloaded files: Elixar never deletes them on its own. The one exception you can choose: \"Old installers in Downloads\" in the Cleaner lists setup files of apps that are already installed (Review; they go to Undo for 7 days).",
              "הקבצים שהורדתם: Elixar לעולם לא מוחק אותם בעצמו. היוצא מן הכלל שאתם יכולים לבחור: \"Old installers in Downloads\" במנקה מציג קבצי התקנה של אפליקציות שכבר מותקנות (לסקירה; הם עוברים לביטול ל-7 ימים).", "cleaner"),
            W("onedrive", @"\bone\s?drive\b",
              "OneDrive folder", "תיקיית OneDrive", WindowsTool,
              "Synced with your OneDrive in the cloud: deleting a file here deletes it in the cloud too. To get space back without losing files, right-click a folder in OneDrive and choose \"Free up space\": files stay online and download when you open them.",
              "מסונכרנת עם OneDrive בענן: מחיקת קובץ כאן מוחקת אותו גם בענן. כדי לפנות מקום בלי לאבד קבצים, לחצו לחיצה ימנית על תיקייה ב-OneDrive ובחרו \"פנה מקום\": הקבצים נשארים בענן ויורדים כשפותחים אותם."),
            W("recovery", @"\brecovery\s+partition\b|\bc:\\recovery\b|\bwinre\b|מחיצת\s+(?:ה)?שחזור",
              "Recovery partition (Windows RE)", "מחיצת השחזור (Windows RE)", Leave,
              "What Windows starts when it can't start normally, to repair or reset the PC. Don't delete it: without it you may need a USB stick to repair Windows. It's usually under 1 GB.",
              "מה ש-Windows מפעיל כשהוא לא מצליח לעלות כרגיל, כדי לתקן או לאפס את המחשב. אל תמחקו אותה: בלעדיה ייתכן שתצטרכו דיסק און קי כדי לתקן את Windows. לרוב היא פחות מ-1 GB."),
            W("perflogs", @"\bperflogs\b",
              "PerfLogs", "PerfLogs", Leave,
              "A folder Windows makes for performance reports. It's usually empty, so there's nothing to gain: leave it.",
              "תיקייה ש-Windows יוצר לדוחות ביצועים. לרוב היא ריקה, אז אין מה להרוויח: השאירו אותה."),
            W("searchindex", @"\bwindows\.edb\b|\bsearch\s+index\b|\bindex(?:ing)?\s+(?:file|database)\b|אינדקס\s+(?:ה)?חיפוש",
              "Windows Search index (Windows.edb)", "אינדקס החיפוש של Windows (Windows.edb)", WindowsTool,
              "The index that makes searching your files fast. Don't delete the file. If it has grown huge, rebuild it: Windows' Indexing Options > Advanced > Rebuild. PC health warns when it's unusually big.",
              "האינדקס שמאיץ את החיפוש בקבצים. אל תמחקו את הקובץ. אם הוא גדל מאוד, בנו אותו מחדש: אפשרויות אינדקס של Windows > מתקדם > בנה מחדש. בריאות המחשב מזהירה כשהוא גדול במיוחד.", "dashboard"),
            W("inetpub", @"\binetpub\b",
              "inetpub", "inetpub", Leave,
              "Usually empty. A Windows security update in 2025 creates it on purpose as a protection, and Microsoft says not to delete it. Leave it: it takes no space.",
              "לרוב ריקה. עדכון אבטחה של Windows משנת 2025 יוצר אותה בכוונה כהגנה, ו-Microsoft מבקשת לא למחוק אותה. השאירו אותה: היא לא תופסת מקום."),
            W("fonts", @"\bwindows\\fonts\b|\bfonts\s+folder\b",
              "Fonts", "גופנים (Fonts)", Leave,
              "The fonts Windows and your apps use. Don't delete fonts you didn't install yourself: menus and apps can show wrong letters. Remove a font you added from Windows' Settings > Personalization > Fonts.",
              "הגופנים ש-Windows והאפליקציות משתמשים בהם. אל תמחקו גופנים שלא התקנתם בעצמכם: תפריטים ואפליקציות עלולים להציג אותיות שגויות. גופן שהוספתם מסירים בהגדרות של Windows > התאמה אישית > גופנים."),
            W("cbslogs", @"\bcbs\.log\b|\bwindows\\logs\b|\bcbspersist\b",
              "Windows servicing logs (C:\\Windows\\Logs\\CBS)", "יומני השירות של Windows (C:\\Windows\\Logs\\CBS)", Elixar,
              "Logs Windows Update writes. The current log must stay; the archived ones can go: tick \"Old Windows servicing logs\" in the Cleaner.",
              "יומנים ש-Windows Update כותב. היומן הנוכחי חייב להישאר; הישנים יכולים להימחק: סמנו \"Old Windows servicing logs\" במנקה.", "cleaner"),
            W("windowsupdate", @"\bupdat\w*\s+(?:my\s+)?windows\b|\bwindows\s+updates?\b(?!\s+(?:download|leftover|file|cache|assistant|log))|(?:לעדכן|עדכון|עדכוני)\s+(?:את\s+)?Windows",
              "Windows Update", "Windows Update", WindowsTool,
              "Windows updates itself: Settings > Windows Update shows what's waiting and lets you check now. Elixar doesn't install Windows updates, but PC health warns when updates fail or fall behind, and the Cleaner removes update downloads that are already installed.",
              "Windows מעדכן את עצמו: הגדרות > Windows Update מראה מה ממתין ומאפשר לבדוק עכשיו. Elixar לא מתקין עדכוני Windows, אבל בריאות המחשב מזהירה כשעדכונים נכשלים או מפגרים, והמנקה מוחק הורדות של עדכונים שכבר הותקנו.", "dashboard"),
            W("recall", @"\brecall\s+snapshots?\b|\bcoreaiplatform\b",
              "Recall snapshots", "תמונות המצב של Recall", WindowsTool,
              "Windows Recall's snapshots of your screen (only on Copilot+ PCs where Recall is on). Delete them in Windows' Settings > Privacy & security > Recall & snapshots, where you can also limit how much room they take.",
              "תמונות המצב של המסך ש-Windows Recall שומר (רק במחשבי Copilot+ שבהם Recall פועל). מוחקים אותן בהגדרות של Windows > פרטיות ואבטחה > Recall ותמונות מצב, ושם גם אפשר להגביל כמה מקום הן תופסות."),
        };

        static WinThing Curated(WinThing t, string id) { t.Curated = id; return t; }

        // where each of these really is on a PC. A pasted path gets one of the answers above only when it's that place: a folder
        // of your own that happens to be called "temp" or "Windows.old" is not Windows' (its files may be the only copy).
        // The most exact first; Windows' folder itself last.
        static readonly string[][] Places = {
            new[] { "hiberfil", @"hiberfil\.sys$" }, new[] { "pagefile", @"pagefile\.sys$" }, new[] { "swapfile", @"swapfile\.sys$" },
            new[] { "recyclebin-folder", @"\$recycle\.bin(?:\\|$)" }, new[] { "windowsold", @"windows\.old(?:\\|$)" }, new[] { "svi", @"system volume information(?:\\|$)" }, new[] { "upgradefolders", @"\$windows\.~(?:bt|ws)(?:\\|$)" },
            new[] { "recovery", @"recovery(?:\\|$)" }, new[] { "perflogs", @"perflogs(?:\\|$)" }, new[] { "inetpub", @"inetpub(?:\\|$)" },
            new[] { "winsxs", @"windows\\winsxs(?:\\|$)" }, new[] { "temp", @"windows\\temp(?:\\|$)" }, new[] { "temp", @"users\\[^\\]+\\appdata\\local\\temp(?:\\|$)" },
            new[] { "softwaredistribution", @"windows\\softwaredistribution(?:\\|$)" }, new[] { "prefetch", @"windows\\prefetch(?:\\|$)" }, new[] { "installer", @"windows\\installer(?:\\|$)" },
            new[] { "driverstore", @"windows\\system32\\driverstore(?:\\|$)" }, new[] { "dumps", @"windows\\(?:memory\.dmp$|minidump(?:\\|$)|livekernelreports(?:\\|$))" },
            new[] { "dumps", @"users\\[^\\]+\\appdata\\local\\crashdumps(?:\\|$)" }, new[] { "fonts", @"windows\\fonts(?:\\|$)" }, new[] { "cbslogs", @"windows\\logs(?:\\|$)" },
            new[] { "packagecache", @"(?:programdata|users\\[^\\]+\\appdata\\local)\\package cache(?:\\|$)" }, new[] { "searchindex", @"programdata\\microsoft\\search(?:\\|$)" },
            new[] { "recall", @"users\\[^\\]+\\appdata\\local\\coreaiplatform[^\\]*(?:\\|$)" }, new[] { "thumbs", @"users\\[^\\]+\\appdata\\local\\microsoft\\windows\\explorer(?:\\thumbcache_[^\\]*)?$" },
            new[] { "thumbs", @"(?:.*\\)?thumbs\.db$" }, new[] { "desktopini", @"(?:.*\\)?desktop\.ini$" },
            new[] { "downloads", @"users\\[^\\]+\\downloads(?:\\|$)" }, new[] { "onedrive", @"users\\[^\\]+\\onedrive[^\\]*(?:\\|$)" },
            new[] { "appdata", @"users\\[^\\]+\\appdata(?:\\(?:local|roaming|locallow))?$" }, new[] { "programdata", @"programdata$" },
            new[] { "programfiles", @"program files(?: \(x86\))?(?:\\|$)" }, new[] { "system32", @"windows(?:\\|$)" } };

        // the Windows place a full path (C:\...) is, or is inside of (null: none of them)
        public static WinThing AtPath(string path)
        {
            string p = (path ?? "").ToLowerInvariant();
            if (p.Length < 4 || p.Length > 400) return null;
            foreach (var x in Places)
                try { if (Regex.IsMatch(p, @"^[a-z]:\\" + x[1], RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) return Things.FirstOrDefault(t => t.Id == x[0]); }
                catch (RegexMatchTimeoutException) { }
            return null;
        }
        public static IEnumerable<string> PlaceIds { get { return Places.Select(x => x[0]).Distinct(); } }   // self-test


        // a Windows file or folder the question names (null: none)
        public static WinThing Find(string q)
        {
            if (string.IsNullOrEmpty(q)) return null;
            if (q.Length > HelpKb.MaxQuestion) q = q.Substring(0, HelpKb.MaxQuestion);   // as the chat takes a question
            foreach (var t in Things)
            {
                try { if (t.Rx.IsMatch(q)) return t; }
                catch (RegexMatchTimeoutException) { }
            }
            return null;
        }

        public static string VerdictWords(string v, bool he)
        {
            if (v == Leave) return he ? "השאירו את זה" : "Leave it";
            if (v == Elixar) return he ? "Elixar מנקה את מה שבטוח" : "Elixar cleans what's safe";
            return he ? "דרך הכלי של Windows" : "Use Windows' own tool";
        }

        // ---------- the Cleaner's items ----------

        public class ItemInfo { public string Name = "", NameHe = "", Info = "", InfoHe = "", Curated = "", Where = ""; public Tier Tier; public HashSet<string> Must = new HashSet<string>(), All = new HashSet<string>(), HeMust; }
        public static Func<IEnumerable<CleanItem>> CatalogSource;   // self-test; else Elixar's own Cleaner list
        static List<ItemInfo> items;
        static readonly object gate = new object();

        // words too common to pick an item by ("cache", "files"...): an item is named by its other words
        static readonly HashSet<string> Common = new HashSet<string>(StringComparer.Ordinal);
        static readonly string[] CommonWords = { "cache", "caches", "file", "files", "data", "old", "other", "your", "more", "app", "apps", "logs", "log", "and", "the",
                                                 "download", "downloads", "leftover", "leftovers", "unused", "version", "versions", "web", "storage", "tighter", "packed", "global" };

        // an item already answered by a written answer
        static readonly Dictionary<string, string> CuratedFor = new Dictionary<string, string> { { "Previous Windows installation (Windows.old)", "windows-old" } };

        public static List<ItemInfo> Items()
        {
            lock (gate)
            {
                if (items != null) return items;
                if (Common.Count == 0) foreach (var w in CommonWords) foreach (var s in HelpKb.Words(w)) Common.Add(s);
                var l = new List<ItemInfo>();
                try
                {
                    var src = CatalogSource != null ? CatalogSource() : Catalog.Build();
                    foreach (var it in src)
                    {
                        if (string.IsNullOrEmpty(it.Name)) continue;
                        var ii = new ItemInfo { Name = it.Name, Info = it.Info ?? "", Tier = it.Tier };
                        try { ii.Where = string.IsNullOrEmpty(it.Where) ? "" : Environment.ExpandEnvironmentVariables(it.Where).TrimEnd('\\', '/'); } catch { }
                        try { ii.NameHe = Lang.HeOf(it.Name); ii.InfoHe = Lang.HeOf(it.Info ?? ""); } catch { }
                        string c; if (CuratedFor.TryGetValue(it.Name, out c)) ii.Curated = c;
                        string main = it.Name; int p = main.IndexOf(" ("); if (p > 0) main = main.Substring(0, p);
                        foreach (var w in HelpKb.Words(main)) { ii.All.Add(w); if (!Common.Contains(w)) ii.Must.Add(w); }
                        if (ii.NameHe.Length > 0)
                        {
                            string mh = ii.NameHe; int ph = mh.IndexOf(" ("); if (ph > 0) mh = mh.Substring(0, ph);
                            ii.HeMust = new HashSet<string>(HelpKb.Words(mh).Where(w => !Common.Contains(w)));
                        }
                        if (ii.Must.Count == 0) ii.Must = new HashSet<string>(ii.All);
                        l.Add(ii);
                    }
                }
                catch (Exception) { }
                items = l;
                return items;
            }
        }
        public static void ResetForTest() { lock (gate) items = null; }

        // the Cleaner item the question names (null: none). All of its telling words must be there; the one with the most wins.
        // app names as people write them in Hebrew
        static readonly string[][] HeNames = { new[] { "כרום", "chrome" }, new[] { "אדג'", "edge" }, new[] { "אדג", "edge" }, new[] { "פיירפוקס", "firefox" },
            new[] { "ספוטיפיי", "spotify" }, new[] { "דיסקורד", "discord" }, new[] { "טימס", "teams" }, new[] { "זום", "zoom" }, new[] { "סטים", "steam" },
            new[] { "וואטסאפ", "whatsapp" }, new[] { "ווטסאפ", "whatsapp" }, new[] { "טלגרם", "telegram" }, new[] { "דוקר", "docker" }, new[] { "ג'אווה", "java" },
            new[] { "אנבידיה", "nvidia" }, new[] { "אדובי", "adobe" } };

        public static ItemInfo FindItem(string q)
        {
            q = q ?? "";
            if (q.Length > HelpKb.MaxQuestion) q = q.Substring(0, HelpKb.MaxQuestion);
            foreach (var n in HeNames) if (q.IndexOf(n[0], StringComparison.Ordinal) >= 0) q = q.Replace(n[0], " " + n[1] + " ");
            var words = new HashSet<string>(HelpKb.Words(q));
            if (words.Count == 0) return null;
            ItemInfo best = null; int bestN = 0;
            foreach (var it in Items())
            {
                bool en = it.Must.Count > 0 && it.Must.All(words.Contains);
                bool he = it.HeMust != null && it.HeMust.Count > 0 && it.HeMust.All(words.Contains);
                if (!en && !he) continue;
                int n = (en ? it.All.Count(words.Contains) : 0) + (he ? it.HeMust.Count : 0);
                if (n > bestN) { best = it; bestN = n; }
            }
            return best;
        }
    }

}
