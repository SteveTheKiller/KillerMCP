namespace KillerMCP.Services.Mcp;

internal sealed record ToolGroupInfo(string Id, string Title, string Description);

internal sealed record ToolGroupSummary(string Id, string Title, string Description, int ToolCount, int LoadedCount);

/// <summary>
/// Maps every KillerMCP tool to one or more discovery groups. Built-in KillerTools utilities mirror
/// killertools.net's 9 categories; installed Killer apps each form their own group, and cross-app
/// exports live in workflows.
/// </summary>
internal static class ToolGroups
{
    public static readonly IReadOnlyList<ToolGroupInfo> Definitions =
    [
        new("windows", "Windows", "Windows errors, events, Group Policy, Exchange NDRs, M365 SKUs, PowerShell cmdlets, KillerModules and KillerScripts"),
        new("network", "Network", "DNS, RDAP, CVE lookup, IPv4 subnets and ranges, IPv6 ULA, MAC vendors, ports, email headers, SPF and DMARC"),
        new("conversion", "Conversion", "Base64, local file read/write helpers, case, color, date/time, JSON/YAML/TOML/XML, Markdown, math, Roman numerals, temperature, binary and NATO"),
        new("web", "Web", "URL, User-Agent, phone numbers, HTML entities, HTTP status codes, JSON diff, JWT, OTP, meta tags and browser companion"),
        new("text", "Text", "ASCII art, emoji search, Lorem Ipsum, text diff and text statistics"),
        new("crypto", "Crypto", "Passwords, bcrypt, BIP39, AES-GCM cipher, hashing, HMAC, RSA keys, offline PDF signature checks, ULIDs and UUIDs"),
        new("development", "Development", "chmod, cron, JSON/XML/YAML/SQL formatting and minify, JSON to CSV and regex testing"),
        new("photography", "Photography", "Depth of field, exposure equivalence, ND filters, film reciprocity and film development"),
        new("images_and_videos", "Images and videos", "GIF search, QR codes, SVG placeholders, browser camera and signature companion"),
        new("killerpdf", "KillerPDF", "PDF inspection, editing, conversion, OCR, forms, redaction, signing, printing and accessibility"),
        new("killernotes", "KillerNotes", "Search, read, create, edit, organize, tag, convert, history, import, export and vault backups"),
        new("killershot", "KillerShot", "Screenshots, MP4 and GIF recording, OCR, QR reading, image edits and capture collections"),
        new("killerscan", "KillerScan", "Local network discovery, host probes, MAC lookup, ping, route tracing, diagnostics, history and speed tests"),
        new("killerbench", "KillerBench", "Windows code lookups, diagnostic checks and scans, evidence/knowledge reviews and guarded repairs"),
        new("killershell", "KillerShell", "Read-only file search, directory listing, file info and hashing, processes, services, event logs, registry and storage reports"),
        new("killendar", "Killendar", "Calendar agenda lookup and single appointments while Killendar is open and unlocked"),
        new("workflows", "Workflows", "Cross-app exports and reports such as creating PDFs or saving scan, agenda, PDF and directory reports as notes"),
    ];

    private static readonly Dictionary<string, ToolGroupInfo> ById = Definitions.ToDictionary(group => group.Id, StringComparer.Ordinal);

    private static readonly HashSet<string> CoreTools = new(StringComparer.Ordinal)
    {
        "killermcp_list_groups",
        "killermcp_find_tools",
        "killermcp_load_tools",
        "killermcp_run_readonly",
        "killermcp_run_tool",
        "killermcp_update_status",
    };

    private static readonly HashSet<string> WorkflowTools = new(StringComparer.Ordinal)
    {
        "killer_create_pdf",
        "killernotes_export_pdf",
        "killernotes_export_notes_pdf",
        "killerscan_export_report_pdf",
        "killerscan_export_report_html",
        "killerscan_save_report_note",
        "killendar_export_agenda_pdf",
        "killendar_save_agenda_note",
        "killershell_export_directory_pdf",
        "killershell_save_directory_note",
        "killerbench_save_scan_note",
        "killerpdf_save_text_as_note",
        "killerpdf_save_report_as_note",
        "killerpdf_save_pages_as_notes",
    };

