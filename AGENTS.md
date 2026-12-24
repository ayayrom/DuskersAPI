# Repository instructions

Leave `README.md` unchanged unless the user explicitly asks you to update it.
This applies to feature work, version bumps, releases and documentation tasks.

Commit only major code changes unless the user explicitly requests a commit.
Include related tests and documentation in the same commit. Leave minor fixes,
checklist edits and documentation-only changes uncommitted.

Whenever the DuskersAPI version changes, build the plugin locally against
the installed game libraries. When a commit includes a version change, push
to the current branch's upstream and verify the remote commit.

Use GitHub Actions for automated testing. Check the Mission tests workflow
for the pushed commit and wait for both Windows and Linux results. Fix any
failures and verify the new run, or report the specific blocker.
