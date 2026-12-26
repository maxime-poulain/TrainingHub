---
name: traininghub-issue
description: Writes, rewrites, splits and reviews TrainingHub backlog issues, and pull request descriptions in the same format, that a developer or an agent can build and test without coming back with questions, meaning an outcome title, a short description, user stories, today's behavior checked in the code and the functional rules, the owner's decisions kept apart from proposals, numbered Given/When/Then acceptance criteria, scope and slices. Use whenever someone asks for an issue, a ticket, a user story, a bug report, acceptance criteria or a backlog entry, wants an idea or a defect noted for later, or asks to improve, complete, shorten or split an existing issue, even if they never mention the format. Use it too before opening or updating a pull request, to write its title and description. Not for implementing an issue.
---

# TrainingHub issues and pull request descriptions

An issue is read by somebody who was not in the conversation. Whatever that reader would have to
guess is either decided by the owner, proposed or asked, and the issue says which. *The owner* here is
the person who decides what TrainingHub does. For the glossary's Owner, write “the trainer who owns
the training”. For a pull request, read “Pull request descriptions” below first.

## Workflow

Copy this checklist and tick it as you go:

```
Issue:
- [ ] 1. Request sorted into decisions, facts and open points
- [ ] 2. Open and closed issues searched
- [ ] 3. Today's behavior checked in the rules, the records and the code
- [ ] 4. Size chosen: short, full or split
- [ ] 5. Draft written from the template
- [ ] 6. Criteria challenged
- [ ] 7. "Done when" list passed, then shown or published
```

1. **Sort the request:** what the owner decided, what somebody observed, what nobody has settled. Ask
   only when the answer changes the outcome and neither the conversation nor the repository gives it.
   Otherwise propose: a proposal is quicker to correct than a question is to answer.
2. **Search the issues, closed ones included,** with the words of the request, then with the glossary
   terms. Read the close ones with their comments. If the work looks done, confirm it in the code,
   since a closed issue proves nothing by itself. Then write no issue: name the old one, its rule and
   its evidence, and ask what the owner saw. If an open issue covers it, improve that one.
3. **Check what happens today.** Take the terms from `docs/strategic-design/ubiquitous-language.md`.
   In `docs/functional/`, find the rules with their status, the lists of what a context does not do
   yet and the open questions. Follow `docs/adr/README.md` to the records and their amendments. Then
   read the code in both stacks and the screen, since only the code shows that something is missing.
   Cite only what you opened, and say how a defect is known: reproduced, read in the code, or only
   reported. When the request goes against a rule or a record in force, still write the draft, say so
   under “What happens today”, and tell the owner before anything is published. A neighboring defect
   goes to the owner, not into this issue.
4. **Choose the size.** Every issue has a description, at least one user story and Given/When/Then
   criteria, a small defect included: this is the format the owner chose. A defect, a wording or one
   changed rule takes the short form, which adds “What happens today” and any other section it really
   needs. Its description can carry the owner's one decision. A new capability takes the whole
   template. Work that one pull request cannot carry is split.
5. **Write the draft** from the template, with the length and tone of `references/examples.md`.
6. **Challenge the criteria** with the questions below. When several operations can break a rule, find
   the cases with the `traininghub-invariants` skill.
7. **Read it as the developer who will build it.** Fix the issue for each question you would still
   ask, go through “Done when” again, then show it or publish it.

## Template

The title is an order that names the outcome for somebody, such as “Tell the colleague who teaches a
class when it is postponed”, with no prefix and no class name. Leave out any other section with
nothing to say.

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
- **When a decision looks costly,** write it as it was taken and give the cost under “Known risk”.
- **Never invent an identifier.** Say “a new rule beside NOT-27” or “a new record amends ADR 0204”.
  The pull request takes the next free number.

## Criteria a test can settle

- **One situation, one event, one outcome.** A boundary may add its other side: “With 501, it is
  refused.” Causes that lead to the same outcome may share a criterion.
- **Use values:** 500 characters, June 22 at 10:00 in Brussels, two requests at once. “Correctly” and
  “if needed” settle nothing.
