# Blazor, BFF and screen text

- Follow the TrainingHub UI skill and nearby MudBlazor components. Reuse theme tokens,
  typography and the existing day ticket. Check keyboard operation, narrow layouts and both themes.
- Keep the access token in the BFF. Check both the API access policy and proxy routing before
  changing a public route. A suspended trainer still has member capabilities (ADR 0157).
- Read complete sentences from the appropriate resource family in `src/TrainingHub.Translations`.
  Supply matching English, French and Russian keys. Use AccountResources for account text.
  Resolve request culture at the BFF and display session times in Brussels time.
- Use the generated API client. Regenerate it with `./scripts/generate-clients.sh` from the root
  when the API changes. Cover loading, empty, refused and successful states with bUnit.
  For overlapping requests, test an earlier response arriving last. For a time-sensitive action,
  test the control on both sides of the deadline and handle a refusal from a stale page.
