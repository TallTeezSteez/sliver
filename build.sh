#!/bin/bash
# Builds on Linux: ./build.sh [output folder] [extra compiler flags, like -d:TEST]
# Needs mono-mcs. Compiles against Microsoft's own .NET Framework 4.8 reference files, never Mono's: an exe built against Mono's crashes on real Windows.
set -e
cd "$(dirname "$0")"
out=${1:-build}; shift || true
ref=${REFASM:-.refasm}/v4.8
if [ ! -d "$ref" ]; then
  git clone -q --depth 1 --filter=blob:none --sparse https://github.com/mono/reference-assemblies "$(dirname "$ref")"
  git -C "$(dirname "$ref")" sparse-checkout set v4.8
fi
refs=(); for r in mscorlib System System.Core System.Drawing System.Windows.Forms; do refs+=("-r:$ref/$r.dll"); done
opt=(-noconfig -nostdlib -target:winexe -optimize+ -langversion:5 -nowarn:108,219 "${refs[@]}" "$@")
mkdir -p "$out/Layouts"
mcs "${opt[@]}" -win32icon:assets/logo.ico -resource:assets/logo.ico,logo.ico -out:"$out/Sliver.new.exe" src/Sliver.cs
for i in assets/layouts/*.ico; do n=$(basename "$i" .ico); mcs "${opt[@]}" -win32icon:"$i" -out:"$out/Layouts/$n.exe" src/Layouts.cs; done
echo "Built $out/Sliver.new.exe"
