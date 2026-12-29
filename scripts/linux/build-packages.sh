#!/bin/bash
# Pack a published linux-x64 folder three ways:
#   killermcp_<version>_amd64.deb              for Debian and Ubuntu, installs in /opt/KillerMCP
#   killermcp-<version>-1.x86_64.rpm           for Fedora and openSUSE, installs in /opt/KillerMCP
#   killermcp-<version>-linux-x86_64.tar.gz    a KillerMCP folder that runs where it is unpacked
#   build-packages.sh <published folder> <version> <output folder>
# The files are assembled in a temp folder on a Linux file system, because a Windows drive keeps no file modes.
# Needs dpkg-deb, rpmbuild, tar and gzip. Neither package runs scripts on install or removal: apt, dnf and zypper run
# those as root, and the agent clients belong to a user.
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

# The RPM carries the same files. Its libraries are named by soname, which Fedora and openSUSE both provide, and
# rpmbuild adds the glibc and libstdc++ versions it reads from the files themselves. The .NET runtime's own libraries
# stay out of what the RPM provides and requires, so no other package sees them and none is asked to supply them.
# So does LTTng, which only the runtime's optional tracing library wants and the .deb does not ask for either.
rpmtop=$work/rpm
mkdir -p "$rpmtop/SPECS" "$rpmtop/RPMS"
icu=$(for n in 78 77 76 75 74 73 72 71 70; do printf 'libicuuc.so.%s()(64bit) or ' "$n"; done)
bundled=$(cd "$app" && find . -type f -name '*.so*' -printf '%f\n' | sort -u | sed 's/\./\\\\./g' | paste -sd'|')
cat > "$rpmtop/SPECS/killermcp.spec" <<EOF
Name: killermcp
Version: $version
Release: 1
Summary: Killer Tools utilities and Killer apps for agent clients
License: GPL-3.0-only
URL: https://killertools.net/mcp
ExclusiveArch: x86_64
AutoReqProv: yes
%global __provides_exclude_from ^/opt/KillerMCP/.*\$
%global __requires_exclude ^($bundled|liblttng-ust\\\\.so).*\$
%global debug_package %{nil}
%global __strip /bin/true
%global __brp_strip /bin/true
%global __os_install_post %{nil}
Requires: ca-certificates
Requires: (${icu% or })
Requires: libssl.so.3()(64bit), libstdc++.so.6()(64bit), libgcc_s.so.1()(64bit)

%description
KillerMCP is a local MCP server. It gives agent clients the KillerTools
utilities, guarded file tools and the Killer apps installed on this computer.

Run killermcp-configure register to connect the agent clients in your account,
and killermcp-configure unregister before removing the package.

%install
cp -a "$root/opt" "$root/usr" %{buildroot}/

%files
%defattr(-,root,root,-)
/opt/KillerMCP
/usr/bin/killermcp
/usr/bin/killermcp-configure
%doc /usr/share/doc/killermcp
EOF
# Without _buildhost the package carries the name of the computer it was built on.
rpmbuild --quiet -bb --define "_topdir $rpmtop" --define "_buildhost localhost" --define "_build_id_links none" "$rpmtop/SPECS/killermcp.spec" > "$work/rpm.log" 2>&1 \
    || { cat "$work/rpm.log" >&2; exit 1; }
rpm=killermcp-${version}-1.x86_64.rpm
cp --no-preserve=all "$rpmtop/RPMS/x86_64/$rpm" "$output/$rpm"
echo "$output/$rpm"

# The tarball is one KillerMCP folder: the host, the configuration helper, the .NET runtime and the license.
# It needs no installing; ./KillerMCP starts the host where it was unpacked.
tree=$work/tar/KillerMCP
mkdir -p "$tree"
cp -a "$app/." "$tree/"
cp -a "$doc" "$tree/doc"
tarball=killermcp-${version}-linux-x86_64.tar.gz
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -czf "$work/$tarball" KillerMCP
cp --no-preserve=all "$work/$tarball" "$output/$tarball"
echo "$output/$tarball"
