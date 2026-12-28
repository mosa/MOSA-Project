# Copyright (c) MOSA Project. Licensed under the New BSD License.

import pathlib
import unittest


DOCS = pathlib.Path(__file__).resolve().parents[2] / "Source" / "Docs"


class Arm32DocumentationTests(unittest.TestCase):
    def test_introduction_matches_documented_arm32_generations(self):
        introduction = (DOCS / "introduction.rst").read_text(encoding="utf-8")
        settings = (DOCS / "settings-options.rst").read_text(encoding="utf-8")
        arguments = (DOCS / "command-line-arguments.rst").read_text(encoding="utf-8")

        self.assertIn("32-bit ARM (ARMv6/ARMv7; in early development)", introduction)
        self.assertIn("64-bit ARMv8+ (in early development)", introduction)
        self.assertIn("``Base`` (ARMv6) and ``Modern`` (ARMv7, the default)", settings)
        self.assertIn("``Base`` for ARMv6 or ``Modern`` for ARMv7 (default)", arguments)


if __name__ == "__main__":
    unittest.main()
