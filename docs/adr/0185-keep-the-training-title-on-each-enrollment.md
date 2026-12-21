# 0185 — Keep the training title on each enrollment

- **Status:** Proposed
- **Date:** 2026-12-21

## Context

[ADR 0128](0128-offer-a-trainings-sessions-to-anybody-and-show-a-member-what-they-enrolled-in.md)
asks Catalog for the current training title each time a participant reads an enrollment.
When a trainer renames Practical DDD to Advanced DDD, the participant sees Advanced DDD
even on an earlier enrollment. Deletion leaves only a generic label. Two courses on the
same dates can then look identical (OPEN-10, #314).

## Decision

**Keep the title that Catalog supplies when a member enrolls and show it with the session
dates in that participant's enrollment history.**

- **Each enrollment has its own title.** Scheduling asks Catalog through a neutral port
  when the member takes a seat, including when they accept a waiting list offer. A member
  who withdraws and enrolls again after a rename sees both titles on the respective rows.
  A later transfer, withdrawal from sale or deletion leaves the earlier title intact.
- **The participant reads the same title on the page and in the detail.** A missing
  historical title gives a neutral label alongside the dates. A legacy row has no reliable
  evidence of the original title, even if the training still exists.
- **Catalog controls navigation.** Only a current public offer gets a link. While
  Catalog reports a training as withheld, the original title is hidden too. The retained
  title conveys no permission to see materials, contact details or a private offer.
- **Participant access and retention still apply.** Only the account that owns a visible
  enrollment can read it. Unlinking the participant clears the stored title (RET-04).
  Notices keep the title lookup and fallback in NOT-09. Trainers
  reading participant history still see the current title under ENR-38.

## Consequences

Scheduling stores a nullable title alongside the agreed price. New enrollments require a
Catalog read. A missing training prevents enrollment before a seat changes hands.
The stored title is the value returned by Catalog during the request. Catalog and
Scheduling commit separately, so a concurrent rename can precede the seat commit.
The participant page still needs the current visibility of each distinct training,
answered in one batch. The shared read model keeps this separate from the
title recorded for each enrollment.

## Alternatives considered

**Keep the current lookup.** A rename reaches every participant at once, but it changes
how an earlier enrollment reads and deletion removes the only identifying title.

**Copy the title when the session is published.** This saves a read on every enrollment,
but a member who joins after a rename sees the title that preceded their choice.

**Fill existing rows from Catalog.** This gives a label to more rows at the cost of
claiming a member agreed to a title that may have changed.

## Verification

Exercise a rename between two enrollments, transfer, withdrawal from sale, deletion,
moderation and missing legacy data on the list and detail in both hosts. Check the
owner and retention boundaries. Verify the dates, link and neutral label on the
English, French and Russian screens.
