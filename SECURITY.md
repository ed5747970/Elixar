# Security policy

Elixar runs with administrator rights, so security reports matter a lot. Thank you for helping.

## Reporting a vulnerability

Please **don't** open a public issue for a security problem.
Use GitHub's private report instead: **Security** tab > **Report a vulnerability**
(https://github.com/ed5747970/Elixar/security/advisories/new).

Include what you found, the Elixar version (Settings shows it), the steps to reproduce it,
and what an attacker could do with it. You'll get an answer as soon as possible.

## Supported versions

Only the latest release gets security fixes. Elixar's "Check for updates" installs it
(the update must be signed with Elixar's release key, or it is refused).

## What Elixar does to stay safe

- No telemetry and no third-party code libraries. Elixar for Private opens no network listener; in Elixar for Business,
  only the Cure Server listens, and only on a PC where IT installs it (HTTPS, enrolled agents only).
- Updates are checked with an RSA-3072 signature and SHA-256 hashes before anything runs.
- Logs and email sign-ins are in folders only administrators can open.
- On company PCs (joined to a domain or Microsoft Entra ID) the Phone, Sysprep and Email tools are off unless IT allows them.
- Every file Elixar deletes, moves or changes as administrator is opened through a checked handle and never through a
  link (a junction, symbolic link or second name of a file), and folders are made while every folder above them is held.
- Every build runs about 380 self-tests on real Windows, including attacks with links and races, and a fuzz test that
  gives each of Elixar's 41 readers of outside text thousands of broken inputs.
- The full review: [audit-reports/BACKDOOR_AND_COMPROMISE_ASSESSMENT.md](audit-reports/BACKDOOR_AND_COMPROMISE_ASSESSMENT.md).
