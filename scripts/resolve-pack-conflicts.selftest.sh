#!/usr/bin/env bash
# Exercise #5651 through real stopped merges, cherry-picks and rebases.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts
fixture=$(mktemp -d "$PWD/artifacts/pack-conflicts.XXXXXX")
trap 'rm -rf "$fixture"' EXIT
PYTHON=()
for candidate in python3 python py; do
  command=("$candidate")
  [ "$candidate" != py ] || command+=(-3)
  if version=$("${command[@]}" --version 2>&1) && [[ "$version" == Python\ 3.* ]]; then
    PYTHON=("${command[@]}")
    break
  fi
done
[ -n "${PYTHON[0]:-}" ] || { echo 'pack conflict self-test: needs Python 3 (python3, python or py -3)'; exit 1; }

"${PYTHON[@]}" - "$PWD/scripts/resolve-pack-conflicts.py" "$fixture" <<'PY'
import json
import os
from pathlib import Path
import subprocess
import sys

os.environ["GIT_CONFIG_NOSYSTEM"] = "1"
os.environ["GIT_CONFIG_GLOBAL"] = os.devnull
# Each case owns its repository, even when this script is invoked from a Git hook.
for variable in ("GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE",
                 "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES"):
    os.environ.pop(variable, None)
resolver = Path(sys.argv[1])
fixture = Path(sys.argv[2])
pack = "IDE/HexIDE/Localization/Packs/en.json"
runtime = "IDE/HexIDE.Runtime/Localization/Packs/ja.json"
test_pack = "IDE/HexIDE.Tests/Localization/Packs/fixture.json"
passed = failed = 0


def git(repo, *args, expected=0):
    result = subprocess.run(["git", "--literal-pathspecs", *args], cwd=repo, capture_output=True)
    assert result.returncode == expected, (args, result.stdout, result.stderr)
    return result.stdout


def source(keys, name="English", direction="ltr", newline="\n", final=True, bom=False):
    lines = ['{']
    for key, value in (("name", name), ("direction", direction)):
        if value is not None:
            lines.append('  ' + json.dumps(key) + ': ' + json.dumps(value, ensure_ascii=False) + ',')
    lines.append('  "strings": {')
    lines += ['    ' + json.dumps(k) + ': ' + json.dumps(v, ensure_ascii=False)
              + (',' if i < len(keys) - 1 else '') for i, (k, v) in enumerate(keys)]
    lines += ['  }', '}']
    return (b"\xef\xbb\xbf" if bom else b"") + (newline.join(lines) + (newline if final else '')).encode("utf-8")


def write(repo, path, data):
    target = repo / path
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(data)


def conflict(repo, base, ours, theirs, operation="merge", style="merge", autocrlf=False):
    repo.mkdir()
    git(repo, "init", "-q", "-b", "ours")
    git(repo, "config", "user.name", "Pack resolver self-test")
    git(repo, "config", "user.email", "pack-resolver@example.invalid")
    git(repo, "config", "commit.gpgsign", "false")
    git(repo, "config", "core.autocrlf", "true" if autocrlf else "false")
    git(repo, "config", "merge.conflictStyle", style)
    for path, data in base.items():
        write(repo, path, data)
    git(repo, "add", ".")
    git(repo, "commit", "-qm", "base")
    git(repo, "branch", "theirs")
    for path, data in ours.items():
        if data is None:
            (repo / path).unlink()
        else:
            write(repo, path, data)
    git(repo, "add", "-A")
    git(repo, "commit", "-qm", "ours")
    git(repo, "checkout", "-q", "theirs")
    for path, data in theirs.items():
        if data is None:
            (repo / path).unlink()
        else:
            write(repo, path, data)
    git(repo, "add", "-A")
    git(repo, "commit", "-qm", "theirs")
    git(repo, "checkout", "-q", "ours")
    args = {"merge": ["merge", "--no-edit", "theirs"],
            "cherry-pick": ["cherry-pick", "theirs"],
            "rebase": ["rebase", "theirs"]}[operation]
    git(repo, *args, expected=1)
    assert git(repo, "ls-files", "-u"), "fixture must actually conflict"


def resolve(repo, expected=0):
    result = subprocess.run([sys.executable, str(resolver)], cwd=repo, capture_output=True, text=True)
    assert result.returncode == expected, result.stdout + result.stderr
    return result.stdout + result.stderr


def unique(pairs):
    result = {}
    for key, value in pairs:
        assert key not in result, key
        result[key] = value
    return result


