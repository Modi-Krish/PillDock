#!/bin/bash
# Builds dist/PillDock.exe: one file that runs on any 64-bit Windows 11 PC, with .NET inside.
cd "$(dirname "$0")" || exit 1
"/c/Program Files/dotnet/dotnet.exe" publish -c Release -r win-x64 --self-contained true -o dist --nologo -v q \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DisableTransitiveFrameworkReferenceDownloads=true -p:SatelliteResourceLanguages=en -p:DebugType=none -p:DebugSymbols=false \
  -p:PathMap="$(pwd -W | tr / '\\')=PillDock" -p:OutDir="$(pwd -W)/obj/publish/"
