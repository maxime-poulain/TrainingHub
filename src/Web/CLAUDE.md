@AGENTS.md

## Skills for work here

Load each one whose line names what your task does here, when the work reaches it, as the root
`CLAUDE.md` says. Keep this order:

- **traininghub-ui** for any screen, component, dialog, BFF call or resource key. It holds the
  house identity and the MudBlazor patterns.
- **frontend-design** for any visual change, after traininghub-ui, whose conventions win.
- **traininghub-verification** before you deliver a change, to choose the evidence and the suites
  to run.

To see a screen working, use the `playwright` plugin against the local services with a
development account. The [plugin guide](../../.claude/references/plugins.md) covers the setup.