def resolved(repo, path, expected, newline="\n", final=True, bom=False):
    data = (repo / path).read_bytes()
    actual = json.loads(data.decode("utf-8-sig"), object_pairs_hook=unique)
    assert list(actual["strings"].items()) == expected, actual
    assert data.startswith(b"\xef\xbb\xbf") == bom
    assert data.endswith(newline.encode()) == final
    if newline == "\r\n":
        assert b"\n" not in data.replace(b"\r\n", b""), data
    else:
        assert b"\r" not in data, data
    assert not git(repo, "ls-files", "-u", "--", path), "result must be staged"
    assert not git(repo, "diff", "--", path), "worktree must match staged result"
    assert git(repo, "show", ":" + path).replace(b"\r\n", b"\n") == data.replace(b"\r\n", b"\n")
    return actual


def refused(repo, path, key):
    before = (repo / path).read_bytes()
    index = git(repo, "ls-files", "-u", "--", path)
    output = resolve(repo, expected=1)
    assert "refused" in output.lower() and path in output and key in output, output
    assert (repo / path).read_bytes() == before, "refused worktree changed"
    assert git(repo, "ls-files", "-u", "--", path) == index, "refused index changed"
    return output


def check(label, test):
    global passed, failed
    try:
        test(fixture / str(passed + failed))
        passed += 1
        print("  ok     " + label, flush=True)
    except Exception as error:
        failed += 1
        print("  WRONG  " + label + ": " + str(error), flush=True)


base = [("Str.Base", "base")]
ours = base + [("Str.Ours", "ours"), ("Str.Ours2", "ours 2")]
theirs = base + [("Str.Theirs", "日本語"), ("Str.Theirs2", "theirs 2")]


def append(repo, operation="merge", style="merge", newline="\n", final=True, bom=False, autocrlf=False, path=pack):
    def data(keys):
        return source(keys, newline=newline, final=final, bom=bom)
    conflict(repo, {path: data(base)}, {path: data(ours)}, {path: data(theirs)}, operation, style, autocrlf)
    output = resolve(repo)
    # During rebase Git calls the upstream side ours, and the replayed commit theirs.
    expected = base + (theirs[1:] + ours[1:] if operation == "rebase" else ours[1:] + theirs[1:])
    resolved(repo, path, expected, newline, final, bom)
    assert path in output and "resolved" in output and "ours: 2" in output and "theirs: 2" in output, output


check("merge appends ours then theirs, fixes commas and stages", append)
check("cherry-pick", lambda r: append(r, operation="cherry-pick"))
check("rebase uses Git's ours/theirs order", lambda r: append(r, operation="rebase"))
check("diff3 conflict style", lambda r: append(r, style="diff3"))
check("zdiff3 conflict style", lambda r: append(r, style="zdiff3"))
check("CRLF bytes", lambda r: append(r, newline="\r\n"))
check("CRLF checkout with autocrlf and LF index blobs", lambda r: append(r, newline="\r\n", autocrlf=True))
check("no final newline", lambda r: append(r, final=False))
check("UTF-8 BOM and non-ASCII bytes", lambda r: append(r, bom=True))
check("runtime pack folder", lambda r: append(r, path=runtime))
check("test fixture pack folder", lambda r: append(r, path=test_pack))
check("pack path with spaces", lambda r: append(r, path="other module/Localization/Packs/a pack.json"))
check("pack path is a literal Git pathspec", lambda r: append(r, path="other/Localization/Packs/[ab].json"))


def arguments(repo, option, expected):
    conflict(repo, {pack: source(base)}, {pack: source(ours)}, {pack: source(theirs)})
    before = (repo / pack).read_bytes()
    index = git(repo, "ls-files", "-u")
    result = subprocess.run([sys.executable, str(resolver), option], cwd=repo, capture_output=True, text=True)
    output = result.stdout + result.stderr
    assert result.returncode == expected and "usage:" in output.lower() and option in output, output
    assert (repo / pack).read_bytes() == before and git(repo, "ls-files", "-u") == index


check("help leaves conflicts untouched", lambda r: arguments(r, "--help", 0))
check("unknown options leave conflicts untouched", lambda r: arguments(r, "--dry-run", 2))


def shared(repo, same):
    left = base + [("Str.Shared", "one")]
    right = base + [("Str.Shared", "one" if same else "two")]
    # Different neighbouring additions force a textual conflict even with the same shared value.
    conflict(repo, {pack: source(base)}, {pack: source(left + [("Str.Left", "left")])},
             {pack: source(right + [("Str.Right", "right")])})
    if same:
        resolve(repo)
        resolved(repo, pack, left + [("Str.Left", "left"), ("Str.Right", "right")])
    else:
        output = refused(repo, pack, "Str.Shared")
        assert "one" in output and "two" in output, output


check("same added key and value kept once", lambda r: shared(r, True))
check("different added values refused with both values", lambda r: shared(r, False))


