# What KillerMCP can do

KillerMCP gives an MCP compatible agent one local connection to KillerTools and the supported Killer apps installed on the computer. People can ask in ordinary language. They do not need to remember internal operation names.

Examples:

```text
killer domain search thekiller.net
killer calculate 192.168.10.0/24
killer merge these PDFs
killerscan my network
killer find my notes about the office network
```

The agent chooses a matching available tool from the request and context. `killer` is usually enough. An app name such as `killerpdf`, `killerscan`, or `killernotes` can make the intended target explicit.

## How KillerMCP works

The installed native .NET 10 host includes 83 KillerTools website utilities from the pinned KillerTools engine, plus tools supplied by supported Killer apps found on the computer. It runs as one local stdio MCP connection.

### Finding tools

KillerMCP starts each connection with nine tools listed: `killermcp_list_groups`, `killermcp_find_tools`, `killermcp_describe_tool`, `killermcp_load_tools`, `killermcp_run_readonly`, `killermcp_run_tool`, `killermcp_update_status`, `killermcp_list_ai_apps` and `killermcp_connect_ai_app`. The rest are grouped the way killertools.net groups them (`windows`, `network`, `conversion`, `web`, `text`, `crypto`, `development`, `photography` and `images_and_videos`), plus one group for each installed Killer app and `workflows` for cross app exports.

- `killermcp_find_tools` searches every installed tool by words in its name, description, group or the values it takes.
- `killermcp_describe_tool` shows one tool in full, with every argument it takes and which of the two run tools runs it.
- `killermcp_load_tools` adds groups or single tools to the list, or takes them off with `unload`, and `replace` starts the list over. The client is told the list changed. Past 90 listed tools it warns, because some clients slow down or refuse long lists.
- `killermcp_run_readonly` runs any read-only tool by name without loading it, and refuses tools that change files, settings or apps. `killermcp_run_tool` runs any tool by name and is marked destructive, so clients ask before using it.
- A client can still call any installed tool directly by name, listed or not. Every call gets the same argument, path and approval checks however it arrives, and the call log records the tool that actually ran.

Clients on the 2026-07-28 protocol are told when they subscribe to changes of the list, as Claude Code does. If a client doesn't show the loaded tools, the answer of `killermcp_load_tools` tells the agent to call them through `killermcp_run_readonly` or `killermcp_run_tool`. To list every tool at once, as before 2.0.1, start the host with `--all-tools` or set `KILLERMCP_ALL_TOOLS=1`.

### Tool permissions and visibility

KillerMCP exposes each action as a separate MCP tool with its own name, description, and JSON input schema. The schema tells a client which arguments the action accepts. Each tool also includes `readOnlyHint`, `destructiveHint`, and `openWorldHint` annotations so clients can distinguish reads, changes, and external interaction. These are advisory metadata. Client approval behavior still depends on the client, and users should review the tool arguments before approving a call.

The 83 KillerTools utilities include calculations, lookups, and generated output. Some lookups contact public services, and local utilities can read files or private values. App tools add other effects:

- KillerShell tools inspect local files and Windows information. They cannot run commands or modify the system.
- KillerScan probes the local network.
- The internet speed test can use up to 200 MB of data.
- KillerPDF tools can create new files and send pages to a printer. They refuse to overwrite existing output paths.
- KillerNotes tools can create and change notes and export files.
- Killendar can create an appointment in the open, unlocked app.
- KillerBench checks and scans read Windows state without changing it. KillerBench repairs change Windows and stay off until the user turns them on.
- KillerShot tools capture the screen and save image or video files. They refuse to overwrite existing output paths and leave the clipboard alone unless asked.
- Cross app workflows can create PDFs, notes, or page images.

Tool availability depends on the supported apps installed on the computer. Review a client's proposed tool call, especially its arguments, before approving access to sensitive data, network targets, printers, or local output paths.

