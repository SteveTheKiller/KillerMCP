import assert from 'node:assert/strict';
import { spawn, spawnSync } from 'node:child_process';
import { rmSync } from 'node:fs';
import { createServer } from 'node:http';
import { createConnection } from 'node:net';
import { mkdir, mkdtemp, readFile, rm, symlink, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { isAbsolute, join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { brotliDecompressSync } from 'node:zlib';

if (process.argv[2]?.startsWith('--review-')) {
  const { runReview } = await import('../tests/McpProtocolReview.mjs');
  await runReview(process.argv[3], process.argv[4], process.argv[2].slice('--review-'.length), process.argv[5]);
  process.exit(0);
}

// Fixture paths are relative to the repository, so the checks run the same from any folder.
process.chdir(fileURLToPath(new URL('..', import.meta.url)));
// Tools that reach outside services would make the result depend on them, so they run only on request.
const live = process.env.KILLERMCP_LIVE_TESTS === '1';

const releaseVersion = (await readFile(resolve('KillerMCP.csproj'), 'utf8')).match(/<Version>(\d+\.\d+\.\d+)<\/Version>/)[1];
const options = new Map();
for (let index = 2; index < process.argv.length; index += 2) {
  const option = process.argv[index];
  const value = process.argv[index + 1];
  assert.ok(['--host', '--fixture', '--scratch-root'].includes(option) && value && isAbsolute(value), 'Expected --host, --fixture, or --scratch-root with an absolute path.');
  options.set(option, resolve(value));
}
const hostExecutable = options.get('--host') ?? resolve('bin/Release/net10.0', process.platform === 'win32' ? 'KillerMCP.exe' : 'KillerMCP');
const fixtureExecutable = options.get('--fixture') ?? resolve('tests/KillerMCP.Runtime.Checks/bin/Release/net10.0/KillerMCP.Runtime.Checks.exe');
const scratchRoot = options.get('--scratch-root') ?? tmpdir();
await mkdir(scratchRoot, { recursive: true });
const updateDirectory = await mkdtemp(join(scratchRoot, 'killermcp-update-'));
const mcpState = join(updateDirectory, 'state');
const benchState = join(updateDirectory, 'bench-state');
const hostArguments = ['--review-mcp-host', mcpState, benchState];
// Settings-sensitive checks use the test executable's scoped folders and the real MCP server.
// Production executable startup and identity are covered separately by the review modes above.
// However the checks end, owned hosts and their child processes stop and the fixture folder is removed.
const hosts = [];
process.on('exit', () => {
  for (const host of hosts) {
    if (host.exitCode !== null || host.signalCode !== null) continue;
    if (process.platform === 'win32') spawnSync('taskkill', ['/PID', String(host.pid), '/T', '/F'], { stdio: 'ignore' });
    else host.kill();
  }
  rmSync(updateDirectory, { recursive: true, force: true });
});
const pdfSourceOne = join(updateDirectory, 'source-one.pdf');
const pdfSourceTwo = join(updateDirectory, 'source-two.pdf');
const signedPdf = join(updateDirectory, 'signed.pdf');
await writeFile(pdfSourceOne, 'fixture one');
await writeFile(pdfSourceTwo, 'fixture two');
await writeFile(signedPdf, brotliDecompressSync(Buffer.from(await readFile(resolve('dependencies/KillerTools/tests/KillerTools.Engine.ParityHost/Data/signed-pdf.br64'), 'utf8'), 'base64')));
let updateRequests = 0;
const releaseNotes = 'Fixture summary.\n\n### Fixed\n\n- Fixture note.';
const updateServer = createServer((request, response) => {
  updateRequests++;
  response.writeHead(200, { 'Content-Type': 'application/json' });
  response.end(JSON.stringify({ tag_name: 'v99.0.0', body: releaseNotes }));
});
await new Promise(resolve => updateServer.listen(0, '127.0.0.1', resolve));
const updateAddress = updateServer.address();
const environment = {
  ...process.env,
  KILLERMCP_UPDATE_API: `http://127.0.0.1:${updateAddress.port}/latest`,
  KILLERMCP_UPDATE_CACHE: join(updateDirectory, 'status.json'),
  KILLERMCP_TOOL_CALL_LOG: join(updateDirectory, 'tool-calls.jsonl'),
  KILLERNOTES_CLI: fixtureExecutable,
  KILLERMCP_FAKE_NOTES: '1',
  KILLERMCP_FAKE_KILLENDAR: '1',
  KILLERMCP_FAKE_SHELL: '1',
  KILLERMCP_FAKE_SCAN: '1',
  KILLERMCP_FAKE_PDF: '1',
  KILLERMCP_FAKE_PDF_VERSION: '1.9.5',
  KILLERPDF_CLI: fixtureExecutable,
  KILLERSCAN_CLI: fixtureExecutable,
  KILLERSHELL_CLI: fixtureExecutable,
  KILLENDAR_CLI: fixtureExecutable,
  KILLERBENCH_CLI: fixtureExecutable,
  KILLERMCP_FAKE_BENCH: '1',
  KILLERSHOT_CLI: fixtureExecutable,
  KILLERMCP_FAKE_SHOT: '1',
  KILLERMCP_FAKE_SHOT_MARK: join(updateDirectory, 'slow-capture.done'),
  // These checks audit every tool's schema and annotations, so they read the full flat list.
  KILLERMCP_ALL_TOOLS: '1',
};
const child = spawn(fixtureExecutable, hostArguments, { stdio: ['pipe', 'pipe', 'inherit'], env: environment });
hosts.push(child);
let closing = false;
child.on('exit', code => {
  if (closing) return;
  console.error(`KillerMCP exited before the checks finished (exit code ${code}).`);
  process.exit(1);
});
let buffer = '';
const pending = new Map();
const unmatchedErrors = [];
child.stdout.setEncoding('utf8');
child.stdout.on('data', chunk => {
  buffer += chunk;
  while (buffer.includes('\n')) {
    const end = buffer.indexOf('\n');
    const message = JSON.parse(buffer.slice(0, end));
    buffer = buffer.slice(end + 1);
    if (!pending.has(message.id) && message.error) unmatchedErrors.push(message.error);
    pending.get(message.id)?.(message.error ? { error: message.error } : message.result);
    pending.delete(message.id);
  }
});
let id = 0;
// A host that stops answering fails the checks instead of holding them open.
function request(method, params = {}) {
  const requestId = ++id;
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      pending.delete(requestId);
      reject(new Error(`KillerMCP did not answer ${method} within two minutes.`));
    }, 120000);
    pending.set(requestId, result => { clearTimeout(timer); resolve(result); });
    child.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: requestId, method, params })}\n`);
  });
}

const initialized = await request('initialize', { protocolVersion: '2025-06-18' });
assert.equal(initialized.serverInfo.name, 'KillerMCP');
assert.equal(initialized.serverInfo.version, releaseVersion);
async function waitForUpdateStatus(invoke) {
  for (let attempt = 0; attempt < 100; attempt++) {
    const result = await invoke('tools/call', { name: 'killermcp_update_status', arguments: {} });
    const status = JSON.parse(result.content[0].text);
    if (status.checkedAt) return status;
    await new Promise(done => setTimeout(done, 25));
  }
  throw new Error('The background update check did not finish.');
}
assert.equal((await waitForUpdateStatus(request)).latestVersion, '99.0.0');
const cachedStatus = JSON.parse(await readFile(join(updateDirectory, 'status.json'), 'utf8'));
assert.equal(cachedStatus.LatestVersion, '99.0.0');
assert.equal(cachedStatus.Notes, releaseNotes);
const listed = await request('tools/list');
for (const tool of listed.tools) {
  assert.equal(typeof tool.annotations.readOnlyHint, 'boolean', tool.name);
  assert.equal(typeof tool.annotations.destructiveHint, 'boolean', tool.name);
  assert.equal(typeof tool.annotations.openWorldHint, 'boolean', tool.name);
}
// An agent has only the schema to go by, so every argument says what it is. The alternatives in a oneOf
// repeat the tool's own arguments, which are described once.
const undescribed = [];
const collectUndescribed = (schema, where) => {
  for (const [name, argument] of Object.entries(schema.properties ?? {})) {
    if (!argument.description?.trim()) undescribed.push(`${where}.${name}`);
    collectUndescribed(argument, `${where}.${name}`);
  }
};
for (const tool of listed.tools) collectUndescribed(tool.inputSchema, tool.name);
assert.deepEqual(undescribed, [], 'Every tool argument needs a description.');
const safety = name => listed.tools.find(tool => tool.name === name).annotations;
assert.equal(safety('killershell_read_event_log').readOnlyHint, true);
assert.equal(safety('killerscan_scan_network').readOnlyHint, false);
assert.equal(safety('killerscan_scan_network').openWorldHint, true);
assert.equal(safety('killernotes_update').destructiveHint, true);
assert.equal(safety('killendar_create_appointment').destructiveHint, false);
assert.equal(safety('killerpdf_print').destructiveHint, true);
assert.equal(safety('killerpdf_signatures').readOnlyHint, true);
assert.equal(safety('killerpdf_redact').destructiveHint, false);
assert.equal(safety('killerpdf_preview_redaction').readOnlyHint, true);
assert.equal(safety('killerpdf_sign').openWorldHint, true);
assert.equal(safety('killerbench_check').readOnlyHint, true);
assert.equal(safety('killerbench_check').openWorldHint, true);
assert.equal(safety('killerbench_repair_preview').readOnlyHint, true);
assert.equal(safety('killerbench_repair_execute').destructiveHint, true);
assert.equal(safety('decode_file_base64_local').destructiveHint, true);
assert.equal(safety('killerbench_save_scan_note').destructiveHint, false);
assert.equal(safety('killershot_list_windows').readOnlyHint, true);
assert.equal(safety('killershot_capture_monitor').readOnlyHint, false);
assert.equal(safety('killershot_capture_monitor').destructiveHint, false);
assert.equal(safety('killershot_record').openWorldHint, false);
assert.deepEqual(listed.tools.map(tool => tool.name), [
  'text_statistics', 'convert_case', 'encode_base64', 'decode_base64', 'text_to_ascii_binary',
  'ascii_binary_to_text', 'draw_ascii_text', 'search_emoji', 'arabic_to_roman', 'roman_to_arabic', 'text_to_nato_alphabet',
  'convert_integer_base', 'convert_temperature', 'calculate_percentage', 'escape_html_entities',
  'unescape_html_entities', 'markdown_to_html', 'format_sql',
  'convert_date_time', 'lookup_exchange_ndr', 'lookup_group_policy', 'lookup_http_status',
  'lookup_m365_sku', 'lookup_port_protocol', 'lookup_windows_error', 'lookup_windows_event',
  'list_killer_modules', 'list_killer_scripts',
  'search_powershell_cmdlets', 'get_powershell_cmdlet', 'build_powershell_command',
  'diff_text', 'format_json', 'minify_json', 'diff_json', 'convert_xml_json', 'format_xml',
  'convert_json', 'convert_yaml', 'convert_toml', 'format_yaml', 'generate_meta_tags', 'search_gifs',
  'open_browser_companion_local', 'get_browser_device_information_local', 'get_browser_keycode_local',
  'get_browser_html_local', 'get_browser_signature_local', 'get_browser_camera_local',
  'describe_cron', 'calculate_nd_exposure', 'calculate_exposure_equivalence',
  'calculate_depth_of_field', 'generate_svg_placeholder', 'generate_qr_code', 'calculate_chmod',
  'expand_ipv4_range', 'calculate_ipv4_subnet', 'generate_ipv6_ula', 'json_to_csv',
  'parse_url', 'parse_user_agent', 'parse_phone_number', 'convert_color', 'lookup_mac_vendor', 'lookup_domain_dns', 'lookup_domain_rdap', 'compare_dns_resolvers', 'lookup_ip_address', 'test_internet_speed', 'lookup_cve', 'generate_spf_record', 'generate_dmarc_record', 'parse_email_headers',
  'test_regex',
  'encode_file_base64_local', 'decode_file_base64_local', 'write_text_file_local', 'check_pdf_signatures_local',
  'otp_private', 'generate_otp_secret_private',
  'generate_ulids', 'generate_uuids', 'generate_lorem_ipsum',
  'parse_jwt_private',
  'generate_rsa_keypair_private', 'crypt_text_private', 'hash_text_private', 'hmac_private', 'bcrypt_private', 'bip39_private',
  'analyze_password_private', 'generate_password_private',
  'evaluate_math',
  'list_film_stocks', 'calculate_reciprocity',
  'list_film_development_options', 'calculate_film_development',
  'killermcp_update_status', 'killermcp_list_ai_apps', 'killermcp_connect_ai_app',
  'killernotes_search', 'killernotes_list', 'killernotes_get', 'killernotes_groups',
  'killernotes_tags', 'killernotes_backlinks', 'killernotes_links', 'killernotes_history',
  'killernotes_stats', 'killernotes_create', 'killernotes_update', 'killernotes_create_group',
  'killernotes_set_group_color', 'killernotes_set_title_color', 'killernotes_import_image',
  'killernotes_export',
  'killendar_agenda', 'killendar_create_appointment',
  'killershell_search_files', 'killershell_list_directory', 'killershell_file_info', 'killershell_read_text_file',
  'killershell_list_processes', 'killershell_list_services', 'killershell_read_event_log',
  'killershell_read_registry_key', 'killershell_list_drives', 'killershell_hash_file',
  'killerscan_local_network', 'killerscan_scan_network', 'killerscan_probe_host',
  'killerscan_mac_vendor', 'killerscan_ping', 'killerscan_trace_route',
  'killerscan_diagnose_host', 'killerscan_watch_hosts',
  'killerpdf_merge', 'killerpdf_extract_pages', 'killerpdf_split', 'killerpdf_decrypt',
  'killerpdf_render_pages', 'killerpdf_flatten', 'killerpdf_print', 'killerpdf_ocr',
  'killerpdf_resave', 'killerpdf_benchmark_render', 'killerpdf_rotate_pages',
  'killerpdf_delete_pages', 'killerpdf_move_pages', 'killerpdf_insert_blank_page',
  'killerpdf_duplicate_page', 'killerpdf_document_info', 'killerpdf_search_text',
  'killerpdf_optimize', 'killerpdf_number_pages', 'killerpdf_bates', 'killerpdf_booklet', 'killerpdf_nup',
  'killerpdf_auto_bookmarks', 'killerpdf_scan_to_text', 'killerpdf_reverse_pages',
  'killerpdf_fix_orientation', 'killerpdf_straighten', 'killerpdf_divide_spreads',
  'killerpdf_rasterize_region', 'killerpdf_print_production', 'killerpdf_signatures', 'killerpdf_layers',
  'killerpdf_portfolio', 'killerpdf_comments', 'killerpdf_navigation_audit', 'killerpdf_measurements',
  'killerpdf_separations', 'killerpdf_render_separations', 'killerpdf_compare_structure',
  'killerpdf_list_attachments', 'killerpdf_extract_attachments', 'killerpdf_recognize_fields',
  'killerpdf_add_form_fields', 'killerpdf_set_layer', 'killerpdf_portfolio_view', 'killerpdf_add_attachment',
  'killerpdf_edit_attachment', 'killerpdf_repair_links', 'killerpdf_table_of_contents',
  'killerpdf_page_labels', 'killerpdf_initial_view', 'killerpdf_redact', 'killerpdf_preview_redaction', 'killerpdf_protect',
  'killerpdf_export', 'killerpdf_convert_office', 'killerpdf_convert_book', 'killerpdf_data_merge', 'killerpdf_replace_text',
  'killerpdf_export_form_data', 'killerpdf_import_form_data', 'killerpdf_xfa_to_acroform',
  'killerpdf_flatten_forms', 'killerpdf_run_macro', 'killerpdf_list_macros', 'killerpdf_sign',
  'killerpdf_scan', 'killerpdf_list_scanners', 'killerpdf_images_to_pdf',
  'killerpdf_preflight', 'killerpdf_accessibility', 'killerpdf_pdfua', 'killerpdf_verify_install',
  'killerbench_code_lookup', 'killerbench_diagnostic_scopes', 'killerbench_check', 'killerbench_scan',
  'killerbench_job', 'killerbench_repair_actions', 'killerbench_repair_preview', 'killerbench_repair_execute',
  'killerbench_repair_recover', 'killerbench_save_scan_note',
  'killershot_list_monitors', 'killershot_list_windows', 'killershot_capture_monitor', 'killershot_capture_all',
  'killershot_capture_window', 'killershot_capture_region', 'killershot_record', 'killershot_recent',
  'killershot_open_in_editor', 'killershot_settings',
  'killer_create_pdf', 'killernotes_export_pdf', 'killernotes_export_notes_pdf', 'killerscan_export_report_pdf',
  'killerscan_export_report_html', 'killerscan_save_report_note', 'killendar_export_agenda_pdf', 'killendar_save_agenda_note',
  'killershell_export_directory_pdf', 'killershell_save_directory_note', 'killerpdf_save_text_as_note',
  'killerpdf_save_report_as_note',
  'killerpdf_save_pages_as_notes',
  'killermcp_list_groups', 'killermcp_find_tools', 'killermcp_describe_tool', 'killermcp_load_tools', 'killermcp_run_readonly', 'killermcp_run_tool',
]);
const templates = await request('resources/templates/list');
assert.equal(templates.error.code, -32601);
assert.deepEqual(await request('ping'), {});
const nullParams = await request('tools/call', null);
assert.equal(nullParams.error.code, -32602);
const nameless = await request('tools/call', { arguments: {} });
assert.equal(nameless.error.code, -32602);
const noArguments = await request('tools/call', { name: 'list_film_stocks' });
assert.equal(JSON.parse(noArguments.content[0].text).length, 41);
const called = await request('tools/call', { name: 'text_statistics', arguments: { text: 'hello world' } });
assert.deepEqual(JSON.parse(called.content[0].text), { characterCount: 11, wordCount: 2, lineCount: 1, byteSize: 11 });
// Every call is checked against the schema the tool advertises before anything runs.
const unexpected = await request('tools/call', { name: 'text_statistics', arguments: { text: 'abc', unexpected: true } });
assert.equal(unexpected.isError, true);
assert.match(unexpected.content[0].text, /unexpected/);
const tooLong = await request('tools/call', { name: 'text_statistics', arguments: { text: 'x'.repeat(4097) } });
assert.equal(tooLong.isError, true);
assert.match(tooLong.content[0].text, /4096/);
assert.notEqual((await request('tools/call', { name: 'text_statistics', arguments: { text: '😀'.repeat(4096) } })).isError, true);
const wrongType = await request('tools/call', { name: 'arabic_to_roman', arguments: { number: 'ten' } });
assert.equal(wrongType.isError, true);
const outOfRange = await request('tools/call', { name: 'arabic_to_roman', arguments: { number: 4000 } });
assert.equal(outOfRange.isError, true);
const missingRequired = await request('tools/call', { name: 'diff_text', arguments: { left: 'a' } });
assert.equal(missingRequired.isError, true);
assert.match(missingRequired.content[0].text, /right/);
const invalidAction = await request('tools/call', { name: 'bcrypt_private', arguments: { action: 'invalid', value: 'review-fixture', rounds: 4 } });
assert.equal(invalidAction.isError, true);
const nestedExtra = await request('tools/call', { name: 'calculate_chmod', arguments: { permissions: { owner: { read: true, write: true, execute: true, extra: true }, group: { read: true, write: false, execute: false }, public: { read: true, write: false, execute: false } } } });
assert.equal(nestedExtra.isError, true);
// Patterns follow JSON Schema: a match covers the whole value, and \d means ASCII digits only.
for (const code of ['123456\n', '١٢٣٤٥٦']) {
  const looseCode = await request('tools/call', { name: 'otp_private', arguments: { secret: 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ', mode: 'hotp', counter: 0, code } });
  assert.equal(looseCode.isError, true, JSON.stringify(code));
}
const looseColor = await request('tools/call', { name: 'generate_svg_placeholder', arguments: { width: 10, height: 10, bgColor: '#cccccc\n' } });
assert.equal(looseColor.isError, true);
const arrayArguments = await request('tools/call', { name: 'list_film_stocks', arguments: ['invalid'] });
assert.equal(arrayArguments.error.code, -32602);
// A bcrypt hash names its own cost, so a compare with a cost above what hashing allows is refused before it runs.
const costly = await request('tools/call', { name: 'bcrypt_private', arguments: { value: 'review-fixture', action: 'compare', hash: '$2a$15$abcdefghijklmnopqrstuuKGQeXj/1sQqQ5dDQnmCzdBoSg3PlMS6' } });
assert.equal(costly.isError, true);
assert.match(costly.content[0].text, /cost/);
const encoded = await request('tools/call', { name: 'encode_base64', arguments: { text: 'hé' } });
assert.deepEqual(JSON.parse(encoded.content[0].text), { encoded: 'aMOp' });
const asciiArt = await request('tools/call', { name: 'draw_ascii_text', arguments: { text: 'Killer', font: 'Circle', width: 20 } });
assert.deepEqual(JSON.parse(asciiArt.content[0].text), { art: 'Ⓚⓘⓛⓛⓔⓡ' });
const emoji = await request('tools/call', { name: 'search_emoji', arguments: { query: 'grinning face', limit: 1 } });
assert.equal(JSON.parse(emoji.content[0].text)[0].emoji, '😀');
const percentage = await request('tools/call', { name: 'calculate_percentage', arguments: { mode: 'change', x: 10, y: 12 } });
assert.deepEqual(JSON.parse(percentage.content[0].text), { value: '+20%' });
const statuses = await request('tools/call', { name: 'lookup_http_status', arguments: { query: 'not found' } });
assert.equal(JSON.parse(statuses.content[0].text)[0].code, 404);
const policies = await request('tools/call', { name: 'lookup_group_policy', arguments: { query: 'minimum password length', limit: 1 } });
assert.equal(JSON.parse(policies.content[0].text)[0].name, 'Minimum Password Length');
if (live) {
  const modules = await request('tools/call', { name: 'list_killer_modules', arguments: { name: 'pivot' } });
  assert.equal(JSON.parse(modules.content[0].text)[0].name, 'KillerPivot');
  const scripts = await request('tools/call', { name: 'list_killer_scripts', arguments: { query: 'AMORT' } });
  assert.equal(JSON.parse(scripts.content[0].text)[0].filename, 'AMORT.ps1');
}
const cmdlets = JSON.parse((await request('tools/call', { name: 'search_powershell_cmdlets', arguments: { query: 'ActiveDirectory', limit: 20 } })).content[0].text);
assert.equal(cmdlets.some(item => item.cmdlet === 'Get-ADUser'), true);
const cmdlet = JSON.parse((await request('tools/call', { name: 'get_powershell_cmdlet', arguments: { cmdlet: 'get-aduser' } })).content[0].text);
assert.equal(cmdlet.cmdlet, 'Get-ADUser');
const builtCommand = JSON.parse((await request('tools/call', { name: 'build_powershell_command', arguments: { cmdlet: 'Get-ADUser', parameters: { Identity: "O'Brien", Properties: 'DisplayName, mail' } } })).content[0].text);
assert.equal(builtCommand.command, "Get-ADUser -Identity 'O''Brien' -Properties 'DisplayName','mail'");
const vietnameseNdr = await request('tools/call', { name: 'lookup_exchange_ndr', arguments: { query: 'SPF Validation Failed', limit: 1, locale: 'vi' } });
assert.equal(JSON.parse(vietnameseNdr.content[0].text)[0].name, 'Xác thực SPF không thành công');
const exposure = await request('tools/call', { name: 'calculate_nd_exposure', arguments: { baseSeconds: 0.5, stops: 6 } });
assert.deepEqual(JSON.parse(exposure.content[0].text), { seconds: 32 });
const difference = await request('tools/call', { name: 'diff_text', arguments: { left: 'one\ntwo', right: 'one\nnew' } });
assert.equal(JSON.parse(difference.content[0].text).added, 1);
const formattedSql = await request('tools/call', { name: 'format_sql', arguments: { sql: 'select a,b from t where x=1' } });
assert.equal(JSON.parse(formattedSql.content[0].text).text, 'SELECT\n  a,\n  b\nFROM\n  t\nWHERE\n  x = 1');
const formattedJson = await request('tools/call', { name: 'format_json', arguments: { text: '{b:2,a:1,}' } });
assert.equal(JSON.parse(formattedJson.content[0].text).text, '{\n   "a": 1,\n   "b": 2\n}');
const invalidJson = await request('tools/call', { name: 'minify_json', arguments: { text: '{broken:' } });
assert.equal(invalidJson.isError, true);
const parsedUserAgent = JSON.parse((await request('tools/call', { name: 'parse_user_agent', arguments: { userAgent: 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36' } })).content[0].text);
assert.equal(parsedUserAgent.browser.name, 'Chrome');
assert.equal(parsedUserAgent.engine.name, 'Blink');
const parsedPhone = JSON.parse((await request('tools/call', { name: 'parse_phone_number', arguments: { phone: '+1 415 555 2671' } })).content[0].text);
assert.equal(parsedPhone.countryCode, 'US');
assert.equal(parsedPhone.e164, '+14155552671');
const convertedColor = JSON.parse((await request('tools/call', { name: 'convert_color', arguments: { color: '#1ea54c' } })).content[0].text);
assert.equal(convertedColor.rgb, 'rgb(30, 165, 76)');
const macVendor = JSON.parse((await request('tools/call', { name: 'lookup_mac_vendor', arguments: { macAddress: '00:00:0c:12:34:56' } })).content[0].text);
assert.equal(macVendor.prefix, '00000C');
assert.match(macVendor.details, /^Cisco Systems, Inc/);
const qrCode = JSON.parse((await request('tools/call', { name: 'generate_qr_code', arguments: { mode: 'text', text: 'https://killertools.net' } })).content[0].text);
assert.match(qrCode.svg, /^<svg/);
assert.match(qrCode.svg, /width="256"/);
const wifiQr = await request('tools/call', { name: 'generate_qr_code', arguments: { mode: 'wifi', wifi: { ssid: 'Example', password: 'secret', encryption: 'WPA' } } });
assert.equal(wifiQr.isError, undefined);
if (live) {
  const cve = JSON.parse((await request('tools/call', { name: 'lookup_cve', arguments: { query: 'CVE-2021-44228' } })).content[0].text);
  assert.equal(cve.results[0].id, 'CVE-2021-44228');
}
const xmlJson = await request('tools/call', { name: 'convert_xml_json', arguments: { text: '<a x="1"/>', direction: 'xml_to_json' } });
assert.match(JSON.parse(xmlJson.content[0].text).text, /"_attributes"/);
const formattedXml = await request('tools/call', { name: 'format_xml', arguments: { text: '<a><b>text</b></a>' } });
assert.equal(JSON.parse(formattedXml.content[0].text).text, '<a>\n  <b>text</b>\n</a>');
const yamlJson = await request('tools/call', { name: 'convert_yaml', arguments: { text: 'a: 1', to: 'json' } });
assert.equal(JSON.parse(yamlJson.content[0].text).text, '{\n  "a": 1\n}');
const formattedYaml = await request('tools/call', { name: 'format_yaml', arguments: { text: 'b: 2\na: 1', sortKeys: true } });
assert.equal(JSON.parse(formattedYaml.content[0].text).text, 'a: 1\nb: 2\n');
for (const [indentSize, expected] of [[1, 'Invalid arguments: indentSize must be at least 2'], [2, 'a:\n  b: 1\n'], [9, 'a:\n         b: 1\n'], [10, 'Invalid arguments: indentSize must be at most 9']]) {
  const sized = await request('tools/call', { name: 'format_yaml', arguments: { text: 'a: {b: 1}', indentSize } });
  assert.equal(sized.isError ? sized.content[0].text : JSON.parse(sized.content[0].text).text, expected);
}
const nestedSql = await request('tools/call', { name: 'format_sql', arguments: { sql: `select ${'('.repeat(60)}` } });
assert.equal(nestedSql.isError, true);
const sqlAfterNested = await request('tools/call', { name: 'format_sql', arguments: { sql: 'select a from t' } });
assert.equal(sqlAfterNested.isError, undefined);
const metaTags = await request('tools/call', { name: 'generate_meta_tags', arguments: { fields: { title: 'KillerTools' } } });
const cryptoActions = listed.tools.find(tool => tool.name === 'crypt_text_private').inputSchema.properties.action.enum;
const updatedEngine = cryptoActions.includes('encrypt');
if (process.env.KILLERMCP_REQUIRE_UPDATED_ENGINE === '1') assert.equal(updatedEngine, true);
assert.match(JSON.parse(metaTags.content[0].text).html, updatedEngine
  ? /property="og:title" content="KillerTools"/
  : /property="og:title" value="KillerTools"/);
const invalidMetaTags = await request('tools/call', { name: 'generate_meta_tags', arguments: { fields: { unknown: 'value' } } });
assert.equal(invalidMetaTags.isError, true);
assert.match(invalidMetaTags.content[0].text, /^Unknown metadata field/);
const missingBrowserState = await request('tools/call', { name: 'get_browser_device_information_local', arguments: {} });
assert.equal(missingBrowserState.isError, true);
const companion = JSON.parse((await request('tools/call', { name: 'open_browser_companion_local', arguments: {} })).content[0].text);
const companionPage = await fetch(companion.url);
assert.equal(companionPage.status, 200);
assert.match(await companionPage.text(), /KillerTools MCP Browser Companion/);
const companionUrl = new URL(companion.url);
for (const [type, tool, value] of [
  ['device', 'get_browser_device_information_local', '{"userAgent":"test"}'],
  ['key', 'get_browser_keycode_local', '{"key":"A"}'],
  ['html', 'get_browser_html_local', '<p>test</p>'],
  ['signature', 'get_browser_signature_local', 'data:image/png;base64,dGVzdA=='],
  ['camera', 'get_browser_camera_local', 'data:image/png;base64,dGVzdA=='],
]) {
  const stateResponse = await fetch(new URL(`/state${companionUrl.search}`, companionUrl), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Origin: companionUrl.origin },
    body: JSON.stringify({ type, value }),
  });
  assert.equal(stateResponse.status, 204);
  const browserState = JSON.parse((await request('tools/call', { name: tool, arguments: {} })).content[0].text);
  assert.equal(browserState.value, value);
  assert.equal(typeof browserState.updatedAt, 'number');
}
// A connection that never finishes its request must not block the page for everyone else.
const stalledSockets = [];
for (let index = 0; index < 3; index++) {
  const socket = createConnection({ host: '127.0.0.1', port: Number(companionUrl.port) });
  socket.on('error', () => {});
  socket.write('GET / HTTP/1.1\r\n');
  stalledSockets.push(socket);
}
await new Promise(done => setTimeout(done, 300));
const pageStarted = Date.now();
const pageWhileStalled = await fetch(companion.url, { signal: AbortSignal.timeout(10000) });
assert.equal(pageWhileStalled.status, 200);
await pageWhileStalled.text();
assert.ok(Date.now() - pageStarted < 2000, 'A stalled connection held up the companion page.');
for (const socket of stalledSockets) socket.destroy();
const cron = await request('tools/call', { name: 'describe_cron', arguments: { expression: '*/5 * * * *' } });
assert.equal(JSON.parse(cron.content[0].text).description, 'Every 5 minutes, every hour, every day');
const subnet = await request('tools/call', { name: 'calculate_ipv4_subnet', arguments: { address: '198.51.100.27/24' } });
assert.equal(JSON.parse(subnet.content[0].text).cidr, '198.51.100.0/24');
const spf = await request('tools/call', { name: 'generate_spf_record', arguments: { providers: ['include:_spf.google.com'], ipAddresses: ['198.51.100.7'], enforcement: '-all' } });
assert.deepEqual(JSON.parse(spf.content[0].text), { record: 'v=spf1 include:_spf.google.com ip4:198.51.100.7 -all', lookupCount: 1, note: 'This record needs 1 DNS lookup, plus those inside the records it includes. Receivers fail it when all of them together are more than 10.' });
const regex = await request('tools/call', { name: 'test_regex', arguments: { pattern: 'a+', text: 'caaab' } });
assert.equal(JSON.parse(regex.content[0].text).matches.length, 1);
const pdfSignatures = JSON.parse((await request('tools/call', { name: 'check_pdf_signatures_local', arguments: { path: signedPdf } })).content[0].text);
assert.equal(pdfSignatures.signatures.length, 1);
assert.equal(pdfSignatures.signatures[0].integrity, true);
const directory = await mkdtemp(join(updateDirectory, 'files-'));
const downloadsProbe = spawnSync(fixtureExecutable, ['--review-downloads-folder'], { encoding: 'utf8' });
assert.equal(downloadsProbe.status, 0, downloadsProbe.stderr);
assert.ok(isAbsolute(downloadsProbe.stdout.trim()), 'The fixture did not return the actual Downloads folder.');
const destination = join(downloadsProbe.stdout.trim(), `killermcp-native-${process.pid}-${Date.now()}.txt`);
let decodedCreated = false;
try {
  const source = join(directory, 'source.bin');
  await writeFile(source, Buffer.from([0, 1, 2, 254, 255]));
  const fileEncoded = await request('tools/call', { name: 'encode_file_base64_local', arguments: { path: source } });
  assert.deepEqual(JSON.parse(fileEncoded.content[0].text), { base64: 'AAEC/v8=', byteLength: 5 });
  const fileDecoded = await request('tools/call', { name: 'decode_file_base64_local', arguments: { path: destination, base64: 'AAEC/v8=' } });
  assert.notEqual(fileDecoded.isError, true, fileDecoded.content[0].text);
  decodedCreated = true;
  assert.equal(JSON.parse(fileDecoded.content[0].text).bytes, 5);
  assert.deepEqual(await readFile(destination), Buffer.from([0, 1, 2, 254, 255]));
  const overwrite = await request('tools/call', { name: 'decode_file_base64_local', arguments: { path: destination, base64: 'AAEC/v8=' } });
  assert.equal(overwrite.isError, true);
  const program = await request('tools/call', { name: 'decode_file_base64_local', arguments: { path: destination.replace(/\.txt$/, '.exe'), base64: 'AAEC/v8=' } });
  assert.equal(program.isError, true);
  // Agents must not write the files that decide what KillerMCP and KillerBench let them do,
  // whether the path names the folder directly, takes a detour or goes through a link.
  await mkdir(join(benchState, 'nested'), { recursive: true });
  await mkdir(mcpState, { recursive: true });
  const link = join(directory, 'bench-link');
  await symlink(benchState, link, 'junction');
  const forged = Buffer.from(JSON.stringify({ level: 'all' })).toString('base64');
  const protectedTargets = [
    join(benchState, 'agent-repairs.json'),
    `${benchState}${sep}nested${sep}..${sep}agent-repair-lock.json`,
    join(link, 'agent-repairs.json'),
    join(mcpState, 'killerbench-settings-approved.json'),
  ];
  if (process.platform === 'win32') protectedTargets.push(join(benchState.toUpperCase(), 'agent-repairs.json'));
  for (const target of protectedTargets) {
    const refused = await request('tools/call', { name: 'decode_file_base64_local', arguments: { path: target, base64: forged } });
    assert.equal(refused.isError, true, target);
  }
  await assert.rejects(readFile(join(benchState, 'agent-repairs.json')));
  await assert.rejects(readFile(join(benchState, 'agent-repair-lock.json')));
  await assert.rejects(readFile(join(mcpState, 'killerbench-settings-approved.json')));
} finally {
  if (decodedCreated) await rm(destination);
  await rm(directory, { recursive: true, force: true });
}
const hotp = await request('tools/call', { name: 'otp_private', arguments: { secret: 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ', mode: 'hotp', counter: 0 } });
assert.deepEqual(JSON.parse(hotp.content[0].text), { code: '755224', counter: 0 });
const otpSecret = await request('tools/call', { name: 'generate_otp_secret_private', arguments: { issuer: 'Killer Tools', account: 'user@example.com' } });
const generatedOtp = JSON.parse(otpSecret.content[0].text);
assert.match(generatedOtp.secret, updatedEngine ? /^[A-Z2-7]{32}$/ : /^[A-Z2-7]{16}$/);
assert.match(generatedOtp.uri, /^otpauth:\/\/totp\/Killer%20Tools:user%40example\.com\?/);
const ulids = await request('tools/call', { name: 'generate_ulids', arguments: { count: 2 } });
assert.match(JSON.parse(ulids.content[0].text).ids[0], /^[0-9A-HJKMNP-TV-Z]{26}$/);
const uuids = await request('tools/call', { name: 'generate_uuids', arguments: { version: 'v5', count: 1, name: 'example.com', namespace: '6ba7b810-9dad-11d1-80b4-00c04fd430c8' } });
assert.deepEqual(JSON.parse(uuids.content[0].text).ids, ['cfbff0d1-9375-5685-968c-48ce8b15ae17']);
const lorem = await request('tools/call', { name: 'generate_lorem_ipsum', arguments: { paragraphCount: 1, sentencePerParagraph: 1, wordCount: 4 } });
assert.equal(JSON.parse(lorem.content[0].text).text, 'Lorem ipsum dolor sit amet, consectetur adipiscing elit.');
const jwt = await request('tools/call', { name: 'parse_jwt_private', arguments: { token: 'eyJhbGciOiJub25lIn0.eyJzdWIiOiJsb2NhbCJ9.x' } });
assert.equal(JSON.parse(jwt.content[0].text).signatureVerified, false);
const crypt = arguments_ => request('tools/call', { name: 'crypt_text_private', arguments: arguments_ });
assert.equal((await crypt({ value: 'private π', secret: 'secret', algorithm: 'AES', action: 'encrypt' })).isError, true);
if (updatedEngine) {
  const plaintext = 'π'.repeat(8192);
  const encrypted = JSON.parse((await crypt({ value: plaintext, secret: 'secret', action: 'encrypt' })).content[0].text).output;
  assert.match(encrypted, /^kt1:/);
  const decrypted = JSON.parse((await crypt({ value: encrypted, secret: 'secret', action: 'decrypt' })).content[0].text).output;
  assert.equal(decrypted, plaintext);
  assert.equal((await crypt({ value: encrypted, secret: 'wrong', action: 'decrypt' })).isError, true);
}
const hash = await request('tools/call', { name: 'hash_text_private', arguments: { value: 'abc' } });
assert.equal(JSON.parse(hash.content[0].text).hash, 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad');
const bcryptHash = await request('tools/call', { name: 'bcrypt_private', arguments: { value: 'private', action: 'hash', rounds: 4 } });
const generatedPassword = JSON.parse((await request('tools/call', { name: 'generate_password_private', arguments: { mode: 'random', length: 32 } })).content[0].text).password;
assert.equal(generatedPassword.length, 32);
assert.match(generatedPassword, /[A-Z]/);
assert.match(generatedPassword, /[a-z]/);
assert.match(generatedPassword, /[0-9]/);
const generatedPassphrase = JSON.parse((await request('tools/call', { name: 'generate_password_private', arguments: { mode: 'passphrase', wordCount: 6, appendNumber: true } })).content[0].text).password;
assert.equal(generatedPassphrase.split('-').length, 7);
const formattedPassword = JSON.parse((await request('tools/call', { name: 'generate_password_private', arguments: { mode: 'format', format: 'base64url', length: 24 } })).content[0].text).password;
assert.match(formattedPassword, /^[A-Za-z0-9_-]{24}$/);
const shortEntropy = await request('tools/call', { name: 'bip39_private', arguments: { entropy: '0000000000000000' } });
assert.equal(shortEntropy.isError, true);
const japaneseMnemonic = JSON.parse((await request('tools/call', { name: 'bip39_private', arguments: { entropy: '00000000000000000000000000000000', language: 'Japanese' } })).content[0].text);
assert.equal(japaneseMnemonic.mnemonic, [...Array(11).fill('あいこくしん'), 'あおぞら'].join('　'));
const japaneseEntropy = JSON.parse((await request('tools/call', { name: 'bip39_private', arguments: { mnemonic: japaneseMnemonic.mnemonic, language: 'Japanese' } })).content[0].text);
assert.equal(japaneseEntropy.entropy, '00000000000000000000000000000000');
if (updatedEngine) {
  const entropy = '0'.repeat(64);
  const generated = await request('tools/call', { name: 'bip39_private', arguments: { entropy } });
  const { mnemonic } = JSON.parse(generated.content[0].text);
  assert.equal(mnemonic.split(' ').length, 24);
  const decoded = await request('tools/call', { name: 'bip39_private', arguments: { mnemonic } });
  assert.equal(JSON.parse(decoded.content[0].text).entropy, entropy);
}
const bcryptCompare = await request('tools/call', { name: 'bcrypt_private', arguments: { value: 'private', action: 'compare', hash: JSON.parse(bcryptHash.content[0].text).hash } });
assert.equal(JSON.parse(bcryptCompare.content[0].text).matches, true);
const rsa = await request('tools/call', { name: 'generate_rsa_keypair_private', arguments: { bits: '2048' } });
const rsaPair = JSON.parse(rsa.content[0].text);
assert.match(rsaPair.publicKeyPem, /BEGIN PUBLIC KEY/);
assert.match(rsaPair.privateKeyPem, /BEGIN RSA PRIVATE KEY/);
const strength = await request('tools/call', { name: 'analyze_password_private', arguments: { password: 'Secret123!' } });
assert.equal(JSON.parse(strength.content[0].text).charsetLength, 94);
const math = await request('tools/call', { name: 'evaluate_math', arguments: { expression: 'sqrt(81) + max(2, 5)' } });
assert.equal(JSON.parse(math.content[0].text).value, 14);
const stocks = await request('tools/call', { name: 'list_film_stocks', arguments: {} });
assert.equal(JSON.parse(stocks.content[0].text).length, 41);
const reciprocity = await request('tools/call', { name: 'calculate_reciprocity', arguments: { filmStockId: 'fuji-acros100ii', meteredSeconds: 120 } });
assert.equal(JSON.parse(reciprocity.content[0].text).noFailure, true);
const developmentOptions = await request('tools/call', { name: 'list_film_development_options', arguments: {} });
assert.ok(JSON.parse(developmentOptions.content[0].text).developers.some(developer => developer.id === 'd76'));
const development = await request('tools/call', { name: 'calculate_film_development', arguments: { filmName: 'Ilford HP5 Plus', developerId: 'd76' } });
assert.equal(JSON.parse(development.content[0].text).displayTime, '7m 30s');
const update = await request('tools/call', { name: 'killermcp_update_status', arguments: {} });
assert.equal(JSON.parse(update.content[0].text).updateAvailable, true);
assert.equal(updateRequests, 1);
const invalidUpdate = await request('tools/call', { name: 'killermcp_update_status', arguments: { force: true } });
assert.equal(invalidUpdate.isError, true);
const notes = await request('tools/call', { name: 'killernotes_search', arguments: { query: 'subnet', limit: 1 } });
assert.equal(JSON.parse(notes.content[0].text)[0].title, 'Subnet plans');
const agenda = await request('tools/call', { name: 'killendar_agenda', arguments: { date: '2026-09-28', days: 7, limit: 5 } });
assert.equal(JSON.parse(agenda.content[0].text)[0].title, 'Field visit');
const appointment = await request('tools/call', { name: 'killendar_create_appointment', arguments: { requestId: '591231b9-7268-4714-a352-803822b07104', title: 'Field visit', start: '2026-09-28T09:00', end: '2026-09-28T10:00' } });
assert.equal(JSON.parse(appointment.content[0].text).title, 'Field visit');
const files = await request('tools/call', { name: 'killershell_search_files', arguments: { root: resolve('.'), name: '*.txt', limit: 2 } });
assert.equal(JSON.parse(files.content[0].text).results.length, 1);
const benchVitals = await request('tools/call', { name: 'killerbench_check', arguments: { check: 'vitals' } });
assert.equal(JSON.parse(benchVitals.content[0].text).result.data.state, 'Clear');
const benchRepairs = await request('tools/call', { name: 'killerbench_repair_actions', arguments: {} });
assert.equal(JSON.parse(benchRepairs.content[0].text).repairLevel, 'off');
const network = await request('tools/call', { name: 'killerscan_local_network', arguments: {} });
assert.equal(JSON.parse(network.content[0].text).localIp, '192.168.50.10');
const scan = await request('tools/call', { name: 'killerscan_scan_network', arguments: {} });
const scanned = JSON.parse(scan.content[0].text);
assert.equal(scanned.target, '192.168.50.0/24');
assert.equal(scanned.devices[0].ipAddress, '192.168.50.10');
const preflight = await request('tools/call', { name: 'killerpdf_preflight', arguments: { path: pdfSourceOne, profile: 'print' } });
assert.equal(JSON.parse(preflight.content[0].text).valid, true);
// Opening a file on a server sends the user's Windows sign-in to it, so servers outside the local
// network are refused before anything contacts them unless the user listed them, and device paths
// are refused outright. 203.0.113.0/24 is a documentation range that no one owns.
const networkMessage = /local-network IP address or by server name listed in network-servers\.json/;
for (const path of ['\\\\203.0.113.5\\share\\a.pdf', '//203.0.113.5/share/a.pdf', '\\\\?\\UNC\\203.0.113.5\\share\\a.pdf', '\\\\203.0.113.5@SSL\\DavWWWRoot\\a.pdf']) {
  const refused = await request('tools/call', { name: 'killerpdf_document_info', arguments: { path } });
  assert.equal(refused.isError, true, path);
  assert.match(refused.content[0].text, networkMessage, path);
}
const mergedRemote = await request('tools/call', { name: 'killerpdf_merge', arguments: { inputs: [pdfSourceOne, '\\\\203.0.113.5\\share\\b.pdf'], output: join(updateDirectory, 'remote-merge.pdf') } });
assert.match(mergedRemote.content[0].text, networkMessage);
const decodedRemote = await request('tools/call', { name: 'decode_file_base64_local', arguments: { path: '\\\\203.0.113.5\\share\\x.bin', base64: 'AA==' } });
assert.match(decodedRemote.content[0].text, networkMessage);
const device = await request('tools/call', { name: 'encode_file_base64_local', arguments: { path: '\\\\.\\PhysicalDrive0' } });
assert.match(device.content[0].text, /Device paths are not accepted/);
// Address ranges are covered in the runtime checks; here a loopback server shows the rule lets local servers through.
const loopback = await request('tools/call', { name: 'killerpdf_document_info', arguments: { path: '\\\\127.0.0.1\\no-such-share\\a.pdf' } });
assert.doesNotMatch(loopback.content[0].text, networkMessage);
await mkdir(mcpState, { recursive: true });
await writeFile(join(mcpState, 'network-servers.json'), JSON.stringify({ servers: ['files.invalid'] }));
const allowlisted = await request('tools/call', { name: 'killerpdf_document_info', arguments: { path: '\\\\files.invalid\\share\\a.pdf' } });
assert.doesNotMatch(allowlisted.content[0].text, networkMessage);
const unlisted = await request('tools/call', { name: 'killerpdf_document_info', arguments: { path: '\\\\other.invalid\\share\\a.pdf' } });
assert.match(unlisted.content[0].text, networkMessage);
const mergedPath = join(updateDirectory, 'merged.pdf');
const merged = await request('tools/call', { name: 'killerpdf_merge', arguments: { inputs: [pdfSourceOne, pdfSourceTwo], output: mergedPath } });
assert.equal(JSON.parse(merged.content[0].text).inputCount, 2);
assert.equal((await readFile(mergedPath, 'utf8')), 'fixture pdf');
const unknown = await request('tools/call', { name: 'no_such_tool', arguments: {} });
assert.equal(unknown.error.code, -32602);
const afterUnknown = await request('tools/call', { name: 'text_statistics', arguments: { text: 'still running' } });
assert.notEqual(afterUnknown.isError, true);
// A line that is valid JSON but not a request object must not end the server.
child.stdin.write('1\n[]\n"text"\nnull\n{"id":[],"method":7}\n');
assert.deepEqual(await request('ping'), {});
assert.equal(unmatchedErrors.length, 5);
assert.deepEqual(unmatchedErrors.map(error => error.code), [-32600, -32600, -32600, -32600, -32601]);
// A message over the size limit is refused without being read whole, and the server keeps going.
const oversized = new Promise(done => pending.set(null, done));
child.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: 'oversized', method: 'tools/call', params: { name: 'text_statistics', arguments: { text: 'x'.repeat(17 * 1024 * 1024) } } })}\n`);
assert.equal((await oversized).error.code, -32600);
assert.deepEqual(await request('ping'), {});

