# 0218 — Hand over the sentence of a refusal with its values apart

- **Status:** Accepted
- **Amends:** [0089](0089-localize-every-surface-and-translate-the-refusal-at-its-funnel.md)
- **Date:** 2026-12-24

## Context

ADR 0089 translates a refusal where the API answers it, and looks its sentence up by its code. It
left two groups in English and said so: a sentence that carries a value, "until a format-argument
mechanism is decided", and a code that several sentences share.

Forty-six codes had no translation. A trainer who reads the site in French and publishes an eleventh
training read "A trainer cannot publish more than 10 trainings." A lost race, a withheld training and
an address without a city were refused in English too.

The code alone cannot find these sentences. `Training.Withheld` raises four of them. And once
`$"A trainer cannot publish more than {MaximumPerTrainer} trainings."` is a `string`, nobody can tell
the 10 from the words around it.

The owner of the product asked that the texts stay in the `.resx` files, and settled what becomes of
the emails.

## Decision

**A refusal hands over its sentence with its values apart, and the boundary finds the translation by
that sentence.**

- **The kernel holds an `ErrorSentence`.** `Error`, `ErrorCollection.Add` and `Result.Failure` take it
  in place of a `string`. It is an interpolated string handler, so the author of a refusal still writes
  an ordinary string beside its code, and the compiler hands over the template and the values. It
  knows no language, and no domain project references the translations (ADR 0088).
- **The neutral entry is the sentence.** `DomainErrorCatalog`, in `Shared.Api`, compares the template
  with the neutral entries of `DomainErrorResources`, then formats the translation with the same
  values. A date or an amount takes the format its language gives it.
- **A code may own several entries.** Their key is the code followed by a name:
  `Training.Withheld.Publish`, `Training.Withheld.Delete`. The name never leaves the API: the caller
  still reads `Training.Withheld` under `errorCode`.
- **An entry under the code alone still answers a whole code.** It is used when no entry repeats the
  sentence, as ADR 0089 decided, and then has no placeholder. The one exception wraps a detail the
  application supplies, such as the hours of a conflicting commitment.
- **A helper that composes a sentence answers an `ErrorSentence`.** A finished text has lost its values.
- **Emails are still translated on the server**, in the language of their recipient (ADR 0091,
  ADR 0158), and so are the account sentences. An email often leaves when nobody is connected, so no
  browser could translate it.

## Consequences

- **Every refusal the API raises reads in English, French and Russian.** A new sentence without its
  entry is a red build.
- **The codes, the statuses and the shape of a refusal do not move.** No client changes.
- **Rewording a sentence in the domain means rewording its neutral entry.** The rule names the file and
  the line. This is the cost of finding an entry by its sentence.
- **Sentences built from English fragments became whole sentences**, in `PostalAddress` and
  `DeliveryConfiguration`. Two wordings of the same missing training, trainer or class became one.
- **Thirty-two codes keep one translated sentence for several authored ones.** A reader understands
  why they are refused, less precisely than in the domain's words. Their sentences can each take an
  entry without another decision.
- **The refusals of a query's parameters stay in the field map of ADR 0012.** FluentValidation says its
  own messages in the culture of the request. The few this product words itself stay in English: the
  screens limit the search term and send only known values.

## Alternatives considered

**Leave the English sentence when it carries a value.** It is the code before this record, and costs
nothing. Rejected: the limits are the refusals a person most needs to understand.

**Give each sentence a code of its own.** The code alone would then find the translation. Rejected: a
client that branches on `Training.Withheld` does not care which action was refused, and the published
codes would change for the sake of the words.

**Name each sentence in the domain.** `Result.Failure(code, "Delete", ...)` would look the entry up by
its key. Rejected: every refusal would carry a name that only the translations read.

**Translate in the browser.** The API would send the template and the values. Rejected: a caller
without the web application would read English, the values would become a second public contract, and
the emails would still need the server.

## Verification

`EveryRefusal_IsTranslated` binds the sources and reads every string the compiler turns into an
`ErrorSentence`. It was made to fail by rewording the refusal of a full catalog, and by interpolating a
missing training into a `string` first. `EveryTranslatedRefusal_KeepsTheValuesOfItsSentence` was made
to fail by dropping the limit from a French entry, and `EveryDomainErrorKey_IsACodeTheDomainRaises` by
naming an entry whose sentence nothing raises.

`ErrorSentenceTests` covers the values, the formats and the braces. `ProblemResultExtensionsTests`,
`CatalogRefusalsTests` and `SchedulingRefusalsTests` cover the three languages, and
`CatalogCapacityTest` reads the limit in French from both hosts.
