# Security policy

## Supported versions

Granary is in early development, before 1.0. Only the latest release receives security fixes. An installed copy
updates itself, so staying on the latest release is the default.

## Report a vulnerability

Please report security problems privately. Do not open a public issue, pull request or discussion about them.

Use **Report a vulnerability** on this repository's **Security** tab (GitHub private vulnerability reporting):
<https://github.com/JoKeRIsCraZy/granary/security/advisories/new>. Only the maintainers see the report and the
discussion that follows it.

Please include:

- what the problem is and what an attacker could do with it
- the steps to reproduce it, and the Granary, Windows and Silo Server versions involved
- any proof-of-concept, logs or screenshots. Remove tokens, passwords and other private data, and mark what you
  removed.

You will get a reply once the report has been read. A fix is released as soon as it is ready, and the report is
credited unless you ask otherwise.

## Scope

- **In scope:** this repository: the Granary app, its installer and updater, and the release workflow.
- **Out of scope:** Silo Server and Silo's own apps. Report problems in them to Silo privately with **Report a
  vulnerability** on the Security tab of [Silo's repository](https://github.com/Silo-Server/silo-server), as Silo's
  CONTRIBUTING.md asks.
- **Third-party components:** report problems in libmpv, FFmpeg, the Windows App SDK or Velopack to their
  projects. Tell us as well if they affect Granary.

Granary keeps sign-in tokens in a file encrypted with Windows DPAPI for the current user, sends media
credentials only in headers, and keeps tokens out of its logs. A TMDB key you enter is kept the same way, goes only to
TMDB, and nothing of your server's sign-in goes with it. A weakness in any of these counts as a
vulnerability.

An installed copy applies only updates whose release is signed with Granary's update key (docs/release.md, "Signed
releases"). A way to make it apply anything else counts as a vulnerability too.
