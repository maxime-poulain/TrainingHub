---
name: traininghub-issue
description: Writes, rewrites, splits and reviews TrainingHub GitHub issues (Feature, Task or Bug), so that a developer or an agent who was not in the conversation can build and test them without coming back with questions. Gives a Feature its context, user stories, today's behavior checked in the code, the owner's decisions kept apart from proposals, linked business rules, numbered Given/When/Then criteria and, when it saves time, a plan of Tasks for several agents. Also writes pull request descriptions, which add to their issue instead of repeating it. Use whenever someone asks for an issue, a ticket, a feature, a task, a user story, a bug report, acceptance criteria or a backlog entry, wants an idea or a defect noted for later, or asks to improve, complete, shorten, freeze or split an existing issue, even if they never mention the format. Use it too before fixing a reported bug, whose issue comes first, and before opening or updating a pull request. Not for implementing an issue.
---

# TrainingHub issues and pull request descriptions

An issue is read by somebody who was not in the conversation. Whatever that reader would have to
guess is either decided by the owner, proposed or asked, and the issue says which. *The owner* here is
the person who decides what TrainingHub does. For the glossary's Owner, write “the trainer who owns
the training”. For a pull request, read “Pull request descriptions” below first.

Read a file in full before the work its row names, for a review as much as for new text:

| File | Applies to |
|---|---|
| [references/feature.md](references/feature.md) | A Feature: its template, its rules, its size, its Tasks, its freeze and its publication |
| [references/task.md](references/task.md) | A Task of a Feature |
| [references/examples.md](references/examples.md) | Any issue: two Features, a plan of Tasks, a Task, a Bug and three criteria corrected |
| [references/pull-request.md](references/pull-request.md) | A pull request description: its template, its rules and its examples |
| [Definition of Ready and Definition of Done](../../references/definition-of-ready-and-done.md) | A Feature or a Task: the two shared checks, which an issue links to and never copies |

## Three kinds of issue

| Kind | Label | It is | Template |
|---|---|---|---|
| **Feature** | `feature` | A capability somebody will have and does not have today, a changed or removed rule included, or technical work that changes nothing for a user | `references/feature.md` |
| **Bug** | `bug` | A gap between the behavior already established, by a rule, a record or a decision, and the one observed | Below |
| **Task** | `task` | A contribution to a Feature, always as its sub-issue | `references/task.md` |

When the kind is unclear, establish first what had been agreed. An issue without a parent is a Feature
or a Bug, and a Task has no sub-issue. The title carries no prefix, so name the kind and its label when
you show an issue.

## Local and permanent rule references

