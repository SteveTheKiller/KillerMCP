#!/usr/bin/env bash
# Runs as root. The configurator must refuse unless every client it can change is redirected, Codex included.
# Usage: test-root-configure.sh <dotnet> <KillerMCP.Configure.dll>
set -euo pipefail
[ "$(id -u)" = 0 ] || { echo "Run this check as root." >&2; exit 1; }
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir "$work/home"

# Any run of Codex leaves a mark.
printf '#!/bin/sh\ntouch "%s/codex-ran"\nexit 1\n' "$work" > "$work/codex"
chmod 755 "$work/codex"

settings=()
for name in CLAUDE CURSOR COPILOT GEMINI ANTIGRAVITY WINDSURF CLAUDE_DESKTOP; do
  settings+=("KILLERMCP_TEST_${name}_CONFIG=$work/$name.json")
done
configure() { env -i "HOME=$work/home" "PATH=$work" "${settings[@]}" "$@" "$dotnet" "$configurator" unregister /opt/KillerMCP/KillerMCP; }
dotnet=$1 configurator=$2

code=0; configure > /dev/null 2>&1 || code=$?
[ "$code" = 11 ] || { echo "FAIL: root configured clients with Codex not redirected (exit $code)." >&2; exit 1; }
[ ! -e "$work/codex-ran" ] || { echo "FAIL: root ran the Codex found on the PATH." >&2; exit 1; }
code=0; configure "CODEX_CLI_PATH=$work/missing" > /dev/null || code=$?
[ "$code" = 0 ] || { echo "FAIL: a fully redirected run was refused (exit $code)." >&2; exit 1; }
echo "PASS: root is refused unless every client is redirected."