def edits(repo, left, right, expected=None, key="Str.Base", field_left=None, field_right=None):
    conflict(repo, {pack: source(base)},
             {pack: source(left, **(field_left or {}))}, {pack: source(right, **(field_right or {}))})
    if expected is None:
        return refused(repo, pack, key)
    resolve(repo)
    return resolved(repo, pack, expected)


check("theirs changes an existing value", lambda r: edits(r, ours, [("Str.Base", "changed")],
                                                        [("Str.Base", "changed")] + ours[1:]))
check("ours changes an existing value", lambda r: edits(r, [("Str.Base", "changed")], theirs,
                                                      [("Str.Base", "changed")] + theirs[1:]))
check("both change a value identically", lambda r: edits(r, [("Str.Base", "changed")] + ours[1:],
                                                       [("Str.Base", "changed")] + theirs[1:],
                                                       [("Str.Base", "changed")] + ours[1:] + theirs[1:]))
check("both change a value differently", lambda r: edits(r, [("Str.Base", "left")], [("Str.Base", "right")]))
check("delete versus change refused", lambda r: edits(r, [], [("Str.Base", "changed")]))
check("change versus delete refused", lambda r: edits(r, [("Str.Base", "changed")], []))
check("ours deletes, theirs leaves unchanged", lambda r: edits(r, [], theirs, theirs[1:]))
check("theirs deletes, ours leaves unchanged", lambda r: edits(r, ours, [], ours[1:]))


def delete_last(repo):
    conflict(repo, {pack: source(base + [("Str.Last", "last")])},
             {pack: source([("Str.Base", "changed"), ("Str.Last", "last")])}, {pack: source(base)})
    resolve(repo)
    resolved(repo, pack, [("Str.Base", "changed")])


def delete_all(repo):
    conflict(repo, {pack: source(base)},
             {pack: source([]).replace(b'"name": ', b'"name":  ')},
             {pack: source([]).replace(b'"name": ', b'"name":   ')})
    resolve(repo)
    resolved(repo, pack, [])


check("deleting the last key removes the preceding comma", delete_last)
check("both delete the only key, leaving an empty object", delete_all)


def metadata(repo):
    actual = edits(repo, ours, theirs, ours + theirs[1:], field_left={"name": "左"}, field_right={"direction": "rtl"})
    assert actual["name"] == "左" and actual["direction"] == "rtl", actual


def same_metadata(repo):
    actual = edits(repo, ours, theirs, ours + theirs[1:],
                   field_left={"name": "Same"}, field_right={"name": "Same"})
    assert actual["name"] == "Same", actual


def deleted_metadata(repo, both=False):
    actual = edits(repo, ours, theirs, ours + theirs[1:],
                   field_left={"direction": None}, field_right={"direction": None} if both else {})
    assert "direction" not in actual, actual


check("independent top-level changes merge", metadata)
check("same top-level changes kept once", same_metadata)
check("direction deleted on one side", deleted_metadata)
check("direction deleted on both sides", lambda r: deleted_metadata(r, both=True))
check("direction deletion versus change refused", lambda r: edits(r, ours, theirs, key="direction",
                                                                field_left={"direction": None}, field_right={"direction": "rtl"}))
check("different names refused", lambda r: edits(r, ours, theirs, key="name",
                                               field_left={"name": "Left"}, field_right={"name": "Right"}))
check("different directions refused", lambda r: edits(r, ours, theirs, key="direction",
                                                    field_left={"direction": "left"}, field_right={"direction": "right"}))


def invalid(repo, transform, stage):
    versions = [source(base), source(ours), source(theirs)]
    versions[stage] = transform(versions[stage])
    conflict(repo, {pack: versions[0]}, {pack: versions[1]}, {pack: versions[2]})
    refused(repo, pack, "")


for stage, label in enumerate(("base", "ours", "theirs")):
    check(label + " duplicate key refused", lambda r, s=stage: invalid(
        r, lambda b: b.replace(b'    "Str.Base": "base"', b'    "Str.Base": "base",\n    "Str.Base": "base"'), s))
check("duplicate top-level key refused", lambda r: invalid(
    r, lambda b: b.replace(b'  "name": "English",', b'  "name": "English",\n  "name": "English",'), 2))
check("invalid JSON refused", lambda r: invalid(r, lambda b: b.replace('"日本語"'.encode(), b'not-json'), 2))
check("multiline key refused", lambda r: invalid(r, lambda b: b.replace(b'"Str.Theirs": ', b'"Str.Theirs":\n      '), 2))
check("mixed line endings refused", lambda r: invalid(r, lambda b: b.replace(b'{\n', b'{\r\n', 1), 1))


def missing_stage(repo, delete=False):
    conflict(repo, {pack: source(base)} if delete else {"base.txt": b"base\n"},
             {pack: None if delete else source(ours)}, {pack: source(theirs)})
    refused(repo, pack, "stage")


