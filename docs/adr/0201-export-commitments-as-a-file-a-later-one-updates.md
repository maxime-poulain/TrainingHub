# 0201 — Export commitments as a file a later one updates

- **Status:** Accepted
- **Amends:** [0064](0064-write-this-repository-in-american-english.md)
- **Date:** 2026-12-22

## Context

My commitments shows a member the classes they attend and teach (CAL-12). Many members live by
another calendar, and [issue #361](https://github.com/maxime-poulain/TrainingHub/issues/361) asked
to bring those classes there. Its owner chose a file the member downloads, over an address their
calendar would read by itself, and declined the import of an external calendar.

A file is a copy. Take a class on Monday from 9 to 12, imported by its participant. On Friday it
moves to Wednesday, or loses its date, or the participant declines it. The copy still says Monday.
The member can download again, and then one of two things happens: their calendar recognizes the
class and corrects it, or it adds a second one beside the first. ADR 0186 decided that a former slot
is no appointment, and an imported one that nothing corrects is exactly that.

RFC 5545 gives a calendar three things to decide with. `UID` says which event this is, `SEQUENCE`
which revision of it is the newest, and `STATUS` whether it still takes place.

## Decision

**A member's commitments leave as an iCalendar file in which each class keeps one identifier for each
role, so importing a later file corrects an earlier one.**

- **The identifier is the occurrence's own, and the role's.** `UID` is
  `{occurrence}-participant@traininghub` or `{occurrence}-trainer@traininghub`. An occurrence keeps
  its identity through a move, a postponement and a replacement, and a member who enrolls again
  finds the event they had.
- **The sequence is the instant of the read**, in whole seconds since January 1, 2020. It always
  grows, it is the same for every event of one file, and nobody has to store it. An older file
  imported late carries lower numbers, so it undoes nothing.
- **What the member no longer holds stays in the file, canceled.** A class that was canceled, that
  awaits a new date, or that the member declined, left or handed to a colleague is written at its
  former slot with `STATUS:CANCELLED` and `TRANSP:TRANSPARENT`. Its title says which of these
  happened. Leaving it out would leave the imported copy standing.
- **A class missed on break stays in the file as a class.** ADR 0199 keeps the seat, so the class is
  not given up. It is written with `STATUS:CONFIRMED` and `TRANSP:TRANSPARENT`: its title says the
  member is on break, and its slot leaves their time free. An early return makes it an ordinary
  appointment again in the next file.
- **The commitments are the ones of CAL-12.** `IPersonalCalendarQuery` answers the page and the
  export from one definition of what is held. The export adds the former commitments and nothing
  else. It takes no parameter: the filters of the screen are ways to look, and a file filtered to
  one month would correct one month.
- **The file gives no way in.** It names the class, the role, the mode of delivery and, for a class
  held in a room, the city. It holds no remote link, no address, no access instructions and no name
  or address of anybody. A file is copied, synchronized and shared beyond the reach of the product.
  `ExportedCommitmentDto` has no such member, so the writer has none to write.
- **The file is data, not an invitation.** It declares no `METHOD`, no `ORGANIZER` and no
  `ATTENDEE`. `PUBLISH` would require an organizer, which is somebody's address.
- **Every instant is in UTC.** A class at nine in Brussels is at nine before and after the clocks
  change, with no time zone to describe in the file.
- **The API layer writes the format, in the language of the request.** Application answers facts.
  `CommitmentCalendarFile` turns them into text in `TrainingHub.Shared.Scheduling.Api`, once for
  both hosts, beside the other shapes HTTP gives them, and adds no package.
- **Both hosts answer `GET /PersonalCalendar/export`**: 200 with the file, or 204 when the member
  has no commitment, present or former. RFC 5545 requires a component in every calendar.
- **The spelling rule lets the format keep its own word.** This amends ADR 0064. The RFC
  writes `STATUS:CANCELLED` and a calendar recognizes nothing else, so
  `EveryWordThisRepositoryWrites_UsesAmericanSpelling` skips that literal and still reads the rest
  of the line.

## Consequences

- Nothing is stored, no migration is needed and no address opens the calendar without a session.
- **The copy is as old as its last import.** A change reaches the member through the notices they
  already receive, and their own calendar only once they download again. The screen says so.
- **Every import rewrites every event**, moved or not, since every sequence grows. A color or a
  reminder the member added to an imported event may be lost, depending on their application.
- **A first import may show classes that are already canceled**, struck out or hidden depending on
  the application. The product does not know what was imported before.
- **Some events cannot be corrected.** An occurrence removed from a session, or a session taken back
  to draft, leaves no record of a promise. Both need a session without an enrollment, so only the
  trainer who made the change is concerned.
- **Expired records leave the file**, as they leave the screen after 24 months (RET-01).
- How strictly a calendar application applies `UID` and `SEQUENCE` is its own choice. The file
  follows the standard, and no application was tested against it here.
- The sequence is a 32-bit integer and reaches its limit in 2088.

## Alternatives considered

**An address the member's calendar reads by itself.** Moves would arrive without a second import.
Rejected by the owner: a calendar application cannot sign in, so the address itself would be the
secret, to be stored, renewed and revoked.

**Leave out what is no longer held.** The file would match the screen exactly. Rejected: no calendar
removes an event because a later file does not mention it.

**Count the changes of each occurrence**, or use the instant the session was last modified, as the
sequence. A sequence would grow only with a change. Rejected: a declined class, a new training title
and a replaced trainer each change the event and not the same record. A counter covering them would
be stored for the file alone, and the modification instant of a session tells a participant when
somebody else enrolled.

**Declare `METHOD:PUBLISH`.** Some descriptions of the format recommend it. Rejected: the method
makes an organizer mandatory, and without a method the standard calls the file a snapshot, which is
what it is.

**Use a package such as Ical.Net.** It knows the whole standard, recurrences and time zones
included. Rejected: this file needs ten properties, one escape and one way to fold a line, all of
which the tests read back. A dependency would cost more than it removes.

**Write the file in the query, or in the browser.** Rejected: Application and Infrastructure hold no
translated word, and a file written by the screen would leave the API answering facts its other
clients would each have to format.

## Verification

`CalendarFileRules.NoExportedCommitment_CarriesAWayIn` reads the members of the export's contracts.
It was made to fail by adding a `RemoteUrl` to `ExportedCommitmentDto`.
`CalendarFileRules.EveryExportedCommitment_KeepsItsIdentifierUnderAHigherSequence` writes each
standing at two instants. It was made to fail by numbering every event zero.

`CommitmentCalendarFileTests` reads the file back in three languages.
`PersonalCalendarExportTests` runs the read over SQLite through the shared query, the Application
Service and the query handler. `AttendanceTest.CalendarExport_KeepsTheEventOfAMovedClass_AndGivesNoWayIn`
and `AttendanceTest.CalendarExport_CancelsACanceledClass_InTheMembersLanguage` hold the same
contract over HTTP on both hosts. See AC-CAL-05 to AC-CAL-09.
