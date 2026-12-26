# Write a pull request description

The issue says what to build and why. The description says what this branch delivers, what somebody
has to confirm, where to look and what nobody checked. A reviewer reads it in under a minute, with
the issue one click away, so a sentence copied from the issue only hides the ones they need.

## Contents

1. [Template](#template)
2. [Which parts to keep](#which-parts-to-keep)
3. [Write it from the branch](#write-it-from-the-branch)
4. [What stays where it is](#what-stays-where-it-is)
5. [Closing an issue](#closing-an-issue)
6. [Reporting the evidence](#reporting-the-evidence)
7. [Examples](#examples)
8. [Checks](#checks)

## Template

The title is the subject of the branch's one commit, without the `(#123)` that GitHub adds at the
merge. It names the result of this branch, so that two branches of one Feature can be told apart.
Remove the empty parts and every `<...>`.

```markdown
**Feature** [#<number> <short title>](<url>) · **Task** [#<number> <short title>](<url>)

<Two or three sentences: what somebody can do now, and what is still missing.>

Closes #<number>.

No issue: <why this work has none>.

> [!WARNING]
> **<What merging destroys or needs.>** <What to do, and in which order.>

## Changes

- **<API, data, screen, email, rules>:** <the change and its consequence.>

## Review focus

- **To confirm (P):** <what the branch decided and the issue does not say, or says otherwise.>
- **To read closely:** <what could go wrong and why, with the names of the code and of its test.>

## Screenshots

<Before and after, with the language, the theme and the width.>

## Verification

- **Passed:** <what ran, and what it proves.>
- **Not run:** <the suite, and why.>
- **Not verified:** <the behavior, and why.>
```

## Which parts to keep

| Part | When |
|---|---|
| First line | There is an issue: `Feature` and `Task`, `Feature` alone, `Bug`, or `Issue` for one without a kind |
| Opening | Always, without a heading. Without an issue, it also says the problem and why it mattered |
| `Closes` | The branch finishes that issue |
| `No issue:` | There is none, in place of the first line and of `Closes`. The reason fits in one sentence |
| Warning | Somebody has to act before or during the merge, or data is lost |
| Changes | The opening does not already say it |
| Review focus | There is a choice to confirm or a precise risk. “Check the business logic” is neither |
| Screenshots | A screen looks different. Without a screenshot, “Verification” says how the screen was checked, or that it was not |
| Verification | Always, and last. A plain *Generated with Claude Code* line may follow it |

A small change often needs only its opening and its verification. Add no other heading: a known limit
or a departure from the issue is a point “To confirm”, and a manual check worth repeating is a point of
“Verification”. Repeat a label for each point, and keep “Review focus” to five points of one or two
sentences, grouping those that go together. Beyond that, nobody knows where to look first.

## Write it from the branch

1. **Read the whole diff** from the merge base to the head, then the issue, its parent and their
   comments. The diff says what the branch does. When the two differ, the difference goes to “Review
   focus”.
2. **Look for what the issue does not say:** a case the developer had to settle, a limit, a delay, what
   happens to existing data. Each one somebody can notice is “To confirm”, with (P), until the owner
   decides, even when a record of this branch already explains it. These points are the main reason to
   write a description. When the branch builds a proposal the issue still marks (P), name its criterion.
3. **Pick at most three places to read closely,** the ones where a mistake would pass the tests or cost
   the most.
4. **Name code by its type, method or test,** in code font. The reviewer has the diff open. Records and
   functional rules are links to `master`, and those this branch adds open after the merge.
5. **Read the published text back** with `gh api -H "Accept: application/vnd.github.full+json"
   repos/maxime-poulain/TrainingHub/pulls/<n> --jq .body_html`. A link to a file at a commit, sent from
   a cloud session, came back as plain text in #477 and #480.
6. **Rewrite it after each push** to say what the branch holds now, never what changed since the last
   version. A choice the owner confirmed leaves “Review focus”.

A change somebody using the product can see has an issue. For a bug the owner reported, publish the one
that is missing, as “Publishing” in the skill says, and close it here. For anything else, tell the owner
instead of inventing a number or a user story. A guide, a refactoring or a workflow may have none, and
the description then says why with `No issue:`.

The check `Linked issue` refuses a description that neither closes an issue, nor links one by its
address, nor starts a line with `No issue:` and a reason. A bare `#474` is not enough, since it may be a
pull request. The check runs again when the description changes. It cannot tell whether the reason is
true, so never write one to pass it.

## What stays where it is

| Content | Its place | In the description |
|---|---|---|
| Stories, decisions, criteria, text of the rules | The issue | The link of the first line, or “criteria 22 to 26” when the branch delivers a part |
| Reasons of a technical decision, rejected options | Its record | One sentence and the link |
| Which test proves which criterion | `docs/functional/` | A link to the rows |
| Files, line counts, a green check | GitHub shows them | Nothing |

One thing has no other place. When the issue numbers its rules locally, such as BR-01, say which
official identifier each one received: a published Feature is not edited to add it.

A rule or a record you name is a Markdown link to the section or the file that holds it. The public
reads the description: leave out private data, any link to a session or to the Claude project, and any
visible *Requested by* line, even when a tool adds one.

## Closing an issue

- **Write `Closes #901` as a sentence of its own.** GitHub documents a keyword followed by a number,
  not by a Markdown link, so the first line closes nothing.
- **Close an issue that has no Tasks,** such as a Task or a Bug, once the branch delivers all of it. What
  nobody could check stays under “Not verified”. A Feature with Tasks stays open for the owner, who
  checks the whole result.
- **A partial delivery closes nothing.** The opening says what is missing. The commit message follows
  the same rule, because GitHub reads its keywords too.

## Reporting the evidence

This description runs no test. It condenses the report of the `traininghub-verification` skill.

- **Same content, same results.** The report names the tree it verified. Compare it with
  `git rev-parse HEAD^{tree}`, never with the commit, whose number changes each time the one commit is
  rewritten. If they differ, have the change verified again. When that is not possible, write “Ran on
  other content” instead of “Passed”. The tree itself stays out of the description.
- **Without a report, one line says that no result is available.**
- **A check of the CI counts once it has finished,** for the commit it ran on. The commit in which the
  CI regenerates the client starts no workflow, so it has no result of its own.
- **Say what a figure proves.** Name each new or changed architecture rule and how it was made to fail.
  Report a failure even when the change does not explain it.

## Examples

Take the shape, never the facts. The first is invented, numbers and results included. The second
describes #474, which is merged and had no issue.

### A finished Task

**Title:** Save and count lunch choices on both hosts

```markdown
**Feature** [#900 Let participants choose a lunch for each day they attend](https://github.com/maxime-poulain/TrainingHub/issues/900) · **Task** [#901 Save and count lunch choices](https://github.com/maxime-poulain/TrainingHub/issues/901)

Both API hosts now keep one lunch per participant and day, refuse a change after the kitchen's
deadline, and give the organizers the count. Nobody can use it yet: the pages come with #902.

Closes #901.

## Changes

- **API:** one endpoint to choose a lunch, one to read one's choices and one to read the count.
- **Data:** one new table. Existing data does not change.
- **Rules:** BR-01 to BR-05 of the Feature are now LUN-01 to LUN-05.

## Review focus

- **To confirm (P):** the Feature does not say what happens to a choice when the class moves to
  another date. This branch deletes it.
- **To read closely:** a refused change must leave the former choice in place. The right error code
  would not reveal an accidental write.

## Verification

- **Passed:** Release build, unit and architecture suites, and the lunch scenario on both hosts.
- **Not verified:** the whole journey with the pages. #902 checks it.
```

In a real one, “To read closely” names the refusal and the test that reads the choice again. If the
branch had left out the count, the opening would say so and “Closes #901” would go.

### A small change without an issue

**Title:** Define the four statuses of a decision record

```markdown
The conventions named three statuses for a decision record and defined none. The four statuses are now
defined in [one place](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/adr/README.md),
and the architecture suite refuses any other.

No issue: only a guide and its architecture rule change.

## Verification

- **Passed:** architecture suite, 398 tests. The new rule failed on a record set to `Implemented`, and
  passed once restored.
- **Not run:** the other suites, since only documents and the architecture tests changed.
```

### A migration that loses data

```markdown
> [!WARNING]
> **Merging deletes data.** The migration `KeepEachFeedbackAnswer` drops the former survey totals.
> Going back does not restore them. Surveys that are still open invite their participants again.
```

## Checks

- [ ] The first line opens the right issue, and `Closes` names only what the branch finishes. Without an
      issue, `No issue:` gives the true reason.
- [ ] Nothing repeats the issue, a record or a functional rule.
- [ ] Every visible choice that the issue does not hold is in “Review focus”, with (P).
- [ ] The description matches the present diff, and each result matches the present content.
- [ ] What did not run or was not verified is named, with the reason.
- [ ] No private data, no session link, and American English.
