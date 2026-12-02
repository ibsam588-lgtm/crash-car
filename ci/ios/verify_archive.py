"""Verify the native Unity product and every embedded Apple privacy manifest."""
import argparse
import hashlib
import json
import plistlib
import re
import subprocess
from pathlib import Path

BUNDLE = "com.corsairlabs.crashCarElysian"
LEVELPLAY_KEY = "2a20f5dbd"
INTERSTITIAL_ID = "0kv9r4kg1ot93wfy"
LANDSCAPE = {"UIInterfaceOrientationLandscapeLeft", "UIInterfaceOrientationLandscapeRight"}
VENDOR_PRIVACY_LOCATIONS = {
    "ChartboostSDK": "ChartboostSDKPrivacyInfo.bundle",
    "InMobiSDK": "Frameworks/InMobiSDK.framework",
    "InMobiCMP": "Frameworks/InMobiCMP.framework",
}


def load_plist(path):
    with path.open("rb") as source:
        return plistlib.load(source)


def verify(archive, version, build_number, expect_ads, verify_runtime=False):
    products = list((archive / "Products" / "Applications").glob("*.app"))
    if len(products) != 1:
        raise ValueError("Unity archive must contain exactly one game app")
    app = products[0]
    info = load_plist(app / "Info.plist")
    expected = {
        "CFBundleIdentifier": BUNDLE,
        "CFBundleDisplayName": "Crash Car: Elysian",
        "CFBundleShortVersionString": version,
        "CFBundleVersion": build_number,
        "MinimumOSVersion": "17.0",
        "CrashCarAdsEnabled": expect_ads,
        "LevelPlayAppKey": LEVELPLAY_KEY,
        "LevelPlayInterstitialAdUnitID": INTERSTITIAL_ID,
        "ITSAppUsesNonExemptEncryption": False,
    }
    for key, value in expected.items():
        if info.get(key) != value:
            raise ValueError(f"Unexpected value for {key}")
    if set(info.get("UIDeviceFamily", [])) != {1, 2}:
        raise ValueError("Archive must support iPhone and iPad")
    orientations = info.get("UISupportedInterfaceOrientations", [])
    if set(orientations) != LANDSCAPE or set(info.get("UISupportedInterfaceOrientations~ipad", orientations)) != LANDSCAPE:
        raise ValueError("Archive must support both landscape orientations")
    if any(key.startswith("NSLocation") for key in info):
        raise ValueError("Unexpected location permissions")
    if not info.get("NSUserTrackingUsageDescription") or not info.get("SKAdNetworkItems"):
        raise ValueError("Missing ad privacy purpose or supported ad attribution IDs")
    if bool(info.get("InMobiCMPPublisherCode")) != expect_ads:
        raise ValueError("Unexpected Choice CMP configuration")
    if not (app / "Frameworks" / "UnityFramework.framework" / "UnityFramework").is_file():
        raise ValueError("Unity native game framework missing")
    resources = ("PrivacyInfo.xcprivacy", "storefront-regions.json", "THIRD_PARTY_NOTICES.md")
    if any(not (app / resource).is_file() for resource in resources):
        raise ValueError("Game privacy, storefront, or credits resource missing")
    copied_manifests = {
        vendor: app / location / "PrivacyInfo.xcprivacy" for vendor, location in VENDOR_PRIVACY_LOCATIONS.items()
    }
    missing = [vendor for vendor, manifest in copied_manifests.items() if not manifest.is_file()]
    if missing:
        raise ValueError(f"Missing embedded vendor privacy manifests: {', '.join(missing)}")
    manifests = list(app.rglob("*.xcprivacy"))
    if len(manifests) < 5:
        raise ValueError("Native ad package privacy resources are incomplete")
    for manifest in manifests:
        data = load_plist(manifest)
        if data.get("NSPrivacyTrackingDomains") and data.get("NSPrivacyTracking") is not True:
            raise ValueError(f"Apple ITMS-91064 privacy manifest inconsistency in {manifest.relative_to(app)}")
    report = {
        "app": app.name, "bundle": BUNDLE, "version": version, "build_number": build_number,
        "ads_enabled": expect_ads, "privacy_manifests": sorted(path.relative_to(app).as_posix() for path in manifests),
        "vendor_privacy_sha256": {
            bundle: hashlib.sha256(manifest.read_bytes()).hexdigest() for bundle, manifest in copied_manifests.items()
        },
    }
    if verify_runtime:
        report["verified_dynamic_executables"] = check_dynamic_dependencies(app)
    print(json.dumps(report, indent=2))


def check_dynamic_dependencies(app):
    sdk = Path(subprocess.check_output(("xcrun", "--sdk", "iphoneos", "--show-sdk-path"), text=True).strip())
    game = app / load_plist(app / "Info.plist")["CFBundleExecutable"]
    framework_dir = app / "Frameworks"
    unity = framework_dir / "UnityFramework.framework" / "UnityFramework"
    launch_paths = subprocess.check_output(("xcrun", "otool", "-l", str(game)), text=True)
    if "path @executable_path/Frameworks " not in launch_paths:
        raise ValueError("The native app launcher cannot search its embedded Frameworks directory")

    pending = [game, unity]
    visited = set()
    expected = {f"@rpath/{vendor}.framework/{vendor}" for vendor in ("InMobiSDK", "InMobiCMP", "FBAudienceNetwork")}
    while pending:
        binary = pending.pop()
        if binary in visited:
            continue
        visited.add(binary)
        listing = subprocess.check_output(("xcrun", "otool", "-L", str(binary)), text=True)
        dependencies = {line.strip().split(" (", 1)[0] for line in listing.splitlines() if line.startswith("\t")}
        if binary == unity and not expected.issubset(dependencies):
            raise ValueError("UnityFramework is missing an expected InMobi or Meta dynamic library link")
        for dependency in dependencies:
            if not dependency.startswith("@rpath/"):
                continue
            relative = dependency.removeprefix("@rpath/")
            installed = framework_dir / relative
            if installed.is_file():
                pending.append(installed)
                continue
            if re.fullmatch(r"libswift[A-Za-z0-9_]+\.dylib", relative) and (
                sdk / "usr" / "lib" / "swift" / Path(relative).with_suffix(".tbd")
            ).is_file():
                continue
            raise ValueError(f"{binary.name} has an unresolved runtime dependency: {dependency}")
    return sorted(binary.relative_to(app).as_posix() for binary in visited)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("archive", type=Path)
    parser.add_argument("version")
    parser.add_argument("build_number")
    parser.add_argument("--ads", action="store_true")
    args = parser.parse_args()
    verify(args.archive, args.version, args.build_number, args.ads, verify_runtime=True)
