#!/bin/bash
# Check the killermcp packages: install the .deb into a throwaway root with dpkg, use it, and remove it again, then
# check the RPM and the tarball against it.
#   test-packages.sh <folder build-packages.sh wrote to> <version>
# Nothing is installed on this computer, so no administrator rights are needed.
set -euo pipefail
folder=$(realpath "$1") version=$2
package=$folder/killermcp_${version}_amd64.deb
rpmfile=$folder/killermcp-${version}-1.x86_64.rpm
tarball=$folder/killermcp-${version}-linux-x86_64.tar.gz
for f in "$package" "$rpmfile" "$tarball"; do [ -f "$f" ] || { echo "FAIL: $f was not built" >&2; exit 1; }; done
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

# Start a KillerMCP host and use it. ICU and OpenSSL come from the system, so a package that cannot load them fails here.
cat > "$work/host-check.py" <<'EOF'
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
    assert {"killermcp_find_tools", "killermcp_load_tools", "killermcp_run_tool"} <= names, names
    ask(5, "tools/call", {"name": "killermcp_load_tools", "arguments": {"groups": ["conversion"]}})
    names = {tool["name"] for tool in ask(6, "tools/list", {})["tools"]}
    assert {"convert_case", "write_text_file_local"} <= names, names
    answer = ask(3, "tools/call", {"name": "convert_case", "arguments": {"text": "Hello World"}})
    assert "hello-world" in answer["content"][0]["text"], answer
    digest = ask(4, "tools/call", {"name": "hash_text_private", "arguments": {"value": "x", "algorithm": "SHA256"}})
    assert "2d711642b726b04401627ca9fbac32f5c8530fb1903cc4db02258717921a4881" in json.dumps(digest).lower(), digest
finally:
    host.stdin.close()
    host.wait(20)
print(f"The installed host offers {len(names)} tools.")
EOF
python3 "$work/host-check.py" "$work/killermcp" "$version" || fail "the installed host did not answer"

"$work/killermcp-configure" register
grep -q "\"$app/KillerMCP\"" "$HOME/.cursor/mcp.json" || fail "Cursor was not connected"
"$work/killermcp-configure" unregister
if grep -q KillerMCP "$HOME/.cursor/mcp.json"; then fail "Cursor is still connected"; fi
# One app by itself, and the no that connecting every app respects.
"$work/killermcp-configure" status | grep -q '^Cursor: not connected' || fail "status does not list Cursor as not connected"
"$work/killermcp-configure" connect Cursor
"$work/killermcp-configure" status | grep -q '^Cursor: connected' || fail "Cursor was not connected by name"
"$work/killermcp-configure" disconnect Cursor
"$work/killermcp-configure" register
if grep -q KillerMCP "$HOME/.cursor/mcp.json"; then fail "Cursor was connected again after disconnecting it"; fi
"$work/killermcp-configure" unregister
[ ! -e "$HOME/.killermcp" ] || fail "disconnecting every app left KillerMCP's own notes"
if unshare --user --map-root-user true 2>/dev/null; then
    if unshare --user --map-root-user "$work/killermcp-configure" register 2>"$work/refusal"; then fail "root connected the clients"; fi
    grep -q "without sudo" "$work/refusal" || fail "root was refused with: $(cat "$work/refusal")"
else
    echo "SKIP: this system does not allow a user namespace, so the refusal to run as root was not checked."
fi

# Keep the extracted files for the RPM and tarball comparisons below.
extracted=$work/extracted
dpkg-deb --extract "$package" "$extracted"
debneeds=$(dpkg-deb --field "$package" Depends | sed -n 's/.*libc6 (>= \([0-9.]*\)).*/\1/p')
[ -n "$debneeds" ] || fail "the .deb names no glibc version"

install --remove killermcp
[ ! -e "$root/opt/KillerMCP" ] || fail "removal left $(find "$root/opt/KillerMCP" | head -3)"
[ ! -L "$root/usr/bin/killermcp" ] && [ ! -L "$root/usr/bin/killermcp-configure" ] || fail "removal left a command in /usr/bin"
echo "PASS: the .deb installs, answers, connects a client, refuses root and removes cleanly."

