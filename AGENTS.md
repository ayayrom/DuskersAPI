# Repository instructions

Leave `README.md` unchanged unless the user explicitly asks you to update it.
This applies to feature work, version bumps, releases and documentation tasks.

When writing or updating any README, keep it concise and organized around
reader tasks. Mention recent changes only when they affect those tasks.
Prefer stable download links. Link to the changelog for release history
and to the guides for detailed instructions.

Commit only major code changes unless the user explicitly requests a commit.
Include related tests and documentation in the same commit. Leave minor fixes,
checklist edits and documentation-only changes uncommitted.

Skip the version bump when only Markdown (`.md`) files change. Otherwise,
increment the version in `build/DuskersAPI.Version.props` based on the
largest change outside Markdown files.

- Bug fixes, fixes to existing features and other small changes increment
  the patch number (1.1.0 → 1.1.1).
- New features increment the minor number and reset the patch number
  (1.1.1 → 1.2.0).
- Reserve the major number for big features. Increment it and reset both
  lower numbers (1.2.3 → 2.0.0).

Whenever the DuskersAPI version changes, build the plugin locally against
the installed game libraries. When a commit includes a version change, push
to the current branch's upstream and verify the remote commit.

Use GitHub Actions for automated testing. Check the Mission tests workflow
for the pushed commit and wait for both Windows and Linux results. Fix any
failures and verify the new run, or report the specific blocker.
