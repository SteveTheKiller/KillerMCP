#!/bin/bash
# Install a killermcp package into a throwaway root with dpkg, use it, and remove it again.
#   test-deb.sh <package> <version>
# Nothing is installed on this computer, so no administrator rights are needed.
set -euo pipefail
package=$1 version=$2
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }
root=$work/root
mkdir -p "$root/var/lib/dpkg/info" "$root/var/lib/dpkg/updates" "$work/home/.cursor" "$work/tmp" "$work/elsewhere"
touch "$root/var/lib/dpkg/status"

dpkg-deb --contents "$package" > "$work/contents"
if awk '$2 != "root/root"' "$work/contents" | grep -q .; then fail "a packaged file does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/contents" | grep -q .; then fail "another account can change a packaged file"; fi
[ "$(dpkg-deb --field "$package" Version)" = "$version" ] || fail "the package version is not $version"
scripts=$(dpkg-deb --ctrl-tarfile "$package" | tar -t | grep -E '/(pre|post)(inst|rm)$' || true)
[ -z "$scripts" ] || fail "the package runs scripts as root: $scripts"

install() { fakeroot dpkg --root="$root" --force-not-root --force-depends "$@" > "$work/dpkg.log" 2>&1 || { cat "$work/dpkg.log" >&2; fail "dpkg $1"; }; }
install --install "$package"
app=$root/opt/KillerMCP
[ "$(readlink "$root/usr/bin/killermcp")" = /opt/KillerMCP/KillerMCP ] || fail "killermcp is not on the PATH"
[ "$(readlink "$root/usr/bin/killermcp-configure")" = /opt/KillerMCP/KillerMCP.Configure ] || fail "killermcp-configure is not on the PATH"
# The commands are started through links, as they are from /usr/bin.
ln -s "$app/KillerMCP" "$work/killermcp"
ln -s "$app/KillerMCP.Configure" "$work/killermcp-configure"
export HOME=$work/home TMPDIR=$work/tmp PATH=/usr/sbin:/usr/bin:/sbin:/bin KILLERMCP_UPDATE_API=http://127.0.0.1:1/unavailable
for name in ${!XDG_*}; do unset "$name"; done
cd "$work/elsewhere"

python3 - "$work/killermcp" "$version" <<'EOF' || fail "the installed host did not answer"
import json, subprocess, sys
host = subprocess.Popen([sys.argv[1]], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
def ask(number, method, params):
    host.stdin.write(json.dumps({"jsonrpc": "2.0", "id": number, "method": method, "params": params}) + "\n")
    host.stdin.flush()
    while True:
        answer = json.loads(host.stdout.readline())
        if answer.get("id") == number: return answer["result"]
try:
    info = ask(1, "initialize", {"protocolVersion": "2025-06-18"})["serverInfo"]
    assert (info["name"], info["version"]) == ("KillerMCP", sys.argv[2]), info
    names = {tool["name"] for tool in ask(2, "tools/list", {})["tools"]}
    assert {"convert_case", "write_text_file_local"} <= names, names
    answer = ask(3, "tools/call", {"name": "convert_case", "arguments": {"text": "Hello World"}})
    assert "hello-world" in answer["content"][0]["text"], answer
    # ICU and OpenSSL come from the system, so a package that cannot load them fails here.
    digest = ask(4, "tools/call", {"name": "hash_text_private", "arguments": {"value": "x", "algorithm": "SHA256"}})
    assert "2d711642b726b04401627ca9fbac32f5c8530fb1903cc4db02258717921a4881" in json.dumps(digest).lower(), digest
finally:
    host.stdin.close()
    host.wait(20)
print(f"The installed host offers {len(names)} tools.")
EOF

"$work/killermcp-configure" register
grep -q "\"$app/KillerMCP\"" "$HOME/.cursor/mcp.json" || fail "Cursor was not connected"
"$work/killermcp-configure" unregister
if grep -q KillerMCP "$HOME/.cursor/mcp.json"; then fail "Cursor is still connected"; fi
if unshare --user --map-root-user true 2>/dev/null; then
    if unshare --user --map-root-user "$work/killermcp-configure" register 2>"$work/refusal"; then fail "root connected the clients"; fi
    grep -q "without sudo" "$work/refusal" || fail "root was refused with: $(cat "$work/refusal")"
else
    echo "SKIP: this system does not allow a user namespace, so the refusal to run as root was not checked."
fi

install --remove killermcp
[ ! -e "$root/opt/KillerMCP" ] || fail "removal left $(find "$root/opt/KillerMCP" | head -3)"
[ ! -L "$root/usr/bin/killermcp" ] && [ ! -L "$root/usr/bin/killermcp-configure" ] || fail "removal left a command in /usr/bin"
echo "PASS: the package installs, answers, connects a client, refuses root and removes cleanly."
