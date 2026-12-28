#!/usr/bin/env python3
"""Check the locked defNames of the save and settings contract.

Players' key bindings refer to these defNames, so for every game version in About.xml's supportedVersions each must be
loaded exactly once as a concrete def of the expected type. What a version loads comes from LoadFolders.xml: the
<Defs> folder under each listed folder ("/" is the mod root). Folders with a mod condition (IfModActive and the like)
do not count, since they may not load. Abstract defs (Abstract="True") do not count.
Exit code 0 when every locked defName is loaded exactly once in every supported version, 1 otherwise.
"""
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LOCKED = {
    "MUR_ToggleBoost": "KeyBindingDef",
    "MUR_OOCSpeedBoost": "KeyBindingCategoryDef",
}


def supported_versions():
    about = ET.parse(ROOT / "About" / "About.xml").getroot()
    return [li.text.strip() for li in about.findall("supportedVersions/li") if li.text and li.text.strip()]


def load_folders():
    """version -> list of unconditional folders, from LoadFolders.xml."""
    root = ET.parse(ROOT / "LoadFolders.xml").getroot()
    result = {}
    for node in root:
        version = node.tag[1:] if node.tag.startswith("v") else node.tag
        folders = []
        for li in node.findall("li"):
            if li.attrib:
                continue
            folders.append((li.text or "").strip().strip("/"))
        result[version] = folders
    return result


def concrete_defs(folder):
    defs_dir = (ROOT / folder / "Defs") if folder else (ROOT / "Defs")
    if not defs_dir.is_dir():
        return
    for path in sorted(defs_dir.rglob("*.xml")):
        for node in ET.parse(path).getroot():
            if (node.get("Abstract") or "").strip().lower() == "true":
                continue
            name = node.findtext("defName")
            if name:
                yield name.strip(), node.tag, path.relative_to(ROOT)


def main():
    versions = supported_versions()
    folders = load_folders()
    failures = 0
    if not versions:
        print("FAIL About.xml lists no supportedVersions")
        return 1
    for version in versions:
        if version not in folders:
            failures += 1
            print(f"FAIL LoadFolders.xml has no entry for supported version {version}")
            continue
        found = {}
        for folder in folders[version]:
            for name, tag, rel in concrete_defs(folder):
                found.setdefault(name, []).append((tag, rel))
        for name, tag in LOCKED.items():
            hits = found.get(name, [])
            if len(hits) != 1:
                failures += 1
                where = ", ".join(str(r) for _, r in hits) or "nowhere"
                print(f"FAIL {version} {name}: expected exactly one concrete {tag}, found {len(hits)} ({where})")
            elif hits[0][0] != tag:
                failures += 1
                print(f"FAIL {version} {name}: expected {tag}, found {hits[0][0]} in {hits[0][1]}")
            else:
                print(f"ok   {version} {name} ({tag}, {hits[0][1]})")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
