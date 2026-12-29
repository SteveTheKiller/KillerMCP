# KillerMCP Changelog

All notable changes to KillerMCP are documented here.

Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.0.3] - 2026-12-28

2.0.3 makes PDFs from HTML look the way the page was written, and shows Claude Code the tools it loads.

### Security

- File reads and searches refuse `.npmrc`, `.pypirc`, `.netrc` and `.git-credentials` in every folder, and a project's `.yarnrc.yml` or `NuGet.Config` when it holds a sign-in.
- They also refuse private keys in every folder: SSH key files such as `id_rsa`, and any other file with a private key in it.

### Fixed

- `killer_create_pdf` leaves a page's own styles alone, prints no second heading, and takes the title from the page when none is given.
- When `killer_create_pdf` leaves out web fonts, pictures or scripts, its answer names them instead of only saying that it worked.
- In Claude Code, tools loaded with `killermcp_load_tools` show up under their own names. For apps that don't show them, the answer tells the agent how to run them.
- Setup recognizes the KillerMCP entry that Antigravity writes itself, and no longer calls it a different connection.
- Setup and updates no longer connect an AI app again that you disconnected, and an update connects no new ones by itself.
- A refused tool call names every wrong or missing argument at once, with the ones the tool accepts.
- Tools that can't use what they were given, such as a date that doesn't exist, broken Base64 or a reversed address range, say what is wrong and what they take instead of failing.
- When a filter for the event log or for process details finds nothing, the answer no longer claims that there are more matches. It says when some entries weren't looked at.
- Tools no longer take half a second longer when the call log can't be written.
- PDFs made from HTML, notes and reports name KillerPDF as their creator, and no longer carry the browser's details.
- `killerpdf_set_metadata` can empty a property, such as the author's name.
- With KillerPDF 2.0.2 or later, document details, text search, accessibility and the other PDF reports open password-protected files.
- Tools that save a report as a note ask for KillerNotes before they scan or read anything.
- The `storage` check of `killerbench_check` works again. It failed for every drive.
- `killerbench_review` can review a scheduled task again. It took the task's folder for a file path and refused every call.
- When KillerBench crashes, runs out of time or can't do a check, scan or review, the call comes back as an error instead of a finished job.
- With KillerBench 2.0.1 or later, an answer names the checks that need administrator rights.
- `killerbench_evidence` can open the workflow journals, task journals and problem records that KillerBench saves in its own folder.
- KillerBench results that only need attention are no longer called failed, and a check that didn't run is not saved as a note.
- `killermcp_find_tools` also searches a tool's group and the values it takes, so "windows update failed" finds the KillerBench checks.
- KillerBench tools name the option they don't take and the ones they do.
- The .rpm no longer names the computer it was built on.
- `killershell_hash_file` says when the path is a folder, and the PDF crop and region tools explain the four numbers of their `box`.
- `generate_lorem_ipsum` says that its limit of 20 words is for each sentence.
- When `killernotes_convert` would lose formatting, its answer names `allowLoss` instead of KillerNotes' own `--allow-loss`.
- Colors and MAC addresses can have capital letters, fixed words can be in any case, and `tags` can be a list.
- Tools accept the name a related tool uses for the same argument, such as `path` and `root`.
- `killerpdf_export` lists what could not carry over exactly, and `killerpdf_set_bookmarks` describes the file it reads.
- When KillerPDF asks for a password or another setting, the answer names the tool's own parameter instead of an option such as `--password`.
- `killerpdf_compare_structure` says that it doesn't compare page rotation, comments or form fields.

### Changed

- KillerBench answers are short and say what they leave out. `fullEvidence` returns everything, which used to fill an agent's memory with up to 3 MB.
- Every name in a KillerScan answer starts with a small letter, such as `ipAddress` and `latencyMs`. Before, some started with a capital.
- In `test_regex`, a dot stops at the end of a line unless `dotAll` is set, as in most other regex tools.
- `killerscan_list_history` lists the newest 50 scans, or up to 500 with `limit`.
- `killernotes_list` leaves out the text of the notes unless `previews` asks for it.
- With a KillerPDF older than 2.0.2, `killerpdf_set_metadata` says that the old values can still be read in the new file.
- When you move through setup, updates, and repair approvals with the keyboard, the marked button has a frame on its own round edge, as in the other Killer apps. Clicking a marked button hides the frame.
- Under a Windows contrast theme, the tray menu takes the theme's own colors.

### Added

- On Windows, Connect AI apps in the Start menu lists your AI apps and connects or disconnects each one with a button.
- When KillerMCP finds a new AI app on Windows, it asks whether to connect it. It remembers a no.
- Your agent can connect KillerMCP to an AI app you installed later, such as Antigravity, or disconnect one. On Linux, `killermcp-configure` does the same for a single app.
- `killermcp_describe_tool` shows everything one tool takes, for AI apps that don't show the tools they load.
- `killer_create_pdf` can make the PDF from a local HTML file, with the pictures, fonts and CSS files from that file's own folder.
- `killer_create_pdf` takes an author, subject and keywords, has settings for the heading and the plain styles, and answers with the page count.
- With KillerPDF 2.0.2 or later, `killerpdf_set_metadata` also sets the producer.
- With KillerPDF 2.0.3 or later, `killerpdf_import_form_data` also fills a form from a JSON or CSV file.
- With KillerBench 2.0.1 or later, `killerbench_knowledge` names the makers of network, PCI, USB, Bluetooth and UEFI devices without a knowledge pack.
- With KillerScan 2.0.3 or later, `killerscan_mac_vendor` says when a MAC address is a made-up one.

## [2.0.2] - 2026-12-27

2.0.2 gives scans of large networks the time they need and makes PDFs on a PC without Microsoft Edge.

