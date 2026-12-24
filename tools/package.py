"""Build one reproducible VPM zip and add its checksum to the public listing."""
import hashlib
import io
import json
import re
import zipfile
from datetime import datetime, timedelta
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = ROOT / "Packages/dev.vrcq.unity"
INDEX = ROOT / "docs/index.json"
REPOSITORY = "https://github.com/geniro-art/vrcq-for-unity"
LISTING = "https://geniro-art.github.io/vrcq-for-unity/index.json"


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def package_info():
    info = json.loads((PACKAGE / "package.json").read_bytes())
    name, version = info["name"], info["version"]
    require(name == PACKAGE.name and re.fullmatch(r"\d+\.\d+\.\d+", version), "Invalid package ID or version")
    filename = f"{name}-{version}.zip"
    url = f"{REPOSITORY}/releases/download/v{version}/{filename}"
    require(info["url"] == url, f"Update package.json url to {url}")
    for readme in ("README.md", "README.ja.md"):
        require(f"?path=/Packages/{name}#v{version}\n" in (ROOT / readme).read_text(encoding="utf-8"),
                f"Update the git URL in {readme} to #v{version}")
    require(info["license"] == "MIT" and
            (ROOT / "LICENSE").read_bytes() == (PACKAGE / "LICENSE.txt").read_bytes(), "License mismatch")
    pins = json.loads((ROOT / "unity-dependencies.json").read_bytes())["dependencies"]
    require(all(pins.get(k) == v for k, v in info["dependencies"].items()), "Unity dependency mismatch")
    for package in ("com.vrchat.avatars", "nadena.dev.ndmf"):
        require(info["vpmDependencies"].get(package) == ">=" + pins[package],
                f"{package} dependency mismatch")
    return filename, info


def build(version):
    # Unity can miss changed assembly definitions when upgrades preserve mtimes.
    # Keep ZIPs reproducible per version. ZIP timestamps have two-second precision.
    major, minor, patch = map(int, version.split("."))
    stamp = datetime(2026 + major, 1, 1) + timedelta(days=minor, seconds=2 * patch)
    files = {}
    guids = set()
    for path in sorted(PACKAGE.rglob("*")):
        name = path.relative_to(PACKAGE).as_posix()
        require(not path.is_symlink(), f"Unexpected link {name}")
        if path.suffix == ".meta":
            require(path.with_suffix("").exists(), f"Orphaned meta file {name}")
            match = re.search(r"^guid: ([a-f0-9]{32})$", path.read_text(), re.M)
            require(match and match[1] not in guids, f"Invalid or duplicate GUID in {name}")
            guids.add(match[1])
        else:
            require(Path(str(path) + ".meta").is_file(), f"Missing .meta for {name}")
            if path.is_dir():
                require(name == "Editor", f"Unexpected directory {name}")
                continue
            require(name in ("LICENSE.txt", "package.json", "README.md") or
                    path.suffix in (".cs", ".asmdef"), f"Unexpected file {name}")
        files[name] = path.read_bytes()
    archive = io.BytesIO()
    with zipfile.ZipFile(archive, "w") as out:
        for name, contents in files.items():
            entry = zipfile.ZipInfo(name, stamp.timetuple()[:6])
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            out.writestr(entry, contents, compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
    with zipfile.ZipFile(archive) as check:
        require(check.testzip() is None and set(check.namelist()) == files.keys(), "Invalid package zip")
    return archive.getvalue()


def main():
    filename, info = package_info()
    data = build(info["version"])
    info["zipSHA256"] = hashlib.sha256(data).hexdigest()
    listing = {
        "name": "VRCQ for Unity",
        "id": "dev.vrcq.packages",
        "url": LISTING,
        "author": "geniroart",
        "packages": {},
    }
    if INDEX.exists():
        old = json.loads(INDEX.read_bytes())
        require(old["id"] == listing["id"], "Unexpected VPM repository ID")
        listing["packages"] = old["packages"]
    versions = listing["packages"].setdefault(info["name"], {"versions": {}})["versions"]
    versions[info["version"]] = info
    target = ROOT / "build" / filename
    target.parent.mkdir(exist_ok=True)
    target.write_bytes(data)
    INDEX.write_text(json.dumps(listing, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"{info['zipSHA256']}  {target.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
