ELIXAR  (version 1.2.91)
The cure for a cluttered PC
Made by Elisar
=======================

TWO EDITIONS
- Elixar for Private (Elixar.zip / Elixar.msi): every Elixar feature, for home
  PCs, free for personal and noncommercial use.
- Elixar for Business (Elixar-Business.zip / Elixar-Business.msi): for IT -
  the Domain PCs tab with Cure Agent + Cure Server, no Sysprep tools
  (business license, see LICENSE).

NEW IN 1.2.68
- Growing fast (Elixar for Private): you choose what happens to an app's
  folder that keeps growing: just tell me, cap its size (for example
  over 20 GB, delete the oldest files down to 2 GB), delete files older
  than N days, or ignore it. Never your files or Windows' folders, and
  never programs.
- The daily growing-folders check measures ProgramData and Windows first
  and tells you when it can't finish.
- A notice when C: loses 10 GB or more in a week, naming the folder.
- SecureAPlus's stuck uploads (ProgramData\SecureAge Technology) are
  recognised and explained.
- Settings > Sounds: Elixar's own sounds (Potion), Windows' own, or none.

NEW IN 1.2.67
- Startup > Also starts by itself: scheduled tasks and services that apps
  added, flagged when they look like unwanted software. Tasks can be
  turned off and on again; services are only shown.
- PC health: battery health on laptops (charge it still holds, cycles,
  6-month trend).
- Cleaner > Cookies to keep: clearing cookies keeps you signed in
  to the sites you choose; the original file goes to Undo.
- The Recycle Bin item now empties the bin even where Windows refuses.

NEW IN 1.2.66
- What Elixar did for you: space freed, how much faster Windows starts
  since you turned off start-up apps, and PC health then and now. On the
  Dashboard and in the weekly email.
- Cleaner: a "Comes back" column shows how fast each item fills up again.
  What's back in a day or two (like a browser cache) isn't worth cleaning
  often, so the weekly clean leaves it out.
- When C: is low and the clean by itself is on, the Safe clean runs first;
  the alert shows only if C: is still low.
- PC health: "Fix all safe" does the one-click fixes together, after a
  restore point, and shows the score before and after.
- Tools > Leftover installers: old installer copies in C:\Windows\Installer
  that no program or update uses, checked with Windows Installer itself,
  moved to Undo (not deleted).
- Security and PC health alerts: a notification (and an email, when
  connected) when the antivirus or firewall is off, after a blue screen,
  or when PC health drops 10 points. Only reads; on at first.
- Cleaner: two more Caution items, the Media Creation Tool's download
  (C:\ESD) and the Windows Update Assistant's folder. Never ticked for you.
- Tools > System space: the Windows Search index's size, and Windows' own
  rebuild when it is far too big (over 4 GB).
- Tools > Old accounts: accounts nobody signed in to for 6 months on a
  shared PC. Nothing ticked, asks twice, Windows' own profile removal.

NEW IN 1.2.91
- Potionseller never calls your own files safe to clean: a folder of yours
  called "temp" or "Windows.old" is not Windows' own, and "can I delete my
  photos?" or "should I turn off my antivirus?" get plain answers.
- Check & fix shows every PC health finding it doesn't cover itself (unwanted
  software that starts by itself, a nearly full C:, a slow start).
- The Ollama check knows CVE-2026-103663 (fixed in Ollama 0.35.0).
- Learned wordings are no longer lost when there are many long ones.

NEW IN 1.2.90
- Check & fix is one summary of the PC: what PC health found is listed with
  the fixes, grouped Needs attention now / Recommended / Your decision /
  For your information, each with why it matters and what a click does.
  Findings are never ticked or done by Fix; their button only opens the
  tool or Windows page for them.
- Cure (Business): the CSV export adds Status, Free %, Days since report and
  Restart pending; the console filters PCs under 20% free or waiting for a
  restart.

NEW IN 1.2.89
- Potionseller follows up on its own lists: "is the first one safe?",
  "what about Chrome cache?", "can I delete it?" (Hebrew too).
- It asks back when a question is too vague ("my PC is bad").
- Paste any folder path (C:\ProgramData\Package Cache, %LOCALAPPDATA%\Temp):
  what it is, who writes there, how big, safe to clean or not. It only
  looks; network paths, device names and links are never opened.
- It learns the wording behind a "Did you mean" pick (kept in your own
  account's folder; Questions > Forget deletes it; new policy rule
  "Potionseller remembers your picks").

