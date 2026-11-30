#!/usr/bin/env python3
# Resolve and stage clean three-way language-pack unions from Git's index (#5651).
# Run from the repository root after a merge, cherry-pick or rebase stops on conflicts:
#   python3 scripts/resolve-pack-conflicts.py
# Refused files keep their conflict markers and unmerged index entries.
import argparse
import codecs
from dataclasses import dataclass
import json
import os
from pathlib import Path
import re
import subprocess
import sys


class Refused(Exception):
    pass


def git(*args):
    result = subprocess.run(["git", "--literal-pathspecs", *args], capture_output=True)
    if result.returncode:
        raise Refused(result.stderr.decode("utf-8", errors="replace").strip())
    return result.stdout


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise Refused(f"duplicate key {key!r}")
        result[key] = value
    return result


def invalid_constant(value):
    raise Refused(f"invalid JSON constant {value}")


STRING = r'"(?:[^"\\]|\\.)*"'
KEY_LINE = re.compile(r'(?P<body>    (?P<key>' + STRING + r')[ \t]*:[ \t]*'
                      + STRING + r'[ \t]*)(?P<comma>,?)(?P<tail>[ \t]*)')
FIELD_LINE = re.compile(r'  (?P<key>' + STRING + r')[ \t]*:[ \t]*' + STRING + r',[ \t]*')


@dataclass
class Pack:
    data: dict
    lines: list
    key_lines: dict
    field_lines: dict
    newline: str
    final_newline: bool
    bom: bool

    @classmethod
    def read(cls, raw):
        try:
            text = raw.decode("utf-8-sig")
            data = json.loads(text, object_pairs_hook=unique_object, parse_constant=invalid_constant)
        except (UnicodeError, ValueError, RecursionError) as error:
            raise Refused(f"invalid UTF-8 JSON: {error}") from error
        if (not isinstance(data, dict) or not set(data) <= {"name", "direction", "strings"}
                or not isinstance(data.get("strings"), dict)
                or any(not isinstance(value, str) for key, value in data.items() if key != "strings")
                or any(not isinstance(value, str) for value in data["strings"].values())):
            raise Refused("expected a strings object of string values and only name/direction metadata")

        newline = "\r\n" if "\r\n" in text else "\n"
        remainder = text.replace(newline, "")
        if "\r" in remainder or "\n" in remainder:
            raise Refused("mixed or unsupported line endings")
        final = text.endswith(newline)
        lines = text.split(newline)
        if final:
            lines.pop()
        start = len(data)
        if (len(lines) < start + 3 or lines[0] != "{" or lines[start] != '  "strings": {'
                or lines[-2:] != ["  }", "}"]):
            raise Refused("expected one field per line and a multiline strings object")
        fields = {}
        for i in range(1, start):
            match = FIELD_LINE.fullmatch(lines[i])
            if not match:
                raise Refused(f"unsupported top-level field line {i + 1}")
            fields[json.loads(match["key"])] = i
        if set(fields) != set(data) - {"strings"}:
            raise Refused("expected name and direction before strings")
        keys = {}
        for line in lines[start + 1:-2]:
            match = KEY_LINE.fullmatch(line)
            if not match:
                raise Refused("each strings key must occupy one line with four spaces of indent")
            keys[json.loads(match["key"])] = line
        if list(keys) != list(data["strings"]):
            raise Refused("key lines do not match the strings object")
        return cls(data, lines, keys, fields, newline, final, raw.startswith(codecs.BOM_UTF8))


MISSING = object()


def describe(value):
    return "<deleted>" if value is MISSING else json.dumps(value, ensure_ascii=False)


def merge_values(base, ours, theirs):
    merged = {}
    for key in dict.fromkeys([*base, *ours, *theirs]):
        old = base.get(key, MISSING)
        left = ours.get(key, MISSING)
        right = theirs.get(key, MISSING)
        if left == right:
            value = left
        elif left == old:
            value = right
        elif right == old:
            value = left
        else:
            raise Refused(f"key {key!r}: ours {describe(left)}, theirs {describe(right)}")
        if value is not MISSING:
            merged[key] = value
    return merged


def fix_comma(line, last):
    match = KEY_LINE.fullmatch(line)
    return match["body"] + ("" if last else ",") + match["tail"]


