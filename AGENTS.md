<!-- Last edited: 2026-12-22T09:13:39Z by Aaron Ba -->
# Repository instructions

Leave `README.md` unchanged unless the user explicitly asks you to update it.
This applies to feature work, version bumps, releases and documentation tasks.

Use the `duskers-file-edits` skill for DuskersAPI changes. For authorized
commits, stage only the intended paths and run
`python tools/file_edits.py commit -m "message"` with Python 3.10 or later.
It records the Git author and UTC author date in comments or in
`docs/file-edits.json` for the frozen README and other formats.
Run `python tools/file_edits.py check` to verify the committed tree.

Whenever the DuskersAPI version changes, build the plugin locally against
the installed game libraries. Commit the version change and its related work,
then push to the current branch's upstream and verify the remote commit.

Use GitHub Actions for automated testing. Check the Mission tests workflow
for the pushed commit and wait for the file edit, Windows and Linux checks. Fix any
failures and verify the new run, or report the specific blocker.
