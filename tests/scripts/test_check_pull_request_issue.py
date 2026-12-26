"""Exercise the check on the descriptions a pull request can carry, without GitHub."""

from importlib import import_module
from io import BytesIO, StringIO, TextIOWrapper
import json
import runpy
from unittest import TestCase
from unittest.mock import patch

checker = import_module("scripts.check-pull-request-issue")

REPOSITORY = "maxime-poulain/TrainingHub"
ISSUES = f"https://github.com/{REPOSITORY}/issues"


class LinkedIssueTests(TestCase):
    def run_on(self, description):
        """Run the script as the workflow does, and return its exit code and its output."""
        event = {"pull_request": {"body": description}, "repository": {"full_name": REPOSITORY}}
        sent = TextIOWrapper(BytesIO(json.dumps(event, ensure_ascii=False).encode("utf-8")))

        with (
            patch("sys.stdin", sent),
            patch("sys.stdout", new_callable=StringIO) as output,
            self.assertRaises(SystemExit) as end,
        ):
            runpy.run_path(checker.__file__, run_name="__main__")

        return end.exception.code, output.getvalue()

    def test_accepts_a_description_that_answers_for_its_issue(self):
        for description in (
            "Both pages now agree.\r\n\r\nCloses #490.\r\n",
            "Fixes #490",
            "resolved: #490",
            f"**Bug** [#490 Recalculate the price]({ISSUES}/490)\n\nThe API only.",
            "Four statuses are now defined.\n\nNo issue: this only changes a guide.",
        ):
            with self.subTest(description=description):
                self.assertEqual(self.run_on(description)[0], 0)

    def test_refuses_a_description_that_does_not(self):
        for description in (
            None,
            "",
            "The price now follows the VAT rate.",
            "Same defect as #474.",
            "Closes #<number>.",
            "Closes #0.",
            "Discloses #490.",
            "**Bug** [#490](https://github.com/somebody/else/issues/490)",
            f"See {ISSUES}.",
            "No issue:",
            "No issue: \nThe next line is no reason.",
            "No issue: <reason>",
            "There is No issue: here in the middle of a line.",
            "<!-- Closes #490. -->",
            "<!-- never closed\nCloses #490.",
            "```markdown\nCloses #490.\n```\n",
            "```markdown\nnever closed\nCloses #490.",
            "Write `Closes #490` in it.",
        ):
            with self.subTest(description=description):
                code, output = self.run_on(description)
                self.assertEqual(code, 1)
                self.assertIn("::error title=No linked issue::", output)

    def test_reads_what_follows_a_comment_or_a_code_block(self):
        for hidden in ("<!-- a note -->", "```bash\nls\n```", "Write `<!--` — “today”."):
            with self.subTest(hidden=hidden):
                self.assertEqual(self.run_on(f"{hidden}\n\nCloses #490.")[0], 0)
