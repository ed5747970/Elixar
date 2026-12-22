# Elixar

The cure for a cluttered PC. Made by Elisar.

Elixar shows what fills drive C:, from Critical to Safe, and removes only what you choose: caches, temp files,
old drivers, Windows.old, apps you don't use, phone clutter and more, with Undo for anything risky.
Every change it makes (registry values with before and after, files, commands, apps, settings) is listed in
the Logs tab, where a registry change can be undone with one click.
The full user guide is in `guide/UserGuide.html` (also built into the app: press F1).

## Download and run

**[⬇ Download Elixar (installer)](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar.msi)** · [portable zip](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar.zip) · [all files and release notes](https://github.com/ed5747970/Elixar/releases/latest)

These links always give the newest version. For Windows 10 and 11 (64-bit).

1. Download **Elixar.msi** and double-click it. (Or unzip **Elixar.zip** and run `Elixar.exe`: nothing is installed.)
2. If Windows says "Windows protected your PC", click **More info → Run anyway**. Elixar isn't code-signed yet (see "Optional: code signing" below).
3. Accept the administrator prompt: Elixar needs it to clean system folders. Nothing is deleted until you choose it.

Already have Elixar? **Settings → Check for updates** installs the newest version after checking its signature.

Companies: [Elixar for Business installer](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar-Business.msi) · [zip](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar-Business.zip) (business license).


## Two editions

| | Elixar for Private | Elixar for Business |
|---|---|---|
| Download | [Elixar.msi](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar.msi) / [Elixar.zip](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar.zip) | [Elixar-Business.msi](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar-Business.msi) / [Elixar-Business.zip](https://github.com/ed5747970/Elixar/releases/latest/download/Elixar-Business.zip) |
| For | Home PCs (free, noncommercial) | Companies (business license) |
| Cleaning, apps, tools, Policy manager, fleet report, Group Policy template, Event Log | ✓ | ✓ |
| Sysprep and golden image tools | ✓ | — |
| **Domain PCs** tab + Cure Agent / Cure Server: every company PC, the ones at risk first, what to clean on each (reports only) | — | ✓ |

Both are built from the same code (`/define:BUSINESS` for Business) and both always obey an organization's Group Policy and the company-PC locks. Set-up of Cure: User Guide > Cure Agent and Cure Console.

## Build

On any Windows 10/11 PC: `powershell -ExecutionPolicy Bypass -File build.ps1 -SelfTest`
(uses the C# compiler that comes with Windows; the result is `out\Elixar.exe`).

## Release checklist (in this order)

1. **Put the code on GitHub** (a new repository, then push this folder). From then on every push is built and
   self-tested on a real Windows machine; the report is attached to each run under *Actions*.
2. **Signed updates**: run `tools\new-signing-key.ps1`, commit `update-key.pub.xml`, add the `ELIXAR_SIGNING_KEY` secret.
3. **One-click email sign-in**: add `ELIXAR_GOOGLE_ID` / `ELIXAR_GOOGLE_SECRET` and `ELIXAR_MS_ID` (see below).
4. **No blue SmartScreen box**: buy a code-signing certificate and add `CODESIGN_PFX` / `CODESIGN_PASSWORD`.
   (An OV certificate from a public CA; Microsoft's Trusted Signing service also works with the signing step.)
5. **Release**: change `AssemblyVersion` in `src/CDriveCleaner.cs`, then push a tag like `v2.2.2`.
   The release workflow builds, tests, signs, packages and publishes; Elixar's *Check for updates* finds it.

## Automatic testing and releases (GitHub Actions)

- **Every push** builds Elixar on a real Windows machine and runs the full self-test as administrator
  (`.github/workflows/ci.yml`). The report is kept with each run.
- **Every tag** like `v1.8.0` builds, tests, packages and publishes a release (`.github/workflows/release.yml`).
  Elixar's *Check for updates* (Settings) finds it.

### One-time setup for signed updates

1. On your PC: `powershell -ExecutionPolicy Bypass -File tools\new-signing-key.ps1`
2. Commit `update-key.pub.xml`.
3. GitHub > Settings > Environments > `release` (make it if it isn't there):
   - **Deployment branches and tags** > Selected: `main` and `v*`.
   - **Required reviewers**: yourself, so every release waits for your approval.
   - **Environment secrets** > `ELIXAR_SIGNING_KEY` = the private key file from your Desktop. Keep a backup somewhere safe
     and delete the Desktop copy.

   Don't keep it under Settings > Secrets and variables > Actions as a *repository* secret: any workflow on any branch can
   read those, which is how stolen accounts were used to take signing keys in December 2026. If it's there now, add it to
   the environment first, then delete the repository one. The code-signing secrets below belong there too.

Elixar installs an update only when its manifest is signed with that key and every file matches its SHA-256.

### Optional: "Sign in with Google" without setup for everyone
Email reports need a Google "Desktop app" client. Without one, each person sets it up once in Elixar (Settings > Email reports).
To build it in, do the steps from Elixar's setup window once in your Google account, then add two repository secrets:
`ELIXAR_GOOGLE_ID` (the client ID, ending in `.apps.googleusercontent.com`) and `ELIXAR_GOOGLE_SECRET`.
Google treats Desktop-app clients as public, so this is safe to ship; Elixar only ever asks for the "send email" permission.
To remove Google's "unverified app" warning, submit the app for verification in Google Auth Platform (needs a privacy policy page).

### Optional: "Sign in with Microsoft" without setup for everyone
Register Elixar once at entra.microsoft.com (personal and work accounts, public client, redirect `http://localhost`,
delegated Mail.Send and Mail.ReadWrite) and add the repository secret `ELIXAR_MS_ID` (the Application ID; no secret needed).

### Optional: code signing

With a code-signing certificate (.pfx), add the secrets `CODESIGN_PFX` (base64 of the file) and `CODESIGN_PASSWORD`.
Releases are then signed and Windows stops showing "Windows protected your PC".

## License

Free for personal and other noncommercial use under the [PolyForm Noncommercial License 1.0.0](LICENSE).
Using Elixar in or for a business, or selling it or anything made from it, needs a commercial license from Elisar:
ask through [Issues](https://github.com/ed5747970/Elixar/issues).

## Security

See [SECURITY.md](SECURITY.md) to report a problem privately, and the
[backdoor and compromise assessment](audit-reports/BACKDOOR_AND_COMPROMISE_ASSESSMENT.md).
