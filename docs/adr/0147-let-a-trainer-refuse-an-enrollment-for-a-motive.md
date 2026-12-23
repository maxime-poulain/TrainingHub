# 0147 — Let a trainer refuse an enrollment for a motive

- **Status:** Accepted — amended by [0208](0208-link-a-refused-participant-to-the-trainer-only-while-they-have-a-public-page.md): a refused participant is given the way to write to the trainer only while that trainer has a public page; the decision is built, its Verification section predates that, and 0208 says what defends it today
- **Date:** 2026-12-18

## Context

An enrollment is immediate. A member who has proved their address and finds a seat enrolls, and
nobody is asked (ADR 0127). The two rules that turn a person away look at nothing of their past: a
trainer does not enroll in their own session (ENR-17), and an unverified address does not enroll
(ENR-18). The trainer is told of each enrollment by an email naming the participant (ADR 0136),
and learns nothing of the participant's past from it.

The business tells participants that they are graded on their follow-up, and that some enrollments
may be refused when their record is bad. A trainer who refuses must say why, from reasons the
platform knows. The record a trainer reads is the history other trainers left, under their names
(ADR 0148), and any trainer reads it for any member who has enrolled. The alert below spares a
trainer from opening the history of every participant.

`EnrollmentDomainService` alone takes and gives back a seat (ADR 0127), a member who gives a seat
back before the first day leaves an enrollment `Withdrawn` (ENR-14, ENR-15), and a trainer's session
is private to them (ADR 0122). A member may reach a trainer without learning their address
(ADR 0082).

## Decision

**A trainer is warned when a participant with a negative record enrolls in their session, and may
refuse any enrollment of it until its first day starts, for a motive chosen from a closed list; the
refused participant reads that the trainer refuses them and how to write to the trainer, and nothing
of the motive or of the records.**

- **The trainer is warned of a negative record, and only of one.** When a member enrolls, the
  trainer of the session is sent an alert, in addition to the notice every enrollment already sends
  (ADR 0136), that names the participant, says that their record is negative in other sessions, says
  how many entries make it so and links their history (ADR 0148). A participant without a negative
  record triggers none. A record is negative when it holds a refusal, an evaluation that carries a
  motive, or an evaluation under a threshold, which is OPEN-24; an evaluation counts as soon as it is
  saved, provisional or final. The alert carries no grade, no comment, no motive, no trainer's name
  and no training: the platform holds them behind the link, and an email does not.
- **A refusal ends an enrollment.** `EnrollmentStatus.Refused` joins `Confirmed`, `Withdrawn` and
  `Canceled`. It is final, like them. The seat is given back through `EnrollmentDomainService`, the
  enrollment is kept as history, and the freeze the first seat set stays (SES-15). The act is
  refused once the first occurrence has started, as a withdrawal is.
- **The motive is required and comes from a closed list**, `ConductMotive`, which an evaluation draws on too (ADR 0148): `NotActive`,
  `NotProactive`, `DisturbsOthers`, `ArrivesLate`, `RepeatedAbsences`, `DisrespectfulBehavior` and
  `Other`. `Other` asks for a note of one to five hundred characters, which is part of the motive:
  it is read wherever the motive is. The list is the business's to complete, and a new motive is a
  new case, not a free sentence.
- **The trainer may refuse any enrollment of their session**, warned or not. The alert only spares them
  from opening every history.
- **A refusal is never repeated by the same door.** A participant refused from a session cannot
  enroll in it again (`Enrollment.RefusedByTheTrainer`). Another session of the same trainer is open
  to them, and the trainer sees them again on its list.
- **Only the trainer of the session refuses**, through the ownership guard: the enrollment of
  another trainer's session is "not found" (ADR 0122). A suspended trainer loses the act with every
  other write (USR-12). No administrator refuses, and no rule does so on its own.
- **The refused participant is told, and reads a refusal.** An email, in their language, says that
  the trainer refuses their enrollment and links the way to write to that trainer (ADR 0082); "My
  enrollments" shows the same. Neither carries the motive, a note or a record.
- **A refusal triggers no second check of the minimum**, as a withdrawal after the close does not
  (ENR-19, ADR 0121).

## Consequences

- **A refused participant has somewhere to turn.** They cannot read their record, and a refusal
  tells them whom to ask.
- **The seat is taken, confirmed, and then taken away.** The participant received a confirmation
  when they enrolled. That is the cost of an enrollment that stays immediate, accepted on purpose.
- **The motive is the justification and it travels.** It is kept on the enrollment and every trainer
  reads it in the history of the participant (ADR 0148), under the name of the trainer who refused
  and with the training. A refusal is read by the colleagues of the one who gave it.
- **The seat is held until the trainer reads the alert.** A warned participant keeps a confirmed seat,
  and may change its kind, until the trainer decides. The alert is sent after the enrollment commits.
- **A trainer can ask the colleague who refused**, since the history names them (ADR 0148).
- **Refusing is not banning.** A member refused from one session is not refused from the next; each
  trainer decides on each enrollment.
- **It costs a status, a use case to refuse in both stacks, a consumer of the enrollment fact that
  reads the history and sends the alert, an error code and its sentence in three
  languages, a notice, a screen on the list of participants and a migration of the status set.**
  Whether a refusal needs a delay before it takes effect, and what the list's causes are for a
  participant who changed their account, is left for the record that builds it.
- **The legal basis is outside the record.** Refusing a person on notes they cannot read touches the
  right of access and the rules on decisions about a person. The business answers for it, and it
  should be settled by whoever answers for the protection of data before this is built.

## Alternatives considered

**A standing refusal of a member, by the trainer.** One decision would serve every session of a
trainer, and an enrollment would be refused before it existed. Rejected: one judgment would bar a
person from a trainer's whole catalog without the trainer having met them again, and the person's
record already warns the trainer at each enrollment.

**An enrollment that waits for the trainer's approval.** It is the literal reading of "refused": the
trainer looks at each member before the seat is theirs. Rejected: it ends the immediacy ADR 0127
chose, gives a seat a pending state that the minimum and the seat count would have to read, and
delays every member to catch a few.

**An administrator who blocks a member for the whole platform.** The center would hold the history
and one decision would serve every trainer. Rejected: the business keeps the administrator from
reading evaluations (ADR 0148), and one trainer's judgment would bar a member from every other
trainer.

**An automatic rule over a threshold, such as a number of absences.** It needs no one and treats
every member alike. Rejected: it is a decision about a person taken without a person, on a mark that
the trainer may not have meant as one (an absence refunds nothing and proves nothing, ATT-06), and
the threshold is a business rule nobody has stated.

**No warning: the trainer opens the history of every participant.** It needs nothing new, and no
decision about what is negative. Rejected: a trainer with thirty participants would read thirty
histories to find two, and the business asked for a warning on those two.

**A free sentence instead of a closed list of motives.** The trainer could say anything, and nothing
would be constrained. Rejected: a history other trainers read has to be read at a glance, and a
sentence cannot be counted or filtered. `Other`, with its note, is the one place the list lets a
sentence in.

## Verification

None yet: this record is `Proposed`, which asks for no rule, and nothing builds the decision. The
record that builds it is `Accepted` with the rules that hold it, among them one that no use case of
the administrator's surface reads or writes a refusal, and one that no alert and no notice carries a
grade, a comment or a motive.
