// Counts the KillerTools utilities and operations KillerMCP offers, and checks every text that states them.
// node scripts/Sync-ToolCount.mjs <website folder> [--write]
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';

const write = process.argv.includes('--write');
const site = process.argv.slice(2).find(value => value !== '--write');
assert.ok(site, 'Name the folder of the KillerTools website.');
const path = file => resolve(import.meta.dirname, '..', file);
const read = file => readFileSync(path(file), 'utf8');

// A utility is a tool of the website with at least one operation in KillerMCP's own registry.
const registered = new Set([...read('Features/Tools/BuiltInTools.Definitions.cs').matchAll(/Tool\((?:ToolSafety\.\w+, )?"([a-z0-9_]+)"/g)].map(match => match[1]));
const website = Object.entries(JSON.parse(readFileSync(resolve(site, 'mcp/coverage.json'), 'utf8')))
  // The website's own server has no speed test, so its list can't name KillerMCP's.
  .map(([tool, operations]) => tool === 'speed-test' ? ['test_internet_speed'] : operations);
const utilities = website.filter(operations => operations.some(name => registered.has(name))).length;
// The browser companion belongs to several utilities, and the website counts it too.
const operations = new Set([...website.flat(), 'open_browser_companion_local'].filter(name => registered.has(name))).size;
assert.ok(utilities > 50 && operations >= utilities, 'The registry could not be read.');

const bengali = number => String(number).replace(/\d/g, digit => String.fromCodePoint(0x09E6 + Number(digit)));
const stated = number => new RegExp(`(?<!\\p{Nd})(?:${number}|${bengali(number)})(?!\\p{Nd})`, 'gu');
const change = (text, old, now) => text.replace(stated(old), found => (found === String(old) ? String(now) : bengali(now)));

const listing = 'store/KillerMCP-Store-listing.csv';
const oldUtilities = Number(/plus (\d+) built-in KillerTools utilities/.exec(read('README.md'))?.[1]);
const oldOperations = Number(/KillerTools utilities with (\d+) operations/.exec(read(listing))?.[1]);
assert.ok(oldUtilities && oldOperations, 'The README or the Store listing no longer states a number this script knows.');

let wrong = 0;
for (const file of ['README.md', 'claude-plugin/README.md', 'docs/CAPABILITIES.md', 'scripts/New-WinGetManifest.ps1', listing]) {
  const text = read(file);
  // Only lines about KillerTools, so another number that happens to be the same stays.
  const next = text.split('\n').map((line) => {
    if (!/KillerTools|utilities for networks/.test(line)) {
      return line;
    }
    const counted = change(line, oldUtilities, utilities);
    return file === listing ? change(counted, oldOperations, operations) : counted;
  }).join('\n');
  const places = (text.match(stated(oldUtilities)) ?? []).length + (file === listing ? (text.match(stated(oldOperations)) ?? []).length : 0);
  console.log(`${file}: ${places} places, ${next === text ? 'right' : write ? 'updated' : 'wrong'}`);
  if (next !== text) {
    wrong++;
    if (write) {
      writeFileSync(path(file), next);
    }
  }
}
console.log(`KillerMCP has ${utilities} KillerTools utilities with ${operations} operations. The texts said ${oldUtilities} and ${oldOperations}.`);
if (write && oldUtilities !== utilities) {
  console.log('Read the Store listing in Polish, Russian, Ukrainian and Slovenian: the word after the number can change its ending.');
}
process.exitCode = wrong && !write ? 1 : 0;
