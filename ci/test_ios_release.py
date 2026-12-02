import contextlib
import io
import plistlib
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from ios.verify_archive import (
    BUNDLE, INTERSTITIAL_ID, LANDSCAPE, LEVELPLAY_KEY, VENDOR_PRIVACY_LOCATIONS,
    check_dynamic_dependencies, verify,
)


class ApplePrivacyArchiveTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.archive = Path(directory.name)
        self.app = self.archive / "Products" / "Applications" / "CrashCar.app"
        framework = self.app / "Frameworks" / "UnityFramework.framework"
        framework.mkdir(parents=True)
        (framework / "UnityFramework").touch()
        (self.app / "storefront-regions.json").touch()
        (self.app / "THIRD_PARTY_NOTICES.md").touch()
        for name in ("", "IronSource.bundle", "Meta.bundle", *VENDOR_PRIVACY_LOCATIONS.values()):
            bundle = self.app / name
            bundle.mkdir(parents=True, exist_ok=True)
            (bundle / "PrivacyInfo.xcprivacy").write_bytes(plistlib.dumps({
                "NSPrivacyTracking": False, "NSPrivacyTrackingDomains": [],
            }))
        self.info = {
            "CFBundleIdentifier": BUNDLE, "CFBundleDisplayName": "Crash Car: Elysian",
            "CFBundleExecutable": "CrashCarElysian",
            "CFBundleShortVersionString": "1.1.0", "CFBundleVersion": "1",
            "MinimumOSVersion": "17.0", "CrashCarAdsEnabled": True,
            "LevelPlayAppKey": LEVELPLAY_KEY, "LevelPlayInterstitialAdUnitID": INTERSTITIAL_ID,
            "ITSAppUsesNonExemptEncryption": False, "UIDeviceFamily": [1, 2],
            "UISupportedInterfaceOrientations": sorted(LANDSCAPE),
            "NSUserTrackingUsageDescription": "Ad privacy", "InMobiCMPPublisherCode": "sample-code",
            "SKAdNetworkItems": [{"SKAdNetworkIdentifier": "su67r6k2v3.skadnetwork"}],
        }
        (self.app / "Info.plist").write_bytes(plistlib.dumps(self.info))

    def test_accepts_verified_iPhone_and_iPad_archive(self):
        with contextlib.redirect_stdout(io.StringIO()) as receipt:
            verify(self.archive, "1.1.0", "1", True)
        self.assertIn(BUNDLE, receipt.getvalue())

    def test_rejects_apple_ITMS_91064_for_any_embedded_manifest(self):
        (self.app / "ChartboostSDKPrivacyInfo.bundle" / "PrivacyInfo.xcprivacy").write_bytes(plistlib.dumps({
            "NSPrivacyTracking": False, "NSPrivacyTrackingDomains": ["ads.invalid"],
        }))
        with self.assertRaisesRegex(ValueError, "ITMS-91064.*Chartboost"):
            verify(self.archive, "1.1.0", "1", True)

    def test_rejects_missing_device_manifest_from_a_static_sdk(self):
        (self.app / VENDOR_PRIVACY_LOCATIONS["InMobiCMP"] / "PrivacyInfo.xcprivacy").unlink()
        with self.assertRaisesRegex(ValueError, "Missing embedded vendor privacy manifests.*InMobiCMP"):
            verify(self.archive, "1.1.0", "1", True)

    def test_rejects_linked_ad_framework_that_was_not_embedded(self):
        frameworks = self.app / "Frameworks"
        vendors = ("InMobiSDK", "InMobiCMP", "FBAudienceNetwork")
        for vendor in vendors:
            folder = frameworks / f"{vendor}.framework"
            folder.mkdir(exist_ok=True)
            (folder / vendor).touch()

        def otool_output(command, text):
            if "--show-sdk-path" in command:
                return str(self.archive / "iphoneos.sdk")
            if "-l" in command:
                return "path @executable_path/Frameworks (offset 12)\n"
            if command[-1].endswith("UnityFramework"):
                return "".join(f"\t@rpath/{vendor}.framework/{vendor} (compatibility version 1)\n" for vendor in vendors)
            return ""

        with mock.patch("ios.verify_archive.subprocess.check_output", side_effect=otool_output):
            completed = check_dynamic_dependencies(self.app)
            self.assertIn("Frameworks/InMobiCMP.framework/InMobiCMP", completed)
            (frameworks / "FBAudienceNetwork.framework" / "FBAudienceNetwork").unlink()
            with self.assertRaisesRegex(ValueError, "unresolved runtime dependency.*FBAudienceNetwork"):
                check_dynamic_dependencies(self.app)
