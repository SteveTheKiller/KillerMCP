# KillerMCP privacy policy

Last updated: December 31, 2026

This policy covers KillerMCP for Windows and Linux and its Claude plugin. Steve the Killer operates KillerMCP. The hosted KillerTools server at mcp.killertools.net has its own [privacy policy](https://mcp.killertools.net/privacy).

## What KillerMCP collects

KillerMCP runs on your computer, and it sends your tool arguments, files, notes and results nowhere itself unless a tool you call needs a network service, as described below.

Tool results do go back to the agent client you connected KillerMCP to, such as Claude, Codex or Gemini CLI, because that is how the agent uses them. A file read, note, screenshot path or scan report returned by a tool is then part of your conversation, and the client may send it to its AI provider under that provider's policy. Choose what you let an agent read accordingly. KillerMCP never lets an agent read SSH keys, cloud and developer credential files, browser profiles, Windows credential stores, agent sign-in files or `.env` files. The only requests that reach servers Steve the Killer runs are the CVE and GIF searches, which pass through his proxies, and the lookup of your own IP address.

## Network services KillerMCP contacts

KillerMCP contacts a service only when it checks for updates or when a tool you call needs it.

- **GitHub:** KillerMCP checks the GitHub releases API for updates and downloads updates from GitHub releases. The KillerScripts tool reads its script list from GitHub. The Killer modules tool searches an embedded module catalog on your computer.
- **Domain lookups:** DNS lookups go to Cloudflare DNS over HTTPS, and a comparison also asks Google Public DNS. Registration lookups go to IANA's RDAP bootstrap file and the public RDAP server for the domain.
- **IP address lookups:** An address you look up goes to the registry that manages it, such as ARIN or RIPE NCC. KillerMCP finds that registry in IANA's public list, which doesn't get the address. Your own address comes from a small KillerTools service that runs on Cloudflare. It sees your address and the provider and approximate place Cloudflare has for it, sends them back, and keeps nothing.
- **Speed test:** The KillerTools speed test exchanges random test data with Cloudflare's speed test server, `speed.cloudflare.com`. With a KillerScan that keeps speed tests, the result is also saved in its History on your computer, unless you turn that off.
- **CVE lookups:** Your search text goes to the KillerTools NVD proxy, which queries the National Vulnerability Database. Unless it is several words, a named exploit or a CVE that database has, it also goes to GitHub.
- **GIF search:** Your search text goes to the KillerTools GIF proxy, which queries a GIF search provider.
- **Timestamp servers:** When you sign a PDF with a trusted timestamp, KillerPDF sends a hash of the signature to the timestamp server, either its default or the public `https` server you name. The document itself is not sent.
- **KillerScan:** KillerScan contacts the hosts and networks you ask it to probe. Ping, trace route and watch can reach public hosts. Scans, probes and diagnose stay on this PC and private networks unless a scan target is in a saved Location. It can refresh its MAC vendor list from the public Nmap and Wireshark data files.

Each of these services receives your IP address with the request, as any web request does, and handles it under its own policy.

## Data stored on your computer

KillerMCP writes a tool call log to `%LOCALAPPDATA%\KillerMCP\tool-calls.jsonl`, or normally `~/.local/share/KillerMCP/tool-calls.jsonl` on Linux. Each entry records the time, the tool name, whether the call finished or failed, and how long it took. Arguments and results are never logged, and the log is never uploaded. The installed Killer apps keep their own data, such as notes and calendar entries, on your computer.

## Contact

Send privacy questions to [steve@thekiller.net](mailto:steve@thekiller.net) or open an issue on [GitHub](https://github.com/SteveTheKiller/KillerMCP/issues).
