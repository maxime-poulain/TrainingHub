# Claude Code plugins

[Project settings](../settings.json) declare the [official marketplace](https://github.com/anthropics/claude-plugins-official)
and the [.NET team's marketplace](https://github.com/dotnet/skills), and enable the plugins below
for TrainingHub. Open Claude Code at the repository root, review
the project trust and plugin prompts, then check `/plugin`. Each developer controls local
installation and tool permissions. The [project skills](../skills/) work independently.
A plugin skill that matches the task is read in full, references included, like a project skill.

| Plugin | When to use it | First check |
|---|---|---|
| `csharp-lsp` | Navigate C# types and references | Find the caller of `TrainingSession.MoveSeat`. |
| `pr-review-toolkit` | Review a focused diff for silent failures, missing tests and type design | Compare advice against the applicable ADR. |
| `playwright` | Exercise Blazor through the BFF in development | Browse a public training with the local services running. |
| `skill-creator` | Write, improve or evaluate a skill | Start with the prompts and graders under a skill's `evals/` directory. |
| `context7` | Check framework APIs for the version the repository uses | Look up a public EF Core API by name. |
| `dotnet-test` | Write, review or prove tests with the .NET team's skills, after `traininghub-verification` | Ask whether a test for `Trainer.MarkForDeletion` catches a removed event. |

## Local prerequisites and data boundaries

- C# navigation needs `csharp-ls` on the PATH inherited by Claude Code. With the .NET SDK installed,
  run `dotnet tool install --global csharp-ls` if missing. Check `csharp-ls --version`.
- Playwright runs locally through `npx` and needs Node.js, npm and a compatible browser.
  Use a development account and test data. Review actions that submit forms or change state.
- Context7 sends queries to the hosted service at `mcp.context7.com`. Use public library names,
  versions and API questions only. Keep source code, credentials and participant data local.
- Check browser and documentation server connections with `/mcp`. Keep personal overrides in
  `.claude/settings.local.json`. Never commit local credentials.

## Troubleshooting

From the repository root, run `claude plugin list` and `claude plugin marketplace list`.
If the marketplace is missing, run
`claude plugin marketplace add anthropics/claude-plugins-official --scope project`.
To repair one missing plugin, substitute its name from the table in
`claude plugin install <name>@claude-plugins-official --scope project`.
For `dotnet-test`, run `claude plugin marketplace add dotnet/skills --scope project`, then
`claude plugin install dotnet-test@dotnet-agent-skills --scope project`. The repository's
conventions win where its generic advice disagrees: AwesomeAssertions, the shared HTTP TestKit
and bUnit stay.
Restart Claude Code after changing the local tool path.
