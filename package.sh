#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

STEP="${1:-all}"
[[ "$STEP" =~ ^(all|files|uninstaller|installer)$ ]] || { echo "usage: package.sh [files|uninstaller|installer]" >&2; exit 1; }
VERSION="${VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)}"
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Set VERSION (e.g. 1.0.0)" >&2; exit 1; }
BUILD="${BUILD:-$(sed -n 's:.*<AppBuild>\(.*\)</AppBuild>.*:\1:p' Directory.Build.props)}"
[[ "$BUILD" =~ ^[0-9]+$ ]] || { echo "Set BUILD (a whole number, higher than the last release)" >&2; exit 1; }
RID="${RID:-win-x64}"
ARCH="${RID#win-}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

STAGE="${STAGE:-dist/stage-$RID}"
SETUP="dist/Digisensus-Recorder-$VERSION-$BUILD-win-$ARCH-setup.exe"

native() {
    if command -v cygpath >/dev/null; then cygpath -w "$PWD/$1"; else echo "$PWD/$1"; fi
}

nsis() {
    command -v makensis >/dev/null || { echo "Packaging needs NSIS (makensis)" >&2; exit 1; }
    makensis -V2 -DVERSION="$VERSION" -DSTAGE="$(native "$STAGE")" \
        -DICON="$(native src/DigisensusRecorder.App/Assets/AppIcon.ico)" "$@" packaging/installer.nsi
}

files() {
    rm -rf "$STAGE"
    dotnet publish src/DigisensusRecorder.App -c Release -r "$RID" --self-contained -p:DebugType=none -p:Version="$VERSION" -p:AppBuild="$BUILD" \
        ${UPDATE_PUBLIC_KEY:+-p:UpdatePublicKey="$UPDATE_PUBLIC_KEY"} -o "$STAGE"
    cp LICENSE "$STAGE/LICENSE.txt"
}

uninstaller() {
    command -v cygpath >/dev/null || { echo "The uninstaller is written by a Windows program: run this step on Windows" >&2; exit 1; }
    local writer="dist/uninstaller-writer-$RID.exe"
    rm -f "$writer" "$STAGE/Uninstall.exe"
    nsis -DOUTPUT="$(native "$writer")" -DUNINSTALLER_TO="$(native "$STAGE/Uninstall.exe")"
    "./$writer" || true
    rm -f "$writer"
    [ -f "$STAGE/Uninstall.exe" ] || { echo "The uninstaller was not written" >&2; exit 1; }
}

installer() {
    [ -f "$STAGE/DigisensusRecorder.exe" ] || { echo "No app files in $STAGE: run the files step first" >&2; exit 1; }
    rm -f "$SETUP"
    if [ -f "$STAGE/Uninstall.exe" ]; then
        nsis -DOUTPUT="$(native "$SETUP")" -DUNINSTALLER_INCLUDED
    else
        nsis -DOUTPUT="$(native "$SETUP")"
    fi
    ls -lh "$SETUP"
}

case "$STEP" in
    all)
        files
        installer
        ;;
    files) files ;;
    uninstaller) uninstaller ;;
    installer) installer ;;
esac
