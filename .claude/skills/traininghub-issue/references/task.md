# Write a Task

A Task is what one developer or one agent takes and delivers. Its reader has to know what they own,
what they leave to others, which rules apply and when they can start, without the conversation. The
Feature already says who needs it and why, so a Task repeats none of that and has no user story.

## Template

**Title:** an action verb and this Task's own deliverable, so that two Tasks of a Feature are never
confused. Remove the comments, the unused sections and every `<...>`. A section without a comment is
always there.

```markdown
**Feature** [#<n> <short title>](https://github.com/maxime-poulain/TrainingHub/issues/<n>)

<!-- While a proposal remains. -->
**(P)** marks a proposal the product owner has not confirmed.

## Deliverable

<The result this Task owns, and what it brings to the Feature.>

## Scope

- **In:** <What it is responsible for, the components it may change, the shared files it owns.>
- **Out:** <What belongs elsewhere, with a link to the other Task.>
- **Start with:** <The skills to load, and the closest existing code to follow.>

## Business rules

- [BR-<nn>, <the rule in a few words>](https://github.com/maxime-poulain/TrainingHub/issues/<n>#user-content-br-<nn>)

## Acceptance criteria

1. **Given** <situation>, **when** <one event>, **then** <observable outcome>.
   [BR-<nn>](https://github.com/maxime-poulain/TrainingHub/issues/<n>#user-content-br-<nn>)

## Dependencies and parallel work

<!-- When it waits for something, shares a contract or hands something over. -->
- **Can start when:** <The result it waits for, or no prerequisite.>
- **Can run alongside:** <The other Task, and the contract they share.>
- **Handoff:** <Which Task connects this work to the real parts and checks them together. Always there
  when a Task starts on example data.>

## Constraints, questions and risks

<!-- When one of them influences the work. -->
- <A constraint with its source, a question with what it holds back, or a risk and how it is reduced.>

## Quality checks

[Definition of Done](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-done)

<!-- When this Task needs evidence beyond that list. -->
<That evidence.>
```

## What makes it a good Task

- **It defines no business rule.** A rule belongs to the business, not to a piece of work, and a second
  `BR-01` on the page would be confused with the Feature's. When the Task needs a rule that the Feature
  does not give, ask for it under “Constraints, questions and risks”, with the answer you recommend and
  what waits for it. Write no criterion for it, since there is no rule yet to link. The owner decides
  whether the Feature gets it.
- **Its criteria check its own part:** what the API answers and stores, or what the page shows on the
  agreed examples. The end-to-end scenarios stay in the Feature.
- **Its boundary is exact.** Name what it may change, and who owns the files that two Tasks would
  touch. Starting, connecting and going live are three moments, so say which one waits.
- **It leads to everything it relies on.** An agent who starts on example data needs that data, so link
  to the contract in the Feature, and say which Task replaces the examples with the real client.
- **“Start with” saves the agent a search.** Name the skills that the table in the root `CLAUDE.md`
  gives for this work, and one place in the code that already does something close, checked in the
  repository. A back-end Task usually needs `traininghub-use-case`, `traininghub-domain` for a rule,
  `traininghub-persistence` for stored data and `traininghub-verification`. A front-end Task needs
  `traininghub-ui`, `frontend-design` and `traininghub-verification`. The table stays the reference:
  the agent loads every row that its work touches, named here or not.
- **It links only to the Definition of Done.** “Can start when” says whether it can start, and the
  Definition of Ready is about the Feature.
- **One pull request** is the aim. It closes the Task and never the Feature.

## A Task without a Feature

Technical work that changes nothing for a user, such as an upgrade, has no Feature, and inventing one
would call it a business capability. Then:

- The first line says why the work is needed, in place of the link to the Feature.
- “Business rules” says that no rule changes, and what somebody could fear would change.
- The criteria say what a contributor, a reviewer or an operator observes, such as a build that fails or
  a page that answers as before.
