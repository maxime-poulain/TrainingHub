"""Check Codex CLI discovery locally without printing prompts or calling a model."""

import json
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
GUIDES = ("src/Shared", "src/DDD", "src/DDDWithCqrs", "src/Web", "tests", "docs")


def prompt(directory):
    result = subprocess.run(
        ["codex", "debug", "prompt-input"], cwd=directory, check=True,
        capture_output=True, text=True,
    )
    return json.dumps(json.loads(result.stdout), ensure_ascii=False)


def check():
    context = prompt(ROOT)
    skills = sorted((ROOT / ".agents/skills").glob("*/SKILL.md"))
    roles = sorted((ROOT / ".codex/agents").glob("*.toml"))
    guide_path = ROOT / "scripts/codex-workspace.md"
    workspace = guide_path.read_text()
    missing = []
    if not skills or not roles:
        sys.exit("Expected both skills and agent profiles in the checkout.")
    if (ROOT.parent / "AGENTS.md").resolve() == guide_path:
        if workspace.splitlines()[0] not in prompt(ROOT.parent):
            missing.append("workspace guide in the parent session")
    for entry in skills:
        name = entry.parent.name
        if f"- {name}:" not in context or f"/{name}/SKILL.md" not in context:
            missing.append(f"skill {name}")
        procedure = f"../../../.claude/skills/{name}/SKILL.md"
        if f"({procedure})" not in entry.read_text() or not (entry.parent / procedure).is_file():
            missing.append(f"shared instructions for {name}")
        if name not in workspace:
            missing.append(f"workspace skill {name}")
    for role in roles:
        if f"{role.stem}: {{" not in context:
            missing.append(f"role {role.stem}")
        if role.stem not in workspace:
            missing.append(f"workspace role {role.stem}")
    for area in ("", *GUIDES):
        directory = ROOT / area
        active = prompt(directory) if area else context
        for guide in {ROOT / "AGENTS.md", directory / "AGENTS.md"}:
            if guide.read_text().splitlines()[0] not in active:
                missing.append(f"{guide.relative_to(ROOT)} from {area or '.'}")
    if missing:
        sys.exit("Check CLI compatibility and project trust. Missing " + ", ".join(missing))
    print(f"Found {len(skills)} skills, {len(roles)} roles and {1 + len(GUIDES)} guides.")


if __name__ == "__main__":
    try:
        check()
    except (OSError, subprocess.CalledProcessError, json.JSONDecodeError):
        sys.exit("Could not read Codex discovery data. Check codex debug prompt-input locally.")
