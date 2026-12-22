# Last edited: 2026-12-22T09:13:39Z by Aaron Ba
"""Write edit records for a staged commit, or verify the committed tree."""

import argparse
import json
import os
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path


INDEX = "docs/file-edits.json"
PREFIX = "Last edited: "
COMMENTS = {
    ".cs": "// {}",
    ".py": "# {}",
    ".yml": "# {}",
    ".yaml": "# {}",
    ".gitignore": "# {}",
    ".md": "<!-- {} -->",
    ".csproj": "<!-- {} -->",
    ".props": "<!-- {} -->",
    ".targets": "<!-- {} -->",
    ".xml": "<!-- {} -->",
}


def git(*args):
    return subprocess.check_output(["git", "--literal-pathspecs", *args])


def paths(*args):
    return set(git(*args, "-z").decode().split("\0")) - {""}


def record(seconds, author):
    utc = datetime.fromtimestamp(int(seconds), timezone.utc)
    return f"{utc:%Y-%m-%dT%H:%M:%SZ} by {author}"


def last_edit(path):
    raw = git("log", "-1", "--format=%at%x00%an", "HEAD", "--", path)
    return record(*raw.decode().rstrip("\n").split("\0"))


def annotate(path, data, edit):
    """Return annotated bytes, or None for files documented in the index."""
    name = Path(path)
    style = COMMENTS.get(name.suffix or name.name)
    if path == "README.md" or not style or b"\0" in data:
        return None

    # Preserve byte order marks, required first lines and existing line endings.
    bom = b"\xef\xbb\xbf" if data.startswith(b"\xef\xbb\xbf") else b""
    lines = data[len(bom):].splitlines(keepends=True)
    if lines and name.suffix == ".md" and lines[0].strip() == b"---":
        return None
    pos = int(bool(lines and lines[0].startswith((b"#!", b"<?xml"))))
    newline = b"\r\n" if lines and lines[0].endswith(b"\r\n") else b"\n"
    marker = style.split("{}")[0].encode() + PREFIX.encode()
    if style.startswith("<!--"):
        edit = edit.replace("--", "&#45;&#45;")
    header = style.format(PREFIX + edit).encode() + newline
    if pos and not lines[0].endswith(b"\n"):
        lines[0] += newline
    if pos < len(lines) and lines[pos].startswith(marker):
        lines[pos] = header
    else:
        lines.insert(pos, header)
    return bom + b"".join(lines)


def check():
    if git("rev-parse", "--is-shallow-repository").strip() == b"true":
        sys.exit("Edit checks require complete Git history (fetch-depth: 0).")
    files = paths("ls-tree", "-r", "--name-only", "HEAD")
    expected = {}
    errors = []
    for path in sorted(files):
        edit = last_edit(path)
        data = git("show", "HEAD:" + path)
        updated = annotate(path, data, edit)
        if updated is None:
            expected[path] = edit
        elif updated != data:
            errors.append(f"{path}: expected {PREFIX}{edit}")

    if INDEX not in files:
        errors.append(f"Missing {INDEX}")
    else:
        actual = json.loads(git("show", "HEAD:" + INDEX))
        for path in sorted(set(actual) | set(expected)):
            if path not in expected or actual.get(path) != expected[path]:
                errors.append(f"{INDEX}: {path} expected {expected.get(path, 'no entry')}")
    if errors:
        sys.exit("\n".join(errors))
    print(f"Verified edit records for {len(files)} files at HEAD.")


def commit(message, refresh):
    """Only touch staged paths and the generated fallback index."""
    if git("ls-files", "--unmerged"):
        sys.exit("Resolve merge conflicts before recording edits.")
    changed = paths("diff", "--cached", "--name-only", "--no-renames")
    if not changed and not refresh:
        sys.exit("Stage the intended files first.")
    tracked = paths("ls-files", "--cached")
    has_head = subprocess.run(["git", "rev-parse", "--verify", "--quiet", "HEAD"],
                              stdout=subprocess.DEVNULL).returncode == 0
    initialize = not has_head or INDEX not in paths("ls-tree", "-r", "--name-only", "HEAD")
    targets = (tracked if initialize or refresh else changed & tracked) - {INDEX}
    # README.md is tracked through Git metadata only. Never edit or stage it.
    dirty = paths("diff", "--name-only", "--no-renames")
    unsafe = (dirty & (targets | {INDEX})) - {"README.md"}
    if unsafe or (initialize and Path(INDEX).exists()) or Path(INDEX).is_symlink():
        sys.exit(f"Refusing to overwrite unstaged work: {sorted(unsafe or {INDEX})}")
    if INDEX in changed:
        sys.exit(f"Unstage {INDEX} first. The helper generates it automatically.")

    author = git("var", "GIT_AUTHOR_IDENT").decode().rsplit(" <", 1)[0]
    seconds = int(time.time())
    edit = record(seconds, author)
    original = {} if initialize else json.loads(git("show", "HEAD:" + INDEX))
    entries = {} if refresh else original.copy()
    for path in changed:
        entries.pop(path, None)
    writes = {}
    for path in sorted(targets):
        file = Path(path)
        if file.is_symlink() or not file.is_file():
            sys.exit(f"Expected a regular file: {path}")
        data = file.read_bytes()
        updated = annotate(path, data, edit)
        if updated is None:
            entries[path] = edit if path in changed else last_edit(path)
        elif updated != data:
            if refresh and path not in changed and annotate(path, data, last_edit(path)) == data:
                continue
            writes[path] = updated
    if refresh and not initialize:
        entries[INDEX] = last_edit(INDEX)
    if initialize or entries != original:
        entries[INDEX] = edit
        writes[INDEX] = (json.dumps(entries, indent=2, sort_keys=True) + "\n").encode()
    for path, data in writes.items():
        Path(path).parent.mkdir(parents=True, exist_ok=True)
        Path(path).write_bytes(data)
    if writes:
        git("add", "--", *writes)
    env = dict(os.environ, GIT_AUTHOR_DATE=f"@{seconds} +0000")
    subprocess.run(["git", "commit", "-m", message], check=True, env=env)
    check()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("check")
    create = commands.add_parser("commit")
    create.add_argument("-m", "--message", required=True)
    create.add_argument("--refresh", action="store_true", help="Repair stale committed records")
    args = parser.parse_args()
    os.chdir(git("rev-parse", "--show-toplevel").decode().strip())
    if args.command == "check":
        check()
    else:
        commit(args.message, args.refresh)
