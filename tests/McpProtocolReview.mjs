import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { spawn, spawnSync } from 'node:child_process';
import { createServer } from 'node:http';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';

export async function runReview(hostPath, scratchPath, mode, fixturePath) {
  const directory = join(resolve(scratchPath), `fixture-${randomUUID()}`);
  await mkdir(directory, { recursive: true });
  const missing = join(directory, 'missing.exe');
  const hosts = [];
  let hits = 0;
  const server = createServer((request, response) => {
    hits++;
    if (mode === 'startup') return;
    response.writeHead(503);
    response.end('unavailable');
  });
  await new Promise(done => server.listen(0, '127.0.0.1', done));
  const address = `http://127.0.0.1:${server.address().port}/latest`;
  let serial = 0;
  const start = (extraEnvironment = {}) => {
    const child = spawn(resolve(hostPath), [], { stdio: ['pipe', 'pipe', 'pipe'], env: {
      ...process.env,
      KILLERMCP_UPDATE_API: address,
      KILLERMCP_UPDATE_CACHE: join(directory, 'update.json'),
      KILLERMCP_STATE_DIR: join(directory, 'state'),
      KILLERMCP_TOOL_CALL_LOG: join(directory, 'calls.jsonl'),
      ...Object.fromEntries(['KILLERPDF', 'KILLERNOTES', 'KILLERSHELL', 'KILLERSCAN', 'KILLERSHOT', 'KILLENDAR', 'KILLERBENCH'].map(name => [name + '_CLI', missing])),
      ...(mode === 'load' ? { KILLERSHOT_CLI: resolve(fixturePath), KILLERMCP_FAKE_SHOT: '1' } : {}),
      ...extraEnvironment,
    } });
    hosts.push(child);
    let text = '';
    const inbox = [];
    const waiters = [];
    child.stdout.setEncoding('utf8');
    child.stdout.on('data', chunk => {
      text += chunk;
      while (text.includes('\n')) {
        const index = text.indexOf('\n');
        const reply = JSON.parse(text.slice(0, index));
        text = text.slice(index + 1);
        if (waiters.length) waiters.shift()(reply);
        else inbox.push(reply);
      }
    });
    const next = () => new Promise((done, fail) => {
      if (inbox.length) return done(inbox.shift());
      const timer = setTimeout(() => fail(new Error('No protocol reply within five seconds.')), 5000);
      waiters.push(value => { clearTimeout(timer); done(value); });
    });
    const send = value => child.stdin.write(typeof value === 'string' ? value + '\n' : JSON.stringify(value) + '\n');
    const request = async (method, params = {}) => { send({ jsonrpc: '2.0', id: ++serial, method, params }); return await next(); };
    return { child, next, send, request };
  };
  try {
    const host = start();
    if (mode === 'load' || mode === 'request-id') {
      const pending = start({ KILLERNOTES_CLI: resolve(fixturePath), KILLERMCP_FAKE_HANG: '1' });
      await pending.request('initialize');
      const call = '{"jsonrpc":"2.0","id":"request","method":"tools/call","params":{"name":"killernotes_list"}}';
      pending.send(call.replace('"request"', '"\\u0072equest"'));
      pending.send(call);
      assert.equal((await pending.next()).error?.code, -32600, 'Equivalent string IDs must identify the same running request.');
      pending.send({ jsonrpc: '2.0', method: 'notifications/cancelled', params: { requestId: 'request' } });
      console.log('PASS equivalent escaped request IDs');
      if (mode === 'request-id') return;
    }
    if (mode === 'load' || mode === 'pending-catalog') {
      const pending = start({ KILLERNOTES_CLI: resolve(fixturePath), KILLERMCP_FAKE_HANG: '1' });
      await pending.request('initialize');
      for (let id = 1; id <= 9; id++) pending.send({ jsonrpc: '2.0', id, method: 'tools/list' });
      const busy = await pending.next();
      assert.equal(busy.error?.code, -32000, 'Pending catalog requests must be bounded before app discovery completes.');
      console.log('PASS catalog waiters bounded during discovery');
      if (mode === 'pending-catalog') return;
    }
    if (mode === 'load') {
      await host.request('initialize');
      await host.request('tools/call', { name: 'killermcp_load_tools', arguments: { groups: ['killershot'] } });
      const tools = await host.request('tools/list');
      assert.ok(tools.result.tools.some(tool => tool.name === 'killershot_capture_all'));
      await host.request('tools/call', { name: 'encode_base64', arguments: { text: 'warmup' } });
      const slowIds = [];
      for (let index = 0; index < 32; index++) {
        const id = ++serial;
        slowIds.push(id);
        host.send({ jsonrpc: '2.0', id, method: 'tools/call', params: { name: 'killershot_capture_all', arguments: { delay: 10 } } });
      }
      await new Promise(done => setTimeout(done, 2000));
      const started = performance.now();
      const fast = await host.request('tools/call', { name: 'encode_base64', arguments: { text: 'ready' } });
      console.log(`Load builtin answered in ${(performance.now() - started).toFixed(1)} ms`);
      assert.equal(fast.error, undefined, 'A local builtin was refused behind 32 app calls.');
      assert.ok(performance.now() - started < 100, 'A local builtin waited more than 100 ms behind 32 app calls.');
      assert.equal(JSON.parse(fast.result.content[0].text).encoded, 'cmVhZHk=');
      assert.deepEqual((await host.request('ping')).result, {});
      for (const requestId of slowIds) host.send({ jsonrpc: '2.0', method: 'notifications/cancelled', params: { requestId } });
      await new Promise(done => setTimeout(done, 400));
      assert.deepEqual((await host.request('ping')).result, {}, 'A cancelled app call received a reply.');
      console.log('PASS actual host builtin under 32 app calls, ping and cancellation (3 selected regressions)');
    } else if (mode === 'versions') {
      const key = 'io.modelcontextprotocol/';
      const current = (version = '2026-07-28') => ({ _meta: { [key + 'protocolVersion']: version, [key + 'clientCapabilities']: {} } });
      for (const version of ['2025-11-25', '2025-06-18'])
        assert.equal((await host.request('initialize', { protocolVersion: version })).result.protocolVersion, version, 'initialize must agree to a version the host supports.');
      assert.equal((await host.request('initialize', { protocolVersion: '1999-01-01' })).result.protocolVersion, '2025-11-25', 'initialize must offer its newest version for an unknown one.');
      const older = (await host.request('tools/list', { _meta: { progressToken: 1 } })).result;
      assert.deepEqual(Object.keys(older), ['tools'], 'A client that used initialize must get the result it knows.');
      console.log('PASS initialize version agreement');

      // A fresh host: 2026-07-28 has no handshake, so the first message can be any request.
      const direct = start();
      const listed = (await direct.request('tools/list', current())).result;
      assert.equal(listed?.resultType, 'complete');
      assert.equal(listed.ttlMs, 0, 'The progressive tool list follows what was loaded, so it must not be reused.');
      assert.equal(listed.cacheScope, 'private', 'The tool list depends on the apps installed on this computer.');
      assert.equal(listed._meta[key + 'serverInfo'].name, 'KillerMCP');
      const found = (await direct.request('server/discover', current())).result;
      assert.equal(found.resultType, 'complete');
      assert.equal(found.supportedVersions[0], '2026-07-28');
      assert.deepEqual(found.capabilities, { tools: { listChanged: false } });
      assert.ok(Number.isInteger(found.ttlMs) && found.ttlMs >= 0 && found.cacheScope === 'private' && found.instructions);
      assert.equal(found._meta[key + 'serverInfo'].name, 'KillerMCP');
      for (const [name, args] of [['encode_base64', { text: 'ready' }], ['calculate_nd_exposure', { baseSeconds: 1, stops: 3 }]]) {
        const called = (await direct.request('tools/call', { ...current(), name, arguments: args })).result;
        assert.equal(called.resultType, 'complete');
        assert.ok(called.content[0].text && called._meta[key + 'serverInfo'] && !('ttlMs' in called));
      }
      console.log('PASS requests without a handshake');

      const refused = (await direct.request('tools/list', current('1999-01-01'))).error;
      assert.equal(refused.code, -32022);
      assert.equal(refused.data.requested, '1999-01-01');
      assert.ok(refused.data.supported.includes('2026-07-28'));
      const refusedCall = (await direct.request('tools/call', { ...current('1999-01-01'), name: 'encode_base64', arguments: { text: 'x' } })).error;
      assert.equal(refusedCall.code, -32022, 'A tool must not run under a version the host does not support.');
      assert.equal((await direct.request('tools/list', { _meta: { [key + 'protocolVersion']: '2026-07-28' } })).error.code, -32602, 'Client capabilities are required.');
      assert.equal((await direct.request('tools/list', { _meta: { [key + 'protocolVersion']: 5, [key + 'clientCapabilities']: {} } })).error.code, -32602);
      assert.equal((await direct.request('server/discover')).error.code, -32602);
      for (const method of ['ping', 'initialize']) assert.equal((await direct.request(method, current())).error.code, -32601, method + ' is not part of 2026-07-28.');
      console.log('PASS unsupported and incomplete version requests');
    } else if (mode === 'startup') {
      await new Promise(done => setTimeout(done, 150));
      const started = performance.now();
      assert.equal((await host.request('initialize')).result.serverInfo.name, 'KillerMCP');
      const elapsed = performance.now() - started;
      assert.ok(elapsed < 300, `Initialize waited ${elapsed.toFixed(1)} ms for the update network.`);
      console.log(`PASS initialize with stalled update server: ${elapsed.toFixed(1)} ms (1 selected regression)`);
    } else if (mode === 'cache') {
      await host.request('initialize');
      await new Promise(done => setTimeout(done, 300));
      const firstHits = hits;
      assert.equal(firstHits, 1);
      const second = start();
      await second.request('initialize');
      await new Promise(done => setTimeout(done, 300));
      assert.equal(hits, firstHits, 'A second host retried a failed update check within 15 minutes.');
      const cache = JSON.parse(await readFile(join(directory, 'update.json'), 'utf8'));
      cache.CheckedAt = new Date(Date.now() - 16 * 60 * 1000).toISOString();
      await writeFile(join(directory, 'update.json'), JSON.stringify(cache));
      const third = start();
      await third.request('initialize');
      await new Promise(done => setTimeout(done, 300));
      assert.equal(hits, firstHits + 1, 'An expired failed update cache prevented retry.');
      console.log('PASS failed update cache avoids retries and expires (2 selected regressions)');
    } else {
      await host.request('initialize');
      host.send('{');
      const malformed = await host.next();
      assert.equal(malformed.error.code, -32700);
      assert.equal(malformed.id, null);
      console.log('PASS malformed JSON receives -32700');
      for (const invalid of [[], 1, 'text', null]) {
        host.send(JSON.stringify(invalid));
        const reply = await host.next();
        assert.equal(reply.error.code, -32600);
        assert.equal(reply.id, null);
      }
      console.log('PASS nonobject messages receive -32600');
      const unknown = await host.request('tools/call', { name: 'no_such_tool', arguments: {} });
      assert.equal(unknown.error.code, -32602);
      host.send({ jsonrpc: '2.0', id: 'client-response', result: {} });
      const ping = await host.request('ping');
      assert.deepEqual(ping.result, {});
      assert.notEqual(ping.id, 'client-response');
      console.log('PASS parse errors, invalid values, unknown tools and ignored client responses (7 selected regressions)');
      const readable = await host.request('tools/call', { name: 'decode_base64', arguments: { encoded: Buffer.from("Größe + café 😀 <b>'x'</b>").toString('base64') } });
      assert.equal(readable.result.content[0].text, JSON.stringify({ text: "Größe + café 😀 <b>'x'</b>" }), 'An agent must get text, not escape codes.');
      console.log('PASS accents, emoji and symbols arrive readable');
      // Half of a surrogate pair is valid JSON and not valid text, so nothing may try to read or echo it.
      const half = '"\\ud800"';
      for (const message of [
        `{"jsonrpc":"2.0","id":${half},"method":"ping"}`,
        `{"jsonrpc":"2.0","id":${half},"method":"tools/list"}`,
        `{"jsonrpc":"2.0","id":${half},"method":"tools/call","params":{"name":"encode_base64","arguments":{"text":"x"}}}`,
      ]) {
        host.send(message);
        const reply = await host.next();
        assert.equal(reply.error?.code, -32600, 'An unreadable id must be refused: ' + message);
        assert.equal(reply.id, null, 'An unreadable id must not be echoed.');
      }
      for (const [id, body] of [['method', `"method":${half}`], ['name', `"method":"tools/call","params":{"name":${half}}`]]) {
        host.send(`{"jsonrpc":"2.0","id":"${id}",${body}}`);
        const reply = await host.next();
        assert.ok(reply.error, 'Unreadable text must be refused: ' + body);
        assert.equal(reply.id, id, 'A readable id must come back so the caller is not left waiting.');
      }
      host.send(`{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":${half}}}`);
      assert.deepEqual((await host.request('ping')).result, {}, 'The host must still answer after unreadable text.');
      console.log('PASS unreadable text never ends the host');
      const photo = async (name, args) => (await host.request('tools/call', { name, arguments: args })).result;
      const lens = { focalLengthMm: 50, aperture: 2.8, focusDistance: 3, focusUnit: 'm', circleOfConfusionMm: 0.03 };
      for (const [name, args, word] of [
        ['calculate_nd_exposure', { baseSeconds: 1, stops: 5000 }, 'too large'],
        ['calculate_exposure_equivalence', { shutterSeconds: 1, originalAperture: 0, targetAperture: 8 }, 'originalAperture'],
        ['calculate_depth_of_field', { ...lens, aperture: 0 }, 'aperture'],
        ['calculate_depth_of_field', { ...lens, focusDistance: 0.01 }, 'focusDistance'],
      ]) {
        const refused = await photo(name, args);
        assert.equal(refused.isError, true);
        assert.ok(refused.content[0].text.includes(word), `${name} must say what is wrong: ${refused.content[0].text}`);
      }
      assert.ok(JSON.parse((await photo('calculate_depth_of_field', lens)).content[0].text).hyperfocalMeters > 0);
      console.log('PASS photo calculators explain input they cannot use');
      const status = (await host.request('tools/list')).result.tools.find(tool => tool.name === 'killermcp_update_status');
      assert.ok(!/windows installer/i.test(status.description), 'The update check runs on Linux too.');
      console.log('PASS update check wording fits every system');
    }
  } finally {
    for (const child of hosts) {
      child.stdin.end();
      if (child.exitCode === null) {
        await Promise.race([new Promise(done => child.once('exit', done)), new Promise(done => setTimeout(done, 1500))]);
        if (child.exitCode === null) {
          if (process.platform === 'win32') spawnSync('taskkill', ['/PID', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
          else child.kill();
        }
      }
    }
    server.closeAllConnections();
    await new Promise(done => server.close(done));
  }
}