check("add/add without base refused", missing_stage)
check("modify/delete without ours refused", lambda r: missing_stage(r, True))


def non_pack(repo):
    conflict(repo, {pack: source(base), "other.txt": b"base\n"},
             {pack: source(ours), "other.txt": b"ours\n"}, {pack: source(theirs), "other.txt": b"theirs\n"})
    before = (repo / "other.txt").read_bytes()
    index = git(repo, "ls-files", "-u", "--", "other.txt")
    output = resolve(repo)
    resolved(repo, pack, ours + theirs[1:])
    assert (repo / "other.txt").read_bytes() == before and git(repo, "ls-files", "-u", "--", "other.txt") == index
    assert "1 non-pack" in output, output


check("non-pack conflict untouched and counted", non_pack)


def partial(repo):
    conflict(repo, {pack: source(base), runtime: source(base)},
             {pack: source(ours), runtime: source([("Str.Base", "left")])},
             {pack: source(theirs), runtime: source([("Str.Base", "right")])})
    before = (repo / runtime).read_bytes()
    index = git(repo, "ls-files", "-u", "--", runtime)
    output = resolve(repo, expected=1)
    resolved(repo, pack, ours + theirs[1:])
    assert (repo / runtime).read_bytes() == before and git(repo, "ls-files", "-u", "--", runtime) == index
    assert pack in output and runtime in output and "refused" in output, output


check("safe file resolves beside a refused pack", partial)


def changes_in_two_blocks(repo):
    keys = [("Str.First", "first"), ("Str.Second", "second")]
    keys += [("Str.Middle" + str(i), "middle") for i in range(10)]
    keys += [("Str.Penultimate", "penultimate"), ("Str.Last", "last")]
    left, right = keys.copy(), keys.copy()
    left[0], left[-2] = (keys[0][0], "ours"), (keys[-2][0], "ours")
    right[1], right[-1] = (keys[1][0], "theirs"), (keys[-1][0], "theirs")
    conflict(repo, {pack: source(keys)}, {pack: source(left)}, {pack: source(right)}, style="diff3")
    assert (repo / pack).read_bytes().count(b"<<<<<<< ") == 2
    resolve(repo)
    expected = keys.copy()
    expected[0], expected[1], expected[-2], expected[-1] = left[0], right[1], left[-2], right[-1]
    resolved(repo, pack, expected)


check("one-sided changes git splits into two conflict blocks resolve", changes_in_two_blocks)


# The shape two pull requests give when each adds keys beside related ones, in two sections of the pack.
def additions_in_two_blocks(repo):
    keys = [("Str.Dialog.A", "a")] + [("Str.Middle" + str(i), "middle") for i in range(10)] + [("Str.StatusBar.Z", "z")]
    left = keys[:1] + [("Str.Dialog.Ours", "ours")] + keys[1:] + [("Str.StatusBar.Ours", "ours")]
    right = keys[:1] + [("Str.Dialog.Theirs", "theirs")] + keys[1:] + [("Str.StatusBar.Theirs", "theirs")]
    conflict(repo, {pack: source(keys)}, {pack: source(left)}, {pack: source(right)})
    assert (repo / pack).read_bytes().count(b"<<<<<<< ") == 2
    resolve(repo)
    resolved(repo, pack, left + [("Str.Dialog.Theirs", "theirs"), ("Str.StatusBar.Theirs", "theirs")])


check("keys both sides add in two places resolve", additions_in_two_blocks)


def stage_failure(repo):
    conflict(repo, {pack: source(base)}, {pack: source(ours)}, {pack: source(theirs)})
    write(repo, ".git/index.lock", b"self-test holds the index lock\n")
    refused(repo, pack, "index.lock")


check("a failed git add restores the conflicted bytes", stage_failure)


def verbatim(repo):
    left = source(ours).replace(b'"base"', b'"b\\u0061se"').replace(b'"Str.Ours": "ours"', b'"Str.Ours" :  "ours"  ')
    right = source(theirs).replace('"日本語"'.encode(), b'"\\u65e5\\u672c\\u8a9e"')
    conflict(repo, {pack: source(base)}, {pack: left}, {pack: right})
    resolve(repo)
    resolved(repo, pack, ours + theirs[1:])
    data = (repo / pack).read_bytes()
    assert b'"b\\u0061se"' in data and b'"Str.Ours" :  "ours"  ,' in data and b'"\\u65e5\\u672c\\u8a9e"' in data, data


check("escaping and spacing remain verbatim", verbatim)


def no_conflicts(repo):
    repo.mkdir()
    git(repo, "init", "-q")
    output = resolve(repo)
    assert "no" in output.lower() and "conflict" in output.lower(), output


check("no conflicts is a successful no-op", no_conflicts)
print(f"pack conflict self-test: {passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
PY
