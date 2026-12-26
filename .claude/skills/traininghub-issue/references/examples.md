# Examples in the house format

Take the shape and the tone from here, never the facts. The Features, the Tasks and the Bug are
invented: nobody decided or saw any of it, and 900 to 902 are made-up numbers. The examples of pull
requests are in `pull-request.md`.

## Contents

1. [A short Feature](#1-a-short-feature)
2. [A full Feature](#2-a-full-feature)
3. [The same Feature with two Tasks](#3-the-same-feature-with-two-tasks)
4. [A Task of that Feature](#4-a-task-of-that-feature)
5. [A Bug](#5-a-bug)
6. [A criterion, before and after](#6-a-criterion-before-and-after)

## 1. A short Feature

**Title:** Let a trainer say what to bring to a session

```markdown
Participants write to their trainer to know what to bring, and some arrive without it. A trainer will
write it once on their session, and everybody will read it on the session page.

**Status:** Draft · **Context:** [Scheduling](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/strategic-design/bounded-contexts.md#context--scheduling)

## User stories

- As a **participant**, I want to read what to bring, so that I arrive with it.

## What happens today

The session page says nothing about it, and neither stack stores it. Read in the code.

## Business rules

### <a id="br-01"></a>BR-01

The trainer of a session may write one line of at most 200 characters on what to bring. A new line
replaces the former one, and everybody who can open the session page reads it.

## Acceptance criteria

1. **Given** a session without such a line, **when** its trainer saves “A laptop”, **then** the session
   page shows “A laptop”. [BR-01](#user-content-br-01)
2. **Given** the line “A laptop”, **when** its trainer saves a line of 200 characters, **then** the page
   shows it alone. With 201, it is refused and “A laptop” stays. [BR-01](#user-content-br-01)
3. **Given** the line “A laptop”, **when** another trainer tries to replace it, **then** the session is
   not found and the line does not change. [BR-01](#user-content-br-01)

## Open questions

- Can the trainer still change the line once the session is completed? Recommended: no. It holds back
  nothing.

## Quality checks

[Definition of Ready](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-ready) · [Definition of Done](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-done)
```

The owner decided the rule, so there is no (P). The one case they did not mention is a question with a
recommended answer, not a second rule. It is still a Draft, since they have not said that it is ready.
The answer, not the issue, names the idea of an email when the line changes, and says why one agent
builds it alone.

## 2. A full Feature

**Title:** Let participants choose a lunch for each day they attend

```markdown
Participants send their lunch choices by email. When one of them changes a choice, the organizers have
to reconcile several messages before they can tell the kitchen how many meals to prepare. Participants
will choose their lunch themselves, and the organizers will read the count.

**Status:** Draft · **Context:** [Scheduling](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/strategic-design/bounded-contexts.md#context--scheduling)

**(P)** marks a proposal the product owner has not confirmed.

## User stories

- As a **participant**, I want to choose a lunch for each day I attend, so that my meals are settled
  for the whole session.
- As an **organizer**, I want to read how many of each lunch are chosen, so that the kitchen prepares
  the right number.

## What happens today

Participants can read the menu of each day, but not choose from it. The organizers keep the choices
from the emails. Seen on the menu page and in the code of both stacks.

## Ubiquitous Language

| Term | Meaning in this context | Source or status |
|---|---|---|
| Day | A calendar date in Brussels. It may hold two occurrences of a session, and still one lunch | [Glossary](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/strategic-design/ubiquitous-language.md#sessions-and-occurrences), under *Occurrence* |
| Menu | The lunches offered on one day of a session | New, decided by the owner |

## Decisions of the owner

1. <a id="decision-1"></a>The kitchen needs a final count at 16:00 Brussels time on the previous
   calendar day, Sundays included (January 12, 2026).

## Business rules

### <a id="br-01"></a>BR-01

A confirmed participant may choose one lunch from the menu of a day on which they attend at least one
occurrence onsite, and only for themselves.

### <a id="br-02"></a>BR-02

A new choice for a day replaces the former one. Choices for other days do not change.

### <a id="br-03"></a>BR-03

A choice is made or changed strictly before the [kitchen's deadline](#user-content-decision-1). From
that instant, the current choice is final.

### <a id="br-04"></a>BR-04

The organizers of the session, and nobody else, read how many of each lunch are chosen for a day.

### <a id="br-05"></a>BR-05

(P) Before the kitchen's deadline, a participant who no longer attends any occurrence of a day onsite
loses their choice for that day. From the deadline, the lunch stays in the count.

## Effects elsewhere

- (P) When a participant withdrew, or an occurrence was rescheduled to another day, the organizers'
  count for the former day leaves their lunch out, at once. [BR-05](#user-content-br-05)

## Acceptance criteria

**Choosing**

1. **Given** a confirmed participant who attends a morning and an afternoon occurrence onsite on Monday,
   **when** they select the soup offered that day, **then** the page shows soup as their only choice for
   Monday. [BR-01](#user-content-br-01)
2. **Given** a participant who attends Tuesday remotely, **when** they select a lunch for Tuesday,
   **then** it is refused and nothing is recorded. [BR-01](#user-content-br-01)
3. **Given** two confirmed participants, **when** one selects a lunch for the other, **then** it is
   refused and neither choice changes. [BR-01](#user-content-br-01)
4. **Given** a menu without salad, **when** a participant asks for salad, **then** it is refused and
   their current choice does not change. [BR-01](#user-content-br-01)

**Changing**

5. **Given** pasta for Monday and salad for Tuesday, **when** the participant selects soup for Monday
   on Sunday at 15:59 in Brussels, **then** Monday shows soup alone and Tuesday still shows salad.
   [BR-02](#user-content-br-02) · [BR-03](#user-content-br-03)
6. **Given** soup for Monday, **when** the participant asks for pasta on Sunday at exactly 16:00 in
   Brussels, **then** it is refused and Monday still shows soup. [BR-03](#user-content-br-03)

**Counting**

7. **Given** three soups and two pastas for Monday, **when** an organizer of the session opens Monday,
   **then** they read 3 soups and 2 pastas. [BR-04](#user-content-br-04)
8. **Given** the same choices, **when** a participant asks for the count, **then** it is refused.
   [BR-04](#user-content-br-04)

**Leaving**

9. (P) **Given** three soups for Monday, the first day of the session, **when** one of these
   participants withdraws on Sunday at 15:59 in Brussels, **then** the organizers read 2 soups. At
   16:00, they still read 3. [BR-05](#user-content-br-05)
10. (P) **Given** three soups for Monday, which holds one occurrence, **when** the trainer reschedules
    that occurrence to Thursday on the Saturday before, **then** the organizers read no lunch for
    Monday. [BR-05](#user-content-br-05)

## Out of scope

- Writing the menus, payments, and orders to the kitchen.

## Quality checks

[Definition of Ready](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-ready) · [Definition of Done](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-done)

Show Monday's and Tuesday's choices together before and after a change.
```

The decision gives the reason for 16:00, the rule gives the limit, and the criteria show both sides
of it. The organizers have the problem, so they have a story, a rule and criteria too. Asking who
reacts brought up BR-05: nobody had said what a choice becomes when its day goes away. It is a rule with
(P) and not a question, because the count of BR-04 is wrong without it. (P) follows it to its effect and
its criteria, and the Feature stays a Draft until the owner has confirmed it.

## 3. The same Feature with two Tasks

The rules and the criteria above do not move. This section comes after “Out of scope”.

```markdown
## Task breakdown and parallel work

These two Tasks are proposed and not created yet.

**Can start together:** Two agents, one on each Task. The screen works on the examples below until the
API is merged, and they change no file in common.

**Shared contract:** The server knows the participant. The API Task owns the API contracts and the
generated client.

| Call | Example | Answer |
|---|---|---|
| `PUT /TrainingSession/{id}/lunch` | `{ "day": "2027-06-21", "item": "pasta" }` | 204, or 400 with the reason: not on the menu, or closed |
| `GET /TrainingSession/{id}/lunch` | | 200, `[{ "day": "2027-06-21", "item": "pasta" }]` |
| `GET /TrainingSession/{id}/lunch/count` | | 200, `[{ "day": "2027-06-21", "item": "soup", "count": 3 }]` |

| Task | Deliverable and boundaries | Can start when | Independent check |
|---|---|---|---|
| Save and count lunch choices | The API in both stacks, the rules, the storage, its migration and the generated client. No screen. | No prerequisite | An invalid choice is refused, other days do not change, 15:59 and 16:00 answer differently, and the count follows a withdrawal. [BR-01](#user-content-br-01) to [BR-05](#user-content-br-05) |
| Show the choices and the count | The two pages, their words in three languages and their tests. No generated file. | No prerequisite, on the agreed examples | A choice appears, a refused change leaves it visible, and the count is read. [BR-02](#user-content-br-02) · [BR-03](#user-content-br-03) · [BR-04](#user-content-br-04) |

**Integration:** The API merges first. The screen Task then replaces its examples with the generated
client and runs criteria 1 to 10 on both hosts.

**Goes live:** Once the screen Task is merged. Until then, the menu page offers no choice.
```

The front end and the back end give two agents. A third would not help: the choice and the count read
and write the same new table, so the back end is one Task. With an email that reminds participants of
the deadline, there would be three, since that email starts from an agreed fact and touches no endpoint.

## 4. A Task of that Feature

The owner has confirmed BR-05 since, and said that the Feature is ready. So nothing here carries (P).

**Title:** Save and count lunch choices

```markdown
**Feature** [#900 Let participants choose a lunch for each day they attend](https://github.com/maxime-poulain/TrainingHub/issues/900)

## Deliverable

An API, the same on both hosts, that keeps one lunch per participant and day, refuses what the rules
exclude and gives the organizers the count.

## Scope

- **In:** the rules, the storage and its migration, the endpoints in both stacks, the API contracts and
  the generated client.
- **Out:** the two pages and their words, which are
  [#902](https://github.com/maxime-poulain/TrainingHub/issues/902).
- **Start with:** `traininghub-use-case`, `traininghub-domain`, `traininghub-persistence` and
  `traininghub-verification`, then how a participant changes their seat for one occurrence, in both
  stacks.

## Business rules

- [BR-01, one lunch for each day attended onsite](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-01)
- [BR-02, a new choice replaces the former one](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-02)
- [BR-03, the kitchen's deadline](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-03)
- [BR-04, who reads the count](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-04)
- [BR-05, a day no longer attended](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-05)

## Acceptance criteria

1. **Given** soup stored for Monday and salad for Tuesday, **when** pasta arrives for Monday on Sunday
   at 15:59 in Brussels, **then** both hosts accept it, and a fresh read answers pasta for Monday and
   salad for Tuesday. [BR-02](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-02) ·
   [BR-03](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-03)
2. **Given** soup stored for Monday, **when** pasta arrives on Sunday at exactly 16:00 in Brussels,
   **then** both hosts answer 400, and a fresh read still answers soup.
   [BR-03](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-03)
3. **Given** a participant who attends Tuesday remotely, **when** they send a choice for Tuesday,
   **then** it is refused and nothing is stored.
   [BR-01](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-01)
4. **Given** three soups stored for Monday, **when** an organizer of the session asks for the count,
   **then** it answers 3. A participant who asks is refused.
   [BR-04](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-04)
5. **Given** three soups stored for Monday, the first day of the session, **when** one of these
   participants withdraws on Sunday at 15:59 in Brussels, **then** the count answers 2.
   [BR-05](https://github.com/maxime-poulain/TrainingHub/issues/900#user-content-br-05)

## Dependencies and parallel work

- **Can start when:** no prerequisite, since the contract is agreed in the Feature.
- **Can run alongside:** [#902](https://github.com/maxime-poulain/TrainingHub/issues/902), on the examples
  of the [shared contract](https://github.com/maxime-poulain/TrainingHub/issues/900).
- **Handoff:** #902 replaces its examples with the generated client and runs the Feature's criteria.

## Quality checks

[Definition of Done](https://github.com/maxime-poulain/TrainingHub/blob/master/.claude/references/definition-of-ready-and-done.md#definition-of-done)
```

Nothing repeats the need or its story: the Feature has them. Now that this Task holds its boundary and
its start condition, the table of the Feature keeps only its link and its deliverable.

## 5. A Bug

**Title:** Count the seat a participant gave back as free

```markdown
A session page still says that no seat is left after a participant withdrew. A member who would have
taken the seat gives up. The page will count it as free at once.

## User stories

- As a **member**, I want to see the seats that are really free, so that I can enroll.

## What happens today

- **Expected:** a withdrawal before the first occurrence gives the seat back
  ([ENR-10](https://github.com/maxime-poulain/TrainingHub/blob/master/docs/functional/scheduling-rules.md#8-enrollment-and-withdrawal)).
- **Observed:** on March 3, 2026, with 10 participants for 10 seats, Zoé withdrew at 10:00. At 10:05
  the page still said “Full”.
- **Established by:** a member's report, not reproduced.

## Acceptance criteria

1. **Given** a session with 10 seats and 10 participants, **when** one withdraws before the first
   occurrence, **then** the page shows one free seat the next time it is opened.
2. **Given** that session, **when** a member enrolls on the seat given back, **then** they are enrolled
   and the page says “Full” again.
```

The expected behavior was already established, so this is a Bug and not a Feature. It needs no local
rule: it links the official one, in the section that holds it.

## 6. A criterion, before and after

| Before | What is wrong | After |
|---|---|---|
| The limit works correctly. | No value, no event | **Given** a member with 50 saved trainings, **when** they save another, **then** it is refused and the list does not change. |
| Add a unique index on the member and the training. | A design step | **Given** a training already in the list, **when** the member saves it again, **then** it still appears once. |
| **When** a training is withheld and its trainer suspended, **then** it is hidden and the member is told why. | Two events, and it gives the member a reason that is not theirs to read | **Given** a saved training, **when** it is withheld, **then** it leaves the list, and the member reads no reason. |
