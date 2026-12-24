#!/usr/bin/env bash
set -euo pipefail

signing_dir="$RUNNER_TEMP/crash-car-signing"
keychain="$signing_dir/signing.keychain-db"
profile_dir="$HOME/Library/Developer/Xcode/UserData/Provisioning Profiles"
app_bundle="com.corsairlabs.crashCarElysian"

case "${1:-}" in
  prepare)
    : "${IOS_DISTRIBUTION_P12_BASE64:?Missing Apple distribution P12}"
    : "${IOS_DISTRIBUTION_CERT_PASSWORD:?Missing Apple distribution P12 password}"
    : "${IOS_PROVISIONING_PROFILE_BASE64:?Missing the App Store provisioning profile}"
    : "${IOS_ASC_API_KEY_BASE64:?Missing App Store Connect key}"
    [[ "${IOS_APPLE_TEAM_ID:-}" =~ ^[A-Z0-9]{10}$ ]] || { echo 'Set the Apple team ID'; exit 1; }
    [[ "${IOS_ASC_API_KEY_ID:-}" =~ ^[A-Z0-9]{10}$ ]] || { echo 'Set the App Store Connect key ID'; exit 1; }
    [[ "${IOS_ASC_API_ISSUER_ID:-}" =~ ^[0-9a-fA-F-]{36}$ ]] || { echo 'Set the App Store Connect issuer UUID'; exit 1; }

    umask 077
    mkdir -p "$signing_dir/private_keys" "$profile_dir"
    printf '%s' "$IOS_DISTRIBUTION_P12_BASE64" | base64 -D > "$signing_dir/distribution.p12"
    printf '%s' "$IOS_PROVISIONING_PROFILE_BASE64" | base64 -D > "$signing_dir/distribution.mobileprovision"
    printf '%s' "$IOS_ASC_API_KEY_BASE64" | base64 -D > "$signing_dir/private_keys/AuthKey_$IOS_ASC_API_KEY_ID.p8"
    security cms -D -i "$signing_dir/distribution.mobileprovision" > "$signing_dir/profile.plist"
    python3 - "$signing_dir" "$IOS_APPLE_TEAM_ID" "$app_bundle" <<'PY'
import datetime
import plistlib
import re
import sys
from pathlib import Path

folder, team, bundle = Path(sys.argv[1]), sys.argv[2], sys.argv[3]
with (folder / "profile.plist").open("rb") as source:
    profile = plistlib.load(source)
expiry = profile["ExpirationDate"].replace(tzinfo=datetime.timezone.utc)
entitlements = profile["Entitlements"]
if (profile.get("TeamIdentifier") != [team] or
    entitlements.get("application-identifier") != team + "." + bundle or
    entitlements.get("get-task-allow") is not False or
    profile.get("ProvisionsAllDevices", False) or profile.get("ProvisionedDevices") or
    expiry <= datetime.datetime.now(datetime.timezone.utc)):
    raise SystemExit("Use a current App Store distribution profile for this exact team and app.")
uuid, name = profile["UUID"], profile["Name"]
if not re.fullmatch(r"[0-9a-fA-F-]{36}", uuid) or "\n" in name or "\r" in name:
    raise SystemExit("Unexpected Apple profile name or UUID.")
(folder / "profile-uuid").write_text(uuid)
(folder / "profile-name").write_text(name)
with (folder / "ExportOptions.plist").open("wb") as output:
    plistlib.dump({
        "method": "app-store-connect",
        "destination": "export",
        "signingStyle": "manual",
        "signingCertificate": "Apple Distribution",
        "teamID": team,
        "provisioningProfiles": {bundle: name},
        "manageAppVersionAndBuildNumber": False,
    }, output)
