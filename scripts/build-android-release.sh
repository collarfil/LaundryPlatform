#!/bin/bash
# Builds a signed release APK to install on Android test phones.
#
# Usage:
#   export LAUNDRY_KEYSTORE=~/projects/LaundryPlatform-signing/laundry-release.keystore
#   export LAUNDRY_KEYSTORE_PASSWORD='...'          # from the signing folder's README
#   scripts/build-android-release.sh https://cleanwash-api.onrender.com
#
# Output: artifacts/CleanWash-<version>.apk  (share via Google Drive / WhatsApp / Firebase App Distribution)
set -euo pipefail
API_URL="${1:?Usage: $0 <https://your-api-url> [--allow-http]}"
ALLOW_HTTP="false"; [ "${2:-}" = "--allow-http" ] && ALLOW_HTTP="true"
: "${LAUNDRY_KEYSTORE:?Set LAUNDRY_KEYSTORE to the .keystore path}"
: "${LAUNDRY_KEYSTORE_PASSWORD:?Set LAUNDRY_KEYSTORE_PASSWORD}"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT/src/Mobile/Laundry.Mobile/Laundry.Mobile.csproj"
OUT="$ROOT/artifacts"
mkdir -p "$OUT"

dotnet publish "$PROJECT" -f net11.0-android -c Release \
  -p:ApiBaseUrl="$API_URL" \
  -p:AllowCleartext="$ALLOW_HTTP" \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore="$LAUNDRY_KEYSTORE" \
  -p:AndroidSigningKeyAlias=laundry \
  -p:AndroidSigningKeyPass=env:LAUNDRY_KEYSTORE_PASSWORD \
  -p:AndroidSigningStorePass=env:LAUNDRY_KEYSTORE_PASSWORD \
  -o "$OUT/publish"

VERSION=$(grep -o '<ApplicationDisplayVersion>[^<]*' "$PROJECT" | cut -d'>' -f2)
APK=$(ls "$OUT"/publish/*-Signed.apk | head -1)
cp "$APK" "$OUT/CleanWash-$VERSION.apk"
echo "Signed APK: $OUT/CleanWash-$VERSION.apk  (server: $API_URL)"
