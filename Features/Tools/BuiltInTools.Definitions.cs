using System.Reflection;
using System.Text.Json;
using KillerMCP.Services.Mcp;
using KillerTools.Engine.Security;

namespace KillerMCP.Features.Tools;

internal static partial class BuiltInTools
{
    internal const string SpeedTestDescription = "Test the internet speed of this computer: download, upload, latency idle and under load, and jitter, to Cloudflare's nearest server. Takes about 30 seconds and can use up to 200 MB of data, so run it only when asked.";

    private static readonly bool HasUpdatedSecurityFormats = typeof(Bip39).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Any(attribute => attribute.Key == "KillerTools.SecurityFormats" && attribute.Value == "2");

    public static object[] Definitions { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsLinux()
        ? AllDefinitions
        : AllDefinitions.Where(tool => (string?)tool.GetType().GetProperty("name")!.GetValue(tool)
            is not ("decode_file_base64_local" or "write_text_file_local")).ToArray();

    private static object[] AllDefinitions =>
    [
        Tool(ToolSafety.ReadOnly, "text_statistics", "Count characters, words, lines, and UTF-8 bytes.", new { text = StringSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "convert_case", "Write text in every common case at once, such as lower, UPPER, camelCase, PascalCase, snake_case, CONSTANT_CASE and kebab-case.", new { text = StringSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "encode_base64", "Encode text as Base64.", new { text = StringSchema(), urlSafe = BooleanSchema(false) }, ["text"]),
        Tool(ToolSafety.ReadOnly, "decode_base64", "Decode Base64 as text.", new { encoded = StringSchema(), urlSafe = BooleanSchema(false) }, ["encoded"]),
        Tool(ToolSafety.ReadOnly, "text_to_ascii_binary", "Convert text to binary, eight bits for each byte. Letters outside ASCII are written as UTF-8.", new { text = StringSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "ascii_binary_to_text", "Convert binary to text, from ASCII or UTF-8 bytes.", new { binary = StringSchema() }, ["binary"]),
        Tool(ToolSafety.ReadOnly, "draw_ascii_text", "Draw text as large ASCII art letters in a bundled FIGlet font.", new { text = new { type = "string", minLength = 1, maxLength = 128 }, font = new { type = "string", minLength = 1, maxLength = 40, pattern = "^[A-Za-z0-9_ '-]+$", @default = "Standard" }, width = new { type = "integer", minimum = 20, maximum = 200, @default = 80 } }, ["text"]),
        Tool(ToolSafety.ReadOnly, "search_emoji", "Find emoji characters by name, group, keyword, or Unicode code point.", new { query = new { type = "string", minLength = 1, maxLength = 80 }, limit = new { type = "integer", minimum = 1, maximum = 30, @default = 10 } }, ["query"]),
        Tool(ToolSafety.ReadOnly, "arabic_to_roman", "Convert an integer to Roman numerals.", new { number = IntegerSchema(1, 3999) }, ["number"]),
        Tool(ToolSafety.ReadOnly, "roman_to_arabic", "Convert Roman numerals to an integer.", new { roman = StringSchema() }, ["roman"]),
        Tool(ToolSafety.ReadOnly, "text_to_nato_alphabet", "Convert text to the NATO phonetic alphabet.", new { text = StringSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "convert_integer_base", "Convert an integer between number bases 2 to 64, such as binary, octal, decimal and hexadecimal.", new { value = StringSchema(), fromBase = IntegerSchema(2, 64), toBase = IntegerSchema(2, 64) }, ["value", "fromBase", "toBase"]),
        Tool(ToolSafety.ReadOnly, "convert_temperature", "Convert a temperature to Kelvin, Celsius, Fahrenheit, Rankine, Delisle, Newton, Reaumur and Romer at once.", new { value = NumberSchema(), scale = EnumSchema("kelvin", "celsius", "fahrenheit", "rankine", "delisle", "newton", "reaumur", "romer") }, ["value", "scale"]),
        Tool(ToolSafety.ReadOnly, "calculate_percentage", "Find a percent of a number, what percent one number is of another, or the percent change between two numbers.", new { mode = EnumSchema("percent_of", "what_percent", "change"), x = NumberSchema(), y = NumberSchema() }, ["mode", "x", "y"]),
        Tool(ToolSafety.ReadOnly, "escape_html_entities", "Escape text so it is safe to place in HTML.", new { text = StringSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "unescape_html_entities", "Turn HTML entities such as &amp; and &lt; back into plain characters.", new { text = StringSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "markdown_to_html", "Convert Markdown to HTML.", new { markdown = StringSchema() }, ["markdown"]),
        Tool(ToolSafety.ReadOnly, "format_sql", "Format SQL in a chosen dialect. Does not run it.", new { sql = StringSchema(), language = new { type = "string", @enum = new[] { "bigquery", "db2", "hive", "mariadb", "mysql", "n1ql", "plsql", "postgresql", "redshift", "spark", "sql", "sqlite", "tsql" }, @default = "sql" }, keywordCase = EnumSchema("upper", "lower", "preserve"), indentStyle = EnumSchema("standard", "tabularLeft", "tabularRight"), useTabs = BooleanSchema(false) }, ["sql"]),
        Tool(ToolSafety.ReadOnly, "convert_date_time", "Convert a date and time to ISO 8601, ISO 9075, RFC 3339, RFC 7231, Unix seconds, milliseconds, UTC, a MongoDB ObjectId and an Excel serial number at once. A value without a time zone is read as this computer's local time.", new { value = StringSchema(), inputFormat = EnumSchema("iso8601", "iso9075", "rfc3339", "rfc7231", "unix_seconds", "timestamp_ms", "utc", "mongo_object_id", "excel") }, ["value", "inputFormat"]),
        LookupTool(ToolSafety.ReadOnly, "lookup_exchange_ndr", "Look up Exchange and Microsoft 365 mail bounce (NDR) codes, such as 5.7.1, with their causes and fixes."),
        LookupTool(ToolSafety.ReadOnly, "lookup_group_policy", "Look up Windows Group Policy settings by name or topic, with their policy path, registry value, default and recommended setting."),
        LookupTool(ToolSafety.ReadOnly, "lookup_http_status", "Look up what an HTTP status code means, by number or words."),
        LookupTool(ToolSafety.ReadOnly, "lookup_m365_sku", "Look up Microsoft 365 license SKUs by product name, SKU name or GUID."),
        LookupTool(ToolSafety.ReadOnly, "lookup_port_protocol", "Look up which service uses a network port, or which port a service uses."),
        LookupTool(ToolSafety.ReadOnly, "lookup_windows_error", "Look up what a Windows error code means, such as 0x80070005, by code or words."),
        LookupTool(ToolSafety.ReadOnly, "lookup_windows_event", "Look up what a Windows Event ID means, such as 4625, by ID or words."),
        Tool(ToolSafety.ReadOnly, "list_killer_modules", "List the KillerTools PowerShell modules, commands, install text, and repository links.", new { name = new { type = "string", maxLength = 80 } }, []),
        Tool(ToolSafety.ReadOnlyOpenWorld, "list_killer_scripts", "List KillerScripts names, descriptions, and download links from GitHub.", new { query = new { type = "string", maxLength = 80, @default = "" } }, []),
        Tool(ToolSafety.ReadOnly, "search_powershell_cmdlets", "Find PowerShell cmdlets in a built-in catalog by name or purpose. Does not run commands.", new { query = new { type = "string", minLength = 1, maxLength = 80 }, limit = new { type = "integer", minimum = 1, maximum = 20, @default = 10 } }, ["query"]),
        Tool(ToolSafety.ReadOnly, "get_powershell_cmdlet", "Get a cataloged PowerShell cmdlet's parameters and example snippets. Does not run commands.", new { cmdlet = new { type = "string", minLength = 1, maxLength = 80 } }, ["cmdlet"]),
        Tool(ToolSafety.ReadOnly, "build_powershell_command", "Assemble a PowerShell command from a cataloged cmdlet. Returns text only and never executes it. Review scriptblock parameters before use.", new { cmdlet = new { type = "string", minLength = 1, maxLength = 80 }, parameters = new { type = "object", maxProperties = 20, additionalProperties = new { oneOf = new object[] { new { type = "string", maxLength = 512 }, new { type = "boolean" } } }, @default = new { } } }, ["cmdlet"]),
        Tool(ToolSafety.ReadOnly, "diff_text", "Compare two texts of up to 1,000,000 characters and 200 lines each.", new { left = LargeTextSchema(), right = LargeTextSchema() }, ["left", "right"]),
        Tool(ToolSafety.ReadOnly, "format_json", "Prettify JSON5-compatible text of up to 1,000,000 characters with optional key sorting.", new { text = LargeTextSchema(), indentSize = new { type = "integer", minimum = 0, maximum = 10, @default = 3 }, sortKeys = BooleanSchema(true) }, ["text"]),
        Tool(ToolSafety.ReadOnly, "minify_json", "Minify JSON5-compatible text of up to 1,000,000 characters.", new { text = LargeTextSchema() }, ["text"]),
        Tool(ToolSafety.ReadOnly, "diff_json", "Compare two JSON5-compatible documents of up to 1,000,000 characters each.", new { left = LargeTextSchema(), right = LargeTextSchema(), onlyDifferences = BooleanSchema(true) }, ["left", "right"]),
        Tool(ToolSafety.ReadOnly, "convert_xml_json", "Convert XML to JSON or JSON5-compatible text to XML.", new { text = StructuredTextSchema(), direction = EnumSchema("xml_to_json", "json_to_xml") }, ["text", "direction"]),
        Tool(ToolSafety.ReadOnly, "format_xml", "Indent XML so it is easy to read.", new { text = StructuredTextSchema(), indentSize = new { type = "integer", minimum = 0, maximum = 10, @default = 2 }, collapseContent = BooleanSchema(true) }, ["text"]),
        Tool(ToolSafety.ReadOnly, "convert_json", "Convert JSON5-compatible text of up to 1,000,000 characters to YAML or TOML.", new { text = LargeTextSchema(), to = EnumSchema("yaml", "toml") }, ["text", "to"]),
        Tool(ToolSafety.ReadOnly, "convert_yaml", "Convert YAML text to JSON or TOML. Aliases and merge keys (<<) are written out.", new { text = StructuredTextSchema(), to = EnumSchema("json", "toml") }, ["text", "to"]),
        Tool(ToolSafety.ReadOnly, "convert_toml", "Convert TOML text to JSON or YAML.", new { text = StructuredTextSchema(), to = EnumSchema("json", "yaml") }, ["text", "to"]),
        Tool(ToolSafety.ReadOnly, "format_yaml", "Prettify YAML with optional key sorting.", new { text = StructuredTextSchema(), indentSize = new { type = "integer", minimum = 2, maximum = 9, @default = 2 }, sortKeys = BooleanSchema(false) }, ["text"]),
        Tool(ToolSafety.ReadOnly, "generate_meta_tags", "Generate Open Graph and Twitter card meta tags for a web page.", new { type = EnumSchema("website", "article", "book", "profile", "music.song", "music.album", "music.playlist", "music.radio_station", "video.movie", "video.episode", "video.tv_show", "video.other"), fields = new { type = "object", maxProperties = 30, additionalProperties = new { type = "string", maxLength = 1024 } } }, []),
        Tool(ToolSafety.ReadOnlyOpenWorld, "search_gifs", "Search for GIFs online and return links and titles. The search words go to the KillerTools GIF service.", new { query = new { type = "string", minLength = 1, maxLength = 80 }, limit = new { type = "integer", minimum = 1, maximum = 20, @default = 10 } }, ["query"]),
        Tool(ToolSafety.AdditiveOpenWorld, "open_browser_companion_local", "Get the private local page for browser, camera, editor, and signature tools.", new { }, []),
        Tool(ToolSafety.ReadOnly, "get_browser_device_information_local", "Read live device and browser information from the local companion page.", new { }, []),
        Tool(ToolSafety.ReadOnly, "get_browser_keycode_local", "Read the most recent keyboard event from the local companion page.", new { }, []),
        Tool(ToolSafety.ReadOnly, "get_browser_html_local", "Read the current HTML editor content from the local companion page.", new { }, []),
        Tool(ToolSafety.ReadOnly, "get_browser_signature_local", "Read the drawn signature PNG from the local companion page.", new { }, []),
        Tool(ToolSafety.ReadOnly, "get_browser_camera_local", "Read the photo or video captured in the local companion page.", new { }, []),
        Tool(ToolSafety.ReadOnly, "describe_cron", "Check a cron expression and say in plain English when it runs.", new { expression = new { type = "string", minLength = 1, maxLength = 128 }, use24HourTimeFormat = BooleanSchema(true), dayOfWeekStartIndexZero = BooleanSchema(true) }, ["expression"]),
        Tool(ToolSafety.ReadOnly, "calculate_nd_exposure", "Calculate exposure time with a neutral density filter.", new { baseSeconds = NumberSchema(), stops = NumberSchema() }, ["baseSeconds", "stops"]),
        Tool(ToolSafety.ReadOnly, "calculate_exposure_equivalence", "Calculate equivalent shutter speed after an aperture change.", new { shutterSeconds = NumberSchema(), originalAperture = PositiveSchema(), targetAperture = PositiveSchema() }, ["shutterSeconds", "originalAperture", "targetAperture"]),
        Tool(ToolSafety.ReadOnly, "calculate_depth_of_field", "Calculate near and far focus limits, total depth of field and hyperfocal distance for a lens.", new { focalLengthMm = PositiveSchema(), aperture = PositiveSchema(), focusDistance = PositiveSchema(), focusUnit = EnumSchema("m", "ft"), circleOfConfusionMm = PositiveSchema() }, ["focalLengthMm", "aperture", "focusDistance", "focusUnit", "circleOfConfusionMm"]),
        Tool(ToolSafety.ReadOnly, "generate_svg_placeholder", "Generate an SVG placeholder image.", new { width = IntegerSchema(1, 4096), height = IntegerSchema(1, 4096), fontSize = new { type = "integer", minimum = 1, maximum = 512, @default = 26 }, bgColor = new { type = "string", pattern = "^#[0-9a-fA-F]{6}$", @default = "#cccccc" }, fgColor = new { type = "string", pattern = "^#[0-9a-fA-F]{6}$", @default = "#333333" }, useExactSize = BooleanSchema(true), customText = new { type = "string", maxLength = 256, @default = "" } }, ["width", "height"]),
        Tool(ToolSafety.ReadOnly, "generate_qr_code", "Generate a QR code as SVG for text, a link or a Wi-Fi network. Wi-Fi credentials are part of the encoded output.", new { mode = EnumSchema("text", "wifi"), text = new { type = "string", minLength = 1, maxLength = 1024 }, wifi = WifiQrSchema(), foreground = new { type = "string", pattern = "^#[0-9a-fA-F]{6}$", @default = "#000000" }, background = new { type = "string", pattern = "^#[0-9a-fA-F]{6}$", @default = "#ffffff" }, errorCorrectionLevel = new { type = "string", @enum = new[] { "low", "medium", "quartile", "high" }, @default = "medium" } }, ["mode"]),
        Tool(ToolSafety.ReadOnly, "calculate_chmod", "Calculate octal and symbolic Unix permissions.", new { permissions = PermissionSetSchema() }, ["permissions"]),
        Tool(ToolSafety.ReadOnly, "expand_ipv4_range", "Find the smallest covering CIDR block for an IPv4 address range.", new { startIp = new { type = "string", maxLength = 15 }, endIp = new { type = "string", maxLength = 15 } }, ["startIp", "endIp"]),
        Tool(ToolSafety.ReadOnly, "calculate_ipv4_subnet", "Calculate IPv4 network information.", new { address = new { type = "string", minLength = 1, maxLength = 32 } }, ["address"]),
        Tool(ToolSafety.ReadOnly, "generate_ipv6_ula", "Generate IPv6 unique local address ranges from a MAC address.", new { macAddress = new { type = "string", pattern = "^([0-9a-fA-F]{2}:){5}[0-9a-fA-F]{2}$" }, timestampMs = new { type = "integer", minimum = 0L, maximum = 8_640_000_000_000_000L } }, ["macAddress"]),
        Tool(ToolSafety.ReadOnly, "json_to_csv", "Convert an array of JSON objects to CSV.", new { rows = new { type = "array", minItems = 1, maxItems = 100, items = new { type = "object" } } }, ["rows"]),
        Tool(ToolSafety.ReadOnly, "parse_url", "Parse a URL into its parts and query parameters.", new { url = StringSchema() }, ["url"]),
        Tool(ToolSafety.ReadOnly, "parse_user_agent", "Read the browser, engine, operating system, device and processor from a User-Agent string.", new { userAgent = new { type = "string", minLength = 1, maxLength = 1024 } }, ["userAgent"]),
        Tool(ToolSafety.ReadOnly, "parse_phone_number", "Check a phone number and return its country, type, and international, national and E.164 forms.", new { phone = new { type = "string", minLength = 1, maxLength = 64, pattern = "^[0-9 +\\-()]+$" }, defaultCountry = new { type = "string", minLength = 2, maxLength = 2 } }, ["phone"]),
        Tool(ToolSafety.ReadOnly, "convert_color", "Convert a color to hex, RGB, HSL, HWB, LCH, CMYK and its closest name at once.", new { color = new { type = "string", minLength = 1, maxLength = 128 } }, ["color"]),
        Tool(ToolSafety.ReadOnly, "lookup_mac_vendor", "Find the maker of a network device from its MAC address. Works offline.", new { macAddress = new { type = "string", minLength = 6, maxLength = 24, pattern = "^[0-9a-fA-F.:-]+$" } }, ["macAddress"]),
        Tool(ToolSafety.ReadOnlyOpenWorld, "lookup_domain_dns", "Query a domain's public DNS records through Cloudflare DNS.", new { name = new { type = "string", minLength = 4, maxLength = 253 }, type = EnumSchema("A", "AAAA", "MX", "TXT", "CNAME", "NS", "CAA", "SRV") }, ["name"]),
        Tool(ToolSafety.ReadOnlyOpenWorld, "lookup_domain_rdap", "Look up a domain's public registration through RDAP: status, registration and expiry dates, nameservers and DNSSEC.", new { domain = new { type = "string", minLength = 4, maxLength = 253 } }, ["domain"]),
        Tool(ToolSafety.ReadOnlyOpenWorld, "compare_dns_resolvers", "Ask Cloudflare and Google for the same DNS record and say whether their answers agree, with the time to live of each. Shows whether a DNS change has arrived.", new { name = new { type = "string", minLength = 4, maxLength = 253 }, type = EnumSchema("A", "AAAA", "MX", "TXT", "CNAME", "NS", "CAA", "SRV") }, ["name"]),
        Tool(ToolSafety.ReadOnlyOpenWorld, "lookup_ip_address", "Find who an IP address belongs to, from the registry that gave it out. That is mostly an internet provider, not the person using it, and registries have no city. Without an address, get this computer's own public IP address, provider and approximate city, which can be missing.", new { address = new { type = "string", minLength = 2, maxLength = 45 } }, []),
        Tool(ToolSafety.AdditiveOpenWorld, "test_internet_speed", SpeedTestDescription, new { }, []),
        Tool(ToolSafety.ReadOnlyOpenWorld, "lookup_cve", "Look up a CVE ID or search terms in the National Vulnerability Database through a KillerTools service. Returns bounded vulnerability summaries and named multi-CVE exploit chains.", new { query = new { type = "string", minLength = 2, maxLength = 80 } }, ["query"]),
        Tool(ToolSafety.ReadOnly, "generate_spf_record", "Build an SPF TXT record and count the DNS lookups it needs.", new { providers = StringArraySchema(15), ipAddresses = StringArraySchema(20), enforcement = EnumSchema("-all", "~all", "?all") }, []),
        Tool(ToolSafety.ReadOnly, "generate_dmarc_record", "Build a DMARC TXT record.", new { policy = EnumSchema("reject", "quarantine", "none"), subdomainPolicy = EnumSchema("reject", "quarantine", "none", ""), percentage = new { type = "integer", minimum = 0, maximum = 100, @default = 100 }, ruaEmails = StringArraySchema(5), rufEmails = StringArraySchema(5), adkim = EnumSchema("", "s"), aspf = EnumSchema("", "s") }, []),
        Tool(ToolSafety.ReadOnly, "parse_email_headers", "Parse message headers, delivery hops, authentication results, and spam signals.", new { headers = new { type = "string", minLength = 1, maxLength = 16_384 } }, ["headers"]),
        Tool(ToolSafety.ReadOnly, "test_regex", "Match text using safe RE2 syntax.", new { pattern = new { type = "string", minLength = 1, maxLength = 256 }, text = new { type = "string", maxLength = 4096 }, global = BooleanSchema(true), ignoreCase = BooleanSchema(false), multiline = BooleanSchema(false), dotAll = BooleanSchema(false) }, ["pattern", "text"]),
        Tool(ToolSafety.ReadOnly, "encode_file_base64_local", "Read a local file and return a bounded Base64 representation.", new { path = new { type = "string", minLength = 1, maxLength = 1024 } }, ["path"]),
        Tool(ToolSafety.Destructive, "decode_file_base64_local", "Decode up to 4 MiB of Base64 content to a new file directly in Downloads. Existing files are never overwritten.", new { path = new { type = "string", minLength = 1, maxLength = 1024 }, base64 = new { type = "string", minLength = 1, maxLength = 5_592_408 } }, ["path", "base64"]),
        Tool(ToolSafety.Destructive, "write_text_file_local", "Save ordinary text as a new UTF-8 file directly in your Downloads folder. Accepts up to 1,000,000 characters and 4 MiB. Existing files are never overwritten.", new { path = new { type = "string", minLength = 1, maxLength = 1024 }, text = new { type = "string", maxLength = 1_000_000 } }, ["path", "text"]),
        Tool(ToolSafety.ReadOnly, "check_pdf_signatures_local", "Inspect up to 32 signatures in a local PDF of at most 8 MB. Report signature integrity, whole-document coverage and changes after the last signature. Uncovered appended bytes prevent a verified result. The check never goes online, so verified also needs revocationStatus good from revocation data already cached on this PC. Without it, revocationStatus is unknown and verified is false, while authenticity and integrity are still reported.", new { path = new { type = "string", minLength = 1, maxLength = 1024 } }, ["path"]),
        Tool(ToolSafety.ReadOnly, "otp_private", "Generate or verify a six-digit HOTP or TOTP code locally.", new { secret = new { type = "string", minLength = 8, maxLength = 128 }, mode = EnumSchema("totp", "hotp"), counter = new { type = "integer", minimum = 0L, maximum = 9_007_199_254_740_991L }, timeStep = new { type = "integer", minimum = 15, maximum = 300, @default = 30 }, code = new { type = "string", pattern = "^\\d{6}$" } }, ["secret"]),
        Tool(ToolSafety.ReadOnly, "generate_otp_secret_private", "Generate a random Base32 OTP secret and an otpauth URI locally.", new { issuer = new { type = "string", minLength = 1, maxLength = 128, @default = "killer-tools" }, account = new { type = "string", minLength = 1, maxLength = 128, @default = "demo-user" } }, []),
        Tool(ToolSafety.ReadOnly, "generate_ulids", "Generate up to 100 ULIDs.", new { count = new { type = "integer", minimum = 1, maximum = 100, @default = 1 } }, []),
        Tool(ToolSafety.ReadOnly, "generate_uuids", "Generate up to 100 UUIDs.", new { version = EnumSchema("NIL", "v1", "v3", "v4", "v5"), count = new { type = "integer", minimum = 1, maximum = 100, @default = 1 }, name = new { type = "string", maxLength = 128 }, @namespace = new { type = "string", maxLength = 36 } }, []),
        Tool(ToolSafety.ReadOnly, "generate_lorem_ipsum", "Generate Lorem Ipsum placeholder text.", new { paragraphCount = new { type = "integer", minimum = 1, maximum = 10, @default = 1 }, sentencePerParagraph = new { type = "integer", minimum = 1, maximum = 10, @default = 3 }, wordCount = new { type = "integer", minimum = 1, maximum = 20, @default = 10 }, startWithLoremIpsum = BooleanSchema(true), asHTML = BooleanSchema(false) }, []),
        Tool(ToolSafety.ReadOnly, "parse_jwt_private", "Decode a JWT locally without claiming to verify its signature.", new { token = new { type = "string", minLength = 3, maxLength = 16_384 } }, ["token"]),
        Tool(ToolSafety.ReadOnly, "generate_rsa_keypair_private", "Generate an RSA PEM key pair locally.", new { bits = EnumSchema("2048", "3072", "4096") }, []),
        Tool(ToolSafety.ReadOnly, "crypt_text_private", HasUpdatedSecurityFormats ? "Encrypt with authenticated AES-GCM or decrypt legacy CryptoJS ciphertext locally." : "Decrypt legacy CryptoJS ciphertext locally.", new { value = new { type = "string", maxLength = 44000 }, secret = new { type = "string", maxLength = 8192 }, algorithm = HasUpdatedSecurityFormats ? EnumSchema("AES-GCM", "AES", "TripleDES", "Rabbit", "RC4") : EnumSchema("AES", "TripleDES", "Rabbit", "RC4"), action = HasUpdatedSecurityFormats ? EnumSchema("encrypt", "decrypt") : EnumSchema("decrypt") }, ["value", "secret", "action"]),
        Tool(ToolSafety.ReadOnly, "hash_text_private", "Hash text locally with MD5, RIPEMD-160, SHA-1, SHA-2 or SHA-3.", new { value = new { type = "string", maxLength = 8192 }, algorithm = EnumSchema("MD5", "RIPEMD160", "SHA1", "SHA3", "SHA224", "SHA256", "SHA384", "SHA512"), encoding = EnumSchema("Bin", "Hex", "Base64", "Base64url") }, ["value"]),
        Tool(ToolSafety.ReadOnly, "hmac_private", "Calculate an HMAC for a message locally.", new { value = new { type = "string", maxLength = 8192 }, secret = new { type = "string", maxLength = 8192 }, algorithm = EnumSchema("MD5", "RIPEMD160", "SHA1", "SHA3", "SHA224", "SHA256", "SHA384", "SHA512"), encoding = EnumSchema("Bin", "Hex", "Base64", "Base64url") }, ["value", "secret"]),
        Tool(ToolSafety.ReadOnly, "bcrypt_private", "Hash or compare a string with bcrypt locally.", new { value = new { type = "string", maxLength = 8192 }, action = EnumSchema("hash", "compare"), rounds = new { type = "integer", minimum = 4, maximum = 14, @default = 10 }, hash = new { type = "string", maxLength = 128 } }, ["value", "action"]),
        Tool(ToolSafety.ReadOnly, "bip39_private", HasUpdatedSecurityFormats ? "Generate or convert a standard BIP39 mnemonic locally." : "Generate or convert a 12-word BIP39 mnemonic locally.", new { entropy = new { type = "string", pattern = HasUpdatedSecurityFormats ? "^[0-9a-fA-F]{32}(?:[0-9a-fA-F]{8}){0,4}$" : "^[0-9a-fA-F]{32}$" }, mnemonic = new { type = "string", minLength = 1, maxLength = 512 }, language = EnumSchema("English", "Czech", "French", "Italian", "Japanese", "Korean", "Portuguese", "Spanish", "Chinese simplified", "Chinese traditional") }, []),
        Tool(ToolSafety.ReadOnly, "analyze_password_private", "Estimate password strength and crack time locally.", new { password = new { type = "string", maxLength = 8192 } }, ["password"]),
        Tool(ToolSafety.ReadOnly, "generate_password_private", "Generate a random, pronounceable or encoded password, or a passphrase, locally.", new { mode = EnumSchema("random", "passphrase", "pronounceable", "format"), length = new { type = "integer", minimum = 8, maximum = 128, @default = 20 }, uppercase = BooleanSchema(true), lowercase = BooleanSchema(true), numbers = BooleanSchema(true), symbols = BooleanSchema(true), excludeAmbiguous = BooleanSchema(true), requireOneOfEach = BooleanSchema(true), wordCount = new { type = "integer", minimum = 1, maximum = 16, @default = 6 }, wordSeparator = new { type = "string", maxLength = 8, @default = "-" }, capitalizeWords = BooleanSchema(true), appendNumber = BooleanSchema(false), format = EnumSchema("hex", "base64", "base64url", "uuid") }, []),
        Tool(ToolSafety.ReadOnly, "evaluate_math", "Evaluate a bounded arithmetic expression.", new { expression = new { type = "string", minLength = 1, maxLength = 256 } }, ["expression"]),
        Tool(ToolSafety.ReadOnly, "list_film_stocks", "List the film stocks and IDs that calculate_reciprocity accepts.", new { }, []),
        Tool(ToolSafety.ReadOnly, "calculate_reciprocity", "Correct a long metered exposure for a film stock's reciprocity failure.", new { filmStockId = new { type = "string", minLength = 1, maxLength = 64 }, meteredSeconds = new { type = "number", minimum = 0.0001, maximum = 3600 } }, ["filmStockId", "meteredSeconds"]),
        Tool(ToolSafety.ReadOnly, "list_film_development_options", "List the films, developers and dilutions that calculate_film_development accepts.", new { }, []),
        Tool(ToolSafety.ReadOnly, "calculate_film_development", "Calculate film development time and the developer and water volumes for a tank.", new { filmName = new { type = "string", minLength = 1, maxLength = 128 }, developerId = new { type = "string", minLength = 1, maxLength = 32 }, dilutionIndex = new { type = "integer", minimum = 0, maximum = 10 }, baseSeconds = new { type = "number", minimum = 1, maximum = 10_000 }, temperatureC = new { type = "number", minimum = 10, maximum = 42 }, pushPullStops = new { type = "number", minimum = -5, maximum = 5, @default = 0 }, tankMl = new { type = "number", minimum = 100, maximum = 2000, @default = 500 } }, ["filmName", "developerId"]),
        Tool(ToolSafety.ReadOnlyOpenWorld, "killermcp_update_status", "Check the installed KillerMCP version and whether a newer release is available.", new { }, []),
        Tool(ToolSafety.ReadOnly, "killermcp_list_ai_apps", "List the AI apps on this computer that KillerMCP can connect to, such as Claude, Codex, Cursor, Gemini CLI and Antigravity, and which ones are connected.", new { }, []),
        Tool(ToolSafety.Destructive, "killermcp_connect_ai_app", "Connect KillerMCP to another AI app on this computer, or disconnect it, when the user asks for it. It changes that app's MCP settings, and the app has to be restarted afterwards.", new { app = EnumSchema(AiApps), action = EnumSchema("connect", "disconnect", "never") }, ["app"]),
    ];

    private static object Tool(ToolSafety safety, string name, string description, object properties, string[] required) =>
        new { name, description, inputSchema = ToolParameters.Describe(name, JsonSerializer.SerializeToNode(new { type = "object", properties, required, additionalProperties = false })!), annotations = safety.Annotations };
    private static object LookupTool(ToolSafety safety, string name, string description) =>
        Tool(safety, name, description, new { query = StringSchema(), limit = new { type = "integer", minimum = 1, maximum = 20, @default = 10 }, locale = EnumSchema([.. new[] { "en" }.Concat(KillerTools.Engine.Reference.ReferenceTranslations.SupportedLocales)]) }, ["query"]);
    private static object StringSchema() => new { type = "string", maxLength = 4096 };
    private static object LargeTextSchema() => new { type = "string", maxLength = 1_000_000 };
    private static object StructuredTextSchema() => new { type = "string", minLength = 1, maxLength = 4096 };
    private static object BooleanSchema(bool defaultValue) => new { type = "boolean", @default = defaultValue };
    private static object IntegerSchema(int minimum, int maximum) => new { type = "integer", minimum, maximum };
    private static object NumberSchema() => new { type = "number" };
    private static object PositiveSchema() => new { type = "number", exclusiveMinimum = 0 };
    private static object EnumSchema(params string[] values) => new { type = "string", @enum = values };
    private static object StringArraySchema(int maximum) => new { type = "array", maxItems = maximum, items = new { type = "string" }, @default = Array.Empty<string>() };
    private static object PermissionSetSchema()
    {
        var group = new { type = "object", properties = new { read = new { type = "boolean" }, write = new { type = "boolean" }, execute = new { type = "boolean" } }, required = new[] { "read", "write", "execute" }, additionalProperties = false };
        return new { type = "object", properties = new { owner = group, group, @public = group }, required = new[] { "owner", "group", "public" }, additionalProperties = false };
    }
    private static object WifiQrSchema() => new
    {
        type = "object",
        properties = new
        {
            ssid = new { type = "string", minLength = 1, maxLength = 128 },
            password = new { type = "string", maxLength = 128, @default = "" },
            encryption = new { type = "string", @enum = new[] { "nopass", "WPA", "WEP", "WPA2-EAP" }, @default = "WPA" },
            eapMethod = new { type = new[] { "string", "null" }, @enum = new string?[] { null, "MD5", "POTP", "GTC", "TLS", "IKEv2", "SIM", "AKA", "AKA'", "TTLS", "PWD", "LEAP", "PSK", "FAST", "TEAP", "EKE", "NOOB", "PEAP" }, @default = (string?)null },
            isHiddenSSID = BooleanSchema(false),
            eapAnonymous = BooleanSchema(false),
            eapIdentity = new { type = "string", maxLength = 128, @default = "" },
            eapPhase2Method = new { type = new[] { "string", "null" }, @enum = new string?[] { null, "None", "MSCHAPV2" }, @default = (string?)null },
        },
        required = new[] { "ssid" },
        additionalProperties = false,
    };
}
