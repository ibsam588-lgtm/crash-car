"""Verify the native Unity product and every embedded Apple privacy manifest."""
import argparse
import json
import plistlib
from pathlib import Path

BUNDLE = "com.corsairlabs.crashCarElysian"
LEVELPLAY_KEY = "2a20f5dbd"
INTERSTITIAL_ID = "0kv9r4kg1ot93wfy"
LANDSCAPE = {"UIInterfaceOrientationLandscapeLeft", "UIInterfaceOrientationLandscapeRight"}


def load_plist(path):
    with path.open("rb") as source:
        return plistlib.load(source)


def verify(archive, version, build_number, expect_ads):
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
    manifests = list(app.rglob("*.xcprivacy"))
    if len(manifests) < 5:
        raise ValueError("Native ad package privacy resources are incomplete")
    for manifest in manifests:
        data = load_plist(manifest)
        if data.get("NSPrivacyTrackingDomains") and data.get("NSPrivacyTracking") is not True:
            raise ValueError(f"Apple ITMS-91064 privacy manifest inconsistency in {manifest.relative_to(app)}")
    print(json.dumps({
        "app": app.name, "bundle": BUNDLE, "version": version, "build_number": build_number,
        "ads_enabled": expect_ads, "privacy_manifests": sorted(str(path.relative_to(app)) for path in manifests),
    }, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("archive", type=Path)
    parser.add_argument("version")
    parser.add_argument("build_number")
    parser.add_argument("--ads", action="store_true")
    args = parser.parse_args()
    verify(args.archive, args.version, args.build_number, args.ads)