# The RPM holds the same files as the .deb, runs no scripts, and asks for no more glibc than the .deb and for libraries
# by soname. A Debian or Ubuntu builder has no RPM database, so queries use an empty one of their own.
mkdir "$work/rpmdb"
rpm() { command rpm --dbpath "$work/rpmdb" "$@"; }
[ "$(rpm -qp --qf '%{VERSION}' "$rpmfile")" = "$version" ] || fail "the RPM version is not $version"
[ "$(rpm -qp --qf '%{BUILDHOST}' "$rpmfile")" = localhost ] || fail "the RPM names the computer it was built on"
[ -z "$(rpm -qp --scripts "$rpmfile")" ] || fail "the RPM runs scripts: $(rpm -qp --scripts "$rpmfile")"
rpm -qp --qf '[%{FILEUSERNAME}:%{FILEGROUPNAME} %{FILEMODES:perms} %{FILENAMES}\n]' "$rpmfile" > "$work/rpm-files"
if grep -v '^root:root ' "$work/rpm-files" | grep -q .; then fail "a file in the RPM does not belong to root"; fi
if awk '$2 !~ /^l/ && (substr($2, 6, 1) == "w" || substr($2, 9, 1) == "w")' "$work/rpm-files" | grep -q .; then fail "another account can change a file in the RPM"; fi
(cd "$extracted" && find opt usr ! -type d | sed 's:^:/:' | sort) > "$work/deb-list"
awk '$2 !~ /^d/ { print $3 }' "$work/rpm-files" | sort > "$work/rpm-list"
diff "$work/deb-list" "$work/rpm-list" > "$work/list-diff" || fail "the RPM and the .deb hold different files: $(head -5 "$work/list-diff")"
rpm -qp --requires "$rpmfile" > "$work/rpm-requires"
rneeds=$(grep -oP 'GLIBC_\K[0-9.]+' "$work/rpm-requires" | sort -V | tail -1)
dpkg --compare-versions "${rneeds:-9}" le "$debneeds" || fail "the RPM needs glibc ${rneeds:-of an unknown version}, and the .deb needs $debneeds"
for n in 70 72 78; do grep -q "libicuuc.so.$n" "$work/rpm-requires" || fail "the RPM does not accept ICU $n"; done
grep -q 'libssl.so.3' "$work/rpm-requires" && grep -q 'libstdc++.so.6' "$work/rpm-requires" || fail "the RPM does not ask for OpenSSL 3 and libstdc++"
# The .NET runtime's own libraries ship in the package, so nothing may ask another package for them.
rpm -qp --provides "$rpmfile" | grep -v '^killermcp\|^config(killermcp)' > "$work/rpm-provides" || true
[ ! -s "$work/rpm-provides" ] || fail "the RPM provides a library it only carries: $(head -3 "$work/rpm-provides")"
(cd "$extracted/opt/KillerMCP" && find . -type f -name '*.so*' -printf '%f\n' | sort -u) > "$work/bundled"
[ -s "$work/bundled" ] || fail "no bundled libraries were found to compare against"
while read -r lib; do
    if grep -qF "$lib" "$work/rpm-requires"; then fail "the RPM asks for $lib, which it carries itself"; fi
done < "$work/bundled"
if grep -q lttng "$work/rpm-requires"; then fail "the RPM asks for LTTng, which the .deb does not"; fi
mkdir "$work/rpmroot"
(cd "$work/rpmroot" && rpm2cpio "$rpmfile" | cpio -idm --quiet)
for f in $(cat "$work/deb-list"); do
    [ -L "$extracted$f" ] || cmp -s "$extracted$f" "$work/rpmroot$f" || fail "$f differs between the RPM and the .deb"
done
echo "PASS: the RPM holds the .deb's files, belongs to root, runs no scripts, and its requirements are portable."

# The tarball is one KillerMCP folder owned by root, and the host runs from wherever it is unpacked.
tar -tvzf "$tarball" > "$work/tar-list"
if awk '$2 != "root/root" && $2 != "0/0"' "$work/tar-list" | grep -q .; then fail "a file in the tarball does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/tar-list" | grep -q .; then fail "another account can change a file in the tarball"; fi
if awk '{ print $6 }' "$work/tar-list" | grep -v '^KillerMCP/' | grep -q .; then fail "the tarball has files outside its KillerMCP folder"; fi
mkdir "$work/untar"
tar -xzf "$tarball" -C "$work/untar"
for f in KillerMCP KillerMCP.Configure doc/copyright; do [ -e "$work/untar/KillerMCP/$f" ] || fail "the tarball has no $f"; done
[ -x "$work/untar/KillerMCP/KillerMCP" ] && [ -x "$work/untar/KillerMCP/KillerMCP.Configure" ] || fail "the tarball's programs are not executable"
python3 "$work/host-check.py" "$work/untar/KillerMCP/KillerMCP" "$version" || fail "the unpacked host did not answer"
echo "PASS: the tarball is one root-owned KillerMCP folder and its host answers."
