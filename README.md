<p align="center">
  <a href="https://killertools.net/mcp"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/wordmark-light.png">
    <img src="docs/wordmark.png" height="180" alt="KillerMCP: One Local MCP Server for Claude, Codex, and Cursor. PDFs, Notes, Network Scans, Screenshots, and More">
  </picture></a>
</p>

KillerMCP is a free, open-source MCP server for Windows and Linux. One local connection lets your AI agent use the Killer apps on your computer, plus 83 built-in KillerTools utilities.

## Features

- Edit, convert, and inspect PDFs, and fill in forms, with KillerPDF
- Run OCR on scans, redact, print, and check accessibility
- Scan your network and probe a host with KillerScan
- Ping, trace routes, diagnose connections, and run speed tests
- Look up IP addresses, MAC vendors, DNS records, and your own network details
- Browse files and check hashes with KillerShell, without changing anything
- Read processes, services, event logs, the registry, and storage reports
- Search, read, write, and edit notes in KillerNotes
- Organize, tag, and convert notes, and go back through their history
- Import, export, and back up notes
- Look up your agenda and add appointments in Killendar
- Take screenshots and record MP4 or GIF with KillerShot
- Read text and QR codes in images, and edit the images
- Look up Windows error codes and run diagnostic scans with KillerBench
- Run guarded Windows repairs that you approve first
- Turn web pages on your computer, notes, scan reports, agendas, and folder listings into PDFs
- Save reports from the other apps as notes
- 83 utilities for networks, Windows, text, code, security, and photography
- Finds your installed Killer apps and offers what each version can do
- Loads tools when the agent needs them, or all at once
- Connects Claude Code, Claude Desktop, Codex, Cursor, GitHub Copilot, Gemini CLI, Antigravity, and Windsurf
- Asks to connect a new AI app it finds on Windows, or connects one when you ask your agent for it
- Lists your AI apps in a Windows window with a button to connect or disconnect each
- Updates itself on Windows, or asks you first
- Checks every update's checksum and signature before it runs
- Setup, windows, and menus in 30 languages

## Install

**Windows 10 or 11:** get it from [killertools.net](https://killertools.net/mcp), the [Microsoft Store](https://apps.microsoft.com/detail/XP8M0LV7XTWKG5), or a terminal:

```powershell
winget install killermcp
```

```powershell
choco install killermcp
```

**Linux:** install it with [KillerSetup](https://killertools.net/setup#linux), or download the .deb, .rpm, or .tar.gz from the [latest release](https://github.com/SteveTheKiller/KillerMCP/releases/latest) and run `killermcp-configure register`.

Restart your agent afterward. The [tool guide](docs/CAPABILITIES.md) covers everything else. To build KillerMCP or help out, start with [CONTRIBUTING.md](CONTRIBUTING.md).

## License

KillerMCP is licensed under the [GPLv3](LICENSE).