    private static readonly Dictionary<string, string[]> BuiltInGroups = new(StringComparer.Ordinal)
    {
        // Windows
        ["list_killer_scripts"] = ["windows"],
        ["list_killer_modules"] = ["windows"],
        ["lookup_exchange_ndr"] = ["windows"],
        ["lookup_group_policy"] = ["windows"],
        ["lookup_m365_sku"] = ["windows"],
        ["search_powershell_cmdlets"] = ["windows"],
        ["get_powershell_cmdlet"] = ["windows"],
        ["build_powershell_command"] = ["windows"],
        ["lookup_windows_error"] = ["windows"],
        ["lookup_windows_event"] = ["windows"],

        // Network
        ["lookup_cve"] = ["network"],
        ["lookup_domain_dns"] = ["network"],
        ["lookup_domain_rdap"] = ["network"],
        ["parse_email_headers"] = ["network"],
        ["generate_spf_record"] = ["network"],
        ["generate_dmarc_record"] = ["network"],
        ["expand_ipv4_range"] = ["network"],
        ["calculate_ipv4_subnet"] = ["network"],
        ["generate_ipv6_ula"] = ["network"],
        ["lookup_mac_vendor"] = ["network"],
        ["lookup_port_protocol"] = ["network"],

        // Conversion
        ["encode_file_base64_local"] = ["conversion"],
        ["decode_file_base64_local"] = ["conversion"],
        ["write_text_file_local"] = ["conversion"],
        ["encode_base64"] = ["conversion"],
        ["decode_base64"] = ["conversion"],
        ["convert_integer_base"] = ["conversion"],
        ["convert_case"] = ["conversion"],
        ["convert_color"] = ["conversion"],
        ["convert_date_time"] = ["conversion"],
        ["convert_json"] = ["conversion"],
        ["markdown_to_html"] = ["conversion"],
        ["evaluate_math"] = ["conversion"],
        ["calculate_percentage"] = ["conversion"],
        ["arabic_to_roman"] = ["conversion"],
        ["roman_to_arabic"] = ["conversion"],
        ["convert_temperature"] = ["conversion"],
        ["text_to_ascii_binary"] = ["conversion"],
        ["ascii_binary_to_text"] = ["conversion"],
        ["text_to_nato_alphabet"] = ["conversion"],
        ["convert_toml"] = ["conversion"],
        ["convert_xml_json"] = ["conversion"],
        ["convert_yaml"] = ["conversion"],

        // Web (open_browser_companion_local is also included in images_and_videos for camera and signature capture)
        ["open_browser_companion_local"] = ["web", "images_and_videos"],
        ["get_browser_device_information_local"] = ["web"],
        ["escape_html_entities"] = ["web"],
        ["unescape_html_entities"] = ["web"],
        ["get_browser_html_local"] = ["web"],
        ["lookup_http_status"] = ["web"],
        ["diff_json"] = ["web"],
        ["parse_jwt_private"] = ["web"],
        ["get_browser_keycode_local"] = ["web"],
        ["generate_meta_tags"] = ["web"],
        ["otp_private"] = ["web"],
        ["generate_otp_secret_private"] = ["web"],
        ["parse_phone_number"] = ["web"],
        ["parse_url"] = ["web"],
        ["parse_user_agent"] = ["web"],

        // Text
        ["draw_ascii_text"] = ["text"],
        ["search_emoji"] = ["text"],
        ["generate_lorem_ipsum"] = ["text"],
        ["diff_text"] = ["text"],
        ["text_statistics"] = ["text"],

        // Crypto
        ["generate_password_private"] = ["crypto"],
        ["bcrypt_private"] = ["crypto"],
        ["bip39_private"] = ["crypto"],
        ["crypt_text_private"] = ["crypto"],
        ["hash_text_private"] = ["crypto"],
        ["hmac_private"] = ["crypto"],
        ["analyze_password_private"] = ["crypto"],
        ["check_pdf_signatures_local"] = ["crypto"],
        ["generate_rsa_keypair_private"] = ["crypto"],
        ["generate_ulids"] = ["crypto"],
        ["generate_uuids"] = ["crypto"],

        // Development
        ["calculate_chmod"] = ["development"],
        ["describe_cron"] = ["development"],
        ["minify_json"] = ["development"],
        ["json_to_csv"] = ["development"],
        ["format_json"] = ["development"],
        ["test_regex"] = ["development"],
        ["format_sql"] = ["development"],
        ["format_xml"] = ["development"],
        ["format_yaml"] = ["development"],

        // Photography
        ["calculate_depth_of_field"] = ["photography"],
        ["calculate_exposure_equivalence"] = ["photography"],
        ["list_film_development_options"] = ["photography"],
        ["calculate_film_development"] = ["photography"],
        ["calculate_nd_exposure"] = ["photography"],
        ["list_film_stocks"] = ["photography"],
        ["calculate_reciprocity"] = ["photography"],

        // Images and videos
        ["search_gifs"] = ["images_and_videos"],
        ["get_browser_camera_local"] = ["images_and_videos"],
        ["generate_qr_code"] = ["images_and_videos"],
        ["get_browser_signature_local"] = ["images_and_videos"],
        ["generate_svg_placeholder"] = ["images_and_videos"],
    };

    public static bool IsCore(string name) => CoreTools.Contains(name);

    public static bool IsKnownGroup(string groupId) => ById.ContainsKey(groupId);

    public static ToolGroupInfo? Find(string groupId) => ById.TryGetValue(groupId, out var info) ? info : null;

    public static IReadOnlyList<string> GroupsFor(string name)
    {
        if (CoreTools.Contains(name)) return [];
        if (WorkflowTools.Contains(name)) return ["workflows"];
        if (BuiltInGroups.TryGetValue(name, out var builtIn)) return builtIn;
        var prefix = name.Split('_', 2)[0];
        if (prefix is "killerpdf" or "killernotes" or "killershot" or "killerscan" or "killerbench" or "killershell" or "killendar")
            return [prefix];
        throw new InvalidOperationException("Discovery group is missing for " + name);
    }

    public static IReadOnlyList<ToolGroupSummary> AvailableGroups(IEnumerable<string> builtInNames, IEnumerable<string> adapterNames, IReadOnlySet<string>? loadedTools = null)
    {
        var members = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var name in builtInNames.Concat(adapterNames))
        {
            foreach (var groupId in GroupsFor(name))
            {
                if (!members.TryGetValue(groupId, out var set))
                {
                    set = new HashSet<string>(StringComparer.Ordinal);
                    members[groupId] = set;
                }
                set.Add(name);
            }
        }
        var result = new List<ToolGroupSummary>();
        foreach (var definition in Definitions)
        {
            if (!members.TryGetValue(definition.Id, out var set) || set.Count == 0) continue;
            var loadedCount = loadedTools is null ? 0 : set.Count(loadedTools.Contains);
            result.Add(new ToolGroupSummary(definition.Id, definition.Title, definition.Description, set.Count, loadedCount));
        }
        return result;
    }
}
