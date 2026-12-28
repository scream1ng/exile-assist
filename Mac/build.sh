#!/usr/bin/env bash
# Builds "Mac/dist/Exile Assist.app". Needs the .NET SDK in global.json, Apple's command line tools
# and Homebrew's tesseract. Run Mac/signing.sh once first, or macOS asks for Screen Recording again after each build.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
app="$here/dist/Exile Assist.app"
bin="$app/Contents/MacOS"
private="$HOME/.exile-assist-build"
if [ -x "$private/dotnet/dotnet" ]; then
  export DOTNET_ROOT="$private/dotnet" NUGET_PACKAGES="$private/nuget" DOTNET_CLI_HOME="$private/home"
  PATH="$DOTNET_ROOT:$PATH"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Copy a Homebrew library and everything it needs, then point each copy at its neighbours.
bundle() {
  local src=$1 name dep n
  name=$(basename "$src")
  [ -e "$bin/$name" ] && return 0
  cp -L "$src" "$bin/$name"
  chmod u+w "$bin/$name"
  install_name_tool -id "@loader_path/$name" "$bin/$name" 2>/dev/null
  while read -r dep; do
    n=$(basename "$dep")
    [ "$n" = "$name" ] && continue
    install_name_tool -change "$dep" "@loader_path/$n" "$bin/$name" 2>/dev/null
    case $dep in @*) dep="/opt/homebrew/lib/$n";; esac
    bundle "$dep"
  done < <(otool -L "$src" | awk 'NR>1{print $1}' | grep -E '^(/opt/homebrew|@)')
  codesign --force -s - "$bin/$name" 2>/dev/null
}

cd "$here/.."
rm -rf "$app"
mkdir -p "$bin"
dotnet publish Mac/ExileAssist.Mac.csproj -c Release -o "$bin" -v quiet
swiftc -O -emit-library -target arm64-apple-macosx14.0 "$here/Native.swift" \
  -Xlinker -install_name -Xlinker @loader_path/libExileNative.dylib -o "$bin/libExileNative.dylib"
bundle /opt/homebrew/lib/libtesseract.5.dylib
cp "$here/Info.plist" "$app/Contents/Info.plist"
# The Windows icon, repackaged for macOS.
icons=$(mktemp -d)/App.iconset
mkdir -p "$icons" "$app/Contents/Resources"
sips -s format png App/Assets/App.ico --out "$icons/icon_256x256.png" >/dev/null
for n in 16 32 128; do sips -z $n $n "$icons/icon_256x256.png" --out "$icons/icon_${n}x${n}.png" >/dev/null; done
cp "$icons/icon_256x256.png" "$icons/icon_128x128@2x.png"
cp "$icons/icon_32x32.png" "$icons/icon_16x16@2x.png"
iconutil -c icns "$icons" -o "$app/Contents/Resources/App.icns"
rm -r "$(dirname "$icons")"
codesign --force -s - "$bin"/*.dylib 2>/dev/null
identity=$(security find-identity -p codesigning | awk '/"Exile Assist Local Signing"/&&!id{id=$2} END{print id}')
[ -n "$identity" ] || echo "No signing certificate, so macOS will ask for Screen Recording again. Run Mac/signing.sh to stop that."
codesign --force --timestamp=none -s "${identity:--}" "$app"
codesign --verify --strict --deep "$app"
echo "Built $app"
