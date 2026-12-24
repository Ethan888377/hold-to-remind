#!/bin/bash
# Builds the one-file installer on Linux. Needs NSIS 3, the .NET SDK and unzip:
#   apt install nsis dotnet-sdk-8.0 unzip
# Usage: installer/build.sh OUTPUT.exe   (FAST=1 skips the slow compression, for trying out changes)
set -euo pipefail
source=$(cd "$(dirname "$0")/.." && pwd)
out=$(realpath -m "$1")
build=$(mktemp -d)
trap 'rm -r "$build"' EXIT

version=$(sed -n 's/.*AssemblyVersion("\([0-9]*\.[0-9]*\)\..*/\1/p' "$source/App.cs")

cat "$source"/engine/model.int8.onnx.part* > "$build/model.int8.onnx"
echo "c71f0ce00bec95b07744e116345e33d8cbbe08cef896382cf907bf4b51a2cd51  $build/model.int8.onnx" | sha256sum -c --quiet

# The same source and options as install.ps1, against Microsoft's reference files for .NET Framework 4
package=microsoft.netframework.referenceassemblies.net40
curl -fsSL -o "$build/net40.zip" "https://api.nuget.org/v3-flatcontainer/$package/1.0.3/$package.1.0.3.nupkg"
unzip -q "$build/net40.zip" -d "$build/net40"
net="$build/net40/build/.NETFramework/v4.0"
sdk=$(dotnet --list-sdks | tail -1 | sed 's/\(.*\) \[\(.*\)\]/\2\/\1/')
resources=()
for file in "$source"/fonts/*.ttf "$source"/sounds/*/*.wav; do resources+=("/resource:$file,$(basename "$file")"); done
dotnet exec "$sdk/Roslyn/bincore/csc.dll" /nologo /noconfig /nostdlib /langversion:5 /deterministic \
    /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$build/hold-to-remind.exe" \
    "/reference:$net/mscorlib.dll" "/reference:$net/System.dll" "/reference:$net/System.Core.dll" \
    "/reference:$net/System.Drawing.dll" "/reference:$net/System.Windows.Forms.dll" \
    "/win32icon:$source/app.ico" "/resource:$source/app.ico,app.ico" "/resource:$source/logo.png,logo.png" "/win32manifest:$source/app.manifest" \
    "${resources[@]}" "$source"/{Parser,HoldKey,Native,Recorder,Speech,Listener,Fonts,Sounds,Glass,Setup,Settings,App}.cs

total=$(cat "$build/model.int8.onnx" "$build/hold-to-remind.exe" "$source"/engine/{tokens.txt,*.dll} | wc -c)
makensis -V2 ${FAST:+-DFAST} -INPUTCHARSET UTF8 "-DVERSION=$version" "-DSOURCE=$source" "-DBUILD=$build" "-DTOTAL=$total" "-DOUT=$out" "$source/installer/setup.nsi"
ls -l "$out"