NEW IN 1.2.88
- Potionseller understands more ways to ask about this PC ("which folder
  grew the fastest?", "largest files on my computer", "why is my computer
  slow to start", in Hebrew too) and names the fastest-growing folder.
- A question almost like one it knows (typos, other words) gets that
  answer, and it says how it read it. When unsure, it asks "Did you
  mean...?" with choices to click.

NEW IN 1.2.87
- A Potionseller button with a potion flask at the top, next to
  Policy manager: one click opens the chat, and the page you are on
  stays open. Shift+F1 and the footer link still work.

NEW IN 1.2.86
- Potionseller is smarter: "I need 20 GB" gets a plan from your last
  scan (what to tick, Safe first); "When will C: be full?" and "What
  grew this week?" use the daily free-space history; "Why did my PC
  health drop?" explains each finding and the button that fixes it;
  matching questions appear as you type.
- When the chat finds Ollama, it checks it against 2026's Ollama
  advisories (Bleeding Llama, CVE-2026-7482; the Windows updater's
  CVE-2026-42248/42249) and warns if Ollama listens to the network.
- Security and bug check rounds on Potionseller chat. An answer from
  your local AI is not shown when it names a website (even without
  http://), gives a phone number, tells you to turn off your antivirus
  or firewall, or mentions gift cards, bitcoin, credit cards or
  remote-control apps - what tech-support scams say.
- The chat no longer uses up a Windows font handle for every answer,
  and a background job that fails as the chat closes leaves no error
  behind (found by a new stress test that clicks through it at random).

NEW IN 1.2.85
- Potionseller chat (footer link, Guide menu or Shift+F1): ask about
  Elixar in your own words, in English or Hebrew. Answers come from
  Elixar's own guide, built in: nothing is sent anywhere. Questions
  that aren't about Elixar are politely refused. Six common questions
  are one click away, and "Questions" lists all 31 answers by topic.
- It answers about this PC too: "How much space can I free?", "What
  did Elixar delete yesterday?", "What's in Undo?", "What's my PC
  health?" - from the last scan, Logs, Undo and the results. It only
  reads them; the chat never changes anything. It also reads typos,
  splits two-part questions, follows up on the last topic and asks
  "do you mean...?" when a word could mean two things.
- "Why is my PC slow?" and "What should I do?" give the top 3 steps for
  this PC. It explains Windows' own files (hiberfil.sys, pagefile.sys,
  WinSxS, AppData...) and every Cleaner item with a plain verdict, and
  answers "Which apps take the most space?" and "What starts with
  Windows?". When C: is almost full it says so when the chat opens.
- Optional: smarter answers from your own local AI (Ollama on this PC,
  127.0.0.1 only), off until you tick it and confirm. An AI answer is
  plain text, marked as AI, shown with the guide's own answer, and not
  shown at all if it suggests a command or web address the guide
  doesn't have.
- New policy rule "Potionseller's local AI" (Golden image and Locked
  down turn it off: then nothing connects).

NEW IN 1.2.84
- Folders Elixar makes as administrator are made while every folder
  above them is held, so another program can't swap one for a link
  and have the folder made inside Windows' own folders.
- A backup copy gets its date through its own handle.
- The policy file importer is part of the fuzz test.

NEW IN 1.2.83
- Check round 8: the parallel folder-size count can't close Elixar on
  an error, and its waiting helpers sleep instead of using the CPU.
- A policy time written with another script's digits is refused, not
  an error. The Cure Agent service keeps running after a failed round.
- Three windows closed early can't act on late results; every text
  pattern in Elixar has a 5-second limit.

NEW IN 1.2.82
- The dashboard measures several folders at a time: much faster the
  first time on a PC with a very large Program Files or a slow disk,
  with the same totals. A folder that takes long is named in the log.
- Deleting a read-only file no longer changes its attributes first
  (Windows skips read-only itself), so a second name of a Windows file
  (a hard link) can't pass that change on.
- Undo puts things back only from inside its own backup.
- Earlier updates' downloads are cleaned after a day.
- Uninstall removes Elixar's folder by name only when it is still
  administrators-only, with no link in its path.

NEW IN 1.2.81
- A broken answer from GitHub during the update check (found by the
  fuzz test on Windows) gives a clear message, not a format error.
- Clearing the clipboard history (Win+V) says when Windows refused,
  instead of reporting it cleared.
- Windows 10 Pro, like Enterprise and Education, gets a warning you
  can ignore (an organization can still buy security updates for it).
- The end-of-support date is in Hebrew in the Hebrew app.

NEW IN 1.2.80
- Health warns when this Windows no longer gets security updates
  (Windows 10; Windows 11 24H2 Home and Pro since 13 October 2026;
  older versions), with a heads-up 60 days before. Windows Update
  keeps "working" on such a PC, so this was easy to miss.
- Security and bug round for 1.2.79: the permissions-log fix is no
  longer assumed on Windows 11 26H1; the AI models window stays open
  while models are moving; closing a window early can't crash Elixar;
  Show files stops in a tree of empty folders; thousands of Ollama
  models are counted quickly; Undo's Find waits for a pause in typing.

NEW IN 1.2.79
- Tools > System space: Point-in-time restore explained (Windows 11,
  on by itself on 200 GB+ drives since July 2026, up to 2% of the
  drive); Recall snapshots measured; the 2026 Windows permissions-log
  bug detected. Elixar only shows these and opens Windows' settings.
- Local AI models (Ollama, LM Studio, Hugging Face): sizes, models
  downloaded twice, removal to Undo; old Ollama versions flagged.
- Cleaner: "Show files..." lists what an item works on. Undo: Find.
- AI code editors' caches (Cursor, Windsurf, Trae, Kiro).
- Security: 40 parsers fuzzed on every build; crafted browser-database
  logs refused (SQLite CVE-2026-119375); releases carry signed build
  provenance. Check a download:
    gh attestation verify Elixar.zip --repo ed5747970/Elixar

NEW IN 1.2.78
- Safety round for 1.2.77's new items: browser databases and the
  cookie keep-list swap files all-or-nothing (a journal still in use
  means nothing changes), need free room first, refuse special tables,
  and keep SQLite's scratch work in memory. Undo removes a newer
  journal when it puts an original back.
- Unpacked driver installers: asks to close a running installer first.

NEW IN 1.2.77
- Cleaner: Browser databases, packed tighter (Chrome, Edge, Brave,
  Firefox). History, icons and autofill take less space and open
  faster. Nothing in them is removed; passwords and cookies are never
  opened; the old files go to Undo.
- Cleaner: unpacked driver installers (C:\NVIDIA, C:\AMD), Adobe media
  cache, iPhone and iPad update files, Java cache.
- Clipboard item also clears Windows' clipboard history (Win+V);
  pinned items stay.

NEW IN 1.2.76
- Security: huge crafted texts from other programs (an app's name or
  uninstall command, a phone's app list, a company PC's error report)
  can't freeze Elixar or the Cure Server any more.
- Cure Server: many slow network senders can't stall it; it answers
  "busy" at once, and Windows' waits are short.
- Games: a Steam file naming a folder outside its library is ignored.

NEW IN 1.2.75
- Security: checked against the December 2026 Windows Installer and
  .NET Framework fixes, and the link tricks found in other cleaners
  this year. A file with a second name (hard link) is never given new
  attributes as administrator. Installer test copies hide the
  enrollment token in installer logs, as the released one does.

NEW IN 1.2.74
- Security: checked against the holes made public in December 2026.
  A narrow timing trick is closed: a folder swapped for a link in the
  split second after Elixar checked it is always caught, so a delete,
  shred or OneDrive "online-only" can never land on a Windows file or
  another account's file. OneDrive "online-only" and the shredder now
  change files through the same checked handle as every delete.

NEW IN 1.2.73
- Two languages: English and Hebrew. Arabic, Russian and Spanish are no
  longer offered; a PC set to one of them shows English.
- Faster scan (items are measured several at once) and new things to
  clean: AMD and Intel shader caches, other apps built on Chromium,
  browsers' website storage, more developer caches, game launchers, and
  old installers in Downloads (to Undo first).
- Security: every delete Elixar does as administrator goes by a checked
  handle, never through a link put in place (checked against the
  BleachBit and CCleaner attacks of 2026); names with hidden right-to-left
  letters are shown as [?]; a crafted startup or menu entry can't hide
  the others; the scheduled clean's log and the sites you stay signed in
  to are readable by administrators only.
- The full list is in the User Guide's version history (1.2.66 to 1.2.91).

NEW IN 1.2.65
- PC health: Ignore now sticks for an app whose name has a symbol in it
  (like Notepad++).
- A window you move half onto another monitor stays where you put it;
  only a title bar you can't reach is brought back on the screen.
- Cure Server: wrong enrollment tokens are counted per IPv6 network (/64),
  not per single address.

NEW IN 1.2.64
- The top bar works from the keyboard: Tab reaches it, the arrows and
  Enter open a page, Ctrl+Tab and Ctrl+1...9 switch pages. Screen readers
  read it as tabs.
- Arabic, Russian and Spanish now cover every page's title and button,
  PC health and Check & fix.
- Every build is checked on a Windows PC in the cloud: Elixar, Cure Agent
  and Cure Server connect only to the PC itself (and Cure Agent to your
  Cure Server), recorded with Windows' own firewall audit.

NEW IN 1.2.63
- Every Elixar window fits the screen it is on, so a long page (Settings)
  can always be scrolled to the end, and the mouse wheel scrolls the page
  under the pointer (also right after clicking a tab).
- Nothing is cut off in a small window: the tab bar shows icons and then a
  "More" menu instead of drawing tabs on top of each other; the Cleaner's
  buttons, Windows tweaks, Secure wipe, Automation, Domain PCs and the
  setup windows show all their parts or scroll to them.
- Fixed: an email that failed right after one was sent was sometimes not
  shown as failed in Settings.

NEW IN 1.2.62
- PC health: one score (0-100) on the Dashboard for Security, Stability,
  Speed, Space, Drives and your Safety net, from what Windows already
  records. Checking only reads; nothing is sent anywhere.
  - Security: Defender (or your antivirus), firewall, Windows Update
    stuck or failing, apps with updates, Secure Boot, TPM, UAC, BitLocker.
  - Stability: blue screens (stop code in plain words), sudden power-offs
    and apps that keep crashing, in the last 30 days.
  - Speed: startup time and what slows it, memory, power plan.
  - Safety net: restore point age, File History or OneDrive backup.
  - Battery wear on laptops (a battery AND a portable case; a desktop's
    UPS doesn't count).
  Every fix is a button: Elixar's own tools, Windows' own settings page,
  or one logged step after asking (update apps, make a restore point, use
  the Balanced power plan). The weekly summary email shows the score.
- Security review (backdoor and compromise assessment, audit-reports/):
  Check & fix follows the company policy for app updates and startup
  changes; Secure wipe can be turned off by policy (off on company PCs);
  shredding renames through a checked handle; Cure Server limits wrong
  enrollment tokens per address and marks a PC name enrolled twice; the
  MSI keeps the enrollment token out of installer logs; Cure reports never
  carry paths; a non-MSI uninstall also removes the Cure services; winget
  isn't asked when the policy blocks app updates; the release pipeline
  signs updates on a machine where only Elixar's own files run.

NEW IN 1.2.61
- Growing fast: once a day Elixar finds the folders on C: that grow fast
  (1 GB a week, or doubling) and studies each: who writes there, what kind
  of files, whether old ones are ever removed. A notification tells you,
  and the Dashboard's Watch tile shows them.
  - An app's logs, caches and crash dumps: "Keep it in check" deletes the
    old ones daily - only after you allow it, only those kinds of files
    (never programs, documents, pictures, videos or archives), the first
    two times to Undo.
  - Your files and Windows' folders: never deleted; the right step shown.
  - Looks unusual (no owner and new unsigned programs, a hidden random-
    named folder, or many files turned into an unknown type - how
    ransomware looks): scan with Microsoft Defender; never deleted.

NEW IN 1.2.60  (Elixar for Business)
- Email alerts to IT: on the Cure Server PC, Domain PCs > Email alerts
  checks every PC's report each hour and emails you when a disk is failing,
  C: is almost full or a PC stopped reporting (getting full and disk worn
  can be turned on too). One email lists every new problem, with what to do
  on each PC; a problem that stays is reminded once a week, and you can be
  told when it's fixed. It uses the email account connected in Settings and
  only when the policy allows email. Reports only.

NEW IN 1.2.59
- Check & fix (Dashboard): one button checks what fills and slows the PC -
  Safe items to clean, startup programs you can open yourself (game
  launchers, chat, music), app updates, the Recycle Bin (never ticked for
  you), disk health and a waiting restart. Only safe fixes are ticked; a
  restore point is made first; every change is in Logs.
- Repair Windows (Tools): Windows' own DISM and SFC, one after the other,
  with progress and the result in plain words.
- Secure wipe (Tools): wipe a drive's free space (once, or 3 times) so
  deleted files can't be recovered - the wipe files delete themselves, even
  if it's stopped - and shred files you pick. On an SSD it runs TRIM
  instead, and says why. Windows', apps' and Elixar's files are refused.
- Release: code signing through SSL.com eSigner (see ANTIVIRUS.md); every
  signature is checked before a release goes out.

NEW IN 1.2.58  (fewer antivirus false alarms)
- PowerShell is started with its script as plain, readable text: no encoded
  command and no execution-policy bypass (the way malware hides what it runs).
- The golden-image cleanup (Sysprep) clears event logs and restore points
  through Windows' own interfaces instead of the command lines ransomware uses.
- A self-test checks that Elixar's program has none of those command lines.
- If your antivirus still blocks Elixar: see ANTIVIRUS.md in the source, or
  User Guide > Troubleshooting.

NEW IN 1.2.57  (Elixar for Business: Cure)
- Cure is now tested end to end on a real Windows PC with every change: the
  MSI, Cure Server, a Cure Agent set up the Group Policy way, a real report,
  the Cure Console, what must be refused, and an uninstall that leaves nothing.
- Fixed: Cure Agent and Cure Server wouldn't install. Elixar didn't recognise
  Windows' own installer account (TrustedInstaller), so Program Files looked
  unprotected to it. (It was stricter than needed, never looser.)
- Fixed: msiexec ... CUREAGENT=1 (Intune, Group Policy, SCCM) didn't make the
  Cure Agent service.
- Fixed: Cure Server didn't pick up the certificate Windows made for it.
- A Cure Agent waiting for its Group Policy settings looks again every
  5 minutes (it could wait up to an hour).
- CureServer.exe --remove-pc now says what it does: a PC still running Cure
  Agent joins again unless you make a new token (--new-token).

NEW IN 1.2.56
- Elixar is now two apps: Elixar for Private and Elixar for Business.
- Domain PCs (Business): this PC is the Cure Server. Every PC's Cure Agent
  sends its status here - free space, what fills C:, what can be removed (all
  accounts), biggest apps, disks, startup programs - and the Domain PCs tab
  lists them all, the ones at risk first. Pick a PC by name to see why it's at
  risk and what to clean there (with how much each step frees). Reports only:
  nothing is started on another PC. Set-up: User Guide > Domain PCs and Cure.
- Build: the GitHub job's token is no longer kept in the checked-out code.
- Fixed: on some PCs the "Elixar" event log (1.2.55) could stay readable by
  every signed-in user. Elixar now sets its access reliably, checks it exactly,
  and writes nothing there until it's right (an existing log is corrected).

NEW IN 1.2.55  (for companies)
- Company PCs: Email is now off too (with Phone and Sysprep); IT can allow it
  with email = allow. An account connected before sends nothing and can still
  be disconnected.
- Fixed: the weekly clean's email report was still sent when the policy had
  turned email off. Now every email, mailbox check and sign-in check stops
  when email is off.
- Group Policy / Intune template: Policy manager > Export for IT > "Group
  Policy and Intune template (*.admx)", or Elixar.exe --admx <folder>. The zip
  has it ready in PolicyDefinitions (English and Hebrew).
- Every change also goes to Event Viewer > Applications and Services Logs >
  Elixar (administrators and Event Log Readers only), so security tools can
  collect it. Policy manager can turn it off.
- License: free for personal and noncommercial use (PolyForm Noncommercial
  1.0.0, see LICENSE); business use or selling needs a license from Elisar.

NEW IN 1.2.54  (company PCs)
- On a PC joined to a company (Active Directory domain or Microsoft Entra ID)
  the Phone tab and Tools > Sysprep are greyed out and locked, so they can't
  affect the company. A home PC with only a work account added is not affected.
- IT can still allow them on chosen PCs: HKLM\SOFTWARE\Policies\Elixar,
  phone = allow / sysprep = allow.

NEW IN 1.2.53  (security audit: backdoor and compromise review)
- No backdoor, hidden account, remote access or telemetry was found; the full
  report is in audit-reports/BACKDOOR_AND_COMPROMISE_ASSESSMENT.md (source).
- Elixar's logs (what it changed and cleaned, with file paths) moved to
  C:\ProgramData\Elixar\logs, readable by administrators only.
- Policy manager: "Check for Elixar updates" can be turned off (IT presets do),
  so Elixar makes no connection of its own.
- App updates come only from Microsoft's winget or Store source.
- The Android tools' background server is stopped when Elixar closes (when
  Elixar started it).
- Uninstall asks whether to delete the Undo backups and logs too; IT:
  Elixar.exe --uninstall --quiet --purge.
- Disconnecting a Microsoft account shows where to remove Elixar's permission
  at Microsoft too.
- Build: pinned GitHub Actions, read-only test build, a "release" environment
  that can require your approval before the signing key is used.

NEW IN 1.2.52
- First release built and fully self-tested on a real Windows PC (GitHub).
- Fixed: while a duplicate goes to the Recycle Bin, the folders above it are
  now really held, so none can be swapped for a link meanwhile.
- Fixed: photos and videos copied from an iPhone keep their real names when
  Windows hides file extensions (the default).
- Fixed: a Sysprep answer file with a language Windows doesn't have is
  refused (Windows 10 and later accept any well-formed name like "xx-YY").
- Updates: releases are signed with Elisar's key; Elixar installs an update
  only when its signature matches.

NEW IN 1.2.51
- Space map has a new look: a circle. The folder you are in is in the
  middle, the folders in it are the first ring (each slice as wide as the
  space it takes) and the next two levels are the outer rings, in the
  warning-sign colours. "Biggest here" beside it lists the largest with a
  bar each. Double-click a slice to go in, click the middle to go back.

NEW IN 1.2.50
- Tools > Space map: the whole drive as boxes as big as the space they
  take, coloured by warning sign. Double-click to go inside; "Is this safe
  to delete?", Open in Explorer and Move to Undo (never Critical folders).
- "Is this safe to delete?": right-click a Dashboard location, a large file
  or a folder in Explore for a plain answer (never / only with the right
  tool / your decision / yes), what it is and the right way to remove it.
  Web search sends only the folder's name, never the path.
- Tools > Windows tweaks: switch off ads and suggested apps, tips, Bing in
  Start's search, Copilot, extra diagnostic data and background Store
  apps. Every value goes into Logs with its old value (undo from there);
  Policy manager can fix each tweak on or off.
- Apps > Updates: newer versions through Windows' winget, quietly, logged.
- Uninstall + leftovers in one step: after an app's uninstaller finishes,
  Elixar finds the folders it left behind and asks before moving them to
  Undo.
- Tools > Startup: "Slows startup by" from Windows' own measurements, and
  how long the last startups took.
- Dashboard: how much Elixar has freed on this PC in all.
- Languages: Arabic, Russian and Spanish for the main screens.
- For IT: a command line (Elixar.exe --help), an MSI (Elixar-1.2.50.msi,
  msiexec /i ... /qn) and Policy manager > Fleet report (each PC writes a
  small status file with --report into a shared folder).
- Sponsor button in Settings (shows once Elixar is published on GitHub).
- Fixed: uninstalling Elixar now also removes the policy cleaning schedule.

NEW IN 1.2.41
- Policy manager > Folders: the Dashboard's folders by their warning sign
  (Critical, Caution, Review, Safe). Critical folders are never deleted;
  the others get the rule of the item that cleans them (same choices,
  same rule on both pages). Downloads can move files older than 7-90
  days to Undo by itself; the Recycle Bin can empty only old items.
- Policy manager > Cleaning items: for every item in the Cleaner, by its
  warning sign, choose Ask me, Clean it by itself (every day / week / month
  at the time you pick) or Never touch it, and keep files newer than
  1-90 days. Items cleaned by the policy are listed in Logs.
- Schedules moved to Policy manager: the time of every action Elixar runs
  by itself (low-space check, weekly clean, daily tidy, email reports and
  the weekly summary day) is set there, and Task Scheduler follows when
  you save. Your existing times move over once, unchanged.
- Security review: files you save from a Save box (reports, logs, policy,
  answer files, image passport, capture kit) are always written the safe
  way, never through a link another program planted; schedule files are
  read without outside references; a damaged browser password database is
  refused. Fixed: "only files older than" now also keeps a new full crash
  dump, and turning on "Clean it by itself" now always creates its
  schedule.

NEW IN 1.2.40
- Policy manager (next to Logs): the rules for what Elixar may change on
  this PC. Default = Elixar's own rules (works exactly as before); Custom =
  your copy, kept when you switch back. Presets (Careful, Deep clean,
  Golden image, Locked down), cleaning level, restore points, Undo days,
  which tools are allowed, required PIN. Export / import a policy file,
  or export a .reg for IT (HKLM\SOFTWARE\Policies\Elixar via Group Policy /
  Intune): those rules are locked as "Set by your organization".
- Logs (next to Settings): every change Elixar makes to this PC, newest
  first, grouped by day, each under its own section on the left (Cleaner,
  Duplicates, Smart scan, Startup, Phone, Sysprep... plus "Can be undone"
  and "Deleted"), each in plain words ("Startup: turned off
  Spotify") with how to undo it. Registry values show before and after
  (startup switches read On / Off); also files moved to Undo, folders
  moved, each cleaned item, Windows commands that change something, apps
  (also on the phone), security, PIN, email and settings. Search, filter,
  save as .csv or .txt. "Undo this change..." puts a registry value back
  exactly as it was. "Open the log file" opens changes.txt, the same log
  in plain words, in Notepad. Passwords are never written there.

NEW IN 1.2.31
- Dashboard > Watch: the folders that always grow or grow fast, how much a
  month, what to do, and how often to look at them (every week, 2 weeks or
  month). "I checked it" keeps a folder quiet until its next look is due.
  The weekly email and the report list them too. Sizes only, never names.
- Windows' update leftovers ($GetCurrent, $WinREAgent) are now ticked by
  themselves when no update or upgrade is running and nothing waits for a
  restart, and the weekly clean removes them too (to Undo first). Their
  protected parts are moved with Windows' backup rights (no permissions are
  changed), and anything that can't be removed is reported instead of
  being skipped silently. Windows.old says plainly if Windows kept it.
- Email: Gmail can connect with an app password (Settings > Email account >
  Gmail > "Use a Gmail app password instead"), for copies without Google's
  sign-in built in. Needs 2-Step Verification on the Google account.
- Optional lock: Settings > Security and protection > "Secure your data
  with a PIN or password" (also offered the first time Elixar opens).
  Choose a 4, 6 or 8 digit PIN, or a password (8-64 characters). Asked
  whenever Elixar opens or comes back from the tray. Kept only as a slow
  salted hash; wrong tries make you wait longer each time; a recovery code
  (shown once) removes a forgotten one. Scheduled cleans and emails keep
  running. It stops other people using this PC; it doesn't encrypt files.
- Dark mode: switched-off options (check boxes, lists, labels, buttons)
  are written in near white instead of Windows' dark grey, so they stay
  easy to read.
- Fixed: in dark mode a list group title (e.g. "Caution - leftovers") could
  be drawn over a row instead of above the group.
- After the first scan Elixar invites you once to connect your email
  (weekly summary, low-space alerts, clean reports). "Not now" asks again
  after 14 days, 3 times at most; "Don't ask again" never asks. Elixar works
  fully without email, and nothing connects unless you choose to.
- New slogan: "The cure for a cluttered PC".
- Dashboard header tidied: drives and tools on one line, the status line
  never wraps, Overview | Details next to it. The Auto-delete switch no
  longer covers the tile's title.
- Golden image: Tools > Sysprep now also checks what would be copied to
  every PC:
  saved passwords (automatic sign-in, Wi-Fi, Credential Manager, browsers),
  old answer files Windows would use instead of yours, SSH keys and cloud
  sign-ins, and Elixar's own email sign-in. It only checks whether they are
  there; it never reads them. Several can be removed from here (asked first).
- Programs that give each PC its own ID (management, security and remote
  agents such as SCCM, CrowdStrike, TeamViewer) are listed with the vendor's
  golden-image step; Entra ID join and Intune enrollment are flagged.
- Virtual machine: a reminder to take a checkpoint. Restart into Audit mode.
  Copy your Start layout and default apps to every new account.
- Image cleanup: Windows Update leftovers, caches, logs, a final component
  cleanup (DISM /ResetBase), hibernation file and restore points (last).
- Image passport: an HTML report of what is in the image (no passwords).
- Capture kit: DISM scripts for Windows PE to capture and split the image.

NEW IN 1.2.30
- Tools > Sysprep > "Answer file...": full support for the Sysprep answer
  file (unattend.xml). Set the computer name, owner, product key, time zone,
  languages and keyboards, which setup screens to skip, a local admin
  account, CopyProfile, keeping drivers and first sign-in commands.
- Built-in Administrator: Sysprep turns it off. Tick "Turn on the built-in
  Administrator after setup" and give it a password; it is turned on at the
  first sign-in (found by its ID, so any Windows language works). It can't
  be turned on without a password or with the answer file left on the PC.
- Check reads the file the way Windows Setup does and finds wrong names,
  keys, languages, passes and processor types before Sysprep runs.
- Save to Sysprep's folder, Save as, Load an existing file, or run Sysprep
  with it (the command is shown and asked first; /mode:vm for VMs).
- The password is only encoded in the file, so "Delete the answer file
  after setup" is on by default.

NEW IN 1.2.29
- Tools > Sysprep: gets the PC ready for Sysprep before you capture an image.
  Checks BitLocker, Store apps installed for one account only, an upgraded
  Windows, Sysprep's state from earlier runs, a pending restart, Store
  updates, other accounts, domain and free space, and reads Sysprep's log.
  Each problem comes with Microsoft's fix (asked first, restore point made).
  "Open Sysprep..." opens Windows' Sysprep; you choose its options there.

NEW IN 1.2.28 (security check)
- Undo never fills a drive: files you remove stay on their own drive when it
  is nearly full (a move there needs no room), files from C: go to your
  second drive, and if no drive has room nothing is moved and Elixar says so.
- Old copies of Elixar.exe left in Program Files after an update are removed.

NEW IN 1.2.27
- New version numbers: 1.2.27 is the release after 2.2.7. Elixar knows it is
  newer than every earlier version.
- Start the new version once: if an older Elixar is installed on this PC, it
  offers to update that copy in place. Nothing is uninstalled, so your
  settings, schedules and email sign-in stay as they are.
- Every question and message appears in Elixar's own look instead of the
  grey Windows box: light or dark, right to left in Hebrew, lists in a card
  with sizes on the right, a red button when something is deleted, and the
  safe choice on Enter/Esc. Ctrl+C still copies the text.

NEW IN 2.2.6
- Dark theme: no light lines left around lists, at the end of list headers
  or under group titles (like "3 similar photos").

NEW IN 2.2.5
- Dashboard: the Auto-delete tile has an on/off switch. On: every day old
  Recycle Bin items (30+ days by default) and expired Undo items are deleted,
  and the Safe clean runs when C: is low. Elixar asks once before turning it
  on. The details stay in Automation.
- Dark theme: no white frames; list headers, tabs, boxes, drop-downs and
  disabled buttons are dark; coloured text is easier to read.

NEW IN 2.2.4
- Files you remove yourself (Smart scan, Duplicates) go to Elixar's Undo
  instead of the Recycle Bin, kept 7, 30 or 90 days (your choice, 30 by
  default). Tools > Undo puts them back, also files from USB drives.
- Automation > Recycle Bin and Undo (the daily tidy):
  * empties only what has been in your Recycle Bin for more than 14, 30, 60
    or 90 days (recent deletions stay), on every internal drive
  * deletes Undo items whose time is up
  * optional: runs the Safe clean right away when C: is under your limit
  * "Empty old Recycle Bin items now..." does it at once
  Click Save in Automation once to start it.

NEW IN 2.2.3 (security)
- Uninstallers start through cmd.exe /d: an "AutoRun" command any program can
  set for your account no longer runs with administrator rights.
- Elixar refuses to start if an Elixar.exe.config, .local or .manifest was put
  next to it (Windows or .NET would obey them). Elixar.exe now has a manifest.
- .NET "profiler" settings for your account (COR_PROFILER and similar) are
  found before Elixar asks for administrator rights, and you can remove them.
- As administrator, programs Elixar starts get Windows' own Program Files,
  Path and ComSpec, even if they were changed for your account.
- Docker's prune runs with your normal rights.
- Update downloads have a size limit (the signature check is unchanged).

NEW IN 2.2.2
- OneDrive tab: appears only when OneDrive is signed in on this PC with your
  account email (Elixar connects to nothing; it reads OneDrive's settings).
  Lists files you haven't opened for 1-12 months and makes the ones you pick
  online-only, like OneDrive's own "Free up space": nothing is deleted, they
  stay in OneDrive and File Explorer. "Always keep on this device" files are
  left alone. The Dashboard suggests it when 1 GB or more could be freed.
- Smart scan: similar photos (resized, edited, burst shots), empty folders,
  and "Compress selected (keep them)" for files you rarely open.
- Tools > Leftovers: folders of apps you removed (AppData, ProgramData), 3
  months untouched. Nothing ticked; what you pick goes to Undo for 7 days.
- Dashboard: what grew this week. Footer: Export report (print to PDF).
- Settings: minimize Elixar to the icon next to the clock (shows C: free).
- A monthly reminder to Smart scan your other drives.
- Security: OneDrive files are checked by OneDrive's own cloud mark; empty
  folders are removed one at a time only if still empty; hard-linked files
  are never compressed; huge pictures are skipped; report text is web-safe.

NEW IN 2.2.1
- Your other drives (D:, E:, USB): pick one on the Dashboard.
  * Smart scan: reads the drive once and finds duplicate files (you choose
    which copy stays: oldest, newest or shortest path) and big files not used
    for 6 months, a year or 2 years. Nothing is ticked for you; what you pick
    goes to the Recycle Bin. Windows, apps, games and AppData are never listed.
  * Clean D:: its Recycle Bin, disk-check leftovers (found.000), Steam shader
    cache and unfinished downloads. Nothing ticked; never in the weekly clean.
  * Elixar tells a data drive (no Windows on it) from one with its own Windows.
- Duplicates (Tools): "Add a whole drive..." searches any drive, or all.
- Low-space alerts cover C: and every internal drive.
- A USB stick has no Recycle Bin: Elixar warns before deleting there.

NEW IN 2.2
- Dashboard: shows which disk each drive is on and this PC's name, for
  example "Disk 0 of ELISAR-PC" (the number Windows' Disk Management uses).
- Tabs along the top with Settings on the right.
- Security: 11 fixes so programs with normal rights can't use Elixar's
  administrator rights (schedules start through a protected launcher;
  Program Files, Temp and AppData are taken from Windows' own records;
  links open without admin rights; PowerShell and DLLs only from Windows;
  TLS 1.2+ only; email moves check the mailbox first). See the user guide.
- After updating: open Elixar once (as usual). It moves your weekly clean and
  email schedules to the protected launcher by itself.

NEW IN 2.1
- New Dashboard: a ring shows how full C: is, with one plain sentence and a
  "Free ... safely" button (safe caches and temp files only; it asks first).
  Six tiles: Disk health, Space trend, Last clean, Automation, Email reports,
  Undo. Plus quick wins, other drives and recent activity.
- Drive switcher: C:, any other drive (how full it is, its biggest folders
  and largest files) or All drives side by side. Overview / Details for C:.
- Security: 14 fixes from a full review (uninstallers in folders other
  programs can change, exact publisher check, duplicates, email servers,
  email addresses kept out of the shared log...). See the user guide.

NEW IN 2.0
- Email account (Settings): connect Gmail or Outlook/Hotmail with their own
  safe sign-in (no password, send-only), or any other email (Yahoo, iCloud,
  AOL, GMX, Zoho...) with an app password over secure connections.
- Email reports: weekly auto-clean report, alerts (C: almost full, a drive
  that may fail) and a weekly summary with a free-space chart. They never
  contain links or file names. Settings shows how the last email went.
- Email cleaning (Email tab, optional): finds spam, old ads, notifications,
  newsletters and large old emails and moves the ones you pick to the trash
  (restorable). OFF until you turn it on in Settings; Elixar asks you first.
  Starred, flagged and Important emails are never touched, and Elixar only
  looks at senders, dates and sizes, never at what your emails say.

NEW IN 1.9.1
- The blue "Windows protected your PC" box: click More info > Run anyway once,
  then Settings > "Install Elixar on this PC" and start Elixar from the Start
  menu. The installed copy has no "downloaded" mark, so the box stops.
- Security: 7 fixes against other programs tricking Elixar's administrator
  rights (swapped files, links, fake tools, Temp files). See the user guide.

NEW IN 1.9
- Disk health (Tools, and a button on the Dashboard): reads your drives' own
  health, wear, temperature and error data and warns before a drive fails.
  Read only: nothing is written to the drives, nothing is downloaded or sent.
  The daily low-space check also warns you if a drive's health gets worse.
- Settings tab: switch between English and Hebrew, and light, dark or
  "follow Windows", then click "Apply and restart Elixar".
- Security: Windows tools (PowerShell, cmd, schtasks...) are always started
  from the Windows folder by full path, never a same-named file next to Elixar.

NEW IN 1.8
- Free space for me (Cleaner): type how many GB you want back; Elixar ticks the safest items.
- Windows.old (Cleaner, Caution) and the hibernation file (Tools > System space).
- Move off C: (Tools): move Downloads, Videos, Documents... to another drive, safely.
- More caches: Telegram, WhatsApp, Zoom, Firefox/Brave/Opera/Vivaldi, Docker.
- Space trend and Folder map (Dashboard).
- Settings (footer): Hebrew or English, light or dark, Install Elixar on this PC,
  Check for updates (works once Elixar is published on GitHub; see source\README.md).

USER GUIDE
Open UserGuide.html in this folder, or in Elixar press F1 (or click
"User guide" in the footer > Open / Save a copy). It works offline and
your browser can print it or save it as PDF (Ctrl+P).

CHECK YOUR DOWNLOAD (optional)
Elixar is not signed with a paid certificate, so compare its fingerprint:
open a Command Prompt in this folder and type
   certutil -hashfile Elixar.exe SHA256
The result must match SHA256.txt. In the program, the footer link
"Verify this copy" shows the same fingerprint.

FIRST: RUN THE SAFE SELF-TEST
1. Unzip this folder anywhere (for example to your Desktop).
2. Double-click "Run self-test (safe).bat".
   If Windows says "Windows protected your PC": click More info > Run anyway.
   (Install Elixar from its Settings tab afterwards and the box stops.)
   - It only creates and deletes files inside its own test folder in Temp.
   - Your real cleanup items are only measured; nothing of yours is deleted.
   - The program window opens with cleaning switched off, measures, and closes.
3. A message says "All tests passed" or how many failed.
   The details are in selftest-report.txt in this folder.

THEN: CLEAN
1. Double-click "Elixar.exe" and click Yes on the Windows prompt.
2. Click a row to read what it removes. Tick what you want, click "Clean selected".
   You see the full list and the estimated space before anything is deleted.
- Green "Safe" items are ticked by default. Orange "Caution" items are never
  ticked for you: read their note first.
- If Stremio, Chrome or Edge is open, it asks before closing them.
- A restore point is created first (you can untick that).

DASHBOARD TAB (opens first)
- Drive bar: drive C: split into Critical, Caution, Review, Safe, other and free.
- Four cards: how many GB are in each level and what to do about it.
- "Everything on C:": every known location, grouped from Critical to Safe,
  biggest first, with its share of used space and what to do.
  Folders inside other listed folders are never counted twice.
- "Find largest files": scans the whole drive (2-5 minutes, read-only) and
  lists files over 50 MB from Critical to Safe. Double-click one to show it
  in its folder. Nothing is deleted from the Dashboard.
- F5 or "Refresh" measures again. It also refreshes after every clean.
- Double-click a folder row, or click "Explore C:\", to see what is inside it,
  biggest first. Double-click again to go deeper, Backspace to go up.
  This also shows what "Other used" is made of. Read-only.

APPS TAB - PROGRAMS
- Every installed program with its size on disk and when it was last used
  (estimated from Windows' own records). Orange = no use found in 90 days.
- Click a column to sort. "Uninstall..." runs the app's own uninstaller,
  the same one Windows uses. "Open folder" shows where it lives.
- This is the safe way to shrink the Critical part of C:.

APPS TAB - BUILT-IN AND STORE APPS (Copilot, Xbox, News, Solitaire...)
- Optional (green): safe to remove, e.g. Copilot, News, Weather, Tips,
  Solitaire, Clipchamp, Candy Crush.
- Your decision (blue): removable, the note says what you lose, e.g. the
  Xbox app (Game Pass), Game Bar (Win+G recording), Xbox sign-in (some games).
- Keep (gray, locked): the Microsoft Store, Windows Security, picture and
  video codecs, language packs, driver panels and parts of Windows.
  These can never be ticked.
- Nothing is ticked for you. A restore point is made first.
- Removed apps can be reinstalled from the Microsoft Store anytime.

REMOVING APPS FROM OTHER TABS
- Dashboard and Cleaner: "Remove apps..." jumps to the list above.
- Largest files: right-click a file > "Uninstall <app>..." when the file
  belongs to an installed app.
- Folder drill-down: "Uninstall <app>..." when the folder you are in, or the
  one you selected, belongs to an installed app.

TOOLS TAB
- Drivers: shows this PC's hardware (CPU, graphics, motherboard, disks,
  network) and finds drivers it doesn't need:
    Old versions: Windows keeps every driver version you ever installed
      (often old NVIDIA drivers, 1 GB+ each). The newest is kept.
    Not for this Windows: built for another kind of Windows (32-bit/ARM).
    No hardware in this PC uses these: leftovers from devices you no longer
      have (pre-2015 ones are marked "made for Windows 7/8").
    Not plugged in now: devices like a phone or controller. Never ticked
      for you - your decision.
  Never offered: drivers a device uses, drivers Windows needs to start,
  printer and extension drivers. Each one is backed up to Undo, then
  removed with Windows' own pnputil.
- Startup: everything that starts with Windows, checked for who signed it
  and where it runs from. "Needs a look" = hidden scripts, programs in
  temp or download folders, broken or missing signatures. Turn entries off
  or on (the same switch as Task Manager), remove leftovers whose program
  is gone (kept in Undo), or scan any of them with Microsoft Defender.
  Not signed does not mean harmful: many small tools are not signed.
- System space:
    WinSxS: see what DISM can really clean, then clean it.
    Reserved storage: turn off to free ~7 GB (turn on again before big updates).
    Restore points: see how much space they use and set a limit.
    Compact OS: Windows compresses its own files (~2 GB), reversible.
    WSL and Docker disks: shrink virtual disks that only ever grow.
- Duplicates: finds files with exactly the same content in your own folders
  (Documents, Pictures, Videos, Music, Desktop, Downloads, or folders you add).
  Windows, apps and AppData are never searched. Extra copies go to the
  Recycle Bin, and at least one copy of each file is always kept.
- Undo: Caution items (like $GetCurrent, $WinREAgent, Adobe and NVIDIA update
  files) and removed drivers are kept here for 7 days, on your D: drive when
  there is one, so C: space is freed right away. Restore puts them back
  exactly where they were. After 7 days they are deleted for good.

NEW IN THE CLEANER TAB (none ticked by default, none in the weekly clean)
- Discord, Microsoft Teams, Spotify, Epic Games Launcher, EA app and Steam caches
- VS Code cache, old VS Code extension versions, old Claude Code versions
- Developer caches (npm, pip, yarn, NuGet, Gradle, Go) and NuGet packages
- NVIDIA app update downloads (kept in Undo for 7 days)
If an app is open, Elixar asks before closing it.

PRIVACY (Cleaner tab, never ticked for you, never in the weekly clean)
- Browsing history and cookies for Chrome, Edge and Brave; Firefox cookies.
  Saved passwords, bookmarks and logins are never touched.
- Recent files and jump lists, typed history (Win+R, Explorer address and
  search bars, Open/Save windows), the clipboard and the DNS cache.

PHONE TAB
- Android (Samsung, Xiaomi, Pixel...): plug in with a USB cable after turning
  on "USB debugging" (the tab shows how). Elixar uses Google's free Android
  tools; the button downloads them and checks Google's signature.
    Clean: cache of every app, gallery thumbnails, WhatsApp statuses (safe);
      deleted photos in the trash, WhatsApp sent media, Telegram downloads,
      old .apk files (your decision - copied to this PC first).
    Apps: pre-installed extras you can remove for your account only (can be
      put back), your own apps by size and last use.
    Big files: move big videos and files to this PC (copied, checked, then
      deleted from the phone).
- iPhone: install "Apple Devices" from the Microsoft Store, plug in, unlock
  and tap Trust. Elixar shows storage and moves big photos and videos to
  this PC. Apple doesn't let a PC clean apps, so the Clean tab lists what to
  clean on the iPhone itself.
- Copies go to "Phone backup" on your second drive (or Pictures).

SECURITY (new in 1.7)
- Schedules run a protected copy in C:\Program Files\Elixar that only
  administrators can change. Open the Automation tab and click Save once
  after updating, so existing schedules use it.
- The Undo folder is locked to administrators; anything another program
  puts there is ignored, and Restore never writes into Windows' folders.
- Every file is checked for its real location just before it is deleted,
  so a link planted in a temp folder can't redirect Elixar. Windows'
  own folders, drive roots and your main folders are never deleted.
- Uninstallers of apps installed for your account only run with your
  normal rights, not as administrator.
- Logs and the last scan are kept in C:\ProgramData\Elixar.

AUTOMATION TAB
- Low-space alert: a Windows notification when C: drops under the limit you
  choose (default 15%), checked daily and a few minutes after you sign in.
- Weekly auto-clean: cleans only the default Safe items on the day and time
  you choose. Never Caution items, Recycle Bin, browser caches or DISM.
  Open apps are skipped, never closed. A notification shows what was freed.
- Click Save to turn them on or off. They run through Windows Task Scheduler
  even when the program is closed, from the protected copy in Program Files.

RESCAN (Cleaner tab)
- Click "Rescan (F5)" or press F5 any time to measure again.
- The "Change" column shows how much each item grew (orange) or shrank
  (green) since the previous scan, and the line under the free space shows
  when that scan was and how much free space changed.
- The last scan is remembered (C:\ProgramData\Elixar\last-scan.txt), so tomorrow's scan is
  compared with today's. After cleaning, the automatic rescan shows what
  each item freed.

WHAT IT NEVER TOUCHES
Windows system files, Program Files, the Windows\Installer folder,
your documents, pictures, downloads or any other personal files.

DASHBOARD
"Save scan for dashboard" reads drive C: (nothing is deleted) and saves
c-drive-scan.json to your Desktop for the "Elixar Drive Map" dashboard.

FILES
Elixar.exe         the program (uses .NET Framework 4, built into Windows 10/11)
Run self-test (safe).bat    the safe self-test
UserGuide.html              the full user guide (also built into Elixar: F1)
SHA256.txt                  the fingerprint of Elixar.exe, to check your download
C:\ProgramData\Elixar\      cleaner-log.txt (what was cleaned), last-scan.txt,
                            auto-clean-history.txt (weekly clean results)
C:\Program Files\Elixar\    protected copy used by the schedules
selftest-report.txt         created by the self-test
source\                     the program's source code

UPDATING FROM "C DRIVE CLEANER"
- Elixar is the same program with a new name. Delete the old
  "C Drive Cleaner" folder after you have extracted Elixar.
- If you had the low-space alert or weekly clean switched on, open the
  Automation tab once and click Save. Elixar moves those schedules to its
  own name and removes the old ones.
