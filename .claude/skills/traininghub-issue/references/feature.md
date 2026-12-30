# Write a Feature

A Feature describes a capability whose result somebody can observe, most often a business one. One
template serves them all: a fixed base, and sections that appear only when their absence would lose
something. How much detail a Feature needs and how many Tasks it has are two separate choices.

## Contents

1. [Template](#template)
2. [What goes in, what stays out](#what-goes-in-what-stays-out)
3. [Context and effects](#context-and-effects)
4. [Business rules](#business-rules)
5. [A Feature that changes nothing for a user](#a-feature-that-changes-nothing-for-a-user)
6. [Size](#size)
7. [Tasks and parallel work](#tasks-and-parallel-work)
8. [Freezing and changing a Feature](#freezing-and-changing-a-feature)
9. [Publishing a Feature and its Tasks](#publishing-a-feature-and-its-tasks)
10. [Checks](#checks)

## Template

**Title:** an action verb, the capability and who benefits. The body does not repeat it.

A section without a comment is always there, even in one sentence. The others appear when their
comment is true. Remove the comments, the unused sections and every `<...>`.

```markdown
<Two to four sentences: who has the problem, what it costs them, what they will be able to do.>

**Status:** <Draft, or Ready since a date> · **Context:** <The one that owns the behavior, linked>

<!-- While a proposal remains. -->
**(P)** marks a proposal the product owner has not confirmed.

## User stories

- As a **<role>**, I want <capability>, so that <benefit>.

## What happens today

<The present behavior, the gap, and how it was established. Link the evidence, name the uncertainty.>

## Ubiquitous Language

<!-- When a term is new, ambiguous or changing. List only those. -->
| Term | Meaning in this context | Source or status |
|---|---|---|
| <Term> | <Meaning> | <Link to its definition, or (P)> |

## Related capabilities and use cases

<!-- Business Features only, when the entries exist. -->
- <Link the relevant capability and use case IDs to their defining sections.>

## Decisions of the owner

<!-- When the reason, the date or the scope of a decision adds something to its rule. -->
1. <Decision, reason and date.>

## Business rules

### <a id="br-01"></a>BR-01

<Under which condition, who may, must or must not do what. Limit, exception, link to the source.>

## Effects elsewhere

<!-- When somebody else or another context reacts to what happened. -->
- When <a business fact, in the past tense>, <who or which context> <does what>, <at once or shortly
  after>. [BR-01](#user-content-br-01)

## Acceptance criteria

**<Behavior>**

1. **Given** <situation>, **when** <one event>, **then** <observable outcome>.
   [BR-01](#user-content-br-01)

## Documentation impact

<!-- When the change affects the documentation. -->
- <Name the affected chapters or existing functional pages and what needs to change.>

## Out of scope

<!-- When a reader could plausibly expect something that is not here. -->
- <What they will not find.>

## Task breakdown and parallel work

<!-- When the Feature has Tasks. -->
**Can start together:** <How many agents, on which Tasks, and what makes it safe.>

**Shared contract:** <The agreed interface, example data or shared rules, and who owns them.>

| Task | Deliverable and boundaries | Can start when | Independent check |
|---|---|---|---|
| <Title> | <What it owns, what it leaves alone> | <No prerequisite, or the result it waits for> | <Observable result> |

<!-- Once the Tasks exist, keep the first two columns: each Task holds the rest. -->

**Integration:** <The order of the merges, which Task connects the parts, and the end-to-end scenario
that proves it.>

**Goes live:** <What must be finished before anybody can use the Feature.>

## Constraints and risks

<!-- When a constraint is established, a risk is concrete, or a dependency needs an explanation. -->
- <What must happen first outside this Feature, or stay compatible, with its source. What it holds
  back.>
- <A risk, its consequence, how it is reduced, and the trade-off the owner accepted.>

## Open questions

<!-- When a decision is missing. -->
- <Decision needed?> Recommended: <your answer>. <What it holds back, linked, or nothing. What can
  proceed meanwhile.>

## Quality checks

[Definition of Ready](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-ready) · [Definition of Done](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-done)

<!-- When this Feature needs evidence beyond the two lists. -->
<That evidence, such as the end-to-end scenario of a Feature with Tasks.>
```

## What goes in, what stays out

- **A small request gives a short Feature** that fits on one screen. Challenging the criteria often
  brings up new behavior: undoing the choice, marking it on a page, telling somebody. That is an idea,
  not a missing criterion. Name it in your answer, where the owner can pick it, and leave it out of the
  issue.
- **A case the owner did not mention is one open question,** with the answer you recommend: what becomes
  of the choice when the class is canceled, or when the training leaves the catalog. They answer a line
  in a word. The same case as a proposed rule with three criteria is a page to read, and they may refuse
  it. It becomes a rule once they answer. Write a rule with (P) only when a decided rule cannot be built
  or checked without it.
- **A user story is a distinct need,** never a screen, a route or a technical step. Whoever has the
  problem in the opening has a story.
- **The code tells what exists, a decision or a rule tells what is expected.** When they differ, show
  both, then settle whether this is a change or a Bug.
- **The issue chooses no class, aggregate, domain service or storage.** That design comes later. A
  constraint is something already established, such as a compatibility to keep.
- **There is no “What to do” and no section of examples.** The rules set the conditions, the criteria
  define the result, and a situation in which several rules meet is a criterion that links to each.

## Context and effects

**The context** is the bounded context whose rules decide this behavior, linked to its section of
[bounded-contexts.md](../../../../docs/strategic-design/bounded-contexts.md): `#context--training-catalog`,
`#context--scheduling`, `#context--identity--access` or another one. The terms of the Feature have the
meaning they have in it. When two contexts seem to own the behavior, one of them probably only reacts, or
these are two Features.

**An effect** says who changes something or is told once a fact is there: another context, or a person
who asked for nothing. Without this question a Feature forgets the count somebody else keeps, or what
becomes of a choice when a class is rescheduled or a participant withdraws. So look at the facts that
follow from this Feature, and at the existing ones that undo it.

- Tell the fact in business words, never with the name of an event, a class or a queue.
- “At once” or “shortly after” is a business decision, so it carries (P) until the owner makes it.
- A reaction nobody has decided is an open question too, as above.
- The rule holds the condition and the effect holds the reaction, each written once. A criterion shows
  the reaction.

## Business rules

A rule states a permission, an obligation, a prohibition or a limit that a test can check, with its
trigger and its effect. It is written once, and everything else links to it. Each criterion links to
the rules it checks, and each rule has at least one criterion.

- **BR-01 and AC-01 are local to the issue.** Keep criteria numbered and use AC-01 as
  a local label when useful. Preserve existing anchor conventions for linked criteria.
  Follow [artifact identification](../../../../docs/conventions/artifact-identification.md).
  Link existing rules and scenarios to their official entries. Never reserve a permanent
  number in the issue. Map local references in the delivery PR.
- Name the owning context. Link relevant capability and use case entries when they exist.
  If a chapter is empty, describe the goal in words and cite any existing functional rule.
  Identify affected documentation, including contracts and vocabulary where relevant.
  Technical Features keep the technical format below.
- **(P) goes at the start of the rule's text,** not in its heading. A rule can be decided while its
  limit is only proposed.

| The rule is | Write |
|---|---|
| Existing, and relied on or checked here | A local identifier too, what it means here, and a link on its official identifier. It may be there only because it must not change |
| New | Its whole text |
| Changed | A link to the former rule, the difference, the exceptions and what happens to existing data |
| Removed | A link to it, what its removal does and what must not move, with a criterion that shows the former behavior is gone |
| Unknown | An open question |

## A Feature that changes nothing for a user

Technical work, such as an upgrade, a refactoring or a guide, is a Feature too: an issue without a
parent is a Feature or a Bug, and a Task is always the sub-issue of a Feature. Keep it short, and say
the truth where the template asks for the business:

- **The opening and the story** name somebody who works on TrainingHub and what they gain: a
  contributor, a reviewer, an operator or the owner. Never invent a user of the product.
- **The context** is `None, technical work`.
- **“Business rules”** says that no rule changes, and what somebody could fear would change. It defines
  no `BR-`, so no criterion links to one. A decision of the owner about the way of working goes under
  “Decisions of the owner”, and a criterion may link to it.
- **The criteria** say what a contributor, a reviewer or an operator observes, such as a build that
  fails or a page that answers as before.

## Size

A Feature that delivers one benefit is easier to discuss, freeze and check than one that delivers
four. When part of the rules would already help somebody alone, write several Features. Many rules, or
stories for people who want different things, are the usual sign, and no number decides. Each Feature is
complete by itself, links to the others and could be postponed or dropped.

This holds even when the owner asked for one Feature, or for several agents: answer with the cut,
meaning the title of each one, who gains what and which other one it needs first, and write only the
first in full. They may still prefer one.

## Tasks and parallel work

The owner has their code written by several agents at once, so every Feature of the right size gets this
question: how many can work without waiting for each other or editing the same files? Look in this
order.

1. **The front end and the back end,** which gives two agents. This is the usual cut, as soon as the
   Feature has a screen and an API. The agreed contract is what lets both start.
2. **A second agent in the back end,** when a part of it keeps to its own files and its own check. The
   usual places are:
   - what happens after the fact: an email, a reminder, a settlement, or a reaction in the other
     context. It starts from an agreed integration event and touches no endpoint,
   - the work in another bounded context, which has its own schema, migrations and outbox,
   - a read of data that already exists, beside a write that adds some.

   Two endpoints on the same aggregate and the same new table are one Task: both agents would edit the
   same root, mapping and migration.
3. **More Tasks by behavior,** by the same test: its own result, its own files, its own check.

**Keep the Feature whole** when a side is a few lines, or when the agents would wait for each other or
edit the same files. The answer always gives the number of agents and what stopped you from adding one.

- **The Feature holds what is shared:** the need, the decisions, the shared rules and risks, and the
  end-to-end criteria. A Task holds its exact contribution, its boundary, its start condition and its own
  criteria, and links to the rules it inherits. It defines none.
- **Agree on the contract first:** requests, answers and errors, and the facts that one Task sends to
  another. Write the example data itself in the plan, or link to it: two agents who only read that
  examples exist each invent their own. When it is missing, propose it in
  the plan with (P), since one word of the owner then frees every agent. Nobody builds on it before that
  word, and the plan says what can start meanwhile. A small gap in an agreed contract holds back that
  part alone.
- **Let a Task start on a stand-in:** a test repository for a table somebody else creates, example data
  for a read, a test event for a consumer. Only its merge then waits for the real part.
- **Keep the two stacks in one Task.** `BothHosts_PublishTheSameOperations` fails a branch that adds an
  endpoint to one host alone. Do not cut the back end by layer or by project either: the domain, its
  storage and its endpoints only make sense together.
- **Give each shared file one owner.** Parallel branches collide here on the generated HTTP client and
  the API contracts, the migrations and the model snapshot of a context, the next functional rule and
  ADR numbers, and the counted sentences and graphs of the README and of `docs/`. The back-end Task owns
  the first two, and a second back-end Task leaves the shared documents to the first.
- **Give three orders:** what may start, what merges first, what may go live. They can differ. Two
  Tasks can start together while the API has to merge before the screen uses the real client.
- **Name the Task that integrates,** or the connection between two Tasks belongs to neither. It replaces
  the stand-ins with the real parts and runs the end-to-end scenario. Tests on stand-ins never
  close a Feature.
- **Leave the progress to GitHub:** status, assignees and blocking relationships. Use “blocked by” only
  when the other work really prevents progress, since a parent imposes no order. The plan says what
  each Task waits for and never “now”, which stops being true at the first merge.

Until the Tasks exist, the whole table lets the owner judge the cut. Once they do, reduce it to the
links and one line of deliverable each: the same boundary written twice ends up in two versions.
[task.md](task.md) gives the template of a Task. A pull request closes a Feature without Tasks. The
owner closes a Feature with Tasks, once the Definition of Done holds.

Writing a plan starts no agent and no development. *Task*, *slice* and *sub-issue* are engineering
words, which never enter the business glossary.

## Freezing and changing a Feature

A Feature is a **Draft** while it is discussed, published or not, and improving it is the point. It is
**Ready** when the owner says so, never because the text looks finished. Before you ask them, go
through the Definition of Ready and list the proposals and the questions that remain: their word
freezes the text and confirms none of these. Then write “Ready since <date>”.

Once Ready, everything is frozen except “Task breakdown and parallel work”, which stays alive as long
as every rule and criterion keeps a Task. The agreed contract it names still changes only with the
owner's word, since other agents build on it. Agents who work at the same time need a target that does not
move. Whoever finds a gap or a contradiction in the frozen part tells the owner, with the passage and a
proposal, and leaves the text as it is. An older Feature without a status is Ready once its development
started.

When the owner changes a published Feature, Draft or Ready:

- **Write the change in place, with its date:** “A member saves at most 5 sessions (December 26, 2026,
  replaces 3).” A list of amendments at the bottom would let somebody build the former rule.
- **Keep the numbers.** Rules and criteria keep theirs, holes included, and a new one takes the next. A
  removed one stays in its place, marked “Withdrawn on <date>”, with what replaces it. A criterion
  moved to a Task leaves a link to it.
- **Follow the consequences.** Name every rule, criterion and Task to review, and check their links. If
  a Task has lost its purpose, say so and let the owner decide to close it. A Task closed without its
  result leaves its commitment open until the owner changes the scope.

## Publishing a Feature and its Tasks

“Publishing” in the skill applies first.

1. **Before the Tasks exist,** the plan gives working titles without a number and says that they are
   proposed.
2. **Before publishing,** no `<...>`, invented number or invented address is left, and the two quality
   links open.
3. **Create the Feature,** as a Draft unless the owner said it is ready. Then create its Tasks, attach
   them as sub-issues, set the blocking relationships, replace the working titles with their links, and
   reduce the table.
4. **Read it back.** Get `body_html` with `gh api -H "Accept: application/vnd.github.full+json"
   repos/maxime-poulain/TrainingHub/issues/<n>`. Each `#user-content-…` link needs one element with
   that `id`. Open the issue's address followed by one of these anchors too. If an anchor was removed,
   tell the owner and do not call the links verified.
5. **After an interruption,** read what already exists before creating anything.

## Checks

- [ ] The work was considered for several Features, then for several agents. No section is empty.
- [ ] The status is Draft, or the owner said “ready”. The context is named, and each effect elsewhere
      has a criterion.
- [ ] Each rule is written once, under its own `BR-` anchor, and linked from a criterion. Each
      criterion links to its rule, unless the Feature changes nothing for a user and has none.
- [ ] With Tasks: each has a boundary, a start condition and its own check. The shared files and the
      integration have an owner.
- [ ] The answer gives the ideas left out of the issue, the reason when the work stays in one piece,
      and whether the Feature is ready to start. If not, it names the line of the Definition of Ready
      that holds it back.
