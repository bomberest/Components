#!/usr/bin/env python3
"""Validate and archive the UPM source, excluding the development Unity project."""

import argparse
import gzip
import json
from pathlib import Path
import re
import tarfile


DEVELOPMENT = Path(__file__).resolve().parents[2]
PACKAGE = DEVELOPMENT.parent
FOLDERS = {"Runtime", "Editor", "Integrations", "Samples", "Samples~", "Documentation~"}
ROOT_FILES = {"package.json", "README.md", "CHANGELOG.md", "LICENSE.md", "Third-Party Notices.txt"}
JUNK = {".DS_Store", "Thumbs.db", "__pycache__", ".git", ".idea"}


def validate():
    manifest = json.loads((PACKAGE / "package.json").read_text())
    if manifest.get("name") != "com.anvelop.components":
        raise ValueError("Unexpected UPM package identifier.")
    if not re.fullmatch(r"\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?", manifest.get("version", "")):
        raise ValueError("Package version must use semantic versioning.")
    for key in ("displayName", "description", "unity", "unityRelease", "author"):
        if not manifest.get(key):
            raise ValueError(f"Missing manifest field: {key}")
    for folder in FOLDERS:
        if not (PACKAGE / folder).is_dir():
            raise ValueError(f"Missing package folder: {folder}")
    for name in ROOT_FILES:
        if not (PACKAGE / name).is_file():
            raise ValueError(f"Missing package file: {name}")
    sample_roots = set()
    for sample in manifest.get("samples", []):
        path = PACKAGE / sample["path"]
        if not sample.get("displayName") or not path.resolve().is_relative_to((PACKAGE / "Samples~").resolve()) or not path.is_dir():
            raise ValueError(f"Invalid sample: {sample}")
        if any(path.rglob("*.cs")) and not any(path.rglob("*.asmdef")):
            raise ValueError(f"Sample needs its own assembly: {path}")
        sample_roots.add(path)
    for name, assembly in (("Runtime", "Anvelop.Components"), ("Editor", "Anvelop.Components.Editor")):
        definition = json.loads((PACKAGE / name / (assembly + ".asmdef")).read_text())
        if definition.get("name") != assembly:
            raise ValueError(f"Unexpected assembly name: {name}")
        if name == "Editor" and definition.get("includePlatforms") != ["Editor"]:
            raise ValueError("Editor assembly must be restricted to Editor.")
        if any("Samples" in reference or "Tests" in reference for reference in definition.get("references", [])):
            raise ValueError("Production assemblies cannot depend on examples or tests.")

    files, guids = [], {}
    allowed = ROOT_FILES | FOLDERS | {name + ".meta" for name in ROOT_FILES | FOLDERS}
    paths = []
    for root in PACKAGE.iterdir():
        if root == DEVELOPMENT or root.name.startswith("."):
            continue
        if root.name not in allowed:
            raise ValueError(f"Unexpected package content: {root.name}")
        paths.append(root)
        if root.is_dir() and not root.is_symlink():
            paths.extend(root.rglob("*"))
    for path in sorted(paths):
        relative = path.relative_to(PACKAGE)
        if any(part in JUNK for part in relative.parts):
            continue
        if path.is_symlink():
            raise ValueError(f"Symlinks must not be packaged: {relative}")
        if any(part.startswith(".") for part in relative.parts):
            raise ValueError(f"Unexpected package content: {relative}")
        if path.suffix in {".csproj", ".sln", ".tgz", ".unitypackage", ".exe", ".py", ".pyc"}:
            raise ValueError(f"Development or generated file in package: {relative}")
        if len(manifest["name"] + "/" + relative.as_posix()) >= 150:
            raise ValueError(f"Asset Store path must be under 150 characters: {relative}")
        # Documentation and '~' roots are hidden. Scripts inside importable samples
        # still need metadata so importing them preserves their references.
        hidden_root = relative.parts[0].endswith("~") and len(relative.parts) == 1
        if relative.parts[0] != "Documentation~" and not hidden_root and path not in sample_roots and path.suffix != ".meta":
            metadata = path.with_name(path.name + ".meta")
            if not metadata.is_file():
                raise ValueError(f"Missing .meta: {relative}")
        if not path.is_file():
            continue
        if path.suffix == ".meta":
            target = path.with_suffix("")
            if not target.exists():
                raise ValueError(f"Orphan metadata: {relative}")
            match = re.search(r"^guid: ([0-9a-f]{32})$", path.read_text(), re.MULTILINE)
            if not match or match[1] in guids:
                raise ValueError(f"Missing, invalid or duplicate GUID: {relative}")
            guids[match[1]] = relative
        files.append(path)
    return manifest, files


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Validate without creating an archive")
    args = parser.parse_args()
    try:
        manifest, files = validate()
        print(f"Validated {manifest['name']}@{manifest['version']}: {len(files)} files")
        if args.check:
            return
        output = DEVELOPMENT / "Artifacts" / f"{manifest['name']}-{manifest['version']}.tgz"
        output.parent.mkdir(exist_ok=True)
        temporary = output.with_suffix(".tmp")
        try:
            with temporary.open("wb") as raw, gzip.GzipFile(fileobj=raw, mode="wb", filename="", mtime=0) as compressed:
                with tarfile.open(fileobj=compressed, mode="w", format=tarfile.PAX_FORMAT) as archive:
                    for path in files:
                        info = archive.gettarinfo(str(path), arcname="package/" + path.relative_to(PACKAGE).as_posix())
                        info.uid = info.gid = info.mtime = 0
                        info.uname = info.gname = ""
                        info.mode = 0o644
                        with path.open("rb") as source:
                            archive.addfile(info, source)
            temporary.replace(output)
        finally:
            temporary.unlink(missing_ok=True)
        print(f"Built {output}")
        print("See Development~/Docs/Publishing.md for validation and Asset Store submission steps.")
    except (ValueError, OSError, KeyError, json.JSONDecodeError) as error:
        parser.exit(1, f"Package validation failed: {error}\n")


if __name__ == "__main__":
    main()