PY
    profile_uuid=$(cat "$signing_dir/profile-uuid")
    cp "$signing_dir/distribution.mobileprovision" "$profile_dir/$profile_uuid.mobileprovision"
    keychain_password=$(openssl rand -hex 32)
    security create-keychain -p "$keychain_password" "$keychain"
    security set-keychain-settings -lut 21600 "$keychain"
    security unlock-keychain -p "$keychain_password" "$keychain"
    security import "$signing_dir/distribution.p12" -k "$keychain" -P "$IOS_DISTRIBUTION_CERT_PASSWORD" -T /usr/bin/codesign
    security set-key-partition-list -S apple-tool:,apple: -k "$keychain_password" "$keychain" >/dev/null
    security list-keychains -d user -s "$keychain"
    signer=$(security find-identity -v -p codesigning "$keychain" | awk '/Apple Distribution/ && !found {print $2; found = 1}')
    [[ "$signer" =~ ^[[:xdigit:]]{40}$ ]] || { echo 'No Apple Distribution identity in the temporary keychain'; exit 1; }
    cp /usr/bin/true "$signing_dir/signing-probe"
    python3 - "$signer" "$keychain" "$signing_dir/signing-probe" <<'PY'
import subprocess
import sys

identity, keychain, probe = sys.argv[1:]
try:
    subprocess.run(("/usr/bin/codesign", "--force", "--sign", identity, "--keychain", keychain,
                    "--identifier", "com.corsairlabs.crashCarElysian.signing-probe", probe),
                   check=True, timeout=30)
    subprocess.run(("/usr/bin/codesign", "--verify", "--strict", probe), check=True, timeout=30)
except subprocess.TimeoutExpired:
    raise SystemExit("The temporary Apple Distribution keychain requires an interactive signing prompt.") from None
print("Verified noninteractive Apple Distribution signing.")
PY
    rm -f -- "$signing_dir/signing-probe"
    printf 'CRASH_IOS_KEYCHAIN_PATH=%s\n' "$keychain" >> "$GITHUB_ENV"
    printf 'CRASH_IOS_PROFILE_NAME=%s\n' "$(cat "$signing_dir/profile-name")" >> "$GITHUB_ENV"
    printf 'IOS_APPLE_TEAM_ID=%s\n' "$IOS_APPLE_TEAM_ID" >> "$GITHUB_ENV"
    ;;
  upload)
    xcodebuild -exportArchive -archivePath "$RUNNER_TEMP/CrashCar.xcarchive" \
      -exportPath "$signing_dir/export" -exportOptionsPlist "$signing_dir/ExportOptions.plist"
    shopt -s nullglob
    ipas=("$signing_dir/export/"*.ipa)
    [[ "${#ipas[@]}" -eq 1 ]] || { echo 'Expected exactly one signed IPA'; exit 1; }
    ditto -x -k "${ipas[0]}" "$signing_dir/ipa-check"
    apps=("$signing_dir/ipa-check/Payload/"*.app)
    [[ "${#apps[@]}" -eq 1 ]] || { echo 'Expected exactly one signed app'; exit 1; }
    codesign --verify --deep --strict "${apps[0]}"
    python3 ci/ios/verify_archive.py "$signing_dir/ipa-check" "$CRASH_IOS_VERSION" \
      "$CRASH_IOS_BUILD_NUMBER" --exported --ads --sdk "$CRASH_IOS_SDK"
    cd "$signing_dir"
    xcrun altool --upload-app --type ios --file "${ipas[0]}" --apiKey "$IOS_ASC_API_KEY_ID" --apiIssuer "$IOS_ASC_API_ISSUER_ID"
    ;;
  clean)
if [[ -f "$signing_dir/profile-uuid" ]]; then
      profile_uuid=$(cat "$signing_dir/profile-uuid")
      if [[ "$profile_uuid" =~ ^[0-9a-fA-F-]{36}$ ]]; then rm -f -- "$profile_dir/$profile_uuid.mobileprovision"; fi
    fi
if [[ -f "$keychain" ]]; then security delete-keychain "$keychain" || true; fi
    rm -rf -- "$signing_dir"
    ;;
  *)
    echo 'Usage: signing.sh prepare|upload|clean' >&2
    exit 2
    ;;
esac
