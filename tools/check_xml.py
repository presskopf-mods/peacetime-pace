#!/usr/bin/env python3
"""Check that every XML file of the mod is well-formed.

Scans LoadFolders.xml and every *.xml in the folders of the mod. About/About.xml and LoadFolders.xml must exist.
Exit code 0 when all files parse, 1 otherwise.
"""
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
FOLDERS = ("About", "Common", "Languages")
REQUIRED = ("About/About.xml", "LoadFolders.xml")


def xml_files(root):
    paths = [*root.glob("*.xml"), *(p for folder in FOLDERS for p in (root / folder).rglob("*.xml"))]
    for path in sorted(paths):
        yield path, path.relative_to(root)


def main():
    failures = 0
    for rel in REQUIRED:
        if not (ROOT / rel).is_file():
            failures += 1
            print(f"FAIL required file missing: {rel}")
    count = 0
    for path, rel in xml_files(ROOT):
        count += 1
        try:
            ET.parse(path)
        except ET.ParseError as err:
            failures += 1
            print(f"FAIL {rel}: {err}")
    print(f"{count} XML files checked, {failures} failed")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
