#!/usr/bin/env python3
"""Check that every translation key the code uses exists in English Keyed.

Every call of Translate, TranslateSimple or TranslateWithBackup in Source/ (recursively, comments removed) must have
a receiver this script can resolve:
- a bare string literal: "Some.Key".Translate(...) (a literal in parentheses is rejected; write it bare);
- a key built from a configured prefix and an enum, such as ("OOC.DisableSource." + src).Translate(): DYNAMIC maps
  the prefix to the enum, whose members complete the key.
Any other receiver fails the check, so a new kind of call needs explicit handling here. A configured prefix that no
longer appears in the code fails too. English keys that are never used are reported as a warning only; values
"TODO" count as missing.
Exit code 0 when every used key exists, 1 otherwise.
"""
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DYNAMIC = {"OOC.DisableSource.": "BoostDisableSource", "PeacetimePace.Reason.": "BoostReason"}  # prefix -> enum

RAW = r'("{3,})[\s\S]*?\1'
VERBATIM = r'@"(?:[^"]|"")*"'
REGULAR = r'"(?:[^"\\\n]|\\.)*"'
CALL = re.compile(r"\.\s*(Translate|TranslateSimple|TranslateWithBackup)\s*\(")
# The receiver must be exactly one bare literal, or exactly ("prefix" + name).
LITERAL_RECEIVER = re.compile(r'(?<![\w$@"])"([A-Za-z0-9_.]+)"\s*$')
DYNAMIC_RECEIVER = re.compile(r'\(\s*"([A-Za-z0-9_.]+)"\s*\+\s*[A-Za-z_][A-Za-z0-9_.]*\s*\)\s*$')


def strip_comments(code):
    """Remove // and /* */ comments, keeping string literals and line numbers intact.

    Returns the cleaned code and the spans of its string literals (to skip calls written inside strings)."""
    out, spans, i, n = [], [], 0, len(code)
    length = 0

    def emit(text):
        nonlocal length
        out.append(text)
        length += len(text)

    while i < n:
        if code.startswith("//", i):
            j = code.find("\n", i)
            i = n if j < 0 else j
        elif code.startswith("/*", i):
            j = code.find("*/", i + 2)
            seg = code[i:n if j < 0 else j + 2]
            emit("\n" * seg.count("\n"))
            i = n if j < 0 else j + 2
        elif code.startswith('"""', i) or code[i] == '"' or code.startswith('@"', i):
            if code.startswith('"""', i):
                pattern = RAW
            elif code[i] == "@":
                pattern = VERBATIM
            else:
                pattern = REGULAR
            m = re.match(pattern, code[i:])
            if not m:
                emit(code[i]); i += 1; continue
            spans.append((length, length + len(m.group(0))))
            emit(m.group(0)); i += len(m.group(0))
        elif code[i] == "'":
            m = re.match(r"'(?:[^'\\]|\\.)*'", code[i:])
            seg = m.group(0) if m else code[i]
            emit(seg); i += len(seg)
        else:
            emit(code[i]); i += 1
    return "".join(out), spans


def enum_members(code, name):
    match = re.search(r"\benum\s+" + re.escape(name) + r"\b[^{]*\{([^}]*)\}", code)
    if not match:
        return None
    members = []
    for part in match.group(1).split(","):
        part = part.strip()
        if part:
            members.append(re.split(r"\s|=", part)[0])
    return members


def receiver_before(code, pos):
    """The text of the line up to '.Translate'; the receiver regexes are anchored at its end."""
    line_start = code.rfind("\n", 0, pos) + 1
    return code[line_start:pos].rstrip()


# The dynamic form ("prefix" + name) counts only where an expression starts: after one of these characters or reserved
# keywords (looking back across line breaks). Anything else, such as a name, `)`, `]` or `>`, makes the parentheses
# an argument list, so the call is unresolved. Only reserved keywords count: contextual ones (when, await, ...) and
# verbatim identifiers (@return) can be method names.
EXPRESSION_START_CHARS = set("(,=;{}[?:+-*/%!&|^~")
RESERVED_KEYWORDS = {"return", "in", "case", "is", "else", "throw"}


def starts_expression(before):
    before = before.rstrip()
    if not before:
        return True
    if before[-1] in EXPRESSION_START_CHARS:
        return True
    word = re.search(r"(@?)([A-Za-z_][A-Za-z0-9_]*)$", before)
    return bool(word) and not word.group(1) and word.group(2) in RESERVED_KEYWORDS


def literal_key(prefix):
    """The key if the receiver at the end of `prefix` is exactly one bare string literal: "Key".Translate(...).

    A literal in parentheses is not accepted (the parentheses could be a call's argument list); write it bare."""
    m = LITERAL_RECEIVER.search(prefix)
    return m.group(1) if m else None


def dynamic_prefix(prefix):
    """The configured prefix if the receiver at the end of `prefix` is exactly ("prefix" + name)."""
    m = DYNAMIC_RECEIVER.search(prefix)
    if not m or not starts_expression(prefix[:m.start()]):
        return None
    return m.group(1)


def inside(spans, pos):
    return any(a <= pos < b for a, b in spans)


def main():
    failures = 0
    files = sorted((ROOT / "Source").rglob("*.cs"))
    used = set()
    dynamic_seen = set()
    sources = {f: strip_comments(f.read_text(encoding="utf-8")) for f in files}
    for path, (code, spans) in sources.items():
        for m in CALL.finditer(code):
            if inside(spans, m.start()):
                continue
            recv = receiver_before(code, m.start())
            prefix = code[:m.start()].rstrip()
            key = literal_key(prefix)
            dyn = dynamic_prefix(prefix)
            if dyn and dyn in DYNAMIC:
                dynamic_seen.add(dyn)
            elif key:
                used.add(key)
            else:
                failures += 1
                line = code.count("\n", 0, m.start()) + 1
                print(f"FAIL unresolved translation call: {path.relative_to(ROOT)}:{line}: {recv.strip()}.{m.group(1)}(")
    all_code = "\n".join(code for code, _ in sources.values())
    for prefix, enum in DYNAMIC.items():
        if prefix not in dynamic_seen:
            failures += 1
            print(f"FAIL configured dynamic prefix {prefix} not found in any translation call")
            continue
        members = enum_members(all_code, enum)
        if not members:
            failures += 1
            print(f"FAIL enum {enum} not found")
            continue
        used.update(prefix + m for m in members)

    keyed = set()
    for path in sorted((ROOT / "Languages" / "English" / "Keyed").rglob("*.xml")):
        for child in ET.parse(path).getroot():
            if (child.text or "").strip() != "TODO":
                keyed.add(child.tag)

    for key in sorted(used - keyed):
        failures += 1
        print(f"FAIL missing English key: {key}")
    for key in sorted(keyed - used):
        print(f"warn unused English key: {key}")
    print(f"{len(used)} keys used, {len(keyed)} English keys, {failures} failures")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
