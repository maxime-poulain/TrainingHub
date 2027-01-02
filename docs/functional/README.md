# Functional documentation

These pages remain authoritative for unmigrated rules. Follow the
[shared conventions](../conventions/README.md) when working across context guides.

These pages say what TrainingHub does, rule by rule, for a reader who will not open the code: a
person joining the project, a domain expert, or another assistant loading them as context. Each rule
says whether master does it today, which records decided it and which tests prove it, and two
architecture rules hold the pages to the code: every test and every record they cite exists
([ADR 0134](../adr/0134-hold-the-functional-rules-to-the-code.md)).

## The pages

Read them in this order: each stops where the next begins.

| Page | What it holds |
|---|---|
| [identity-and-access-rules.md](identity-and-access-rules.md) | [Account rule index](../IdentityAndAccess/05-business-rules.md) and [final reconciliation](../IdentityAndAccess/14-implementation-plan.md#final-reconciliation). Accounts: registering as a member, signing in and the token, proving an address, recovering a password, erasing one's account, the roles and policies, what a suspension takes away, the administrator, the browser session, anti-abuse, languages and the account notices |
| [catalog-rules.md](catalog-rules.md) | Original section links, overview, glossary, error codes and decision history. The [Catalog directory](../Catalog/05-business-rules.md) leads to all 114 current entries. |
| [scheduling-rules.md](scheduling-rules.md) | Scheduling: [rule index](../Scheduling/05-business-rules.md), [scenario index](../Scheduling/13-acceptance-criteria.md), sessions and their occurrences, the trainer's calendar, delivery and the room, enrollment and seats, the price, rescheduling and canceling, the minimum and its settlement, attendance, occurrence evaluations and session completion, the notices to participants and trainers, and refund calculations. Payment processing remains open |

The [participant retention policy](participant-retention.md) explains retention and unlinking (OPEN-15) and
the 12-month alert window (OPEN-25).

## How to read a rule

- **An identifier for life.** A rule's identifier never changes and is never reused; a rule the
  business abandons stays in its table, struck through and marked *Withdrawn*, with what replaced it.
  Prefixes are unique across the three pages: `ACC`, `AUTH`, `TRN`, `VER`, `PWD`, `ERA`, `POL`,
  `SUS`, `ADM`, `BFF`, `ABU`, `LNG` and `NTC` are the accounts'; `PRF`, `POR`, `TRG`, `STA`, `QUO`,
  `XFR`, `OWN`, `SAN`, `ADL`, `DSC`, `CON`, `NTF` and `FCT` the Catalog's; the others, and the
  acceptance scenarios `AC-*` and the [architecture decisions](../Scheduling/12-technical-architecture.md) `ARC-*`, Scheduling's. Open questions
  share one numbering across the three pages: `OPEN-01` to `OPEN-25` are Scheduling's, `OPEN-26` to
  `OPEN-35` the accounts', `OPEN-36` to `OPEN-46` the Catalog's. Scheduling also owns
  the questions from `OPEN-47` onward, including participant rights (`OPEN-50`).
- **A status that says what master does**, never what was hoped: *Implemented* (the code does it and
  a use case reaches it), *Domain only*, *Decided* (agreed, nothing builds it yet), *Observed* (what
  the code does with no business decision behind it), *Known gap* (the product differs from a
  decided rule), *Open* (waits for a decision) and *Withdrawn*. A status may carry a qualifier in
  parentheses that narrows it, such as *Implemented (screen only)* or *Open (OPEN-nn)*.
  *Decided* records a business agreement. The design for delivering it can still be *Proposed*.
- **Evidence.** *Source* names the records (`ADR 0127`) and pull requests (`#179`); *Tests* names
  the tests that prove the rule, as `ClassName.MethodName`. A test of the TestKit runs against both
  hosts.

## The platform, end to end

1. **A visitor** browses the public catalog — by words of a title, by topic, newest first or by
   title — reads a training's page and its trainer's page, writes to a trainer through a form that
   never reveals their address, and reads the sessions a training is offered in. Nothing of this
   needs an account.
2. **Registering opens a member's account**, never a trainer's. The member is invited by email to
   prove their address. A member reads their own account, chooses the language they are written to
   in, and may erase their account at any time.
3. **A member becomes a trainer by choice, once**, giving a public name and a contact address, and
   is welcomed by email. A trainer keeps a profile and a portrait, and needs a proven address to
   create a training.
4. **A trainer writes trainings**: a title unique among their own, a description, prerequisites,
   acquired skills, topics from a closed set and, if they wish, an indicative price. A training is a
   draft for as long as its trainer keeps it to themselves, and a draft needs a title alone. A
   published training has every part but the price. The owner can publish it, take it back to a draft
   or transfer it unless it is withheld. Both hosts allow owner deletion only of a draft. Account
   erasure removes all the trainer's trainings in any state. Publication and transfer check the
   ten-training quota, which drafts do not count toward.
5. **A trainer creates sessions** for their own trainings and plans each occurrence in Brussels time. They set how the
   session is delivered — in a room with its capacity, in a remote room, or both; when it can be
   enrolled in; the fewest participants worth delivering it to; and its price, which starts from
   the training's indicative price. The trainer's calendar rejects overlapping occurrences. Then the
   trainer publishes the session.
   The trainer can [preview and save repeated occurrences](../Scheduling/business-rules/occurrences-and-recurrence.md#planning-repeated-occurrences).
   The calendar checks [travel and unavailability](../Scheduling/business-rules/availability-travel-and-calendars.md#travel-and-unavailability).
6. **A member with a proven address enrolls**, holding one seat per session, in the room while it
   has one left for every occurrence, or remotely. They may change the seat they hold for one occurrence until
   forty-eight hours before it, and withdraw until the first occurrence begins. The member and the trainer
   are told of every seat taken, changed or given back. A withdrawal releases the seat and keeps
   the enrollment in the member's history. Even after everyone withdraws, the trainer can no
   longer return the session to draft or discard it (LIF-05, LIF-07).
   At the last scheduled end the enrollment remains confirmed but loses access to joining
   details. Participation is recorded separately for each occurrence (ENR-42–43).
7. **When enrollment closes, the session is held to its minimum once**: canceled below it unless it
   has already begun, confirmed at or above it. Twenty-four hours before each occurrence, every participant is
   reminded, with the way in from their seat for that occurrence.
8. **A trainer may reschedule an occurrence** — with forty-eight hours of notice, or without for an
   unforeseen reason — **or cancel the session** for a cause they choose; the participants are
   told, and cancellation ends only the enrollments that still hold a seat.
   One occurrence can be canceled while the others go on (CAN-07), or held elsewhere when its room
   is lost (SES-29). The administration may [close rooms](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md#room-closures) for a period. New bookings are refused and
   the trainers of the classes already there are told (SES-30 to SES-34). A participant may decline an occurrence that was moved and keep the others
   (ENR-64). An occurrence left without a date is recalled to its trainer after fourteen days, then to
   the administration (NOT-38).
9. **Attendance is recorded per occurrence.** Once it starts, the trainer opens the sheet,
   marks each participant present, late or absent, and once the occurrence has ended attests it as given
   or declares it not given, with a cause. Seven days after the occurrence ends, the worker presumes delivery
   if the outcome is missing and either a sheet exists or the session is published.
   Canceling during a sitting records it as interrupted and preserves the marks.
   After cancellation, existing sheets remain available. A missing sheet for a started
   occurrence leaves delivery and the refund amount undetermined (ATT-17, FIN-11), except
   that a free session owes nothing (FIN-02).
   A published session whose every occurrence has an outcome is completed, and from then on, like a canceled
   one, refuses changes to its schedule. Confirmed participants receive a thank-you email
   without a statement of attendance (NOT-29). Those who attended a class are invited in it to rate the trainer and
   the training within 14 days, with a comment on each if they wish. An answer counts at once in the averages
   the trainer and the administration read. The platform keeps who wrote it and shows them to nobody, and its
   author can change or delete it (ENR-95 to ENR-114). Anybody reads the ratings and comments on the public pages
   of the trainer and of the training (ENR-125 to ENR-128). Anybody can report an insulting or discriminatory
   comment there. An administrator keeps it or removes the whole answer. Its author is warned by email. A warning
   counts for 90 days, and the third active one suspends their stars and comments for 90 days (ENR-115 to ENR-123).
   From Planning the trainer accesses available sheets for started occurrences. The page saves individual marks immediately. The trainer confirms
   delivery or gives a reason for an occurrence that did not take place (ATT-24).
   The trainer can correct a mark and add a private observation without grading, even for
   an absence. The sheet shows each change and its time. Recording closes seven days after
   the occurrence ends, or immediately if interrupted or declared not given (ATT-05, ATT-26–27).
   Administrators can correct a recorded mark with a confidential reason even after the
   trainer deadline. Further changes to that mark require another administrative correction
   (ATT-13, ADM-07).
   From their participation summary, participants can request a correction within 30 days of
   the end of class and appeal once within seven days of refusal. Administration handles
   requests, follows up on missing marks with the trainer and, once the trainer’s seven
   days are over, records the missing mark of a request it accepts (ATT-31).
   A participant who reported an absence before the class may make that class up as a guest in
   another session of the same training, once its trainer proposes a class and they confirm it
   (ENR-74 to ENR-84). A proposal holds one place for three days, and a missed class gives three
   proposals at most (ENR-100 to ENR-104).
   After an interruption the trainer declares teaching minutes excluding breaks.
   Administrators can review teaching time by date, including occurrences with no
   marks, and correct a disputed presumption or declaration with a confidential reason.
   The original outcome remains on the sheet (ATT-11, ATT-23, FIN-12).
   On the Evaluations tab, the trainer grades each present or late participant for each occurrence.
   The deadline is seven days after that occurrence ends, even for a completed session.
   Only recorded grades count toward the session average (EVA-01 to EVA-05).
   A trainer can also find an enrolled member by both names and read assessments
   and refusal motives across trainers without seeing the attendance sheet (ENR-38).
   Effective exclusions contribute a neutral entry for 12 months. A trainer records justified
   reprimands and decisions on the roster. Administration corrects mistakes (ENR-44–48). Before the first occurrence,
   the session trainer can refuse an enrollment for a confidential motive. The member sees how
   to contact the trainer, while that trainer has a public page (ENR-107), and the refund due (ENR-35–37, FIN-23). A member who withdraws
   at least seven days before the first dated class or while all dates are pending is owed the
   full agreed price unless a late transfer forfeited it. The member sees the amount before
   confirming (FIN-26–29). After cancellation or
   completion, My enrollments shows the refund for teaching not delivered or indicates
   that the amount is pending. The cancellation email includes an established amount
   (FIN-11–13, FIN-16, NOT-10).
10. **The administration sanctions, and deletes nobody**: it suspends and reinstates a trainer, and
    withholds and releases a training; a sanction always carries a written reason, and the trainer
    is told. A suspended trainer keeps trainer reads but loses trainer writes. Scheduling cancels
    their published sessions whose last occurrence has yet to end.
11. **An account erases itself**, with its password: a trainer leaves with their trainings and
    portrait, their sessions are withdrawn, and a member's seats in sessions not yet begun are given
    back. The answers they gave to surveys are deleted, with those the administration removed and the warnings
    these led to (ENR-113, ENR-119).

A negative record in other sessions triggers an additional private alert to the trainer at enrollment (ENR-39).
Notices are written in their recipient's language: English, French or Russian.

Members may join the [waiting list for an onsite seat](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md).
When all dates have room, the first eligible member receives a private invitation.
They have up to three days to enroll, bounded by the close of enrollment (ADR 0172, ADR 0210).

The principal trainer or administration can invite a qualified colleague for future occurrences.
They can also postpone an occurrence immediately, independently of any invitation.
The trainer may take an absence back until the class starts. Once a colleague agreed to teach it, the
trainer asks them, and the colleague keeps the class unless they agree (SES-36, SES-37).
Meanwhile nobody else is asked to teach it. If the colleague can no longer teach it, they give it up
themselves until it starts, and it needs cover again (SES-38).
If a class still needs cover when it is due to start, participants get the same
postponement alert (USR-07, NOT-27, NOT-32).

## What is decided and not built yet

Scheduling determines the amount due. No money moves. The [Payment study](../Payment/00-overview.md)
explores how collection and refunds might work.

## Where else to look

- [Business glossary](../strategic-design/ubiquitous-language.md) defines the terms used across the contexts.
- [`docs/adr/`](../adr/README.md): how the system is built, decision by decision.
- [`docs/strategic-design/`](../strategic-design/README.md): the bounded contexts, their language,
  their map and the event storming.
- [`README.md`](../../README.md): the architecture, the domain model, the API reference and how to
  run it.