- **Say what somebody observes:** a page, an answer, an email, a refusal and what it leaves unchanged.
  A sentence that would change with the implementation belongs in “What to do”.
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

A pull request keeps one commit, so a reviewer must be able to hold a slice in one reading. Past
about twenty criteria, look for a cut.

- **Cut by behavior, never by layer or by stack.** A slice delivers something a person can use or
  check, from the domain to both hosts and the screen, with its words, tests and rules.
- **Order the slices,** give each one its criteria, and say which cannot go live before another.
- **Keep them in one issue** when they share decisions and follow one another. **Write several issues**
  when each could be postponed or dropped alone, each complete by itself and linked to the others.
- **Show the split first** when the owner asked for one issue. Each decision and criterion of an issue
  you split ends up in exactly one place.

## Publishing

An issue is public the moment it exists, and it notifies people.

- **Publish when the owner asked for the issue.** For an idea, a question or a draft, or as soon as
  they ask to see it first, show the title and the body and wait.
- **Before you rewrite one,** read its present body, every comment and the linked pull requests. Keep
  the decisions, the numbers and what others added. Leave a closed issue as it is and link a new one.
- **Write it in American English,** whatever language the owner speaks. Leave out real people's data,
  secrets and any link to a conversation or a session, even when a tool adds one.
- **Send the body from a file,** so that a shell cannot change it, then read the published issue back.
  Set a label, an assignee or a milestone only when asked.
- **Answer in the owner's language** with the link, the proposals to confirm and the open questions.

## Pull request descriptions

The owner reads both, and a reviewer asks what the developer asked: who gains what, and how somebody
checks it. So a description takes the template above, and only this differs:

- **It says what the branch does, seen in its diff.** “What happens today” becomes “What happened
  before”, in the past, and “What to do” becomes “What changes”. There are no slices. The title is
  the subject of the branch's one commit.
- **It starts from its issue,** when there is one, and links it under the opening sentences:
  “Closes #450”, or “First slice of #471” when work remains. Keep the stories, decisions and criteria
  that this branch delivers, and correct what the work settled otherwise. The rest of the issue goes
  to “Out of scope”. Write what an older issue lacks.
- **Each criterion states what the branch does.** Number them from 1 and cite the rule each one meets,
  with its new identifier when the branch adds one. “Verification” names, as not verified, every
  criterion that nothing has checked.
- **A visible behavior the owner has not confirmed still carries (P),** since they see it in the
  review.
- **“Verification” is its last section,** written as the `traininghub-verification` skill reports it.
  A build or a suite that did not run is named with the reason.
- **A small change takes the short form:** the description, one user story, “What changes”, a few
  criteria and “Verification”. Add another section only when a reviewer would miss it.
- **When the product does not change,** as for a guide, a refactoring or a workflow, the story names
  who gains, such as a contributor or a reviewer, and the criteria say what they observe: a build that
  fails, a page that answers as before. Never invent a benefit for a member.

Steps 2 and 4 of the workflow and “Publishing” are about issues. For a pull request, the
[engineering reference](../../references/engineering.md#pull-requests) says when to open it, when to
rewrite its description and what to leave out.

## Done when

- [ ] The title and the description alone say who gains what, and a user story follows them.
- [ ] No other issue, open or closed, covers the request.
- [ ] Every rule and record cited was opened. Every “today” was seen in the code or is said to be only
      reported.
- [ ] The owner's decisions go no further than what they said, and every proposal has (P).
- [ ] Each criterion has one event, concrete values and an observable outcome. The refusals, limits,
      races and hidden data that matter are covered.
- [ ] The terms match the glossary, and one pull request can carry the issue or each of its slices.
- [ ] No private data, no session link, and a length that fits the change.
- [ ] For a pull request, the criteria describe the branch as it is now, and “Verification” is the last
      section. The search for another issue does not apply.

For a review, apply this list and give each finding with its sentence and a correction.

## Reference

Read `references/examples.md` in full when this skill loads, before the first step, for a review as
much as for a new issue. It shows a full and a short issue, a short pull request, and three criteria
corrected.
