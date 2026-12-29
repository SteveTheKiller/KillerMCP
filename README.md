<p align="center">
  <a href="https://killertools.net/mcp"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/wordmark-light.png">
    <img src="docs/wordmark.png" height="180" alt="KillerMCP: One Local MCP Server for Claude, Codex, and Cursor. PDFs, Notes, Network Scans, Screenshots, and More">
  </picture></a>
</p>

One local MCP server that connects AI agents to KillerTools and your installed Killer apps, on Windows and Linux.

[Website](https://killertools.net/mcp) · [Tool guide](docs/CAPABILITIES.md) · [Changelog](CHANGELOG.md) · [Architecture](docs/ARCHITECTURE.md) · [Privacy](PRIVACY.md) · [Contributing](CONTRIBUTING.md)

## Features

- 81 KillerTools utilities
- PDF editing, conversion, and OCR with KillerPDF
- Notes, network scans, and screenshots
- Read-only file, process, and service details
- Calendar entries and guarded Windows repairs
- Tools load when the agent needs them

## Install

**Windows 10 or 11, x64**

```powershell
winget install killermcp
```

```powershell
choco install killermcp
```

Or get it from the [Microsoft Store](https://apps.microsoft.com/detail/XP8M0LV7XTWKG5) or the [latest release](https://github.com/SteveTheKiller/KillerMCP/releases/latest).

**Linux, 64-bit**

Download the `.deb`, `.rpm`, or `.tar.gz` from the [latest release](https://github.com/SteveTheKiller/KillerMCP/releases/latest), then run this without `sudo`:

```bash
killermcp-configure register
```

Restart your agent client afterward.

## Build

```powershell
git clone --recurse-submodules https://github.com/SteveTheKiller/KillerMCP.git
dotnet build KillerMCP/KillerMCP.slnx -c Release
```

## License

[GPLv3](LICENSE)

Part of [killertools.net](https://killertools.net).
