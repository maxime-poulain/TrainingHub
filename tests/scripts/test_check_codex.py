"""Exercise the discovery check without a Codex installation or a real prompt."""

from importlib import import_module
from io import StringIO
import json
from pathlib import Path
import runpy
import subprocess
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import patch

checker = import_module("scripts.check-codex")


class DiscoveryTests(TestCase):
    def setUp(self):
        workspace = Path(self.enterContext(TemporaryDirectory())).resolve()
        self.root = workspace / "TrainingHub"
        self.enterContext(patch.object(checker, "ROOT", self.root))
        self.output = self.enterContext(patch("sys.stdout", new_callable=StringIO))
        self.cli = self.enterContext(patch("subprocess.run", side_effect=self.prompt))

        self.write("AGENTS.md", "# Project")
        self.write("scripts/codex-workspace.md", "# Workspace\ndomain reviewer")
        self.write(".codex/agents/reviewer.toml", 'name = "reviewer"')
        self.procedure = ".claude/skills/domain/SKILL.md"
        self.entry = ".agents/skills/domain/SKILL.md"
        self.write(self.procedure, "# Domain")
        self.write(self.entry, f"[instructions](../../../{self.procedure})")
        self.context = {
            workspace: "# Workspace",
            self.root: "# Project\n- domain: /project/.agents/skills/domain/SKILL.md\nreviewer: {}",
        }
        for area in checker.GUIDES:
            self.write(f"{area}/AGENTS.md", f"# Guide for {area}")
            self.context[self.root / area] = f"# Project\n# Guide for {area}"

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def prompt(self, command, *, cwd, **options):
        self.assertEqual(command, ["codex", "debug", "prompt-input"])
        self.assertTrue(options["check"])
        return subprocess.CompletedProcess(command, 0, json.dumps([self.context[cwd]]))

    def test_reports_counts_and_only_probes_the_checkout_by_default(self):
        checker.check()
        self.assertEqual(self.output.getvalue(), "Found 1 skills, 1 roles and 7 guides.\n")
        self.assertCountEqual(
            [call.kwargs["cwd"] for call in self.cli.call_args_list],
            [self.root, *(self.root / area for area in checker.GUIDES)],
        )

    def test_checks_the_parent_session_when_the_workspace_guide_is_linked(self):
        (self.root.parent / "AGENTS.md").symlink_to(self.root / "scripts/codex-workspace.md")
        self.context[self.root.parent] = "# A different guide"
        with self.assertRaisesRegex(SystemExit, "workspace guide in the parent session"):
            checker.check()
        self.context[self.root.parent] = "# Workspace"
        checker.check()

    def test_reports_missing_skills_roles_and_local_guides_together(self):
        self.context[self.root] = "# Project"
        self.context[self.root / "docs"] = "# Project"
        self.write("scripts/codex-workspace.md", "# Workspace")
        with self.assertRaises(SystemExit) as failure:
            checker.check()
        missing = str(failure.exception).partition("Missing ")[2].split(", ")
        self.assertCountEqual(missing, [
            "skill domain", "workspace skill domain",
            "role reviewer", "workspace role reviewer",
            "docs/AGENTS.md from docs",
        ])

    def test_requires_both_the_link_and_the_shared_procedure(self):
        self.write(self.entry, "# No link")
        with self.assertRaisesRegex(SystemExit, "shared instructions for domain"):
            checker.check()
        self.write(self.entry, f"[instructions](../../../{self.procedure})")
        (self.root / self.procedure).unlink()
        with self.assertRaisesRegex(SystemExit, "shared instructions for domain"):
            checker.check()

    def test_rejects_an_empty_inventory(self):
        (self.root / self.entry).unlink()
        with self.assertRaisesRegex(SystemExit, "Expected both skills and agent profiles"):
            checker.check()


class CommandTests(TestCase):
    def test_invalid_cli_output_fails_without_exposing_the_prompt(self):
        result = subprocess.CompletedProcess("codex", 0, "private prompt")
        with patch("subprocess.run", return_value=result), self.assertRaises(SystemExit) as failure:
            runpy.run_path(checker.__file__, run_name="__main__")
        self.assertIn("Could not read Codex discovery data", str(failure.exception))
        self.assertNotIn(result.stdout, str(failure.exception))
