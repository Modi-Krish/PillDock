#!/bin/bash
# Builds one file that runs on any PC of its kind, with .NET inside: dist/PillDock.exe (64-bit Intel and AMD), or with "arm" dist/PillDock-arm64.exe.
cd "$(dirname "$0")" || exit 1; K=x64; N=PillDock; [ "$1" = arm ] && { K=arm64; N=PillDock-arm64; }
"/c/Program Files/dotnet/dotnet.exe" publish -c Release -r win-$K --self-contained true -o "obj/out-$K" --nologo -v q \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DisableTransitiveFrameworkReferenceDownloads=true -p:SatelliteResourceLanguages=en -p:DebugType=none -p:DebugSymbols=false \
  -p:PathMap="$(pwd -W | tr / '\\')=PillDock" -p:OutDir="$(pwd -W)/obj/publish-$K/" && mkdir -p dist && mv -f "obj/out-$K/PillDock.exe" "dist/$N.exe" && ls -l "dist/$N.exe"