// A long tool call must not hold up other requests, and cancelling it ends its process without a reply.
const slowId = ++id;
let slowAnswered = false;
pending.set(slowId, () => { slowAnswered = true; });
child.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: slowId, method: 'tools/call', params: { name: 'killershot_capture_all', arguments: { delay: 3 } } })}\n`);
await new Promise(done => setTimeout(done, 500));
const pingStarted = Date.now();
assert.deepEqual(await request('ping'), {});
const meanwhile = await request('tools/call', { name: 'text_statistics', arguments: { text: 'meanwhile' } });
assert.notEqual(meanwhile.isError, true);
assert.ok(Date.now() - pingStarted < 1500, 'Requests waited for a running tool call.');
child.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', method: 'notifications/cancelled', params: { requestId: slowId, reason: 'check' } })}\n`);
await new Promise(done => setTimeout(done, 4500));
assert.equal(slowAnswered, false, 'A cancelled call was still answered.');
await assert.rejects(readFile(environment.KILLERMCP_FAKE_SHOT_MARK), undefined, 'The cancelled capture kept running.');
assert.deepEqual(await request('ping'), {});

const calls = (await readFile(environment.KILLERMCP_TOOL_CALL_LOG, 'utf8')).trim().split('\n').map(line => JSON.parse(line));
assert.ok(calls.some(call => call.tool === 'text_statistics' && call.outcome === 'ok'));
assert.ok(calls.some(call => call.outcome === 'ok' && typeof call.durationMs === 'number'));
assert.ok(calls.some(call => call.tool === 'killermcp_update_status' && call.outcome === 'error'));
assert.ok(calls.some(call => call.tool === 'killendar_create_appointment' && call.outcome === 'ok'));
assert.ok(calls.every(call => !JSON.stringify(call).includes('Secret123!')));
closing = true;
child.stdin.end();

