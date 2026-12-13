#!/bin/bash
# Print the dotnet program that has the .NET 10 runtime, or nothing.
for dotnet in "$(command -v dotnet)" "$HOME/.dotnet/dotnet"; do
    if [ -x "$dotnet" ] && "$dotnet" --list-runtimes | grep -q '^Microsoft\.NETCore\.App 10\.'; then echo "$dotnet"; break; fi
done
