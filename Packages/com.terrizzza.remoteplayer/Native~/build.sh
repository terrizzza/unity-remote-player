#!/bin/sh
# Builds Editor/RemotePlayerVideo.dylib. Usage: build.sh <Unity.app>; restart the Editor afterwards.
set -e
cd "$(dirname "$0")"
xcrun clang++ -std=c++17 -O2 -fobjc-arc -fvisibility=hidden -dynamiclib -arch arm64 -arch x86_64 -mmacosx-version-min=12.0 \
  -Wall -I "$1/Contents/PluginAPI" RemotePlayerVideo.mm -o ../Editor/RemotePlayerVideo.dylib \
  -framework AppKit -framework QuartzCore -framework Metal -framework CoreVideo -framework CoreMedia -framework VideoToolbox
