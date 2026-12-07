#!/bin/sh
set -eu

if [ "$#" -ne 3 ]; then
    echo 'Usage: build.sh HARFBUZZ_SOURCE LIBTESS2_SOURCE OUTPUT_DLL' >&2
    exit 2
fi
harfbuzz=$(cd "$1" && pwd)
tess=$(cd "$2" && pwd)
here=$(cd "$(dirname "$0")" && pwd)
output=$3
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT HUP INT TERM

cc=x86_64-w64-mingw32-gcc
cxx=x86_64-w64-mingw32-g++
for source in "$tess"/Source/*.c; do
    "$cc" -O2 -I"$tess/Include" -c "$source" -o "$work/$(basename "$source" .c).o"
done
"$cxx" -std=c++17 -O2 -DNDEBUG -DHB_NO_MT -I"$harfbuzz/src" -I"$tess/Include" \
    -shared -static -static-libstdc++ -static-libgcc -Wl,--no-insert-timestamp \
    "$here/shape.cpp" "$harfbuzz/src/harfbuzz.cc" "$work"/*.o -o "$output"
