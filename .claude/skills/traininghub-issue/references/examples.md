# Two issues and a pull request in the house format

Take the shape and the tone from here, never the facts. The first feature is invented: nobody decided
it, and the owner's decisions in it are made up. The second rewrites #450, which is closed. It
describes the code before that fix, which NOT-54 now holds. The third rewrites the description of
#474, which is merged.

## Contents

1. A full issue
2. A short issue
3. A short pull request
4. A criterion, before and after

## 1. A full issue

**Title:** Let a member save trainings and find them again

```markdown
A member who finds an interesting training has nowhere to keep it. They search the catalog again
each time, or lose it. A member will be able to save a training and find it in a private list.

**(P)** marks a proposal the owner has not confirmed yet.

## User stories

- As a **member**, I want to save a training, so that I find it again without searching.
- As a **member**, I want my list to stay private, so that no trainer knows what I am considering.

## What happens today

Anybody can search the public catalog by the words of a title and by topic (DSC-04, DSC-06), then
read a training's page (DSC-10). A member's account keeps no trace of it. No rule mentions a saved
training, and neither stack has an operation for one.

## Decisions of the owner

1. A member saves a training from its page, and removes it from the page or from the list.
2. The list is private. The trainer does not see who saved a training, nor how many did.
3. A training that is no longer on offer leaves the list, and returns if it is on offer again.

**Example.** Zoé saves *Project Management* on Monday. On Tuesday its trainer unpublishes it, and it
leaves Zoé's list. On Friday it is published again, and Zoé finds it there.

## What to do

- Keep at most 50 trainings per member (P).
- Show the list on a page of its own, the latest saved first (P).

**Technical notes.** The Catalog owns the list (P). What a member sees follows DSC-02: published, by
an active trainer.

## Acceptance criteria

**Saving**

1. **Given** a training on offer, **when** a member saves it, **then** it is first in their list (P
   for the order).
2. **Given** a member with 49 saved trainings, **when** they save another, **then** it is saved. With
   50, it is refused and the list does not change (P).
3. **Given** a member with 49 saved trainings, **when** they save two others at once, **then** one is
   saved and the other is refused (P).
4. **Given** a training already in the list, **when** the member saves it again, **then** it still
   appears once.
5. **Given** a visitor who is not signed in, **when** they choose to save a training, **then** they
   are asked to sign in, and nothing is saved (P).
6. **Given** a suspended trainer, **when** they save another trainer's training, **then** it is saved:
   a suspension takes away nothing a member does (SUS-05).

**Reading**

7. **Given** a saved training, **when** it is unpublished or withheld, or its trainer is suspended,
   **then** it leaves the list, and the member reads no reason (DSC-02).
8. **Given** a training that left the list this way, **when** it is on offer again, **then** it is
   back at its former place (P for the place).
9. **Given** a saved training, **when** its trainer reads their own pages, **then** nothing says that
   somebody saved it.

**Leaving**

10. **Given** a member with a list, **when** they erase their account, **then** the list is erased
    with it (P).

## Out of scope

- Sharing a list, or saving a session or a trainer.

## Open questions

- Should a member be told when a saved training gets a new session? Until it is answered, nothing is
  sent.
```

Every number, order and place the owner did not give carries (P). There are no slices, since one pull
request can carry it.

## 2. A short issue

**Title:** Tell the colleague who teaches a class when it is postponed

```markdown
A colleague who agreed to teach a class is not told when that class is postponed without a new date.
They prepare it, and may travel for nothing. They will receive one email, as the participants do.

**(P)** marks a proposal the owner has not confirmed yet.

## User stories

- As a **trainer who agreed to replace a colleague**, I want to be told when the class is postponed,
  so that I keep that time for something else.

## What happens today

Sophie agreed to teach Jean's class on Tuesday at 09:00. On Monday Jean postpones it without a new
date. Jean and the participants are told (NOT-27). Sophie is not, although their time is already free
again. When a class is canceled (NOT-36) or held elsewhere (NOT-30), whoever teaches it is told.

Read in the code, not reproduced: `TrainingSession.PostponeWithoutDate` frees the colleague's time,
and the facts it stages name the trainer of the session alone.

## Acceptance criteria

1. **Given** a class Sophie agreed to teach, **when** Jean or the administration postpones it without
   a new date, **then** Sophie receives one email, in their language, saying that the class is
   postponed, that their time is free and that they do not have to come.
2. **Given** the same class, **when** it is postponed this way, **then** Jean and the participants
   receive what they receive today, once each.
3. **Given** that email, **when** Sophie reads it, **then** it says nothing private about Jean (P).
4. **Given** a class nobody agreed to teach, or one Sophie gave up, **when** it is postponed, **then**
   Sophie receives nothing.

## Out of scope

- The cancellation of a whole session.
```

One user story is enough here, and the sections with nothing to say are left out.

## 3. A short pull request

**Title:** Define the four statuses of a decision record

```markdown
The conventions named three statuses for a decision record and defined none, and nothing covered a
decision that stops applying with nothing in its place. The four statuses are now defined in one
place, and the architecture suite refuses any other.

## User stories

- As a **contributor**, I want each status defined, so that I know which one my record takes.

## What changes

- `docs/adr/README.md` defines `Proposed`, `Accepted`, `Superseded by NNNN` and `Deprecated`. The
  `traininghub-adr` skill points there.
- `EveryRecordsStatus_IsOneOfTheFour` is new, and the coverage rule leaves a deprecated record alone.

## Acceptance criteria

1. **Given** a record, **when** its status is `Implemented`, **then** the architecture suite fails and
   names the record.
2. **Given** a record, **when** its status is `Deprecated` without a reason, **then** the suite fails
   and names the record.
3. **Given** a record deprecated with its reason, **when** the suite runs, **then** it asks for no
   rule that defends the record.

## Out of scope

- The present records keep their status.

## Verification

- **Build of the architecture tests:** 0 warnings, 0 errors.
- **Architecture suite:** 398 passed, 0 failed, 0 skipped.
- **New rule, seen failing:** it named ADR 0007 set to `Implemented` and ADR 0010 set to a bare
  `Deprecated`.
- **Not run:** the other suites, since only documents and the architecture tests changed.
```

The description says what happened before, so no section repeats it.

## 4. A criterion, before and after

| Before | What is wrong | After |
|---|---|---|
| The limit works correctly. | No value, no event | **Given** a member with 50 saved trainings, **when** they save another, **then** it is refused and the list does not change. |
| Add a unique index on the member and the training. | A design step | **Given** a training already in the list, **when** the member saves it again, **then** it still appears once. |
| **When** a training is withheld and its trainer suspended, **then** it is hidden and the member is told why. | Two events, and it gives the member a reason that is not theirs to read | **Given** a saved training, **when** it is withheld, **then** it leaves the list, and the member reads no reason. |