// An app that hangs and one that cannot start must not delay initialize or stop the server.
const fakeApp = environment.KILLERNOTES_CLI;
const brokenApp = join(updateDirectory, 'broken.exe');
const missingApp = join(updateDirectory, 'missing.exe');
await writeFile(brokenApp, 'not a program');
// Starting it must fail before Windows reads it: a file it reads that is not a program makes Windows
// show an unsupported 16-bit application dialog on the desktop. Denying execute makes the start fail
// with access denied instead.
if (process.platform === 'win32') {
  const denied = spawnSync('icacls', [brokenApp, '/deny', '*S-1-1-0:(X)'], { stdio: 'ignore' });
  assert.equal(denied.status, 0, 'Could not deny execute on the broken app fixture.');
}
const stalled = spawn(fixtureExecutable, hostArguments, {
  stdio: ['pipe', 'pipe', 'ignore'],
  env: { ...environment, KILLERMCP_FAKE_HANG: '1', KILLERNOTES_CLI: fakeApp, KILLERPDF_CLI: brokenApp, KILLENDAR_CLI: missingApp, KILLERSHELL_CLI: missingApp, KILLERSCAN_CLI: missingApp, KILLERBENCH_CLI: missingApp, KILLERSHOT_CLI: missingApp },
});
hosts.push(stalled);
let stalledExited = false;
stalled.on('exit', () => { stalledExited = true; });
const stalledReplies = new Map();
let stalledBuffer = '';
stalled.stdout.setEncoding('utf8');
stalled.stdout.on('data', chunk => {
  stalledBuffer += chunk;
  while (stalledBuffer.includes('\n')) {
    const end = stalledBuffer.indexOf('\n');
    const message = JSON.parse(stalledBuffer.slice(0, end));
    stalledBuffer = stalledBuffer.slice(end + 1);
    stalledReplies.get(message.id)?.(message.result);
  }
});
const stalledRequest = (requestId, method) => new Promise((done, fail) => {
  const timer = setTimeout(() => fail(new Error(`No ${method} reply while an app hangs or cannot start.`)), 45000);
  stalledReplies.set(requestId, result => { clearTimeout(timer); done(result); });
  stalled.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: requestId, method, params: {} })}\n`);
});
const stalledStarted = Date.now();
const stalledInitialize = await stalledRequest(1, 'initialize');
assert.equal(stalledInitialize.serverInfo.name, 'KillerMCP');
assert.ok(Date.now() - stalledStarted < 6000, 'A hung app delayed initialize.');
const stalledTools = (await stalledRequest(2, 'tools/list')).tools.map(tool => tool.name);
assert.ok(stalledTools.includes('text_statistics'));
assert.ok(!stalledTools.includes('killernotes_search') && !stalledTools.includes('killerpdf_merge'));
assert.equal(stalledExited, false, 'A broken app ended the server.');
stalled.stdin.end();

await new Promise(done => { if (stalledExited) done(); else stalled.on('exit', done); });

// A host that exits while an app it asked for its commands still hangs stops that app instead of
// leaving it running.
if (process.platform === 'win32') {
  const ownedApps = () => `Get-Process -Name 'KillerMCP.Runtime.Checks' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq '${fakeApp.replaceAll("'", "''")}' -and $_.Id -notin @(${hosts.map(host => host.pid).join(',')}) }`;
  const hungApps = () => spawnSync('powershell.exe', ['-NoProfile', '-Command',
    `@(${ownedApps()}).Count`],
    { encoding: 'utf8' }).stdout.trim();
  assert.equal(hungApps(), '0', 'An app was already running before the host that leaves early started.');
  const early = spawn(fixtureExecutable, hostArguments, {
    stdio: ['pipe', 'pipe', 'ignore'],
    env: { ...environment, KILLERMCP_FAKE_HANG: '1', KILLERNOTES_CLI: fakeApp, KILLERPDF_CLI: missingApp, KILLENDAR_CLI: missingApp, KILLERSHELL_CLI: missingApp, KILLERSCAN_CLI: missingApp, KILLERBENCH_CLI: missingApp, KILLERSHOT_CLI: missingApp },
  });
  hosts.push(early);
  const earlyExit = new Promise(done => early.on('exit', done));
  let earlyBuffer = '';
  await new Promise((done, fail) => {
    const timer = setTimeout(() => fail(new Error('No initialize reply from the host that leaves early.')), 45000);
    early.stdout.setEncoding('utf8');
    early.stdout.on('data', chunk => {
      earlyBuffer += chunk;
      if (earlyBuffer.includes('\n')) { clearTimeout(timer); done(); }
    });
    early.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'initialize', params: { protocolVersion: '2025-06-18' } })}\n`);
  });
  let started = hungApps();
  for (let attempt = 0; attempt < 20 && started === '0'; attempt++) {
    await new Promise(wait => setTimeout(wait, 250));
    started = hungApps();
  }
  assert.notEqual(started, '0', 'The host that leaves early never started the hanging app.');
  // A tools/list still waiting on the hanging app does not hold the host open either.
  early.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: 2, method: 'tools/list', params: {} })}\n`);
  const closedAt = Date.now();
  early.stdin.end();
  await earlyExit;
  assert.ok(Date.now() - closedAt < 8000, 'A host waiting on a hanging app took too long to exit.');
  let left = hungApps();
  for (let attempt = 0; attempt < 10 && left !== '0'; attempt++) {
    await new Promise(wait => setTimeout(wait, 500));
    left = hungApps();
  }
  if (left !== '0') spawnSync('powershell.exe', ['-NoProfile', '-Command',
    `${ownedApps()} | ForEach-Object { Stop-Process -Id $_.Id -Force }`], { stdio: 'ignore' });
  assert.equal(left, '0', 'A host that exited left a hanging app running.');
}