def merge(base, ours, theirs):
    strings = merge_values(base.data["strings"], ours.data["strings"], theirs.data["strings"])
    fields = merge_values({k: base.data[k] for k in base.field_lines},
                          {k: ours.data[k] for k in ours.field_lines},
                          {k: theirs.data[k] for k in theirs.field_lines})
    lines = [ours.lines[0]]
    for key, i in ours.field_lines.items():
        if key in fields:
            lines.append(ours.lines[i] if fields[key] == ours.data[key]
                         else theirs.lines[theirs.field_lines[key]])
    lines.extend(theirs.lines[i] for key, i in theirs.field_lines.items()
                 if key in fields and key not in ours.field_lines)
    lines.append(ours.lines[len(ours.field_lines) + 1])

    selected = []
    for key, line in ours.key_lines.items():
        if key in strings:
            selected.append(line if strings[key] == ours.data["strings"][key] else theirs.key_lines[key])
    selected.extend(line for key, line in theirs.key_lines.items()
                    if key in strings and key not in ours.key_lines)
    lines.extend(fix_comma(line, i == len(selected) - 1) for i, line in enumerate(selected))
    lines.extend(ours.lines[-2:])
    text = ours.newline.join(lines) + (ours.newline if ours.final_newline else "")
    raw = (codecs.BOM_UTF8 if ours.bom else b"") + text.encode("utf-8")
    checked = Pack.read(raw)
    if checked.data != dict(fields, strings=strings):
        raise Refused("result does not contain exactly the merged fields and keys")
    return raw


def resolve(path):
    target = Path(path)
    for parent in [target, *target.parents]:
        if parent.is_symlink():
            raise Refused("symbolic link in working-tree path")
    versions = []
    for stage, label in ((1, "base"), (2, "ours"), (3, "theirs")):
        try:
            raw = git("show", f":{stage}:{path}")
        except Refused as error:
            raise Refused(f"missing index stage {stage} ({label}); add/add and modify/delete need manual resolution") from error
        # Git stores LF with core.autocrlf. Ask it for stage 2's checkout bytes so a Windows
        # conflict is written back with ours' CRLF, rather than the index's normalized LF.
        if stage == 2:
            raw = git("cat-file", "--filters", f"--path={path}", f":2:{path}")
        try:
            versions.append(Pack.read(raw))
        except Refused as error:
            raise Refused(f"{label}: {error}") from error
    base, ours, theirs = versions
    # The merge reads the three index stages, never the conflict markers, so how many blocks git left makes no
    # difference: two keys added at two places conflict in two blocks and are still a clean union.
    original = target.read_bytes()
    raw = merge(base, ours, theirs)
    try:
        target.write_bytes(raw)
        git("add", "--", path)
    except (OSError, Refused):
        target.write_bytes(original)
        raise
    return (len(ours.key_lines.keys() - base.key_lines.keys()),
            len(theirs.key_lines.keys() - base.key_lines.keys()))


def main():
    parser = argparse.ArgumentParser(description="Resolve and stage clean three-way language-pack unions (#5651).")
    parser.parse_args()
    try:
        root = os.fsdecode(git("rev-parse", "--show-toplevel")).rstrip("\r\n")
        os.chdir(root)
        paths = [os.fsdecode(path) for path in git("diff", "--name-only", "--diff-filter=U", "-z").split(b"\0") if path]
        packs = [path for path in paths if re.fullmatch(r".+/Localization/Packs/[^/]+\.json", path)]
    except (OSError, Refused) as error:
        print(f"pack conflicts: {error}", file=sys.stderr)
        return 1
    other = len(paths) - len(packs)
    if other:
        print(f"Left {other} non-pack conflict(s) untouched.")
    if not packs:
        print("No language-pack conflicts to resolve.")
        return 0
    failed = False
    for path in packs:
        label = json.dumps(path, ensure_ascii=False)
        try:
            ours, theirs = resolve(path)
            print(f"{label}: resolved (keys added from ours: {ours}, theirs: {theirs}); staged")
        except (OSError, Refused) as error:
            failed = True
            reason = str(error).replace("\r", r"\r").replace("\n", r"\n")
            print(f"{label}: refused: {reason}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
