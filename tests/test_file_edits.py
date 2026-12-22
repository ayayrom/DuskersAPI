# Last edited: 2026-12-22T09:13:39Z by Aaron Ba
"""Exercise edit records in disposable repositories with real Git commits."""

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


TOOL = Path(__file__).resolve().parents[1] / "tools" / "file_edits.py"


class FileEdits(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.repo = Path(temp.name)
        self.env = {k: v for k, v in os.environ.items() if not k.startswith("GIT_")}
        self.env.update(GIT_AUTHOR_NAME="Test Editor", GIT_AUTHOR_EMAIL="test@example.org",
                        GIT_COMMITTER_NAME="Test Bot", GIT_COMMITTER_EMAIL="bot@example.org")
        self.git("init", "--quiet")
        self.git("config", "core.autocrlf", "false")
        self.git("config", "commit.gpgsign", "false")
        self.file = self.repo / "Test File.cs"
        self.file.write_bytes(b"// original\n")
        (self.repo / "README.md").write_bytes(b"# Frozen\n")
        self.git("add", ".")
        self.tool("commit", "-m", "Initial")

    def git(self, *args):
        return subprocess.check_output(["git", *args], cwd=self.repo, env=self.env)

    def tool(self, *args, fail=False):
        run = subprocess.run([sys.executable, TOOL, *args], cwd=self.repo, env=self.env,
                             capture_output=True, text=True)
        self.assertEqual(run.returncode, int(fail), run.stdout + run.stderr)
        return run.stderr

    def test_stale_record_survives_unrelated_commit(self):
        self.assertIn(b"by Test Editor", self.file.read_bytes())
        self.assertEqual((self.repo / "README.md").read_bytes(), b"# Frozen\n")
        self.file.write_bytes(self.file.read_bytes() + b"// changed\n")
        self.git("commit", "-am", "Skipped stamping", "--date=2024-01-01T00:00:00Z")
        self.git("commit", "--allow-empty", "-m", "Later")
        error = self.tool("check", fail=True)
        self.assertIn("Test File.cs", error)
        self.assertIn("2024-01-01T00:00:00Z", error)
        self.tool("commit", "--refresh", "-m", "Repair")

    def test_missing_header_and_stale_fallback(self):
        self.file.write_bytes(b"// no timestamp\n")
        (self.repo / "README.md").write_bytes(b"# Changed\n")
        self.git("commit", "-am", "Missing records", "--author=Someone Else <other@example.org>")
        error = self.tool("check", fail=True)
        self.assertIn("Test File.cs", error)
        self.assertIn("README.md", error)
        self.assertIn("by Someone Else", error)

    def test_partial_staging_is_preserved(self):
        self.file.write_bytes(b"// staged\n")
        self.git("add", self.file.name)
        self.file.write_bytes(b"// unstaged\n")
        self.assertIn("unstaged", self.tool("commit", "-m", "Partial", fail=True))
        self.assertEqual(self.file.read_bytes(), b"// unstaged\n")
        self.assertEqual(self.git("show", ":" + self.file.name), b"// staged\n")

    def test_untouched_file_and_binary(self):
        unchanged = self.file.read_bytes()
        binary = self.repo / "image.bin"
        binary.write_bytes(b"\x00\xff")
        self.git("add", binary.name)
        self.env["GIT_AUTHOR_NAME"] = "Another Editor"
        self.tool("commit", "-m", "Binary")
        self.assertEqual(binary.read_bytes(), b"\x00\xff")
        self.assertIn(b"image.bin", self.git("show", "HEAD:docs/file-edits.json"))
        self.assertEqual(unchanged, self.file.read_bytes())

    def test_rename_and_delete(self):
        self.git("mv", self.file.name, "Moved.cs")
        self.git("rm", "README.md")
        self.env["GIT_AUTHOR_NAME"] = "Another Editor"
        self.tool("commit", "-m", "Move and remove")
        moved = (self.repo / "Moved.cs").read_bytes()
        self.assertEqual(moved.count(b"Last edited:"), 1)
        self.assertIn(b"by Another Editor", moved)
        self.assertNotIn(b"README.md", self.git("show", "HEAD:docs/file-edits.json"))


if __name__ == "__main__":
    unittest.main()