Use issue-local `BR-01` and link the existing rule. Never allocate a permanent
number in an issue. When mapping a new rule in the delivery PR, check chapter 05
for `XXX-BR-NNNN`, the first three letters of the full English context name in
uppercase and four digits starting at `0001`. Examples include `CAT-BR-0001`
and `IDE-BR-0001`. Keep historical IDs on moved rules. If two names yield the
same prefix, require a recorded product owner decision before allocation.
Follow the [BR prefix registry](../../../docs/conventions/artifact-identification.md#permanent-business-rule-ids).

Follow chapter 05 and 13 indexes to their [topic pages](../../../docs/conventions/documentation-structure.md#topic-pages). Cite the section that owns the ID today. For pending groups, use the functional register.

## Workflow

Copy this checklist and tick it as you go:

```
Issue:
- [ ] 1. Request sorted into decisions, facts and open points
- [ ] 2. Open and closed issues searched
- [ ] 3. Today's behavior checked in the rules, the records and the code
- [ ] 4. Kind and size chosen
- [ ] 5. Draft written from the template of its kind
- [ ] 6. Criteria challenged
- [ ] 7. "Done when" list passed, then shown or published
```

1. **Sort the request:** what the owner decided, what somebody observed, what nobody has settled. Ask
   only when the answer changes the outcome and neither the conversation nor the repository gives it.
   Otherwise propose: a proposal is quicker to correct than a question is to answer.
2. **Search the issues, closed ones included,** with the words of the request, then with the glossary
   terms. Read the close ones with their comments. If an open issue covers the request, improve that
   one, or propose the change to the owner when it is a Ready Feature. If the work looks done, confirm
   it in the code, since a closed issue proves nothing by itself. Then write no issue: name the old
   one, its rule and its evidence, and ask what the owner saw.
3. **Check what happens today.** Follow the [documentation conventions](../../../docs/conventions/README.md)
   and [issue trace](../../../docs/conventions/traceability.md). Read the local vocabulary in
   chapter 02 where available and the shared glossary. Find the rules in chapter 05 or the
   current functional page, their status, what is deferred and the open questions. Follow
   the local and repository ADR indexes through amendments and replacements. Then read the code in both stacks and the screen, since only the code shows that something is missing.
   Cite only what you opened, and say how a defect is known: reproduced, read in the code, or only
   reported. When the request goes against a rule or a record in force, still write the draft, say so
   under “What happens today”, and tell the owner before anything is published. A neighboring defect
   goes to the owner, not into this issue.
4. **Choose the kind, then the size.** “Size” and “Tasks and parallel work” in `references/feature.md`
   apply to every Feature, and “Splitting” below to the rest.
5. **Write the draft** with the length and the tone of `references/examples.md`.
6. **Challenge the criteria** with the questions below. When several operations can break a rule, find
   the cases with the `traininghub-invariants` skill.
7. **Read it as the developer who will build it.** Fix the issue for each question you would still
   ask, go through “Done when” again, then show it or publish it.

## Template of a Bug

The title is an order that names the outcome for somebody, such as “Tell the colleague who teaches a
class when it is postponed”, with no class name. The description, a user story and Given/When/Then
criteria are always there, even for a small defect: the owner chose this format. Leave out any other
section with nothing to say. In a Bug, “What happens today” sets the expected behavior beside the
observed one.

```markdown
<Two to four sentences: who has the problem, what it costs them, what will be true afterward.>

**(P)** marks a proposal the owner has not confirmed yet.

## User stories
- As a **<role>**, I want <capability>, so that <benefit>.

## What happens today
<The behavior, with rule IDs. What is missing, and how that was established.>

## Decisions of the owner
1. <One decision, with nothing added to it.>

**Example.** <Named people, dates and amounts.>

## What to do
- <An outcome or a constraint, with (P) when you propose it.>

**Technical notes.** <Owning context, records to amend, what happens to existing data.>

## Acceptance criteria
**<Theme>**
1. **Given** <situation>, **when** <one event>, **then** <what somebody can observe>.

## Out of scope
- <What a reader could expect here and will not find.>

## Open questions
- <Question.> Until it is answered, <what happens, or which slice waits>. Holds back criterion <n>.

## Known risk
<What a decision costs, and how it is reduced.>

## Slices
1. <Outcome>: criteria 1 to 6.
```

## Decisions and proposals

A reader builds a decision and may argue with a proposal. Mixing them puts words in the owner's mouth.

- **A decision is what the owner said.** A number, a limit, an exception or a design choice you added
  is a proposal, even an obvious one. Silence is not agreement.
- **Mark a proposal with (P)** wherever it appears, criteria that rest on it included. One line can
  mark a whole list. Without any proposal, leave out the line that explains the marker.
- **Once the owner confirms it,** move it to their decisions with the date and remove its (P). If they
  reject it, remove it, and name it in “Out of scope” if it is likely to come back.
- **When a decision looks costly,** write it as it was taken and give the cost beside it, as a risk.
- **Never invent an identifier.** Say “a new rule beside NOT-27” or “a new record amends ADR 0204”.
  The pull request takes the next free number.

## Links in an issue

Each rule, record, issue, criterion or piece of evidence that an issue names is a link to that exact
element, in tables and criteria too. A bare “BR-01” could belong to any Feature: in a Task, link it and
name the Feature on the first line.

| Target | Link |
|---|---|
| A functional rule, a table row without an anchor | The section that holds it: `[ENR-10](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/functional/scheduling-rules.md#8-enrollment-and-withdrawal)` |
| A record, a glossary term or another section | Its file on `master`, with the anchor of its heading |
| A rule of this issue, defined by `### <a id="br-01"></a>BR-01` | `[BR-01](#user-content-br-01)` |
| A criterion or a decision of this issue, with `<a id="criterion-3"></a>` at the start of its text | `[criterion 3](#user-content-criterion-3)` |
| A rule of the parent Feature, in a Task | `[BR-01, <the rule in a few words>](https://github.com/maxime-poulain/TrainingHub/issues/<n>#user-content-br-01)` |

- **Write the anchor by hand.** GitHub gives none to the headings of an issue, so `#br-01` goes
  nowhere, and it adds `user-content-` to the anchors you write. A criterion or a decision needs one
  only when something links to it.
- **Never link a file at a commit SHA or at a line.** GitHub received such links wrapped in backticks
  from a cloud session (#477), so they showed as plain text. Lines also move at every merge.
- **Open each link and read what it opens.** An address that answers can show another section than the
  one that holds the rule. Check too that the rule is still in force.
- **Leave a link you could not open visible as unresolved,** and do not publish the issue yet. Never
  invent an address.

## Criteria a test can settle

- **One situation, one event, one outcome.** A boundary may add its other side: “With 501, it is
  refused.” Causes that lead to the same outcome may share a criterion.
- **Use values:** 500 characters, June 22 at 10:00 in Brussels, two requests at once. “Correctly” and
  “if needed” settle nothing.
- **Say what somebody observes:** a page, an answer, an email, a refusal and what it leaves unchanged.
  A sentence that would change with the implementation is no criterion.
- **Number them once across all themes,** so that a slice, a test or a review can cite one. After
  publication a number keeps its meaning, so a new criterion goes last.

Keep the criteria somebody could get wrong here:

| Ask | What it may reveal |
|---|---|
| Who else may try? | A visitor, a suspended trainer, an administrator, or another trainer, for whom somebody else's session or training is not found, never forbidden (ADR 0122, ADR 0152) |
| Where is the limit? | The last value accepted and the first refused, the exact instant included |
| What if it happens twice, or at once? | Two people and one last seat, a second click, a worker at the same moment |
| What if something changes meanwhile? | A training withheld, a class postponed, a session canceled, an account erased |
| What must stay hidden? | A name, a reason or a private note, on the page, in the answer and in the email |
| Who is told? | Each recipient, once and in their language, and who receives nothing |
| What must not move? | The data created before the change, and the nearest behavior that has to stay |

## Splitting

Show the split first when the owner asked for one issue. Each decision, rule and criterion of the
former issue ends up in exactly one place. A Feature is never cut into slices, but into Features or
Tasks. What follows is for a Bug.

A pull request keeps one commit, so a reviewer must be able to hold a slice in one reading. Past
about twenty criteria, look for a cut.

- **Cut by behavior, never by layer or by stack.** A slice delivers something a person can use or
  check, from the domain to both hosts and the screen, with its words, tests and rules.
- **Order the slices,** give each one its criteria, and say which cannot go live before another.
- **Keep them in one issue** when they share decisions and follow one another. **Write several issues**
  when each could be postponed or dropped alone, each complete by itself and linked to the others.

## Publishing

An issue is public the moment it exists, and it notifies people.

- **Publish when the owner asked for the issue.** For an idea or a question, or as soon as they ask to
  see it first, show the title and the body and wait. A request for a Feature does not cover the Tasks
  you propose for it.
- **A bug the owner reports is that request,** even when they only ask for the fix. Publish it without
  asking, once steps 2 and 3 found no other issue and confirmed a gap with the established behavior.
  Do it before the first edit of the code: written after the fix, an issue tells the solution and no
  longer what somebody saw. A cause still unknown does not hold it back, since “Established by” says
  how far you got. The pull request of the fix then says `Closes #<number>`, so that the merge closes
  it. A defect you find yourself goes to the owner first.
- **Work the owner asked for is that request too,** when it changes nothing for a user and has no issue,
  such as a guide, a refactoring or a workflow. Every pull request closes or links an issue, so publish
  its Feature before the pull request opens. A change a user can see goes to the owner first.
- **Set its one label when you create it.** The label alone marks the kind, so set no GitHub issue type
  and never use `epic` or `enhancement`. Set another label, an assignee or a milestone only when asked.
- **Before you rewrite one,** read its present body, every comment and the linked pull requests. Keep
  the decisions, the numbers and what others added. Leave a closed issue as it is and link a new one.
  A Ready Feature is frozen: read “Freezing and changing a Feature” in `references/feature.md`.
- **Write it in American English,** whatever language the owner speaks. Leave out real people's data,
  secrets and any link to a conversation or a session, even when a tool adds one.
- **Send the body from a file,** so that a shell cannot change it, then read the published issue back.
- **Answer in the owner's language** with the link, the proposals to confirm and the open questions.

## Pull request descriptions

A description never takes the template of an issue. The issue says what to build and why. The
description links it, then says what the branch delivers, what to confirm, where to look and what was
not checked. [references/pull-request.md](references/pull-request.md) holds its template, its rules and
its checks, which replace the workflow and the list below. Only (P) keeps its meaning.

## Done when

- [ ] The kind is the right one, and a published issue carries its one label. For a Feature, the checks
      at the end of `references/feature.md` pass too.
- [ ] The title and the description alone say who gains what, and a user story follows them. For a Task,
      the title and the deliverable say what it owns, and it defines no business rule.
- [ ] No other issue, open or closed, covers the request.
- [ ] Every rule and record cited was opened. Every “today” was seen in the code or is said to be only
      reported. In an issue, each citation is a link that opens the element it names.
- [ ] The owner's decisions go no further than what they said, and every proposal has (P).
- [ ] Each criterion has one event, concrete values and an observable outcome. The refusals, limits,
      races and hidden data that matter are covered.
- [ ] The terms match the glossary, and one pull request can carry the issue, or each of its slices or
      Tasks.
- [ ] No private data, no session link, and a length that fits the change.

For a review, apply this list and give each finding with its sentence and a correction.
