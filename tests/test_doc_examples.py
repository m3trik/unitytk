#!/usr/bin/python
# coding=utf-8
"""Gate: every Python example in the docs binds to the live API.

pythontk's ``DocAudit`` checks each fenced Python block of every page under ``docs/``
and the Unity package's manual against the live objects: the block parses, every
attribute chain rooted in a known name resolves, every keyword binds where the call is
rooted so, and every ``from unitytk... import`` exposes its names. A C# or shell block
is not read.
"""
import unittest
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
DOCS = sorted([*(REPO / "docs").rglob("*.md"), *(REPO / "com.m3trik.unitytk" / "Documentation~").rglob("*.md")])


class TestDocExamples(unittest.TestCase):
    def test_the_docs_are_found(self):
        self.assertGreater(len(DOCS), 1, "no docs found: the gate would pass on nothing")

    def test_every_example_binds_to_the_live_api(self):
        import pythontk
        from pythontk import DocAudit

        import unitytk

        roots = {"unitytk": unitytk, "ptk": pythontk, "pythontk": pythontk}
        for path in DOCS:
            with self.subTest(doc=path.name):
                problems = DocAudit.audit_markdown(path.read_text(encoding="utf-8"), roots)
                self.assertEqual(problems, [], f"{path.name}: stale examples:\n" + "\n".join(problems))


if __name__ == "__main__":
    unittest.main()
