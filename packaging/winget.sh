#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."

USAGE="usage: packaging/winget.sh <version> <build> <x64 setup.exe> [arm64 setup.exe]   (SUBMIT=1 opens the pull request to microsoft/winget-pkgs)"
VERSION="${1:?$USAGE}"
BUILD="${2:?$USAGE}"
X64="${3:?$USAGE}"
ARM="${4:-}"
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "The version is like 1.0.0" >&2; exit 1; }
[[ "$BUILD" =~ ^[0-9]+$ ]] || { echo "The build is a whole number" >&2; exit 1; }
[ -f "$X64" ] || { echo "No installer $X64" >&2; exit 1; }
[ -z "$ARM" ] || [ -f "$ARM" ] || { echo "No installer $ARM" >&2; exit 1; }

ID=Digisensus.Recorder
SCHEMA=1.28.0
SITE=https://recorder.digisensus.com
REPOSITORY=https://github.com/Digisensus/digisensus-recorder-windows
UPSTREAM=microsoft/winget-pkgs
FOLDER="manifests/d/Digisensus/Recorder"
OUT="dist/winget/$VERSION"

header() {
    cat <<EOF
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.$1.$SCHEMA.schema.json

PackageIdentifier: $ID
PackageVersion: $VERSION
EOF
}

installer() {
    cat <<EOF
- Architecture: $1
  InstallerUrl: $SITE/v1/app/windows/releases/$BUILD/download?arch=$1
  InstallerSha256: $(shasum -a 256 "$2" | cut -d' ' -f1 | tr a-f A-F)
EOF
}

rm -rf "$OUT"
mkdir -p "$OUT"

{
    header version
    cat <<EOF
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $SCHEMA
EOF
} > "$OUT/$ID.yaml"

{
    header installer
    cat <<EOF
MinimumOSVersion: 10.0.19041.0
InstallerType: nullsoft
Scope: user
InstallModes:
- interactive
- silent
InstallerSwitches:
  Custom: /SOURCE=winget
UpgradeBehavior: install
ProductCode: DigisensusRecorder
ReleaseDate: ${RELEASE_DATE:-$(date -u +%F)}
AppsAndFeaturesEntries:
- DisplayName: Digisensus Recorder
  Publisher: Digisensus
  DisplayVersion: $VERSION
  ProductCode: DigisensusRecorder
Installers:
EOF
    installer x64 "$X64"
    [ -z "$ARM" ] || installer arm64 "$ARM"
    cat <<EOF
ManifestType: installer
ManifestVersion: $SCHEMA
EOF
} > "$OUT/$ID.installer.yaml"

{
    header defaultLocale
    cat <<EOF
PackageLocale: en-US
Publisher: Digisensus
PublisherUrl: https://digisensus.com
PublisherSupportUrl: $REPOSITORY/issues
PrivacyUrl: $SITE/privacy
PackageName: Digisensus Recorder
PackageUrl: https://digisensus.com/call-recorder-mac/
License: GPL-3.0-only
LicenseUrl: $REPOSITORY/blob/main/LICENSE
Copyright: Copyright (c) Digisensus
ShortDescription: Free, open source call recorder and bot-free AI meeting note taker.
Description: |-
  Digisensus Recorder records Zoom, Google Meet, Microsoft Teams, WhatsApp and phone calls with no bot joining the meeting, then gives you transcripts that show who said what and AI meeting notes with the decisions and next steps.
  Recordings stay on your PC. Recording is free with no account, and nothing is uploaded unless you ask for a transcript. Transcripts in 100 languages are free up to 3 hours a day, or use your own server or AI provider.
Moniker: digisensus-recorder
Tags:
- ai-note-taker
- audio-recorder
- call-recorder
- meeting-notes
- meeting-recorder
- open-source
- speech-to-text
- transcription
ReleaseNotesUrl: $SITE/v1/app/windows/releases/$BUILD/notes
ManifestType: defaultLocale
ManifestVersion: $SCHEMA
EOF
} > "$OUT/$ID.locale.en-US.yaml"

echo "Wrote $OUT:"
ls "$OUT"
[ "${SUBMIT:-0}" == 1 ] || { echo "SUBMIT=1 opens the pull request to $UPSTREAM."; exit 0; }

OWNER="${WINGET_FORK:-$(gh api user -q .login)}"
FORK="$OWNER/winget-pkgs"
if ! gh api "repos/$FORK" >/dev/null 2>&1; then
    if [ -n "${WINGET_FORK:-}" ]; then gh repo fork "$UPSTREAM" --clone=false --org "$WINGET_FORK"; else gh repo fork "$UPSTREAM" --clone=false; fi
fi
BASE=""
for _ in $(seq 1 30); do
    gh repo sync "$FORK" --branch master >/dev/null 2>&1 || true
    BASE="$(gh api "repos/$FORK/git/ref/heads/master" -q .object.sha 2>/dev/null || true)"
    [ -n "$BASE" ] && break
    sleep 4
done
[ -n "$BASE" ] || { echo "No fork $FORK to push to" >&2; exit 1; }

KIND="New version"
gh api "repos/$UPSTREAM/contents/$FOLDER" >/dev/null 2>&1 || KIND="New package"
gh api "repos/$UPSTREAM/contents/$FOLDER/$VERSION" >/dev/null 2>&1 && KIND="Update version"
TITLE="$KIND: $ID version $VERSION"
BRANCH="$ID-$VERSION-$BUILD"
gh api "repos/$FORK/git/refs" -f ref="refs/heads/$BRANCH" -f sha="$BASE" >/dev/null
for file in "$OUT"/*.yaml; do
    path="$FOLDER/$VERSION/$(basename "$file")"
    existing="$(gh api "repos/$FORK/contents/$path?ref=$BRANCH" -q .sha 2>/dev/null || true)"
    gh api -X PUT "repos/$FORK/contents/$path" -f message="$TITLE" -f branch="$BRANCH" \
        -f content="$(base64 < "$file" | tr -d '\n')" ${existing:+-f sha="$existing"} >/dev/null
done
gh pr create --repo "$UPSTREAM" --base master --head "$OWNER:$BRANCH" --title "$TITLE" --body "$(cat <<EOF
## Description
Digisensus Recorder $VERSION (build $BUILD), submitted by its publisher. The manifest was written by the app's release script ($REPOSITORY/blob/main/packaging/winget.sh).

## Checklist
- [x] Signed the [Contributor License Agreement](https://cla.opensource.microsoft.com)

## Manifest Checklist
- [x] Checked that there aren't other open [pull requests](https://github.com/microsoft/winget-pkgs/pulls) for the same manifest update/change
- [x] This PR only modifies one (1) manifest
- [x] Manifest conforms to the [${SCHEMA%.*} schema](https://github.com/microsoft/winget-pkgs/tree/master/doc/manifest/schema/$SCHEMA)
EOF
)"