Opening a file on a network server sends your Windows sign-in to that server. File tools accept local-network IP addresses, including loopback, private (10.x, 172.16 to 172.31, 192.168.x), link-local and IPv6 unique local addresses. Server names require an explicit entry in `%LOCALAPPDATA%\KillerMCP\network-servers.json`, for example `{"servers": ["files.example.com"]}`. These rules also apply to mapped drives and links. Device paths such as `\\.\PhysicalDrive0`, alternate data streams and relative file paths are refused. Tools cannot read or write KillerMCP or KillerBench settings (only `killerbench_evidence` can read the journals KillerBench keeps beside them), or write into Startup or installed program folders. Tools save new files only into your Downloads, Documents, Desktop, Pictures, Videos, Music and Temp folders, plus any folder you list in `%LOCALAPPDATA%\KillerMCP\output-folders.json`, for example `{"folders": ["D:\\Exports"]}`. Even there, tools never write dot-folders such as `.claude` or `.git`, agent instruction files such as `CLAUDE.md` and `AGENTS.md`, PowerShell profile folders or build configuration files, and a folder result such as extracted attachments is refused whole if it holds a link, a dot-name or a file Windows would run. Tools also cannot read SSH keys or any file with a private key in its first 256 KB, cloud, developer and package registry credential files (such as `.npmrc` in any folder, and a project's `.yarnrc.yml` or `NuGet.Config` that holds a sign-in), browser, Thunderbird, FileZilla, WinSCP and rclone profiles, PowerShell, shell, Python, Node and database history, Windows credential stores, .NET user secrets, agent sign-in files, repository git settings including those of submodules and worktrees, KillerNotes and Killendar data or `.env` files, and file search and storage reports leave them out. There is no setting to allow these reads. The registry tool refuses keys that hold recent files and commands, saved remote sessions and Windows account secrets. Recursive content search refuses roots containing the protected settings folders.

### Tool call history

KillerMCP writes a local JSON Lines log at `%LOCALAPPDATA%\KillerMCP\tool-calls.jsonl`, or normally `~/.local/share/KillerMCP/tool-calls.jsonl` on Linux. Each entry records the UTC time, tool name, whether the call started, completed, or returned an error, and how long a finished call took. Arguments and results are not logged, so passwords, note content, and other tool data are not copied into this file. A call interrupted by a crash may have only a `started` entry. The file is stored under the current user's profile. KillerMCP does not upload it. When the log reaches 5 MB, it is renamed to `tool-calls.1.jsonl`, replacing any earlier copy, and a new log begins.

### Connecting AI apps

KillerMCP connects to Claude Code, Claude Desktop, Codex, Cursor, GitHub Copilot, Gemini CLI, Antigravity and Windsurf. Setup connects the ones it finds. An app you installed later can be connected by asking an agent that already has KillerMCP.

On Windows, **Connect AI apps** in the Start menu shows the eight apps with a button to connect or disconnect each. When KillerMCP finds an app nobody has decided about, a window asks whether to connect it. No is remembered for that app. When you close the window without an answer, it asks again after a day at the earliest. After an answer, it can ask about the next app.

- `killermcp_list_ai_apps` shows which of the eight are on this computer and which are connected.
- `killermcp_connect_ai_app` connects or disconnects one app. It changes that app's MCP settings, so clients ask before using it, and the app has to be restarted afterwards.
- Setup and updates leave an app alone that you disconnected. An update connects no app that didn't have KillerMCP before.
- An entry that isn't KillerMCP's own, or a settings file with comments, is never changed. The answer says what to add by hand.

In a Linux terminal, `killermcp-configure status` shows the same list, and `killermcp-configure connect Cursor` and `killermcp-configure disconnect Cursor` change one app.

### Linux

The MCP host also runs on 64-bit Linux. Each release has a `.deb`, an `.rpm` and a `.tar.gz`, and [Architecture](ARCHITECTURE.md#linux-package) covers building them yourself. It is tested on Ubuntu 26.04, and its dependencies are named for Debian 12, Ubuntu 22.04 and later. After installing it, run `killermcp-configure register` from your own account, without `sudo`, to connect your agent clients. Run `killermcp-configure unregister` before removing the package.

The KillerTools utilities work on Linux. A Killer app is found at `/opt/<App>/<App>`, such as `/opt/KillerScan/KillerScan`, or where its `_CLI` variable points. KillerShot needs 2.0.1 or newer, the first Linux version with a command line. Under Wayland it can't list or capture windows or copy to the clipboard for an agent, and the first recording waits until you answer your desktop's screen sharing question. KillerMCP's settings, server list and tool call log are normally in `~/.local/share/KillerMCP`. [Architecture](ARCHITECTURE.md#build-and-verification) has the build command.

The file rules are the same, with the Linux locations added: keyrings, password stores, browser profiles, and Snap and Flatpak app data are never read. Paths under `/proc`, `/sys`, `/dev` and `/run` are refused, except for drives mounted in `/run/media`. A folder mounted from a server follows the same server rules as a Windows share, so a home folder mounted by server name needs that server in `network-servers.json`. A folder search is refused when a refused location is mounted inside it.

The tools that create a PDF with Microsoft Edge, or with KillerPDF on a PC without it, are Windows tools and are not listed on Linux. PDF signing needs the Windows approval window, so it is not listed either. KillerMCP doesn't look for KillerShell or KillerBench on Linux, so none of their tools are listed.

## KillerTools utilities

### Network, Windows, email, and technician references

- `domain-lookup`: Check DNS records, compare them between Cloudflare and Google, and check domain registration through RDAP.
- `ip-lookup`: Find who an IP address belongs to, or this computer's own public address.
- `speed-test`: Measure download, upload, latency idle and under load, and jitter to Cloudflare's nearest server. With a KillerScan that keeps speed tests, the result goes into its History unless `saveToHistory` is false. A test can use up to 200 MB of data.
- `ipv4-subnet-calculator`: Calculate IPv4 networks, host ranges, masks, and broadcast addresses.
- `ipv4-range-expander`: Expand a bounded IPv4 address range.
- `ipv6-ula-generator`: Generate an IPv6 unique local address prefix.
- `mac-address-lookup`: Identify a network adapter vendor from a MAC address.
- `port-protocol-reference`: Look up common TCP and UDP ports and protocols.
- `cve-lookup`: Look up CVEs by identifier or keyword using public vulnerability data.
- `windows-error-codes`: Explain Windows system error codes.
- `windows-event-lookup`: Look up Windows event identifiers.
- `group-policy-reference`: Find Group Policy settings and registry paths.
- `m365-sku-decoder`: Decode Microsoft 365 license SKU identifiers.
- `exchange-ndr-lookup`: Explain Exchange non-delivery report codes.
- `email-header-parser`: Parse mail routing and authentication headers.
- `email-record-generator`: Build SPF and DMARC records.
- `powershell-builder`: Search cmdlets, inspect parameters, and assemble a PowerShell command for review.
- `http-status-codes`: Explain HTTP status codes.
- `url-parser`: Break a URL into its components.
- `user-agent-parser`: Identify browser and platform information from a user agent string.
- `crontab-generator`: Explain or build a cron schedule.
- `chmod-calculator`: Convert Unix permissions between symbolic and numeric forms.

### Data conversion, formatting, and comparison

- `base64-string-converter`: Encode or decode Base64 text.
- `base64-file-converter`: Encode a local file or decode Base64 into a new file directly in Downloads, up to 4 MiB.
- `write_text_file_local`: Save ordinary text directly as a new UTF-8 file in Downloads, up to 1,000,000 characters and 4 MiB. Existing files are never replaced, and text needs no Base64 conversion.
- `case-converter`: Convert text among common letter case styles.
- `color-converter`: Convert colors among common formats.
- `date-time-converter`: Convert dates, times, and timestamps.
- `html-entities`: Escape or unescape HTML entities.
- `integer-base-converter`: Convert integers among binary, octal, decimal, and hexadecimal.
- `json-converter`: Convert JSON to or from YAML and TOML.
- `json-diff`: Compare two JSON values.
- `json-minify`: Remove unnecessary JSON whitespace.
- `json-to-csv`: Convert an array of JSON records to CSV.
- `json-viewer`: Validate and format JSON.
- `markdown-to-html`: Convert Markdown to HTML.
- `regex-tester`: Test a regular expression against text.
- `roman-numeral-converter`: Convert between Arabic numbers and Roman numerals.
- `sql-prettify`: Format SQL for readability.
- `temperature-converter`: Convert temperatures among common units.
- `text-diff`: Compare two text values.
- `text-statistics`: Count characters, words, lines, and other text statistics.
- `text-to-binary`: Convert text to ASCII binary or binary back to text.
- `text-to-nato-alphabet`: Spell text with the NATO phonetic alphabet.
- `toml-converter`: Convert or format TOML data.
- `xml-formatter`: Validate and format XML.
- `xml-json-converter`: Convert XML and JSON.
- `yaml-converter`: Convert or format YAML data.
- `yaml-viewer`: Validate and format YAML.
- `phone-parser-and-formatter`: Parse and format phone numbers.

### Generation and general utilities

- `ascii-text-drawer`: Render text as ASCII art.
- `emoji-picker`: Search emoji by name or keyword.
- `gif-search`: Search a public GIF provider.
- `lorem-ipsum-generator`: Generate placeholder prose.
- `math-evaluator`: Evaluate a bounded mathematical expression.
- `meta-tag-generator`: Generate common HTML metadata tags.
- `percentage-calculator`: Calculate percentage values and changes.
- `qr-code-generator`: Generate QR codes, including Wi-Fi payloads.
- `svg-placeholder-generator`: Generate an SVG image placeholder.
- `ulid-generator`: Generate ULIDs.
- `uuid-generator`: Generate UUIDs.
- `killer-modules`: Search the Killer Modules catalog.
- `killer-scripts`: Search the Killer Scripts catalog.

### Photography and film

- `depth-of-field-calculator`: Calculate depth of field and focus limits.
- `dev-calculator`: List film development options and calculate adjusted development times.
- `exposure-equivalence`: Calculate equivalent exposure settings.
- `nd-filter-calculator`: Calculate exposure changes for neutral density filters.
- `reciprocity-calculator`: Calculate long exposures with film reciprocity correction.

### Private and cryptographic tools

These tools run locally through installed KillerMCP.

- `bcrypt`: Hash or verify text with bcrypt.
- `bip39-generator`: Generate BIP39 mnemonic material locally.
- `encryption`: Encrypt or decrypt text locally.
- `hash-text`: Calculate cryptographic hashes.
- `hmac-generator`: Calculate an HMAC.
- `jwt-parser`: Decode a JWT locally. Decoding does not verify its signature.
- `otp-code-generator-and-validator`: Generate an OTP secret or calculate and validate codes.
- `password-generator`: Generate passwords locally.
- `password-strength-analyser`: Analyze password strength locally.
- `rsa-key-pair-generator`: Generate an RSA key pair locally.
- `pdf-signature-checker`: Inspect signatures in a local PDF without changing it.

### Browser and device interaction

Installed KillerMCP can open a token-protected browser companion on the local computer. The user provides or captures the value in that page, then the agent retrieves the latest result.

- `camera-recorder`: Retrieve a user-approved camera capture.
- `device-information`: Retrieve browser and device information shown by the companion.
- `html-wysiwyg-editor`: Retrieve HTML entered in the local editor.
- `keycode-info`: Retrieve the latest key event details.
- `signature-creator`: Retrieve a signature drawn in the local page.

Camera access begins only after the user enables it in the browser. Camera capture still needs final verification on physical hardware.

## Killer app tools

App tools appear only when KillerMCP finds a supported installed version that advertises the required command line capability.

### Cross app workflows

- Create a PDF from HTML or plain text generated by an agent, or from a local HTML file, with its own title, author, subject and keywords.
- Export a KillerNotes note directly to PDF.
- Scan a network and create a PDF report with a device table.
- Save a KillerScan device report as a KillerNotes note.
- Export a Killendar agenda to PDF or save it as a note.
- Export a KillerShell directory listing to PDF or save it as a note.
- Render selected KillerPDF pages and save each page image as a new rich note.
- Save a finished KillerBench scan or check as a KillerNotes note.

PDF creation uses the installed Microsoft Edge print engine in a private session that cannot resolve host names. HTML cannot run scripts or load images, fonts, style sheets or pages from the web, and the answer names everything that was left out. HTML given as text can embed images and fonts as data URLs. A local `.html` file of up to 10 MB can also use pictures, fonts and CSS files from its own folder and the folders inside it, up to 64 MB altogether. It never gets files from anywhere else.

`killer_create_pdf` leaves a page with its own styles as it is, and adds plain styles only to a page without any. The title comes from the `title` argument, the page's own title or its first `h1`, and is printed as a heading only when the page has no `h1`. `styles` and `heading` change both. The answer has the page count. The PDF names KillerPDF 2.1.0 or later as the program that made it, or KillerMCP when that isn't installed.

Without Edge, the PDF tools in this section use KillerPDF 1.9 or later, and their answer says so. That PDF keeps headings, lists, tables, links, text styles and embedded PNG, JPEG, GIF and BMP pictures, but not a page's own style sheets or a note's colors, and each link's address is printed after its text. Text in right-to-left or joined scripts, such as Arabic, Hebrew, Hindi and Thai, is refused, because KillerPDF can't lay it out yet. When neither app is installed, the tool says so before it scans or exports anything.

Output paths must be absolute, their parent folder must already exist, and existing files are never overwritten. Image-note batches accept up to 100 selected pages and check every rendered PNG against a 32 MiB limit before importing the first note.

### KillerPDF

- Merge 2 to 1,000 local PDF files into one new PDF while preserving the requested order.
- Extract selected pages into a new PDF or split every page into separate PDFs.
- Remove encryption into a new PDF, using a supplied password when required.
- Sign a PDF into a new PDF, optionally with a trusted timestamp, after the user approves that signature in a KillerMCP window. A chosen timestamp server must be an https address on a public host, and it receives the signature hash.
- Render selected pages as PNG or JPEG images.
- Flatten a PDF into a new uneditable raster PDF.
- Print selected pages to a named or default printer.
- Allow up to 15 minutes for print preparation and submission. Signature invalidation during optimization requires KillerPDF 1.9.1 or newer; ordinary optimization remains available on older supported versions.
- Add a searchable OCR text layer, downloading the selected language model on first use when needed.
- Resave a PDF through KillerPDF's standard pipeline.
- Render bounded benchmark images with timing data.
- Rotate, delete, move, insert, or duplicate pages into a new PDF when the installed KillerPDF version supports those commands.
- Read document details or search PDF text without changing the file when the installed KillerPDF version supports those commands.
- With KillerPDF 1.9.3 or newer, convert an EPUB or DjVu book into a new PDF. EPUB books take a paper size of A4, Letter or Legal, or a width and height in millimeters, and a margin in millimeters. DjVu books keep their own pages. Book conversion is still in development in KillerPDF, and the result reports any chapters or text it left out.
- Run general, attachment, or print preflight checks when the installed build supports them.
- Run an accessibility report when the installed build supports it.
- Save a form's values to an FDF, XFDF or JSON file, and fill a form from FDF or XFDF in a new PDF. With KillerPDF 2.1.0 or later, JSON and CSV files fill it too.
- Change or empty a PDF's title, author, subject, keywords and creator in a new PDF, and its producer with KillerPDF 2.0.2 or newer. An older KillerPDF leaves the old values readable in the file, and the answer says so.
- With KillerPDF 1.9.5 or newer, preview what a redaction would remove without writing a file, and open password-protected PDFs in most tools that read a document. Document details, text search, accessibility, signatures, layers, print production, links and portfolios need 2.0.2 for that.
- Import bookmarks from a JSON file such as `{"schemaVersion": 1, "bookmarks": [{"title": "Cover", "pageIndex": 0, "children": []}]}`, where `pageIndex` 0 is the first page.
- Export to Office, web, text and EPUB formats, with a list of what could not carry over exactly.
- Refuse to overwrite existing files or output folders.
- Limit each PDF and combined merge inputs to 512 MiB. Render and split tools require a new output folder.

### KillerScan

- Report the active local IPv4 interface, address, subnet, gateway, and DNS server without scanning other hosts.
- Run a quick discovery scan against one IPv4 address or a CIDR containing no more than 1,024 addresses. Targets must be private, link-local, carrier-grade NAT or verified within an existing saved Location.
- Run a full scan with fingerprinting and port checks when explicitly requested.
- Deep probe one IPv4 host, including ports 1 through 1024.
- With KillerScan 1.9.0 or later, list the saved Locations with their names, IDs, customers, and last targets and adapters. Listing reads only and sends no network traffic. An older install lists none until KillerScan moves its data into Locations, which opening KillerScan or scanning with a Location does.
- With KillerScan 1.9.0 or later, use a saved Location by name or ID. A scan records the run and its devices there and reports whether that saved, plus any baseline or new-device notes. A probe uses the Location's device names and types and records no run. Without a Location nothing is saved.
- With KillerScan 1.9.0 or later, turn off named checks and send every probe from one connected adapter.
- Look up a MAC address manufacturer in KillerScan's offline OUI database.
- Ping one IPv4 address or hostname and report latency and packet loss. Public hosts are contacted directly from this PC.
- Trace the route to one IPv4 address or hostname. Public hosts are contacted directly from this PC.
- Diagnose DNS, ping, route selection, and selected TCP ports for this PC or one private, link-local or carrier-grade NAT target. A hostname must resolve only to such addresses, and public hosts are refused.
- Watch up to 16 IPv4 addresses for bounded availability and latency samples. Public addresses are contacted directly from this PC.
- Return no more than 100 discovered devices.
- Take a `timeout` of 10 to 300 seconds. Without one, a direct scan gets 60 seconds, and a scan report gets 60 seconds up to a `/24`, 120 for a `/23` and 180 for a `/22`. With KillerScan 2.0.2 or later, a result marked `timedOut` lists the devices found before the time ran out, `scanNote` names the ones KillerScan had no time to check, and a scan into a Location is not saved in its history. Older versions return no devices then.

Network tools send probes from the local computer. Only test networks that the user is authorized to test. KillerMCP cannot create Locations, so a Location must already exist in KillerScan. Scan reports stay unsaved and use every check.

### KillerShell

- Search one absolute local folder by filename text or wildcard pattern.
- Search file contents for a text value outside protected settings trees. Builds advertising a search deadline return collected matches and `stoppedEarly` after 25 seconds.
- Combine filename and content filters.
- List up to 100 files and folders directly inside one absolute directory.
- Read file or folder size, timestamps, type, and attributes.
- Read up to 32,768 characters from one text file.
- Calculate the SHA-256 hash of one local file.
- List up to 100 running processes with process IDs and memory use. KillerShell 1.5.1 or newer also accepts `detail` (paths, command lines, start times) and `filter` (name text).
- List up to 100 Windows services with their current status, and with KillerShell 1.5.1 or newer, `detail` (start mode, path, account, description) and `filter`.
- With KillerShell 1.5.1 or newer, report the largest folders and files under one absolute directory (`killershell_storage_report`). It only reads folder sizes and leaves out protected folders.
- Read up to 100 recent Application, System, or Security event log entries, filtered by level or text when the installed KillerShell supports it. A text filter looks through the newest 100 entries after secrets are masked.
- List bounded subkeys and values from one registry key.
- Report local drive type, readiness, capacity, and free space.
- Return bounded results without changing files or Windows settings.

All KillerShell MCP tools are read-only. They cannot run terminal commands, start or stop processes, control services, change the registry, clear event logs, or create, edit, move, rename, or delete files. Returned data can include local paths, file text, process and service names, event messages, registry values, drive information, and file hashes. The MCP client and its model provider can receive those results.

### KillerNotes

- Search note titles, tags, and Markdown content.
- List notes by group or tag, with their text only when `previews` asks for it, read a note by ID, and inspect groups, tags, backlinks, outgoing links, history, and vault statistics.
- Create Markdown notes of up to 500,000 characters when the installed app supports content files, and update their title, content, group, tags, or title color. Older command-line-only versions accept content that fits their command line.
- Create nested groups and set or clear group and note title colors.
- Save a local image as a new rich note.
- Export a note to a new TXT, Markdown, HTML, or KNOTE file. The resulting path can be passed to another installed Killer app.
- Bound query, result, and content sizes before KillerNotes receives the request.
- With advertised support, list templates, trash, tag definitions and saved versions; create from templates, open today's note, restore or pin notes, restore versions, rename groups and manage tag names and colors.
- With advertised support, move a note to the trash, convert a note between Markdown and rich text, export every note to a new folder, import a folder of notes after an optional preview, and save a vault backup. A conversion that would lose formatting is refused unless the call allows it. Nothing here empties the trash or deletes a note for good.

Versions advertising `app-pipe-v1` read the active vault through the open, unlocked app, including encrypted vaults. Unlocking stays in the app. A closed or locked vault is refused. Dispatched writes wait up to 40 seconds; a timeout or cancellation warns that the outcome is unknown and the note should be checked before retrying.

### Killendar

- Read the active local calendar starting from a requested date.
- Expand recurring appointments that fall inside the requested range.
- Read up to 31 days and return no more than 100 events.
- Create a single timed or all-day appointment in the open, unlocked Killendar. The app saves it and updates the visible calendar.

Versions advertising `app-pipe-v1` read the active calendar through the open, unlocked app, including password-protected calendars. Unlocking stays in the app. Appointment creation also uses the running unlocked app. Editing, deleting, and creating recurring appointments remain in the app interface.

### KillerBench

Read-only tools:

- Look up Device Manager problem codes, Win32 errors, Windows Update results, Windows Setup results and MSI results offline.
- List the diagnostic scopes and recipes that KillerBench supports.
- Run one read-only check: vitals, pending restart, DHCP leases, printers, print jobs, selected printer queues, DNS resolution, a TCP connection, volume capacity, an NTFS volume check, crash review, update history, update search, servicing logs, Microsoft Defender, firewall alignment, hardware security, services, Windows Time or background transfers.
- Run a full diagnostic scan or a scan limited to selected scopes. Nothing is repaired.
- Return long checks and scans as a job ID. Poll it with `killerbench_job` and save the finished result as a note.
- Answers stay within 128 KB. They leave out raw evidence and the rest of long lists, and `leftOut` says how much. `fullEvidence` returns everything. This works with KillerBench 2.0.0, too, where KillerMCP shortens the answer itself.

Newer KillerBench versions advertise their commands through a versioned capability list. KillerMCP uses that list to offer four additional read-only tools and more focused checks. Older versions keep the original tools; unavailable operations are hidden or rejected before they run.

- `killerbench_evidence` investigates one evidence file or up to 12 files, opens a saved capture, or reviews saved workflow and task journals. A task journal can include an explicitly selected completion record. Historical results do not describe the PC's current health.
- `killerbench_knowledge` reads pack information, performs contextual lookups and bounded text searches, compares packs, analyzes a selected log against a pack, and looks up MAC, PCI, USB, UEFI, Bluetooth and driver references. With KillerBench 2.1.0 or later, the MAC, PCI, USB, UEFI and Bluetooth lookups work without a pack. It can inspect a signed active local pack without downloading or activating anything. References do not authorize a diagnosis or repair.
- `killerbench_review` reviews duplicate or large files under a selected folder, application registrations and saved inventory comparisons, browser extensions, profile age and dependencies, saved task drafts, stored task definitions, named services, one MSI product, or the current Windows Time plan. File review accepts explicit count and size bounds. Task drafts are read without opening their embedded executable or resolving their account.
- `killerbench_catalog` lists workflows, shared workflow options, recipes and packs, validates a selected recipe pack, and reads native validation plans or coverage records. Coverage checks local retained artifact references; missing or incomplete evidence remains unverified. No native acceptance scenario runs.
- Additional `killerbench_check` choices cover focused task, service, installer, update, Defender, network, SMB, storage, backup, time, crash, printing, firewall, proxy, certificate and policy evidence when the installed CLI supports them. `gateway_check` and `printer_endpoint_check` contact only the gateways and printers this PC already uses. Device review uses a selected category through `killerbench_review`.

Each operation accepts only its documented typed fields. Paths must be fully qualified and pass KillerMCP's network and device-path checks. Referenced knowledge and validation files are also checked, and redirected nested evidence is refused. These tools cannot export files, collect a new capture, activate packs, create backups, register tasks, execute repairs or pass arbitrary commands. Explicitly opened evidence can contain private identities, paths or raw contents; share it only as intended. Long reads use the existing job and output limits, including explicit partial and truncated results.

Repairs are off by default. The user turns them on under **KillerMCP Options** in KillerBench's App Settings, or in its About window in KillerBench 1.1.0 and older. The choice is saved immediately. An MCP client cannot change it.

- **Allow KillerMCP to run safe repairs** allows the safe repairs below.
- **Also allow disruptive repairs** adds the disruptive repairs, and each one still needs approval on the desktop. It is available only when safe repairs are allowed.

Safe repairs renew missing or expired DHCP leases, flush the DNS cache for one failing hostname, clear offline mode on printer queues, cancel one stuck print job, repair a missing default printer, create a System Restore point, and change or undo one privacy setting for the current account.

Disruptive repairs run DISM or SFC, install selected Windows updates, reset the Windows Update data store, optimize one volume, rebuild the Windows Search index, turn on firewall profiles, run a Defender scan, retry one background transfer, change the Windows Time source, and permanently remove selected temporary files and caches.

KillerMCP does not run KillerBench's repair recipes.

Every repair follows the same steps:

1. `killerbench_repair_preview` runs KillerBench's own preview. Nothing changes. When repairs are allowed and KillerBench finds something to fix, the result includes a token that works once and expires after 10 minutes.
2. `killerbench_repair_execute` takes only that token, so the client cannot change the command after the preview.
3. Disruptive repairs show a KillerMCP window describing the change, what it applies to, whether it is safe or disruptive, and the exact command. So does the first repair in each host session and after a repair setting changes. This window is a review step that runs with normal rights, so other programs running as the same user could click it. The security boundary is the Windows administrator approval that follows. Continue opens Windows administrator approval through UAC; Cancel leaves the PC unchanged. The review window closes without approval after four and a half minutes. Windows Hello is not required. Agents cannot read or write the KillerMCP or KillerBench settings folders through any KillerMCP tool.
4. Windows asks for administrator approval. Privacy changes run as the current user instead, so they apply to the right account.
5. KillerBench checks the PC again before it changes anything and verifies the result.

Only one repair runs at a time. When a repair fails to verify, times out or stops, KillerMCP locks further repairs. `killerbench_repair_recover` reconciles the interrupted repair without repeating it. **KillerMCP Options** shows which repair caused the lock, and the user clears it there with **Clear lock**.

KillerMCP never offers BitLocker changes, previous Windows removal, offline drive repair, profile or app package removal, Outlook reset, Microsoft 365 app removal, decluttering, power plan or hibernation changes, or computer rename. Use the KillerBench app for those.

Each repair request, approval, denial and outcome is recorded at `%LOCALAPPDATA%\KillerMCP\killerbench-actions.jsonl`. The log records the action, tier, target and exit code, not the command output.

### KillerShot

- List monitors, numbered left to right, with their bounds in screen pixels.
- List up to 500 capturable windows with their handles, titles and process names.
- Take a screenshot of one monitor, every monitor, one window by handle or title, or one rectangle of the desktop, with an optional delay of up to 30 seconds.
- Record a monitor, every monitor, a window or a rectangle to MP4 or GIF for 1 to 300 seconds. Recordings have no sound unless the call asks for it; MP4 can include system sound, the microphone or both.
- List up to 20 of the newest captures in the capture library with their ids, times, sizes, window titles and program names.
- Open an image in the KillerShot editor on the user's screen.
- Read the capture, recording and shortcut settings without changing them.
- Read text and QR codes from existing local images without capturing the screen, changing the clipboard or opening decoded links; list installed OCR languages.
- Trim, rotate, flip, resize or add a border to an image, saving a new PNG or JPEG without replacing existing files.
- Send pause, resume, stop or cancel to a running recording. Stop finishes the file; cancel discards it and requires `confirmDiscard=true`. The response acknowledges the request rather than proving the recording has finished.
- Filter recent captures by words in their titles, program names, notes, collections and recognized text.

OCR, QR reading, image editing, recording controls and library search require KillerShot 1.1.1 or newer and the advertised command. If the version cannot be identified, these additions stay unavailable while the existing supported tools remain available.

Captures are saved as PNG or JPEG and recordings as MP4 or GIF. Output paths must be absolute, and an existing file is never replaced. Without an output path, KillerShot saves into its own output folder. A screenshot is kept in KillerShot's capture library only when the call sets keepInLibrary, and a recording's sound never comes from KillerShot's saved setting. Microphone recording captures room audio. The clipboard is left alone unless the call asks for a copy, and captures honor the app's shutter-sound preference. The tools return file paths, not image data. MP4 recordings can be at most 4096 pixels wide; use GIF or a smaller area for a wider desktop. A screenshot can show anything on the screen, including other apps and private information, so review capture requests before approving them.

## Where data goes

Installed KillerMCP runs its tools and app adapters on the computer. Some KillerTools network and reference lookups still contact their named public data sources.

The MCP client and its model provider can receive tool arguments and results, including local paths, snippets, calendar fields, network results, window titles, or private values. Screenshot and recording files stay on the computer unless the client opens them. The provider's data handling rules still apply. Review sensitive inputs and requested paths before approving a tool call.

## Source and exact operation names

- [KillerMCP](https://github.com/SteveTheKiller/KillerMCP) contains the native host, app adapters, client registration, installer, and integration checks.
- [KillerTools](https://github.com/SteveTheKiller/KillerTools) contains the native engine for the 83 website utilities, parity checks, and migration inventory.

The signed public installer is available from [KillerMCP releases](https://github.com/SteveTheKiller/KillerMCP/releases). App tools appear only when the installed app advertises the required command.
