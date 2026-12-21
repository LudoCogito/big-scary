#!/bin/sh
# Builds libfunchook.dylib (x86_64) for BepInEx's Funchook detour provider on macOS.
# BepInEx's bundled libdobby.dylib patches code in a way Rosetta ignores, so its hooks
# never fire. funchook with rosetta-vm-protect.patch applied does work under Rosetta.
# Usage: sh build.sh <output dir>
set -e
HERE=$(cd "$(dirname "$0")" && pwd); OUT=${1:?output dir}; W=$(mktemp -d)
curl -sL https://github.com/kubo/funchook/archive/refs/heads/master.tar.gz | tar xz -C "$W"
curl -sL https://github.com/gdabah/distorm/archive/refs/tags/3.5.2b.tar.gz | tar xz -C "$W"
cd "$W/funchook-master" && patch -p1 < "$HERE/rosetta-vm-protect.patch"
printf '#define DISASM_DISTORM 1\n#define SIZEOF_VOID_P 8\n' > config.h
clang -arch x86_64 -O2 -fPIC -fvisibility=hidden -DFUNCHOOK_EXPORTS -I. -Iinclude -I"$W/distorm-3.5.2b/include" \
  -dynamiclib -install_name @rpath/libfunchook.dylib -o "$OUT/libfunchook.dylib" \
  src/funchook.c src/arch_x86.c src/os_unix.c src/disasm_distorm.c src/prehook-x86_64-sysv.S "$W"/distorm-3.5.2b/src/*.c
echo "built $OUT/libfunchook.dylib"