### Fixed

- KillerScan reports of a `/23` or `/22` network no longer stop after 60 seconds without a result. They get up to 180 seconds, or 10 to 300 with the new `timeout` setting.
- With KillerScan 2.0.2, a scan that runs out of time keeps the devices it found and names the ones it had no time to check.
- PDFs of folder listings keep all their columns when a name or path is long, and long web addresses are no longer cut off at the edge of the page.
- On a PC where Windows' permission prompt is switched off, setup now connects the AI apps.
- On a small screen, a long message no longer pushes setup's buttons under the taskbar.

### Changed

- The tools that create PDFs work on a PC without Microsoft Edge, where KillerPDF 1.9 or later makes the PDF. Their answer says so, and text KillerPDF can't lay out yet, such as Arabic or Hindi, is refused.
- The app icon has the same outline, blood lines and shadow as the other Killer apps' new icons.

## [2.0.1] - 2026-12-22

2.0.1 gives agents a short list of discovery tools instead of every tool at once, adds Antigravity support, and fixes setup and Linux problems.

### Security

- Tool results no longer leak protected files reached through `\\?\` paths or folder links into a protected store.
- File reads refuse Antigravity's `mcp_config.json` files, desktop profile, session and account files, workspace MCP settings and the recovery copies setup leaves, and agent writes refuse `_agents` and `_agent` customization folders.

### Fixed

- `format_sql` refuses SQL that is nested too deeply instead of stopping the whole MCP server, and formats statements up to its full 4,096 characters.
- KillerBench's evidence, knowledge, review and catalog tools no longer make some model services refuse the request.
- Linux: KillerMCP starts and connects clients when two environment variables differ only in case, such as `http_proxy` and `HTTP_PROXY`.
- Setup installs again when an earlier uninstall left its signed setup file behind, instead of refusing because the file is unregistered.
- Setup asks you to close an open setup window from 2.0.0 or earlier before it installs, because closing that window later deletes the new setup file.
- Setup shows its error and warning messages after you confirm an uninstall or update, instead of closing without them.
- Setup reads a client's settings again when the client creates or deletes them at the same moment.
- Linux: creating a Killendar appointment reaches the open Killendar instead of timing out, and asks you to open Killendar when it is closed.
- Linux: client settings follow `HOME` and `XDG_CONFIG_HOME`, and new settings folders are private to your account.
- YAML output keeps Windows and less common line breaks inside text, and keys such as `a *b` read back correctly. `format_yaml` takes indent sizes 2 to 9, because 1 and 10 always failed.
- `convert_toml` writes dates and times as they appear in the TOML instead of as internal date fields.
- A blank client settings variable no longer puts client settings in the current folder.

### Changed

- The tool list starts with six discovery tools. Agents search, load and unload groups that match killertools.net's categories and each installed app, and the client is told when the list changes. `--all-tools` or `KILLERMCP_ALL_TOOLS=1` lists everything as before.
- Uninstall no longer starts a hidden PowerShell to delete its own setup file. Setup moves the file to your Temp folder, and the next KillerMCP install or uninstall deletes it.
- Updated the KillerTools engine, with CronExpressionDescriptor 2.53.0, Jint 4.18.2, Markdig 1.8.0, QRCoder 1.10.0, Sphere10.HashLib4CSharp 3.2.8, Tomlyn 2.11.6 and YamlDotNet 18.1.2.

### Added

- Setup and `killermcp-configure` detect Antigravity and register KillerMCP in `~/.gemini/config/mcp_config.json`, or `~/.gemini/antigravity/mcp_config.json` when only that legacy file is present. Uninstall removes KillerMCP from both files.
- `killermcp_run_readonly` and `killermcp_run_tool` run any installed tool by name without loading it, with the same argument, path and approval checks as a direct call.

## [2.0.0] - 2026-12-19

2.0.0 runs on Linux, describes every tool argument to your agent, speaks the current MCP version, and reaches more of KillerNotes, KillerPDF, KillerBench and KillerShell.

### Security

- File reads on Windows also refuse Google Cloud, GitHub CLI, PostgreSQL and .NET user secrets, Terraform and Yarn credentials, and Bash, Python, Node and database history. The git settings of submodules and worktrees are refused as well.
- `killershell_storage_report` leaves out protected folders and files, and the registry tool refuses Windows account secrets under every control set.

### Fixed

- A malformed request no longer stops the whole MCP server.
- One client's unusable settings no longer stop KillerMCP from connecting or disconnecting the others.
- Scan results and saved scan reports say when the device limit cut the list.
- A KillerBench check can be saved as a note, and a failed or cancelled scan can no longer be saved as an empty report.
- Large saved versions of a note can be read with `killernotes_version_get`.
- App timeouts, oversized files, long text with emoji and photo calculations out of range explain what went wrong.
- Working copies of documents left behind by a forced stop are cleaned up.
- The Chocolatey package no longer puts `KillerMCP-Setup.exe` on the PATH.
- The WinGet manifest leaves out `DisplayVersion`, which only repeated the package version.
- KillerBench repair messages name App Settings, where KillerBench 1.1.1 keeps the KillerMCP options, as well as the About window older versions use.
- `check_pdf_signatures_local` says when a PDF is not found instead of calling it too large.

### Changed

- Every tool argument has a description, and many tool descriptions are clearer about limits and defaults.
- Results show accented letters, symbols and other scripts as plain text instead of escape codes.
- Panes in the setup, update, repair and confirmation windows are lighter than the window behind them, and the tray menu is lighter too, so each one stands out.

### Added

- The setup, update, repair approval and signing windows and the notification area menu follow your Windows display language, in 28 languages. Arabic, Hebrew, Persian and Urdu read right to left.
- KillerMCP supports MCP 2026-07-28 and still works with clients that use the older versions.
- KillerNotes tools move a note to the trash, convert it between Markdown and rich text, export every note, import a folder of notes and save a vault backup, when the installed KillerNotes supports them.
- `killerpdf_preview_redaction` shows what a redaction would remove without writing a file. With KillerPDF 1.9.5 or newer, the PDF tools that read a document also take its password.
- `killerbench_check` offers 76 more read-only checks, covering printing, Windows Update, installers, storage, firewall, proxy and network settings. Each appears when the installed KillerBench has it.
- `killershell_read_event_log` can return one level, or only the entries among the newest 100 that match a text.
- The MCP host runs on Linux, with the KillerTools utilities, file tools and KillerScan's command line. A `.deb` and an `.rpm` install KillerMCP in `/opt/KillerMCP`, and a `.tar.gz` runs from any folder. They carry their own .NET runtime and connect agent clients with `killermcp-configure register`. KillerScan, KillerPDF, KillerNotes, Killendar and KillerShot 2.0.1 or newer are found by themselves when installed under `/opt`. Agent file rules cover Linux credential stores, system folders, links and network mounts. PDF creation and tools that need the Windows approval window are not available there yet.

## [0.9.8] - 2026-12-10

0.9.8 makes PDF signing ask you first, keeps agent writes out of instruction and settings files, and adds six more lookup languages.

### Security

- `killerpdf_sign` asks you to approve each signature in a KillerMCP window first. The window names the source, the signed copy, the certificate, the timestamp server and any text printed on the page, keeps each value the agent chose on its own line, and never shows the certificate password.
- Agent writes refuse dot-folders such as `.claude` and `.git`, agent instruction files such as `CLAUDE.md` and `AGENTS.md`, PowerShell profile folders and build configuration files such as `Directory.Build.props` and `global.json`.
- Agents save new files only into the user's Downloads, Documents, Desktop, Pictures, Videos, Music and Temp folders. More folders can be listed in `%LOCALAPPDATA%\KillerMCP\output-folders.json`.
- Folder results such as extracted attachments are checked file by file before they appear. A link, a dot-name, an instruction file, a file Windows would run or a macro-enabled Office file stops the whole result.
- File reads refuse PowerShell history, Thunderbird, FileZilla, WinSCP and rclone profiles, Cargo, Gradle and Maven credentials, repository `.git\config` files and the KillerNotes and Killendar data folders.
- DNS lookups refuse names longer than host names need and are limited to 30 a minute, so an agent cannot spell much of a secret into lookups.
- `build_powershell_command` doubles the Unicode single quotes PowerShell also accepts, so a value can no longer break out of its quotes.
- `markdown_to_html` escapes raw HTML and keeps links and images only for http, https and mailto addresses.
- `json_to_csv` quotes fields per RFC 4180 and prefixes cells that look like formulas with an apostrophe.

### Fixed

- Store preflight checks the listing updater before publication, and Store updates use the installer with its runtime bundled.

### Changed

- Updated the KillerTools engine, with System.Security.Cryptography.Pkcs 10.0.16, libphonenumber-csharp 9.0.45, Markdig 1.4.2, QRCoder 1.8.1, Tomlyn 2.10.2 and YamlDotNet 18.1.1.
- Updated the .NET build tools to 10.0.16.

### Added

- Lookup tools answer in Swedish (`sv`), Korean (`ko`), Arabic (`ar`), Hebrew (`he`), Persian (`fa`), Urdu (`ur`), Hindi (`hi`) and Indonesian (`id`), from the updated KillerTools reference catalogs.
- `lookup_cve` knows Java4Shell, HTTP2Shell, NemesIIS, IIS2Bleed, Ruby2Shell, NGINX2Root and NFS2ROOT. The error, event, port, Exchange NDR, HTTP status and Microsoft 365 license lookups gained Windows Update, Intune enrollment, Schannel, Netlogon, High Volume Email, AWS load balancer and unbundled Teams entries.
- Port lookups describe the newer firewall ports in every supported language. A few Group Policy, Exchange, Microsoft 365, error and event labels no longer fall back to English.

## [0.9.7] - 2026-11-21

0.9.7 catches the KillerScan and KillerShot tools up with their new releases, ships the updated KillerTools engine and closes the findings from a review of the read-only tools.

### Security

- The offline PDF signature check no longer downloads certificates, so a crafted PDF cannot make it contact a host.
- Read tools refuse agent and MCP client settings and their backups, Claude Desktop's profile, Vault and Terraform tokens, and NuGet credentials.
- Folder walks refuse a root that contains a credential store, so KillerBench's large file and duplicate listings never name or hash what is inside one.
- The KillerScan report tools now say they reach the network, like the scan they run.
- generate_otp_secret_private makes 160-bit secrets.
- bcrypt_private verifies only standard 60-character hashes with a cost from 4 to 14.

### Fixed

- generate_meta_tags writes the value as an encoded content attribute.
- calculate_ipv4_subnet counts two usable hosts for a /31 network.
- convert_date_time refuses an ObjectId that is not 24 hexadecimal digits.

### Changed

- check_pdf_signatures_local reports revocationStatus. A signature counts as verified only when revocation data already cached on this PC says it is good, since the check no longer goes online.
- bip39_private takes 12 to 24 word phrases, not only 12.
- killerscan_local_network and killerscan_mac_vendor read KillerScan 1.9.6's JSON answers instead of its text output.
- killerscan_watch_hosts takes up to 60 checks at intervals of up to 60 seconds, the same limits KillerScan has.
- The KillerBench scan and repair recover descriptions say what each one records.
- killershot_record leaves the clipboard alone unless the call asks for a copy, now that KillerShot 1.2.1 recordings follow Copy file to clipboard.

### Added

- crypt_text_private encrypts with authenticated AES-GCM, and it still decrypts legacy CryptoJS ciphertext.
- killerscan_list_history and killerscan_history_run read KillerScan's saved History, and a run can be compared with its baseline.
- killerscan_export_report_html saves KillerScan's own HTML report in the theme you pick.
- killerscan_scan_network takes a timeout from 10 to 300 seconds.
- With KillerScan 1.9.6, killerscan_local_network also names the adapter, whether it is wireless and its link speed.
- With KillerShot 1.2.1, new tools export, copy, open, note, move and delete a capture by its id from killershot_recent. Deletes need confirmDelete.
- With KillerShot 1.2.0, new tools list, create, rename and delete collections.

## [0.9.6] - 2026-11-18

0.9.6 lets setup run elevated again, so WinGet can validate and install it.

### Fixed

- Setup refuses only the SYSTEM account now. The 0.9.5 refusal of every administrator token made WinGet's install validation fail with exit code 11.

### Security

- An elevated administrator run installs the program files but no longer configures agent clients, because that step writes settings through links and starts agent CLIs from the account's PATH. Setup warns and asks for a normal run to connect clients. Chocolatey still de-elevates and connects them as before.

## [0.9.5] - 2026-11-18

0.9.5 catches the KillerPDF tools up with KillerPDF 1.9.5 and closes the findings from a full security review of the host, setup and release pipeline.

### Security

- Rebuild elevated repairs from the catalog, run only the KillerBench CLI in Program Files, and show the target, kind and exact command in the approval window.
- Refuse paths that lead back to this PC, unreadable path components, moved destinations, credential stores and secret registry keys.
- Save only inert file types with the Internet zone, load native code from System32, and start apps in an empty folder.
- Keep host diagnosis on local hosts, require public https timestamp servers, and say what each tool sends to the network.
- Refuse to run setup or the configurator as administrator, take a per-user install lease, and register only the bundled KillerMCP.exe.
- Treat altered client entries as different, accept update endpoints and release links only from GitHub, expire stamps from the future, quote arguments exactly and scope notice names to the signed-in account.
- Check the browser companion token in constant time and before a connection takes a working slot, so idle local connections cannot lock out the page.
- Download updates into their own folder and stage notes privately.
- Sign the programs inside the installer and every library in the Store package, check the Store download hash and publisher before submission, and publish WinGet and Chocolatey packages only from a protected release environment and the validated tag.
- Run only the verified Chocolatey setup copy on uninstall, refuse prerelease packages, and keep publishing keys off command lines.
- Lock NuGet packages so a changed package fails the build.

### Fixed

- Setup grows to fit the .NET runtime notice. The Update behavior dropdown used to be cut off when the runtime was missing.
- Preserve client configuration during migration, bound startup requests and update responses, and avoid deleting unrelated installer files.
- Send calendar appointment details through the local app pipe and warn before retrying an uncertain save.
- Skip one client whose settings cannot be read instead of failing setup.
- Bundle the SQL formatter, MAC vendor data, and font notices with Windows installers.

### Changed

- Hidden-data removal and the `keepHidden` option require KillerPDF 1.9.5. Redaction fails when marked content requires rasterization and rasterization is disabled.
- The Chocolatey package installs per user, and from an elevated shell it runs setup as the signed-in account's standard token.
- Explain where browser capture data goes and bound camera recordings before transfer.
- Require standard 128-bit entropy for the host's 12-word BIP39 tool.
- Use authenticated encryption and support all standard BIP39 lengths with the updated engine. Continue to read legacy CryptoJS ciphertext.

### Added

- `killerpdf_export` writes a reflowable EPUB 3 book with KillerPDF 1.9.5 or later.
- `killerpdf_pdfua` checks a PDF against PDF/UA-1, or PDF/UA-2 when the file declares it, with KillerPDF 1.9.5 or later.

## [0.9.4] - 2026-11-14

0.9.4 fixes stalled tool calls and encrypted-app workflows, expands data handling, and uses Windows administrator approval for repairs.

### Security

- Require Windows administrator approval through UAC for repairs and return elevated results through a private, process-verified pipe.
- Bound structured-text parsing and PDF signature inspection, and report changes after signing.
- Close child input pipes, block switch-shaped queries and protect settings, Startup, installed programs and network paths.
- Pin the update publisher's signing key and prevent silent downgrades or installation during active repairs.

### Fixed

- Read unlocked encrypted Notes vaults and calendars through supported app pipes, and warn before retrying uncertain note writes.
- Create PDFs reliably under agent clients, publish complete files atomically and clean up private browser sessions.
- Keep local tools responsive during app calls, cancel network lookups and preserve valid unreachable-host results.
- Stop stalled client registration and its child processes during setup.
- Preserve update choices made during downloads and select the installer matching the installed runtime.
- Honor capture sound preferences, mask likely registry and event secrets, and correct tool permission annotations.
- Prevent clipping of the repair approval window's shadow and clarify its instructions.

### Changed

- Accept PDFs up to 512 MiB, merge up to 1,000 inputs and process larger JSON and text reports.
- Add maintained fuzz and data-move drivers, broader regression checks and pinned WinGet validation.

### Added

- Save ordinary text directly to new files in Downloads with `write_text_file_local`; text needs no Base64 conversion.
- Add capability-gated Notes templates, trash and version reads, restoration, pinning and tag and group organization.
- `killerpdf_convert_book` converts EPUB and DjVu books to PDF with KillerPDF 1.9.3 or later.
- Expanded the port reference with 58 firewall and network appliance entries for common MSP platforms.

## [0.9.3] - 2026-11-03

KillerMCP 0.9.3 brings the small setup back for GitHub, WinGet and Chocolatey, and gives the Microsoft Store its own setup with the .NET runtime inside.

### Fixed

- `KillerMCP-Setup.exe` is about 12 MB again and uses the installed .NET 10 Desktop Runtime. WinGet and Chocolatey install the runtime as a dependency, and a silent install without it returns exit code 10.
- The Microsoft Store installs `KillerMCP-Store.exe`, which carries its own .NET runtime, so Store installs still succeed on computers without .NET 10.
- An installation that carries its own runtime updates with `KillerMCP-Store.exe`, so an update never leaves it needing .NET 10.

## [0.9.2] - 2026-11-03

KillerMCP 0.9.2 installs on computers that do not have .NET 10, including Microsoft Store installs.

### Fixed

- Setup carries its own .NET runtime, so a silent install no longer stops with exit code 10 on a computer without the .NET 10 Desktop Runtime. WinGet and Chocolatey no longer install the runtime as a separate dependency.
- A stalled update download ends at its three-minute limit even when the connection ignores the cancel request.

### Changed

- The update window runs on .NET Framework 4.8, which ships with Windows, so it carries no runtime and setup stays about 46 MB.

## [0.9.1] - 2026-11-01

KillerMCP 0.9.1 reaches KillerScan 1.9.0's Locations, scan settings and adapter choice.

### Fixed

- Bookmark input files follow the network path restrictions before they are opened.
- Setup refuses installation and leftover cleanup paths redirected through links or junctions.
- Failed client registration preserves settings and names any completed registrations that need review.
- Client settings stay locked while an update is written, with a recovery copy for interrupted updates.

### Changed

- `killershell_list_processes` and `killershell_list_services` with `detail` now mask more secret shapes: any switch named for a password, token, secret, API key or credential, URL passwords, `AccountKey`, `SharedAccessKey`, `SharedAccessSignature` and `client_secret` values, whole Authorization header values for every scheme, and brace or quoted connection string values. Masking is best effort, and the tool descriptions say that detail can still expose secrets in unusual forms.

### Added

- KillerBench exposes capability-gated evidence, knowledge, review and catalog tools, MSI code lookup, and more focused diagnostics. File inputs respect agent path restrictions; existing repair consent and exclusions remain in place.
- `killershell_storage_report` reports the largest folders and files under one directory and appears with KillerShell 1.5.1 or later. It only reads folder sizes.
- `killershell_list_processes` and `killershell_list_services` take `detail` and `filter` when the installed KillerShell offers them. Older KillerShell versions keep the plain listings.
- `killerpdf_set_metadata`, `killerpdf_set_bookmarks`, `killerpdf_add_comment`, `killerpdf_delete_comments` and `killerpdf_crop` appear with KillerPDF 1.9.2 or later.
- `killerpdf_print` takes `duplex` and `reverse` with KillerPDF 1.9.2 or later, and `killerpdf_fix_orientation`, `killerpdf_straighten` and `killerpdf_render_separations` take `password`.
- `killerscan_list_locations` lists KillerScan's saved Locations with the name or ID a scan takes. It reads only and sends no network traffic.
- `killerscan_scan_network` and `killerscan_probe_host` take `location`, `skip` and `adapter` when the installed KillerScan offers them. A scan with `location` uses that Location's saved names and types and records the run there, and its result says whether the save worked and passes on KillerScan's baseline and new-device notes. `skip` lists the checks to turn off, and `adapter` sends every probe from one connected adapter.

## [0.9.0] - 2026-10-31

KillerMCP 0.9.0 adds KillerShot text recognition, QR reading, image edits, recording controls and library search, improves KillerPDF compatibility, and brings its windows onto the shared theme.

### Fixed

- `killerpdf_optimize` offers signature invalidation only with KillerPDF 1.9.1 or newer. Older or unidentified versions keep ordinary optimization.
- `killerpdf_search_text` returns its hits and an `unreadablePages` list when KillerPDF 1.9.1 or newer could not read some pages, instead of reporting the search as failed.
- PDF printing allows up to 15 minutes for large jobs instead of stopping after three.

### Added

- KillerShot 1.1.1 or newer can read image text and QR codes, list OCR languages, save image edits to a new file, control a running recording, and search the capture library. Each feature also requires its advertised command; canceling a recording requires explicit discard consent.

### Changed

- Setup, the uninstall prompt, the update window, the repair approval window and the tray menu use the KillerUI Black theme with the Magenta accent instead of their own copies of its colors, so buttons, lists, menus and scroll bars match the rest of the Killer Tools family.

## [0.8.0] - 2026-10-21

KillerMCP 0.8.0 makes repairs, scans, passwords, recordings and updates safer, checks every tool call before it runs, and finds KillerScan's tools again.

### Fixed

- A KillerBench repair is reported as completed only when its full result shows KillerBench verified the change. An empty, malformed, cut-off or failed result is uncertain and locks further repairs, a lock file that cannot be read keeps repairs locked, and turning repairs off while a desktop approval is open stops the repair.
- Every tool call is checked against the tool's published inputs before anything runs. Unknown, missing, mistyped, too long and out of range values are refused, and arguments that are not an object are rejected.
- A scan with no target is held to the same 1,024 addresses as one with a target. KillerMCP checks the detected local network first and refuses a larger one instead of letting KillerScan scan all of it. Network scans, scan notes and scan PDFs report the range and the number of addresses probed, and a target must be four dotted numbers, so shorthand such as 192.168.1 is refused.
- PDF passwords and the signing certificate password never go on KillerPDF's command line. KillerPDF tools offer password inputs only with KillerPDF 1.9 or later, which takes them on standard input; with an older KillerPDF the tools work without passwords.
- KillerShot recordings have no sound unless the agent asks for it, instead of following KillerShot's saved setting, which can include the microphone. Screenshots are saved only where asked, and a copy goes into KillerShot's capture library only on request.
- Note text reaches KillerNotes in a file instead of on its command line whenever KillerNotes supports it, including short notes.
- Setup refuses an installation manifest that names a file outside the KillerMCP folder, through a parent path, drive, stream, device name or link, before it reads or deletes anything, and leaves alone a folder that holds a link or junction instead of following it.
- The update window downloads the installer and its checksum from the same release, refuses a download far larger than an installer, and gives up on one that stops arriving after three minutes. Right before it starts the installer, it checks the file again while holding it open so it cannot be replaced, and starts it only if it is setup for the offered version.
- A bcrypt compare is refused when the hash asks for a cost above 14, the most hashing allows, instead of running for seconds or longer.
- KillerMCP refuses a message larger than 16 MiB without reading it whole, runs at most 32 tool calls at once, and returns an error instead of a result too large to send.
- Requests that arrive together can no longer start more than four KillerBench jobs, and old jobs and unused repair previews are kept to a fixed number.
- KillerScan tools are found again with KillerScan 1.8.2 and later, and scan reports are offered only when KillerScan's scan tools are.
- KillerPDF tools return long document information and search results whole as data instead of cutting them into invalid JSON, and warnings KillerPDF prints while creating a file, such as bookmarks or form fields that could not be kept, reach the agent.
- KillerPDF before 1.9 is no longer offered the split rules and flatten color options it does not support.
- Cross-app tools that read a PDF take files up to the same 64 MiB as the KillerPDF tools.
- The printer repair describes what it does: it clears offline mode on the listed queues.
- KillerMCP no longer offers KillerBench recipe repairs, which KillerBench refuses to run from a full scan, so the action could never succeed.
- The note export tool lists RTF, which KillerNotes already exports.
- The privacy policy explains that tool results go to the connected agent client, which may send them to its AI provider.

### Changed

- Reorganized the app into Features, Services and Models, with a root project and solution and fewer supporting libraries.

### Added

- Added Slovenian reference lookup results.

## [0.7.1] - 2026-10-20

### Fixed

- Setup releases its inherited installation-folder lock before replacing files during an update.
- WinGet publishing registers PSGallery when the build runner is missing it.
- Releases temporarily skip Microsoft Store checks and submission.
- Dry runs reject an undated changelog or a mismatched release date before building.

## [0.7.0] - 2026-10-20

### Fixed

- Updates install only when they are signed with the KillerMCP publisher's certificate from its certificate authority, with every certificate in the chain checked for revocation. A file trusted by Windows but signed by someone else, or by another authority's certificate in the same name, is refused, and an update whose check cannot finish waits for the next one.
- Setup registers agent clients all or nothing. A conflict in one client changes none, and a failure partway puts back the clients already changed. Uninstall removes KillerMCP from every client it can and lists the ones it could not change instead of stopping.
- Client settings that are empty or have trailing commas are read normally. A settings file with comments, such as Gemini CLI's, is left untouched and setup shows the exact entry to add.
- PDFs made from notes, reports and agent content render fully offline. A note with a refresh, base, frame, script or remote image can no longer redirect the page, reach a server or file share, or stop the PDF from being created.
- PDF passwords and the signing certificate password reach KillerPDF on standard input instead of its command line, where other programs and process logs could read them, when the installed KillerPDF supports it. Older KillerPDF versions still get them as before.
- File tools open network paths, mapped drives and links to them only on servers in the local network or listed in `%LOCALAPPDATA%\KillerMCP\network-servers.json`, so an agent cannot send your Windows sign-in to an outside server. Device paths are refused.
- KillerMCP answers right away when it starts, even when a Killer app is slow, hung or broken. Apps are asked for their commands in parallel, and one that does not answer is left out instead of delaying or closing the server. An app KillerMCP is still asking for its commands when the agent client closes it is stopped instead of left behind.
- A long tool call no longer holds up other requests. Calls run side by side, a client can cancel one and its app process stops, and a malformed line no longer closes KillerMCP.
- A tool call returns as soon as its app finishes, even when the app leaves a helper process running, instead of waiting for the timeout.
- The browser companion starts only when a browser tool is first used and keeps serving pages when other connections stall. Its page reports errors instead of failing silently, says when editor content is too large to send, describes the signature area to screen readers, and accepts a typed name as a signature.
- Agents can no longer turn on KillerBench repairs themselves. No tool may write into the KillerMCP or KillerBench settings folders, by any path, and the first repair after the KillerBench repair setting appears or changes asks for approval on the desktop.
- Only one KillerMCP window runs a KillerBench repair at a time. A repair lock that cannot be saved still blocks repairs in that window, and the result says the lock was not saved. A repair hold that cannot be opened is reported and no longer blocks later repairs. A repair that has started finishes even if the agent client closes or cancels the request, and KillerMCP stays open until it ends, so the PC is not left half repaired. A repair cancelled while it waits for approval on the desktop is recorded as not approved.
- Tools check page ranges, DPI, note IDs and MAC addresses before running an app, and a number sent as text gets a clear error. Saving PDF pages as notes reports the notes already made when a later page fails, and a failed MAC vendor lookup is reported as an error.
- Uninstall closes a running KillerMCP before removing it instead of failing partway and leaving a broken folder, and setup can now uninstall or reinstall over a folder an earlier uninstall left half removed.
- Setup closes running hosts right before it replaces the folder, so a host an agent client restarts during an upgrade no longer stops it. A finished install is no longer reported as failed when the old copy cannot be removed yet; the next install clears it.
- Setup reinstalls when its copy beside the install folder was deleted or quarantined, ends a client configuration that stops responding instead of waiting forever, and treats an unreadable update preference as the default instead of failing at every sign-in.
- Downloaded update installers no longer pile up in the temporary folder.
- Client settings keep their other entries as written instead of escaping their characters, a settings file that is a link stays a link, and a change a client saves while setup is updating its file is kept. Codex installed with npm is found and registered with the program built for the PC's processor, and a Codex that cannot be started or restored gets a clear message with the command to run.
- KillerMCP no longer closes when a client asks for something it does not offer, such as resource templates. It answers with a standard error, replies to ping, and treats tools/call without arguments as an empty set.
- The update window keeps other settings in the preferences file and shows a message when your choice cannot be saved instead of closing. After a failed automatic download its Open release button opens the release page, and Update now is unavailable while a download is already running, even when a newer update notice arrives during it, so a second installer no longer starts.
- Screen readers name the close buttons in setup and the Future updates choice in the update window, the .NET runtime download link in setup works from the keyboard, and the uninstall confirmation cancels on Enter or Escape instead of uninstalling.
- Uninstalling the Chocolatey package fails with instructions when KillerMCP's setup copy is missing, instead of reporting success and leaving KillerMCP and its agent connections in place.
- KillerMCP still reports a new release when it cannot save its update status, and the status file the update window reads is replaced whole instead of rewritten in place.
- A silent install or update that finds KillerMCP running exits with 1618, which Intune, Configuration Manager and RMM tools retry, instead of a general failure.

## [0.6.1] - 2026-10-19

### Fixed

- Updates started from an agent client such as Codex finish installing. Setup no longer stops partway when the client closes the KillerMCP hosts it replaces.
- The update window stays open when the agent client that started KillerMCP closes it.
- An update notice that closes before it opens is offered again at the next check instead of a day later.
- An update that cannot install shows why instead of closing silently.

## [0.6.0] - 2026-10-19

### Added

- Setup lets you choose whether updates are checked, downloaded, or installed automatically, and keeps your existing choice during upgrades.
- KillerShot tools list monitors and windows, take screenshots of a monitor, every monitor, a window or a rectangle, record MP4 or GIF for a set time, list recent captures, open an image in the KillerShot editor, and read KillerShot's settings.
- KillerPDF tools cover its 1.9 commands: optimize, page numbers and Bates stamps, booklets and n-up sheets, bookmarks from headings, Convert Scan to Text, reverse, upright, straighten and divide pages, partial rasterizing, redaction, protection, signing with a trusted timestamp, export to Word, Excel, PowerPoint, HTML, Markdown, text and JSON, Office to PDF, data merge, text replacement, form data, field recognition, XFA conversion, form flattening, macros, scanning, layers, attachments, portfolios, links, contents pages, page labels and the initial view.
- KillerPDF reports cover print production, signatures, layers, portfolios, comments, navigation, measurements, separations, attachments, recognized fields and structural comparison.
- killerpdf_split splits by page count, equal parts, bookmark level or file size, and killerpdf_flatten takes color mode, compression and a scanned look.
- killerpdf_scan_to_text can write each converted word as scanned beside it as text for review, and keep the words a review names as scanned.
- killerpdf_save_text_as_note exports a PDF's text as Markdown and saves it as one KillerNotes note.
- killerpdf_save_report_as_note saves a KillerPDF report, such as a PDF's signatures, comments, measurements or preflight findings, as a KillerNotes note.
- killernotes_export_notes_pdf exports several KillerNotes notes into one PDF, in the order given.
- killerpdf_images_to_pdf turns PNG, JPEG, TIFF, BMP and GIF images, such as KillerShot captures, into one PDF.

### Changed

- The keyboard focus outline is a thin solid ring in the theme accent instead of a thick dotted line, and uses the text color where the accent would be too faint to see.

### Fixed

- Silent installs refuse a setup without a valid signature and return 1625 instead of installing.
- Split and data merge reject file name templates that could write outside the output folder.
- Keyboard focus stays visible on setup, update, and repair buttons.
- The Claude plugin starts on Windows clients with the default PowerShell execution policy.
- KillerPDF tools recognize current command help, preserve renamed macro PDFs, and write folder outputs across drives. Bates stamping rejects duplicate file names.
- Reports and notes use a file when escaped text would exceed the command line, support up to 500,000 characters, and clean up failed handoffs.
- KillerShot captures always save a file, and monitor, image, PDF, macro, and signature inputs match their advertised validation.
- The startup update check honors the saved update behavior.
- Release dry runs stop before building when local main has not been pushed or differs from origin.

## [0.5.1] - 2026-10-14

### Added

- killerpdf_verify_install checks every installed KillerPDF program file against the SHA-256 hashes in its payload manifest and reports missing, changed, or extra files.
- Later and the close button keep an offered update in the notification area, where the KillerMCP icon reopens the update window, opens the release notes, or exits.
- The update window lists what is new in the offered version, and its version number and Full release notes link open that release on GitHub.

### Changed

- Setup and the update window show the KillerMCP version alone under the wordmark, centered and a size larger, matching the KillerPDF installer.
- The setup sidebar labels its app list "Works with" in one line instead of a three-line description, so seven apps fit above the footer, and lists KillerShot in teal.
- Release builds now publish and check the native package once instead of twice.

### Fixed

- Updated System.Security.Cryptography.Pkcs to 10.0.13 in the KillerTools engine for the GHSA-846f-f764-76mx and GHSA-2fmv-rv2c-59x7 advisories.
- Upgrades repair an uninstall entry that overlapping installs left at an older version, when the signed setup copy matches the installed files, instead of failing with a changed setup file error.
- Agent clients that start several KillerMCP hosts at once now get one update window instead of one per host, and a later notice brings the open window forward.
- The update and repair approval windows show the KillerMCP icon and their own name on the taskbar instead of a generic KillerMCP.Notify button.
- Installer and update-notifier icon buttons expose their tooltip names to screen readers and show keyboard focus.
- Silent installs return specific Windows error codes and reject a second concurrent install instead of reporting a general failure.

## [0.5.0] - 2026-10-12

0.5.0 brings KillerMCP to WinGet and Chocolatey and hardens the host against failed tools and untrusted PDF content.

### Added

- Added WinGet and Chocolatey packages, submitted automatically when a release is published.

### Changed

- Network report PDFs now return the scan target and device count, and network report notes use the same device table as the PDF.
- Capped the tool call log at 5 MB with one rolled-over file, and recorded how long each call took.
- Added KillerBench to the installer's supported app list.

### Fixed

- Blocked scripts and remote content in agent-generated PDFs.
- Kept KillerMCP running when a tool fails unexpectedly or an unknown tool is called.
- Limited KillerNotes content to 30,000 characters and returned a clear error for requests too large to pass to an app.
- Matched the setup dialog's title icon placement, caption height and padding to the current family dialogs.
- Hovered action buttons in the installer and the update and repair prompts fill with the accent gradient, and the Later and Deny buttons stay neutral on hover.

## [0.4.0] - 2026-10-11

### Added

- Added KillerBench tools for offline code lookups, read-only checks and full diagnostic scans, with long scans returned as jobs to poll and save as notes.
- Added guarded KillerBench repairs that stay off until the user turns them on in the KillerMCP section of the KillerBench About window.
- Required a fresh preview token, Windows administrator approval and, for disruptive repairs, a desktop approval window before any repair runs.
- Ran one repair at a time, recorded each request in a local action log, and locked further repairs after an uncertain result until the user clears the lock.

### Changed

- Set the wordmark in Punktype and Lacquer and the window headings, footer and setup text in Killer Sans, with the family title bar wordmark, grain and close button in setup.

### Fixed

- Made the release script publish by default, with `-DryRun` for local verification.
- Kept app icons sharp at fractional display DPI and app zoom.
- Restored the textured finish on the setup sidebar, setup frame and uninstall and error dialogs.
- Drew rounded button outlines without nicks at the corners.
- Smoothed the wordmark text in the update window, colored its MCP fuchsia, titled it "Update KillerMCP" when no update is selected and showed the new version in its title bar.
- Gave the installer and uninstaller their own taskbar buttons, labeled "KillerMCP Installer" and "Uninstall KillerMCP", with the app icon.

## [0.3.5] - 2026-09-30

### Added

- Labeled tool effects for MCP clients and recorded local tool call history without arguments or results.

### Fixed

- Allowed upgrades when a trusted prior setup file is newer than its stale uninstall entry.

## [0.3.4] - 2026-09-28

### Fixed

- Checked for signed updates at Windows sign-in even when the MCP host cannot start.

## [0.3.3] - 2026-09-28

### Fixed

- Removed the extra ASP.NET Core runtime requirement from the Windows host.
- Registered Claude Desktop through the configuration file used by Windows packaged installations.

## [0.3.2] - 2026-09-28

### Fixed

- Showed the KillerMCP name in Claude Desktop and clarified setup and restart guidance.
- Removed the misleading topology diagram from KillerScan PDF reports.

## [0.3.1] - 2026-09-28

### Fixed

- Matched the Windows installer and setup dialogs to black surfaces with fuchsia accents.

## [0.3.0] - 2026-09-28

### Added

- Added Killendar appointment creation through its open, unlocked calendar.
- Added a Black/Fuchsia Windows updater with a large KillerMCP icon and controls to disable checks, check and ask, download and ask, or install automatically.
- Added KillerNotes tools for reading, writing, organizing, coloring, image import, history, links, statistics, and file export through the open app.
- Added cross app workflows for PDF creation, note export, network reports, agenda reports, directory reports, and PDF page image notes.

### Fixed

- Update checks now refresh hourly instead of keeping a stale release result for a full day.

## [0.2.1] - 2026-09-27

0.2.1 expands KillerShell file and Windows inspection through the shared MCP connection.

### Added

- Added read-only KillerShell tools for file browsing, text reading, file hashing, processes, services, event logs, registry keys, and drives.

## [0.2.0] - 2026-09-27

0.2.0 replaces the bundled Node server with a smaller native .NET 10 host.

### Added

- Added the native KillerTools engine, daily update checks, and complete KillerScan command coverage.

### Changed

- Rebuilt the host, client registration, installer, repair, upgrade, and uninstall paths for native .NET 10.

## [0.1.1] - 2026-09-26

0.1.1 expands KillerPDF automation and makes local app discovery safer.

### Added

- Added KillerPDF tools for extraction, splitting, decryption, rendering, flattening, printing, OCR, resaving, render benchmarking, page editing, document details, and text search.

### Fixed

- Prevented incompatible older KillerNotes, Killendar, and KillerShell installations from opening during tool discovery.

## [0.1.0] - 2026-09-26

0.1.0 introduces one local MCP connection for KillerTools and the Killer app family.

### Added

- Added all 81 KillerTools website utilities through one installed local connection.
- Added automatic tool discovery for KillerPDF, KillerScan, KillerNotes, KillerShell, and Killendar.
- Added registration for Codex, Claude Code, Claude Desktop, Cursor, GitHub Copilot, Gemini CLI, and Windsurf.
- Added the signed Windows installer and Installed Apps uninstall entry.