// A release fetched while the update cache cannot be written is still reported.
const uncached = spawn(fixtureExecutable, hostArguments, {
  stdio: ['pipe', 'pipe', 'ignore'],
  env: { ...environment, KILLERMCP_UPDATE_CACHE: join(pdfSourceOne, 'status.json') },
});
hosts.push(uncached);
let uncachedBuffer = '';
const uncachedInitialize = await new Promise((done, fail) => {
  const timer = setTimeout(() => fail(new Error('No initialize reply when the update cache cannot be written.')), 45000);
  uncached.stdout.setEncoding('utf8');
  uncached.stdout.on('data', chunk => {
    uncachedBuffer += chunk;
    const end = uncachedBuffer.indexOf('\n');
    if (end >= 0) { clearTimeout(timer); done(JSON.parse(uncachedBuffer.slice(0, end)).result); }
  });
  uncached.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'initialize', params: { protocolVersion: '2025-06-18' } })}\n`);
});
assert.equal(uncachedInitialize.serverInfo.name, 'KillerMCP');
let uncachedId = 1;
const uncachedRequest = (method, params) => new Promise((done, fail) => {
  let replyBuffer = '';
  const requestId = ++uncachedId;
  const timer = setTimeout(() => { uncached.stdout.off('data', receive); fail(new Error('No uncached update status reply.')); }, 5000);
  function receive(chunk) {
    replyBuffer += chunk;
    while (replyBuffer.includes('\n')) {
      const end = replyBuffer.indexOf('\n');
      const reply = JSON.parse(replyBuffer.slice(0, end));
      replyBuffer = replyBuffer.slice(end + 1);
      if (reply.id === requestId) { clearTimeout(timer); uncached.stdout.off('data', receive); done(reply.result); }
    }
  }
  uncached.stdout.on('data', receive);
  uncached.stdin.write(`${JSON.stringify({ jsonrpc: '2.0', id: requestId, method, params })}\n`);
});
assert.equal((await waitForUpdateStatus(uncachedRequest)).latestVersion, '99.0.0');
uncached.stdin.end();

updateServer.close();
await rm(updateDirectory, { recursive: true, force: true });
console.log('Native KillerMCP stdio handshake, tool listing, and tool call passed.');
if (!live) console.log('Skipped the tools that reach outside services; set KILLERMCP_LIVE_TESTS=1 to include them.');
// An app process a host left running can keep a pipe to this script open, so the checks end here
// instead of waiting for it.
process.exit(0);
