"""Select the latest stable iPhone device SDK installed on the GitHub macOS runner."""
import os
import re
import subprocess
from pathlib import Path


def version(value):
    return tuple(map(int, value.split(".")))


def select_toolchain(applications):
    candidates = []
    # Versioned aliases on GitHub images can point at a beta or release candidate.
    for app in sorted({path.resolve() for path in applications.glob("Xcode*.app")}):
        if not re.fullmatch(r"Xcode(?:_\d+(?:\.\d+){0,2})?\.app", app.name):
            continue
        developer = app / "Contents" / "Developer"
        env = dict(os.environ, DEVELOPER_DIR=str(developer))
        try:
            build = subprocess.check_output(["xcodebuild", "-version"], env=env, text=True)
            sdk = subprocess.check_output(
                ["xcrun", "--sdk", "iphoneos", "--show-sdk-version"], env=env, text=True
            ).strip()
        except subprocess.CalledProcessError:
            continue
        release = re.match(r"Xcode (\d+(?:\.\d+){0,2})(?:\n|$)", build)
        if not release or not re.fullmatch(r"\d+(?:\.\d+){0,2}", sdk):
            continue
        xcode = release.group(1)
        if version(sdk)[0] >= 27 and version(xcode)[0] >= 27:
            candidates.append((version(sdk), version(xcode), developer, sdk, xcode))
    if not candidates:
        raise RuntimeError("Crash Car requires stable Xcode 27+ with the iOS 27+ device SDK")
    _, _, developer, sdk, xcode = max(candidates)
    return developer, "iphoneos" + sdk, xcode


if __name__ == "__main__":
    directory, device_sdk, release = select_toolchain(Path("/Applications"))
    with Path(os.environ["GITHUB_ENV"]).open("a", encoding="utf-8") as output:
        print(f"DEVELOPER_DIR={directory}", file=output)
        print(f"CRASH_IOS_SDK={device_sdk}", file=output)
    print(f"Selected Xcode {release} with {device_sdk} at {directory}")
