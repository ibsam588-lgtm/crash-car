import contextlib
import io
import plistlib
import tempfile
import unittest
from pathlib import Path

from ios.verify_archive import BUNDLE, INTERSTITIAL_ID, LANDSCAPE, LEVELPLAY_KEY, verify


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
        for name in ("", "Choice.bundle", "IronSource.bundle", "Chartboost.bundle", "Meta.bundle"):
            bundle = self.app / name
            bundle.mkdir(exist_ok=True)
            (bundle / "PrivacyInfo.xcprivacy").write_bytes(plistlib.dumps({
                "NSPrivacyTracking": False, "NSPrivacyTrackingDomains": [],
            }))
        self.info = {
            "CFBundleIdentifier": BUNDLE, "CFBundleDisplayName": "Crash Car: Elysian",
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
        (self.app / "Chartboost.bundle" / "PrivacyInfo.xcprivacy").write_bytes(plistlib.dumps({
            "NSPrivacyTracking": False, "NSPrivacyTrackingDomains": ["ads.invalid"],
        }))
        with self.assertRaisesRegex(ValueError, "ITMS-91064.*Chartboost"):
            verify(self.archive, "1.1.0", "1", True)
