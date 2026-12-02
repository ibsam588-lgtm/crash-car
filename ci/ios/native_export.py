"""Move exact Unity exports through unpublished GitHub draft releases."""
import argparse
import hashlib
import json
import os
import plistlib
import re
import subprocess
import tarfile
from pathlib import Path, PurePosixPath

PROJECT = "unity/CarCrashUnityPrototype"
REPO = "ibsam588-lgtm/crash-car"
EXPORT = "crash-car-xcode.tar.gz"
RECEIPT = "ios-native-source.json"


def git(*arguments):
    return subprocess.check_output(("git", *arguments), text=True).strip()


def gh(*arguments):
    return subprocess.check_output(("gh", *arguments, "--repo", REPO), text=True)


def digest(path):
    with path.open("rb") as data:
        return hashlib.file_digest(data, "sha256").hexdigest()


def validate_export(project, version, build_number):
    if not (project / "Unity-iPhone.xcodeproj" / "project.pbxproj").is_file():
        raise ValueError("The native export is missing its Xcode project")
    with (project / "Info.plist").open("rb") as source:
        metadata = plistlib.load(source)
    if metadata["CFBundleShortVersionString"] != version or metadata["CFBundleVersion"] != build_number:
        raise ValueError("The native export has an unexpected marketing version or build number")


def pack(project, output, version, build_number):
    validate_export(project, version, build_number)
    if git("status", "--porcelain", "--", PROJECT):
        raise ValueError("Restore transient Unity project settings so the source receipt identifies the committed game")
    output.mkdir(parents=True, exist_ok=True)
    archive = output / EXPORT
    with tarfile.open(archive, "w:gz", compresslevel=1) as packed:
        packed.add(project, arcname="CrashCar")
    metadata = {
        "repository": REPO,
        "commit": git("rev-parse", "HEAD"),
        "unity_tree": git("rev-parse", f"HEAD:{PROJECT}"),
        "version": version,
        "build_number": build_number,
        "sha256": digest(archive),
        "bytes": archive.stat().st_size,
    }
    (output / RECEIPT).write_text(json.dumps(metadata, indent=2) + "\n", encoding="utf8")
    print(metadata["sha256"])


def fetch(tag, expected_digest, output, version, build_number):
    if not re.fullmatch(r"ios-native-[0-9a-z.-]{5,70}", tag) or not re.fullmatch(r"[a-f0-9]{64}", expected_digest):
        raise ValueError("Supply an iOS candidate draft tag and the locally computed SHA-256.")
    draft = json.loads(gh("release", "view", tag, "--json", "isDraft,assets"))
    if not draft["isDraft"] or {asset["name"] for asset in draft["assets"]} != {EXPORT, RECEIPT}:
        raise ValueError("The native candidate must be an unpublished GitHub draft with both exact assets")
    temporary = Path(os.environ["RUNNER_TEMP"]) / "ios-candidate"
    temporary.mkdir()
    subprocess.run(("gh", "release", "download", tag, "--repo", REPO, "--dir", str(temporary),
                    "--pattern", EXPORT, "--pattern", RECEIPT), check=True)
    archive = temporary / EXPORT
    receipt = json.loads((temporary / RECEIPT).read_text(encoding="utf8"))
    if (receipt["repository"] != REPO or receipt["version"] != version or
        receipt["build_number"] != build_number or receipt["sha256"] != expected_digest or
        receipt["bytes"] != archive.stat().st_size or archive.stat().st_size >= 2 * 1024**3 or
        digest(archive) != expected_digest):
        raise ValueError("The native candidate receipt does not match the requested app build")

    source = receipt["commit"]
    if not re.fullmatch(r"[a-f0-9]{40}", source):
        raise ValueError("The native source does not identify an exact Git commit")
    subprocess.run(("git", "merge-base", "--is-ancestor", source, "HEAD"), check=True)
    if receipt["unity_tree"] != git("rev-parse", f"{source}:{PROJECT}") or receipt["unity_tree"] != git("rev-parse", f"HEAD:{PROJECT}"):
        raise ValueError("The native export was not built from the game's current source")
    with tarfile.open(archive, "r:gz") as candidate:
        for member in candidate.getmembers():
            path = PurePosixPath(member.name)
            if not path.parts or path.parts[0] != "CrashCar" or ".." in path.parts or not (member.isfile() or member.isdir()):
                raise ValueError("Unexpected path or file type in native export")
        candidate.extractall(output, filter="data")
    validate_export(output / "CrashCar", version, build_number)
    print(f"Verified native iOS candidate {source[:12]}, version {version}, build {build_number}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    subparsers = parser.add_subparsers(dest="command", required=True)
    for name in ("pack", "fetch"):
        subparser = subparsers.add_parser(name)
        subparser.add_argument("--output", type=Path, required=True)
        subparser.add_argument("--version", required=True)
        subparser.add_argument("--build-number", required=True)
        if name == "pack":
            subparser.add_argument("--project", type=Path, required=True)
        else:
            subparser.add_argument("--tag", required=True)
            subparser.add_argument("--sha256", required=True)
    args = parser.parse_args()
    if args.command == "pack":
        pack(args.project, args.output, args.version, args.build_number)
    else:
        fetch(args.tag, args.sha256, args.output, args.version, args.build_number)
