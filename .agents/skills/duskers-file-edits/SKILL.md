---
name: duskers-file-edits
description: Maintain DuskersAPI file edit annotations when changing repository files, preparing authorized Git commits, or diagnosing the File edit records GitHub check. Skip other repositories and read-only code reviews.
---

# DuskersAPI file edits

Work from the DuskersAPI Git root. Check `git status --short` and read
`AGENTS.md`. Keep the README frozen unless the user requests an edit.

Use Python 3.10+ and Git. Use `python3` or an installed Python executable
if `python` is unavailable.

When committing is authorized, stage only intended paths and inspect
`git diff --cached --stat`. If unrelated paths are already staged, preserve
them and isolate the intended commit. The helper includes all staged work.
Never stage the README just to add metadata.

Run `python tools/file_edits.py commit -m "message"`. The helper writes
the Git author's name and UTC author time, stages the records and commits.
It skips deleted paths and uses `docs/file-edits.json` for the README,
binary files and formats without an inline comment. Keep records generated.
A partially staged file needs its work reconciled before using the helper.
Without commit authorization leave the edits pending and report that
records will be generated at commit time.

Verify an existing commit with `python tools/file_edits.py check` in a
full clone. This checks HEAD, ignoring local edits. For stale committed
records after a manual commit or squash, inspect the reported paths and
use `python tools/file_edits.py commit --refresh -m "Repair edit records"`
when a correction commit is authorized. Recheck HEAD. Avoid rewriting
published history. Follow repository instructions for any authorized push.
