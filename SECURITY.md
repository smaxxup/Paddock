# Security policy

## Supported versions

Paddock is a young project. Security fixes are made for the **latest release** only.

## Reporting a vulnerability

Please **do not report security problems in public issues.**

Use GitHub's private vulnerability reporting: open the repository's **Security** tab → **Report a vulnerability**.
Include:

- what an attacker can do and under which conditions,
- steps to reproduce or a proof of concept,
- the affected version and your Windows version.

You can expect an acknowledgement within a few days. Please give us reasonable time to release a fix before
disclosing details publicly. We are happy to credit you in the release notes.

## Security model – what to expect

- **Paddock runs with your normal user rights.** It does not require or request administrator rights and does not
  install services, drivers or shell extensions. It does not load code into other processes.
- **Plugins run inside Paddock with your full user rights.** A plugin can read, change and delete your files, access
  the network and read the settings of other widgets (including decrypted secrets). Paddock does not sandbox or verify
  plugins. **Only install plugins from sources you trust**, ideally ones whose source code you can review.
  Plugins are loaded from `%APPDATA%\Paddock\plugins\` and `plugins\` next to `Paddock.exe` – protect these folders
  like any folder containing programs. Paddock never downloads plugins; installing one from a zip file asks first. The code
  of a plugin that is switched off is not loaded.
- **Secrets** that a widget declares as secret (e.g. the Home Assistant token, the json widget's `secret`) are
  encrypted with Windows DPAPI for the current user. They are protected against someone copying your config file to
  another machine or account, not against programs running as you. Calendar feed links count as secrets (whoever has
  one can read the calendar). Other settings – URLs, headers you type in directly – are stored in plain text in
  `config.json`.
- **Credentials in transit:** the Home Assistant token and json-widget requests with
  credentials are only sent over HTTPS, or over plain HTTP to addresses in the home network. The json widget
  does not follow redirects. Self-signed certificates (Bambu Lab printer, json widget with
  *allowSelfSigned*) are pinned on first use; a different certificate is refused before any credential is sent.
- **Network:** Paddock itself makes no network requests (no telemetry). The only exception is the optional update
  check (off by default, *Settings → General*): once a day it asks `api.github.com` for the latest release of
  this repository, sends nothing besides that request, and never downloads or runs anything – it only shows a link to
  the release page. Apart from that, only widgets you configure contact the hosts you configure.
- **Remote control** (`Paddock.exe --toggle`, Stream Deck plugin) uses a local named pipe that only the signed-in
  Windows user can open; there is no network listener. It accepts a fixed set of commands (show/hide, search, switch
  profile, roll up a paddock, read status) – nothing that touches files or settings.
- **File operations** go through the Windows shell (recycle bin, conflict dialogs). Cleanup rules never overwrite
  existing files; on the way to another drive the source is only removed once the copy is complete.

Issues in third-party plugins should be reported to the plugin's author.
