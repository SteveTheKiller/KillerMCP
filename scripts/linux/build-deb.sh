#!/bin/bash
# Pack a published linux-x64 folder as killermcp_<version>_amd64.deb.
#   build-deb.sh <published folder> <version> <output folder>
# The package is assembled in a temp folder on a Linux file system, because a Windows drive keeps no file modes.
# It runs no scripts on install or removal: apt runs those as root, and the agent clients belong to a user.
set -euo pipefail
published=$1 version=$2 output=$3
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
root=$work/package
app=$root/opt/KillerMCP
doc=$root/usr/share/doc/killermcp
umask 022
mkdir -p "$app" "$root/usr/bin" "$doc" "$root/DEBIAN"
cp -r --no-preserve=all "$published/." "$app/"
rm -f "$app/manifest.json"   # the Windows installer's file list; dpkg keeps its own
find "$app" -type d -exec chmod 755 {} +
find "$app" -type f -exec chmod 644 {} +
chmod 755 "$app/KillerMCP" "$app/KillerMCP.Configure"
[ ! -f "$app/createdump" ] || chmod 755 "$app/createdump"
ln -s /opt/KillerMCP/KillerMCP "$root/usr/bin/killermcp"
ln -s /opt/KillerMCP/KillerMCP.Configure "$root/usr/bin/killermcp-configure"
mv "$app/KillerMCP-LICENSE.txt" "$doc/copyright"

# .NET loads ICU and OpenSSL by whatever version the system has, and each release names those packages differently.
cat > "$root/DEBIAN/control" <<EOF
Package: killermcp
Version: $version
Architecture: amd64
Maintainer: Steve the Killer <steve@thekiller.net>
Section: utils
Priority: optional
Homepage: https://killertools.net/mcp
Installed-Size: $(du -sk "$root/opt" "$root/usr" | awk '{ total += $1 } END { print total }')
Depends: libc6 (>= 2.27), libgcc-s1, libstdc++6, ca-certificates, libssl3t64 | libssl3, libicu78 | libicu77 | libicu76 | libicu74 | libicu72 | libicu70
Description: Killer Tools utilities and Killer apps for agent clients
 KillerMCP is a local MCP server. It gives agent clients the KillerTools
 utilities, guarded file tools and the Killer apps installed on this computer.
 .
 Run killermcp-configure register to connect the agent clients in your account,
 and killermcp-configure unregister before removing the package.
EOF
(cd "$root" && find opt usr -type f -print0 | sort -z | xargs -0 md5sum) > "$root/DEBIAN/md5sums"
chmod 644 "$root/DEBIAN/control" "$root/DEBIAN/md5sums"
mkdir -p "$output"
package=killermcp_${version}_amd64.deb
# xz rather than Ubuntu's zstd default, which older Debian releases cannot unpack.
dpkg-deb --root-owner-group -Zxz --build "$root" "$work/$package" > /dev/null
cp --no-preserve=all "$work/$package" "$output/$package"
echo "$output/$package"
