import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { runInNewContext } from 'node:vm';

const source = process.argv[2] ?? new URL('../Features/Browser/browser-companion.html', import.meta.url);
const page = await readFile(source, 'utf8');
assert.match(page, /may send it to its AI provider/);
const elements = new Map();
const context = { drawImage() {} };
const element = selector => {
  if (!elements.has(selector)) {
    elements.set(selector, {
      addEventListener() {},
      getContext: () => context,
      toDataURL: () => 'data:image/jpeg;base64,AA==',
    });
  }
  return elements.get(selector);
};
let stopped = 0;
let failCameraUpload = false;
let recording;
class Recorder {
  constructor() { recording = this; }
  start(chunkInterval) {
    assert.equal(chunkInterval, 250);
    this.state = 'recording';
  }
  stop() {
    this.state = 'inactive';
    this.onstop();
  }
}
let addressBar;
const requests = [];
const script = page.match(/<script>([\s\S]*?)<\/script>/)[1];
const tab = new Map();
const sessionStorage = { getItem: key => tab.get(key) ?? null, setItem: (key, value) => tab.set(key, String(value)) };
runInNewContext(script, {
  URL,
  URLSearchParams,
  sessionStorage,
  location: { href: 'http://127.0.0.1/#token=test' },
  history: { replaceState: (_, __, url) => { addressBar = url; } },
  document: { querySelector: element, createElement: () => element('canvas') },
  navigator: { mediaDevices: { getUserMedia: async () => ({ getTracks: () => [{ stop() { stopped++; } }] }) } },
  screen: {},
  innerWidth: 800,
  innerHeight: 600,
  devicePixelRatio: 1,
  window: { MediaRecorder: Recorder },
  MediaRecorder: Recorder,
  addEventListener() {},
  fetch: async (url, request) => { requests.push({ url, request }); return { ok: !(failCameraUpload && JSON.parse(request.body).type === 'camera') }; },
});
const settled = () => new Promise(resolve => setImmediate(resolve));
// The token comes from the fragment, leaves the address bar, and travels only in a header.
await settled();
assert.equal(addressBar, '/');
assert.ok(requests.length > 0);
for (const { url, request } of requests) {
  assert.equal(url, '/state');
  assert.equal(request.headers['X-KillerMCP-Token'], 'test');
}
element('#enableCamera').onclick();
await settled();
assert.equal(element('#enableCamera').disabled, true);
Object.assign(element('#preview'), { videoWidth: 1920, videoHeight: 1080 });
failCameraUpload = true;
element('#capturePhoto').onclick();
await settled();
assert.match(element('#cameraStatus').textContent, /previous capture/);
element('#startRecording').onclick();
await settled();
recording.ondataavailable({ data: { size: 1_500_000 } });
await settled();
assert.equal(recording.state, 'inactive');
assert.match(element('#cameraStatus').textContent, /size limit/);
element('#disableCamera').onclick();
assert.equal(stopped, 1);
assert.equal(element('#enableCamera').disabled, false);

// A reload loads the bare address, so the tab keeps the token for itself; a page the server no
// longer knows says to open the companion again instead of a vague failure.
const reload = (storage, answer) => {
  const sent = [];
  const fresh = new Map();
  runInNewContext(script, {
    URL, URLSearchParams, sessionStorage: storage,
    location: { href: 'http://127.0.0.1/' },
    history: { replaceState() {} },
    document: {
      querySelector: selector => fresh.get(selector) ?? fresh.set(selector, { addEventListener() {}, getContext: () => context, toDataURL: () => 'data:,' }).get(selector),
      createElement: () => ({ getContext: () => context, toDataURL: () => 'data:,' }),
    },
    navigator: { mediaDevices: {} }, screen: {}, innerWidth: 800, innerHeight: 600, devicePixelRatio: 1,
    window: {}, addEventListener() {},
    fetch: async (url, request) => { sent.push({ url, request }); return { ok: answer === 204, status: answer }; },
  });
  return { sent, fresh };
};
const reloaded = reload(sessionStorage, 204);
await settled();
assert.ok(reloaded.sent.length > 0);
for (const { request } of reloaded.sent) assert.equal(request.headers['X-KillerMCP-Token'], 'test');
const stale = reload({ getItem: () => null, setItem() {} }, 403);
await settled();
assert.match(stale.fresh.get('#deviceStatus').textContent, /open the browser companion again/i);
console.log('PASS capture disclosure, token header, reload, stale link, photo transfer errors, recording limit and camera shutdown.');
