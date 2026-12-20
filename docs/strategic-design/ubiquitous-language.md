# TrainingHub Ubiquitous Language

## 1. What is TrainingHub?

TrainingHub is a platform where trainers publish what they teach and schedule sessions. Anyone can browse the public catalog. Members can enroll in sessions, attend onsite or remotely, and become trainers themselves.

A **training** describes what a trainer teaches. A **session** is one delivery of that training to a group. An **occurrence** is one scheduled part of the session.

For example, a trainer offers *Project Management* in March and again in June. These are two sessions of the same training. The March session has two occurrences, one in the morning and one in the afternoon. A member enrolls once. The trainer takes attendance twice. If the member attended both occurrences, the trainer gives two grades. The session average uses the grades recorded.

## How to read this page

Read the first two columns for the business vocabulary. Use the other two when you want to check a definition against the project.

- **Term** gives the name used in the current context. The same word can have different meanings in different contexts.
- **Meaning** explains the concept. *Avoid* flags wording that could cause confusion.
- **In the code** points to a type or member that represents the concept. A dash means there is no direct equivalent. *Planned* marks a business concept whose implementation is still pending.
- **Rules** links to the relevant section of the [functional documentation](../functional/README.md). Each identifier points to a rule within that section.

[Across the boundaries](#5-across-the-boundaries) connects the vocabulary of different contexts. [Words to decide](#6-words-to-decide) separates agreed meanings from terminology still under review.

## Contents

1. [What is TrainingHub?](#1-what-is-traininghub)
2. [Accounts and actors](#2-accounts-and-actors)
3. [Catalog](#3-catalog) · [Trainers](#trainers) · [Trainings](#trainings)
4. [Scheduling](#4-scheduling)
   - [Sessions and occurrences](#sessions-and-occurrences) · [Delivery, place and seats](#delivery-place-and-seats)
   - [Price, period and minimum](#price-period-and-minimum) · [The trainer's calendar](#the-trainers-calendar)
   - [Enrollment](#enrollment) · [Cancellation and withdrawal](#cancellation-and-withdrawal)
   - [Attendance](#attendance) · [Participant evaluation](#participant-evaluation) · [Time words](#time-words)
5. [Across the boundaries](#5-across-the-boundaries)
6. [Words to decide](#6-words-to-decide)
7. [What this page does not hold](#7-what-this-page-does-not-hold)

## 2. Accounts and actors

Identity and Access identifies the person using TrainingHub. Catalog and Scheduling describe what that person does. A trainer can teach one session and attend another trainer's session as a member.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Visitor** | Anyone browsing the public catalog. Visitors can view offered sessions and contact a trainer without signing in. | — | [DSC-01][dsc], [CON-01][con] |
| **Account** | A person's registered identity in TrainingHub. It connects their sign-in details, name, email address, language, and permissions.<br>*Avoid* *user* when referring to the account. | `UserId`, `AccountHttpResponse` | [ACC-01–03][acc], [USR-01–02][usr] |
| **Registration** | Creating a member account. Becoming a trainer and enrolling in a session are separate choices. | `AuthControllerBase.Register` | [ACC-01–03][acc], [TRN-01][trn] |
| **Member** | A person with a nonadministrative account. Trainers and participants are both members. | — | [ACC-01][acc], [USR-04][usr], [USR-13][usr] |
| **Administrator** | A person authorized to oversee trainers and trainings. Administrators cannot read session rosters or attendance sheets. Administrative correction allows a justified change to an existing mark. | `IdentityRoles.Administrator` | [ADM-04–07][adm] |
| **Username** | The unique name a person enters with their password to sign in. | `LoginHttpRequest.Username` | [ACC-05][acc], [AUTH-01][auth] |
| **Account email** | The unique email address used for account verification, recovery, and personal notices. A trainer can choose a separate contact address for inquiries.<br>*Avoid* *contact address* for the account email. | `AccountHttpResponse.Email` | [ACC-06][acc], [VER-01–02][ver], [PWD-03][pwd], [TRN-09][trn] |
| **Verified** | An account is verified when its holder confirms access to the account email. This says nothing about a trainer's qualifications or contact address.<br>*Avoid* *confirmed* for email verification. | `AccountHttpResponse.EmailVerified` | [VER-01][ver], [VER-08–11][ver] |
| **Account name** | The first and last name supplied at registration. This name identifies a participant on rosters and attendance sheets, including a trainer attending someone else's session. | `AccountName` | [ACC-03][acc], [USR-14][usr] |
| **Account language** | The language TrainingHub uses when writing to the account holder. Two participants can receive the same announcement in different languages. | `AccountLanguage` | [LNG-06–08][lng] |
| **Erase one's account** | A member permanently removes their account. For trainers, this also removes their profile and all the trainings they own. Scheduling gives back their seats in sessions that have yet to begin.<br>*Avoid* *delete* for an account. | `AuthControllerBase.EraseAccount` | [ERA-01–05][era], [ENR-20][enr] |
| **Notice** | An email about an event that concerns the recipient, such as a seat change or a session cancellation.<br>*Avoid* *notice* alone when describing a *notice period*. | `INotificationComposer` | [NTC-01–07][ntc], [NTF-01–08][ntf], [NOT-01–06][not] |

## 3. Catalog

The catalog describes what trainers offer. A training can appear here before the trainer has planned a single session.

### Trainers

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Trainer** | A member authorized to create trainings. | `Trainer`, `TrainerId` | [TRN-01][trn], [USR-05][usr], [OWN-05][own] |
| **Trainer profile** | The professional details a member supplies when becoming a trainer. The profile includes a trainer name and contact address. The trainer can add a bio and photo later. | `Trainer` | [PRF-01][prf], [PRF-04–07][prf], [POR-01–09][por] |
| **Trainer name** | The first and last name the trainer uses professionally. It can differ from the account name used when the same person participates in a session. | `Trainer.Name` | [PRF-04][prf], [TRN-08][trn], [USR-14][usr] |
| **Contact address** | The email address a trainer chooses for catalog inquiries. It can match the account email or be shared by several trainers. TrainingHub keeps it private and does not verify it.<br>*Avoid* *professional address* and *business address*. | `Trainer.ContactEmail` | [PRF-05–06][prf], [TRN-08–09][trn], [CON-01][con] |
| **Bio** | A short, optional introduction a trainer writes about their background or experience. | `Bio` | [PRF-07][prf] |
| **Photo** | The optional picture on a trainer's profile. TrainingHub removes embedded information, such as the location where the photo was taken, before making it public.<br>*Avoid* *portrait* as a second label for the same photo. | `TrainerPhoto`, `PhotoId` | [POR-01–09][por] |
| **Standing** | Whether a trainer is active or suspended. Standing applies to the trainer's entire catalog.<br>*Avoid* *state* for a trainer's standing. | `TrainerStatus` | [SAN-01–04][san] |
| **Active** | A trainer in good standing. Their published trainings are on offer. | `TrainerStatus.Active` | [SAN-03][san] |
| **Suspended** | A trainer whose catalog is hidden by an administrative decision. They can still read their records and act as a member, but cannot make changes as a trainer. | `TrainerStatus.Suspended`, `SuspensionReason` | [SAN-01–04][san], [SUS-01–05][sus] |
| **Suspend, reinstate** | An administrator suspends a trainer for a stated reason. Reinstatement restores active standing and makes published trainings visible again. Previously canceled sessions stay canceled. | `Trainer.Suspend`, `Trainer.Reinstate` | [SAN-01–04][san], [INT-06–07][int] |
| **Verified trainer** | A trainer whose account email has been verified. A member can create a trainer profile before verifying that address. | `ITrainerVerification` | [TRN-07][trn], [VER-09–10][ver] |

### Trainings

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Training** | A catalog entry describing what a trainer teaches. Each training belongs to one trainer and can have several sessions, each with its own dates, location, and price.<br>*Avoid* *course* and *session* for the catalog entry. | `Training`, `TrainingId` | [TRG-01–07][trg], [SES-01–02][ses] |
| **Title** | The name of a training. Titles must be unique within a trainer's catalog, regardless of capitalization. Unpublished and withheld trainings keep their titles. Other trainers can use the same title. | `TrainingTitle` | [TRG-02–03][trg] |
| **Description, prerequisites, acquired skills** | The description tells people what the training covers. Prerequisites explain what they need beforehand. Acquired skills describe what they should be able to do afterward. | `TrainingDescription`, `TrainingPrerequisites`, `AcquiredSkills` | [TRG-05][trg] |
| **Topic** | A subject used to classify a training. A training about database security can appear under both *Databases* and *Security*.<br>*Avoid* *shelf*. | `Topic` | [TRG-06–07][trg], [DSC-06][dsc] |
| **Indicative price** | The trainer's optional estimate of what the training usually costs. A new session starts with this amount when one is available. Without an estimate, the trainer sets the session price separately.<br>*Avoid* an unqualified *price* for this estimate. | `IndicativePrice` | [TRG-08–10][trg], [FIN-19–20][fin] |
| **VAT rate** | The percentage of value-added tax applied to the price before tax. For example, €100 at 21% VAT gives a total of €121. | `IndicativePrice.VatRate`, `Price.VatRate` | [TRG-08–09][trg], [FIN-02][fin] |
| **Status (of a training)** | The publication status of one catalog entry. A training can be published, unpublished, or withheld. Deletion removes the entry altogether.<br>*Avoid* *state*. | `TrainingStatus` | [STA-01][sta], [STA-06][sta], [SAN-05–08][san] |
| **Published (training)** | A training its owner has made available through the catalog. A new training starts in this status. Public visibility also depends on the trainer's standing. | `TrainingStatus.Published` | [STA-01][sta], [DSC-02][dsc] |
| **Unpublished** | A training that stays in its owner's catalog but leaves public view. The owner can edit, transfer, publish, or delete it.<br>*Avoid* *withdrawn* for this catalog status. | `TrainingStatus.Unpublished` | [STA-03–06][sta], [XFR-07][xfr], [SAN-08][san] |
| **Withheld** | A training an administrator has barred from publication for a stated reason. Its owner can still edit the content. Only an administrator can lift the restriction. | `TrainingStatus.Withheld`, `WithholdingReason` | [SAN-05–09][san], [TRG-13][trg] |
| **Publish, unpublish (a training)** | The owner puts a training back on offer or takes it off offer. Unpublishing preserves the training and its title. | `Training.PublishAsync`, `Training.Unpublish` | [STA-03–05][sta] |
| **Withhold, release** | An administrator restricts one training or lifts the restriction. Release leaves the training unpublished. Its owner decides when to publish it again. | `Training.Withhold`, `Training.Release` | [SAN-05–08][san] |
| **On offer** | A training is on offer when it is published and its trainer is active. Visitors can find it in the public catalog even if no sessions are scheduled.<br>*Avoid* *visible* as a substitute for this business condition. | `ITrainingOffer` | [DSC-02][dsc], [PUB-03–04][pub] |
| **Owner** | The trainer who currently controls a training in the catalog. A transfer changes the owner while existing sessions can remain with their original trainer. | `Training.TrainerId` | [OWN-02][own], [XFR-01][xfr], [USR-07][usr] |
| **Quota** | The limit checked when a trainer creates, republishes, or receives a training. Published and withheld trainings count toward it. Unpublishing a training frees a place.<br>*Avoid* *capacity*, *limit*, or *slot* as the name of the catalog quota. | `Training.MaximumPerTrainer` | [QUO-01–03][quo] |
| **Transfer** | One trainer, the *giver*, hands a training to another, the *recipient*. The recipient becomes the owner. The training keeps its content and publication status. | `TrainingTransferDomainService` | [XFR-01][xfr], [XFR-07][xfr], [INT-02][int] |
| **Delete (a training)** | An owner permanently removes an unpublished training. Erasing a trainer's account also removes all trainings they own, including withheld ones.<br>*Avoid* *erase* for a training. | `Training.MarkForDeletion` | [STA-06–07][sta], [PRF-13][prf] |
| **My trainings** | The owner's private list of all their trainings, including unpublished and withheld entries.<br>*Avoid* *portfolio*. | — | [STA-08][sta] |
| **Public catalog** | The trainings on offer, the trainers who offer them, and their offered sessions. Anyone can browse the catalog without signing in.<br>*Avoid* *shelf*. | — | [DSC-01–02][dsc], [ENR-22][enr] |
| **Contact message** | A visitor's inquiry sent through the public catalog. The trainer can reply directly to the visitor without TrainingHub disclosing the trainer's contact address. | `TrainerContactedIntegrationEvent` | [CON-01–03][con] |

## 4. Scheduling

Scheduling covers when a training takes place, who teaches it, who joins it, and what happens during each occurrence.

### Sessions and occurrences

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Session** | One planned delivery of a training by a particular trainer. A member enrolls for the whole session, which can span several occurrences. The session keeps the same training and trainer throughout its life.<br>*Avoid* *course* or *training* for a scheduled delivery. | `TrainingSession`, `TrainingSessionId` | [SES-01–03][ses], [USR-07][usr], [ENR-01][enr] |
| **Session trainer** | The trainer responsible for this particular session. They plan the occurrences and take attendance. They grade attendees separately for each occurrence. If the training changes owners, the original trainer remains responsible for the session. | `TrainingSession.TrainerId` | [USR-06–07][usr], [INT-02][int], [ATT-04][att], [EVA-01][eva] |
| **Occurrence** | One scheduled part of a session. It can last a full day, half a day, or just part of a day. A morning class and an afternoon class on the same date can be separate occurrences, each with its own start, end, and attendance sheet. Moving an occurrence preserves its identity.<br>*Avoid* *day* and *sitting* when naming an occurrence. | `TrainingOccurrence`, `TrainingOccurrenceId` | [SES-03–05][ses], [SES-09][ses], [SES-22][ses-freeze], [ATT-01][att] |
| **Schedule** | The date and start and end times of one occurrence, expressed in Brussels time. The occurrence ends on the same local date it starts. | `OccurrenceSchedule` | [SES-04][ses], [SES-06–07][ses], [SES-22][ses-freeze] |
| **Status (of a session)** | The stage a session has reached. The possible statuses are draft, published, canceled, completed, and discarded. | `TrainingSessionStatus` | [LIF-08–09][lif] |
| **Draft** | A session the trainer is preparing. Members cannot enroll while the session is a draft. The trainer reserves time on their calendar as soon as they add occurrences. | `TrainingSessionStatus.Draft` | [LIF-01][lif], [SES-03][ses], [CAL-03][cal] |
| **Published (session)** | A session the trainer has made available on a defined schedule and set of terms. It can remain published before enrollment opens, after enrollment closes, or while it continues only for existing participants. | `TrainingSessionStatus.Published` | [LIF-02–04][lif], [PUB-08][pub], [INT-10][int-invariants] |
| **Offered session** | A published session that appears in the catalog for prospective participants until enrollment closes. It can appear before enrollment opens. The list excludes sessions kept for existing participants. | `OfferedSessionDto` | [ENR-22][enr], [INT-10][int-invariants] |
| **Kept for its participants** | A published session that continues with its original trainer after that trainer stops offering the training. It permanently closes to newcomers. Participants can still withdraw before the session begins. | `TrainingSession.KeptForItsParticipants` | [INT-01–04][int], [INT-10–11][int-invariants], [MIN-08][min] |
| **Canceled (session)** | A session called off before it starts or while it is in progress. The session remains on record along with the details of its cancellation. | `TrainingSessionStatus.Canceled` | [LIF-06][lif], [LIF-12][lif], [CAN-01][can], [CAN-06][can] |
| **Completed** | A session that TrainingHub closes automatically once every occurrence has an outcome. An occurrence declared *not given* counts toward completion. Individual attendance marks can still be missing. | `TrainingSessionStatus.Completed` | [LIF-13][lif], [ATT-07][att], [ATT-12][att] |
| **Discarded** | A draft removed before anyone ever enrolled. The reserved time becomes available again, and the draft disappears from the session list. | `TrainingSessionStatus.Discarded` | [LIF-07][lif], [LIF-09][lif] |
| **Final** | A canceled or completed session. Its planning details can no longer change. The trainer can still correct eligible marks within the occurrence window (ATT-26). | `TrainingSession.EnsureNotFinal` | [LIF-12–14][lif], [ATT-04][att] |
| **Take back to draft** | The trainer returns an eligible published session to preparation. Its calendar reservations remain in place. The first enrollment rules out this transition, even after everyone withdraws. | `TrainingSession.Unpublish` | [LIF-05][lif], [SES-15–16][ses-freeze] |
| **Plan an occurrence** | The trainer adds a scheduled part to a session and reserves the corresponding time on their calendar.<br>*Avoid* *schedule* as a competing name for this action. | `TrainingSessionPlanningDomainService.ScheduleOccurrence` | [SES-10–11][ses], [CAL-03–04][cal] |
| **Move an occurrence** | An ordinary edit to an occurrence's schedule before anyone has enrolled. The calendar reflects the change without adding a reschedule history entry.<br>*Avoid* *reschedule* for an ordinary edit. | `TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule` | [RES-12][res], [SES-16][ses-freeze] |
| **Remove an occurrence** | The trainer takes an occurrence out of a session before anyone has enrolled and frees the time it occupied. | `TrainingSessionPlanningDomainService.RemoveOccurrence` | [RES-13][res], [CAL-04][cal] |
| **Reschedule** | A recorded change to the timing of one occurrence of a published session. The trainer classifies the change as *planned* or *unforeseen*. Participants receive the new schedule. The occurrence keeps its duration, seat choices, and any attendance records.<br>*Avoid* *move* alone when a formal reschedule is meant. | `OccurrenceReschedule`, `RescheduleReason` | [RES-01–08][res], [ATT-20][att], [NOT-05][not] |
| **First start** | The start that counts when deciding whether an occurrence has already begun. Moving a class before it begins replaces this start. Moving it once it has begun preserves the first start, even if the new date is in the future. | `TrainingOccurrence.FirstStart` | [ENR-11][enr], [ENR-26][enr], [ATT-23][att] |
| **Scheduled start** | The start time on the current schedule. After a reschedule it can differ from the first start. The trainer waits for this time before taking attendance at the rescheduled occurrence. | `OccurrenceSchedule.StartsAt` | [SES-04–05][ses], [ATT-08][att], [ATT-20][att] |
| **Freeze** | The first enrollment protects the schedule, price, and other terms promised to participants. The freeze remains even if everyone later withdraws. The trainer can still formally reschedule an occurrence, adjust room capacity within its limits, or update remote access. | `TrainingSession.EnrollmentHasBegun` | [SES-15–20][ses-freeze], [FIN-18][fin] |

### Delivery, place and seats

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Delivery** | How and where the trainer gives the session. The same delivery arrangements apply to all its occurrences. | `DeliveryConfiguration` | [DEL-01–04][del] |
| **Delivery mode** | The ways participants can attend a session. *Onsite* means in a physical room, *remote* means online, and *hybrid* offers both. | `DeliveryMode` | [DEL-01–04][del] |
| **Place** | The physical location of an onsite or hybrid session. It includes a postal address and may include a venue name and entry instructions.<br>*Avoid* *location* and *venue* as competing labels for the whole place. | `TrainingLocation` | [DEL-02][del], [DEL-16][del] |
| **Room** | The physical space where onsite participants meet. Its capacity limits how many people can attend in person. | — | [DEL-05][del] |
| **Remote room** | The online meeting space participants join through a secure link. Remote participation has no seat limit. | `RemoteAccess` | [DEL-03][del], [DEL-05][del], [DEL-10][del] |
| **Capacity** | The maximum number of onsite participants the room can hold at any one occurrence. A full room in a hybrid session can still leave the remote option open.<br>*Avoid* *capacity* for a trainer's catalog quota. | `Capacity` | [DEL-05][del], [DEL-08][del], [SES-19][ses-freeze] |
| **Seat** | A participant's place in a session, either onsite or remote. It represents a way to attend, even when there is no physical chair. | — | [ENR-01][enr], [DEL-06][del] |
| **Seat kind** | How one participant attends an occurrence. A hybrid session offers two seat kinds, onsite and remote. Each participant holds one of them for that occurrence.<br>*Avoid* *delivery choice* outside the code. | `DeliveryChoice` | [DEL-05–06][del], [ENR-13][enr] |
| **Held seat** | The seat a participant has for one occurrence. It starts with the choice made at enrollment and reflects any later switch for that particular occurrence. | `OccurrenceSeatChange.SeatOn` | [ENR-13][enr], [ENR-30][enr], [ENR-32][enr] |
| **Counted seats** | The session counts seats by the participants' initial choices. Each occurrence counts the seats held for it. Cancellation preserves the counts as a record of who had places when the session was called off.<br>*Avoid* *held seats* for this count. | `SeatOccupancy` | [DEL-06][del], [ENR-16][enr], [ENR-21][enr] |
| **Seats left** | How many additional participants can enroll onsite for the whole session. If a room holds eight people and two occurrences have five and seven onsite participants, only one additional onsite enrollment fits both. | `OfferedSessionDto.OnsiteSeatsLeft` | [ENR-06][enr], [ENR-22][enr], [ENR-27][enr] |

### Price, period and minimum

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Price** | The price in euros for one participant to attend the entire session. The same amount applies onsite and remotely. A price of zero means the session is free. | `Price` | [FIN-01–02][fin], [FIN-17–18][fin] |
| **Starting price** | The indicative price copied from the training when a session is created, if available. A later change in the catalog leaves the session price unchanged. | `StartingPriceFactory` | [FIN-19][fin], [TRG-10][trg] |
| **Agreed price** | The session price a member accepts when enrolling. It stays with that enrollment through seat changes, withdrawal, and cancellation. | `Enrollment.AgreedPrice` | [ENR-15][enr], [FIN-05–06][fin] |
| **Enrollment period** | The interval during which a session can accept new participants. It includes the opening instant and ends just before the closing instant. | `EnrollmentPeriod` | [PUB-06][pub], [PUB-08–09][pub], [ENR-04][enr] |
| **Close** | The instant the session stops accepting new enrollments. A seat released afterward does not reopen enrollment. The number of participants at close determines whether the minimum was met. | `EnrollmentPeriod.ClosesAt` | [ENR-12][enr], [MIN-03][min], [MIN-07][min] |
| **Minimum** | The number of participants the trainer requires for the session to go ahead. Each enrolled person counts once, whether they attend onsite, remotely, or use different seats across occurrences. | `MinimumParticipants` | [MIN-01–02][min], [DEL-06][del], [DEL-09][del] |
| **Settlement** | The one-time check against the minimum at enrollment close. Someone who withdraws at the exact closing instant still counts. Once the session has begun, a shortfall can no longer trigger cancellation.<br>*Avoid* *settle* alone when the type of check is unclear. | `TrainingSession.SettleEnrollment`, `TrainingSession.EnrollmentSettled` | [MIN-03–07][min], [MIN-12][min] |
| **Confirmed session** | A session that met its minimum at enrollment close. It stays published. An individual enrollment can be confirmed before the session reaches its minimum. | — | [MIN-06][min], [LIF-11][lif], [ENR-15][enr] |

### The trainer's calendar

On Monday, the same trainer teaches *Domain-Driven Design* to Team A from 9 a.m. to noon and *Clean Architecture* to Team B from 1 to 4 p.m. These are two occurrences of two different sessions. They share a trainer and a date. Each has its own participants and attendance sheet.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Calendar** | The trainer's calendar brings together every occurrence they have committed to teach across all sessions and trainings. A trainer can teach different groups on the same date as long as their occurrences do not overlap. | `TrainerCalendar` | [CAL-01–04][cal] |
| **Commitment** | A block of time reserved for one occurrence on the trainer's calendar. Even a draft reserves time.<br>*Avoid* *slot* or *hours* for the commitment itself. | `CalendarCommitment` | [CAL-03][cal], [CAL-07][cal] |
| **Calendar conflict** | An overlap between two occurrences assigned to the same trainer, even across different trainings. One occurrence can start at the exact instant another ends. In the example above, a second class starting at 11 a.m. would conflict with the morning class. A noon start would fit. | `OccurrenceSchedule.Overlaps`, `TrainerCalendar.Reserve` | [CAL-02][cal], [SES-09][ses] |
| **Free the trainer** | Release the time reserved for a session that was canceled or discarded. Returning a session to draft keeps its reservations.<br>*Avoid* *release* alone when the trainer's time is meant. | `TrainerCalendar.ReleaseSession` | [CAL-04][cal], [LIF-05–07][lif] |

### Enrollment

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Enrollment** | One instance of a member joining a whole session at an agreed price. A member who withdraws and enrolls again starts a new enrollment. The earlier one stays in their history.<br>*Avoid* *registration* and *booking* for joining a session. | `Enrollment`, `EnrollmentId` | [ENR-01–03][enr], [ENR-14–15][enr] |
| **Participant** | A member enrolled in a particular session. A trainer can participate in a session led by another trainer. | `Enrollment.Participant` | [USR-03][usr], [USR-09][usr], [ENR-17][enr] |
| **Enroll** | A member joins a session and chooses an available seat kind for all its occurrences. | `EnrollmentDomainService.EnrollAsync` | [ENR-04–06][enr], [ENR-18][enr] |
| **Status (of an enrollment)** | An enrollment begins as confirmed. It can become withdrawn or canceled. Either change ends that enrollment. | `EnrollmentStatus` | [ENR-14–15][enr] |
| **Confirmed (enrollment)** | A member has secured a place in the session. The enrollment remains confirmed after completion, even if the member missed an occurrence. Attendance is recorded separately.<br>*Avoid* *verified* for an enrollment. | `EnrollmentStatus.Confirmed` | [FIN-03][fin], [ENR-15][enr], [ATT-01][att] |
| **Active enrollment** | A confirmed enrollment in a published session before its last scheduled end, including between occurrences. It becomes inactive at that end even if the worker has yet to complete the session. | `EnrollmentStatus.IsActiveAt` | [ENR-42][enr], [DEL-13][del] |
| **Participation** | Whether the member attended each occurrence, as evidenced by the attendance marks and day outcomes. A missing mark leaves attendance unknown. A confirmed reservation or a completed session alone proves no attendance. | `AttendanceMark`, `DayOutcome` | [ENR-43][enr], [ATT-01–03][att] |
| **Withdraw** | A participant chooses to leave the whole session before it begins. This frees the seats they held for each occurrence. The participant can still see the session in their enrollment history.<br>*Avoid* *cancel* for a participant's own decision to leave. | `EnrollmentDomainService.Withdraw` | [ENR-07][enr], [ENR-10–11][enr], [ENR-23][enr] |
| **Withdrawn** | An enrollment that ended because the participant withdrew or their account was erased before the session began. A later session cancellation leaves this status unchanged. | `EnrollmentStatus.Withdrawn` | [ENR-07][enr], [ENR-20–21][enr] |
| **Canceled (enrollment)** | An enrollment that ended when its session was canceled. The participant stays on the historical roster and loses access to joining details. | `EnrollmentStatus.Canceled` | [ENR-21][enr], [ENR-24][enr], [DEL-13][del] |
| **Seat change** | A participant switches between onsite and remote attendance for one occurrence of a hybrid session. The other occurrences, enrollment, and agreed price stay the same. | `OccurrenceSeatChange` | [ENR-13][enr], [ENR-26–31][enr] |
| **Roster** | The session trainer's list of confirmed participants. If the session is canceled, it retains the participants whose enrollments ended with it. People who withdrew earlier are excluded. | `SessionParticipantDto` | [ENR-24][enr] |
| **My enrollments** | A member's personal history of confirmed, withdrawn, and canceled enrollments. Someone who withdrew and enrolled again sees both entries. | `EnrollmentDto` | [ENR-14][enr], [ENR-23][enr], [ENR-34][enr] |
| **Session access** | The joining details a member with an active enrollment can see for the seats they hold. A participant attending onsite on Monday and remotely on Tuesday can see both the venue directions and the meeting link. | `SessionAccess` | [DEL-11][del], [DEL-13][del], [ENR-32][enr] |
| **Reminder** | An email to a participant before an occurrence, with the time and instructions for the seat held for that occurrence. Two classes on the same date have separate reminders. | `TrainingOccurrenceReminderDueIntegrationEvent` | [NOT-20–23][not] |

### Cancellation and withdrawal

A participant can withdraw from a session. A trainer can cancel a session. Scheduling also uses *withdrawal* when a training or trainer becomes unavailable.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Cancel (a session)** | The session trainer or TrainingHub calls off a published session before its last occurrence ends. Confirmed enrollments end, previous withdrawals stand, and the trainer's time becomes available.<br>*Avoid* *discard* or *delete* for a published session. | `TrainingSessionPlanningDomainService.Cancel`, `SessionCancellation` | [LIF-06][lif], [CAN-01–03][can], [ENR-21][enr] |
| **Discard** | Remove a draft without enrollment history and release the time it reserved on the trainer's calendar. | `TrainingSessionPlanningDomainService.Discard` | [LIF-07][lif], [LIF-09][lif] |
| **Cause** | The category explaining a session cancellation or an occurrence declared *not given*. For example, an unavailable venue can explain either event.<br>*Avoid* *reason* as a substitute for a cancellation cause. | `CancellationCause`, `NotGivenCause` | [CAN-01–03][can], [ATT-09][att], [ATT-21][att] |
| **Reason** | A reschedule uses a category. An administrator gives a written explanation for a suspension or withholding. An administrative correction of an attendance mark also requires a reason.<br>*Avoid* *cause* for these explanations. | `RescheduleReason`, `SuspensionReason`, `WithholdingReason` | [RES-15][res], [SAN-01][san], [SAN-05][san], [ATT-13][att] |
| **Note** | An optional, private explanation the trainer adds when canceling a session, rescheduling an occurrence, or declaring it *not given*. Participants receive no copy. | `CancellationNote`, `RescheduleNote` | [CAN-04][can], [RES-09][res], [ATT-09][att], [NOT-03][not] |
| **Training withdrawal** | The original trainer stops offering a specific training. Unpublishing or withholding is reversible. Deletion or transfer is final for that trainer. A published session with confirmed participants stays with its original trainer and closes to newcomers. | `TrainingWithdrawal` | [INT-01–04][int], [INT-10–11][int-invariants] |
| **Trainer withdrawal** | The trainer becomes unavailable through suspension or account erasure. Scheduling cancels published sessions that have yet to end, even if they have participants. Suspension preserves drafts. Account erasure removes drafts without enrollment history. | `TrainerWithdrawal` | [INT-05–07][int], [INT-12][int-invariants] |

### Attendance

A **mark** answers “Did this participant attend?” An **outcome** answers “Did this occurrence take place?” The two answers are independent.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Attendance sheet** | The session trainer's record of who attended one occurrence and whether it took place. Each occurrence has at most one sheet. Two occurrences on the same date have separate sheets, each reached from its day in Planning. | `AttendanceSheet` | [ATT-01][att], [ATT-04][att], [ATT-15–16][att], [ATT-24][att] |
| **Entry** | One participant's line on a sheet. It identifies the enrollment, the seat held for this occurrence, and the current attendance mark. | `AttendanceEntry` | [ATT-01–02][att], [ENR-32][enr] |
| **Mark** | The attendance status of one participant for one occurrence. Every entry begins as *not recorded*. Only the session trainer can record the first mark, from the scheduled start until seven days after the scheduled end, subject to ATT-26. | `AttendanceMark` | [ATT-02][att], [ATT-04][att], [ATT-08][att] |
| **Not recorded** | The trainer has yet to record whether the participant attended. A missing mark stays *not recorded* even after the sheet is closed. It never becomes an absence automatically. | `AttendanceMark.NotRecorded` | [ATT-02][att], [ATT-09–10][att], [ATT-14][att] |
| **Present** | The participant attended from the start of the occurrence. | `AttendanceMark.Present` | [ATT-02][att] |
| **Late** | The participant arrived after the occurrence began. A late arrival counts as attendance, and the sheet distinguishes it from being present from the start. | `AttendanceMark.Late` | [ATT-02–03][att] |
| **Absent** | The participant did not attend this occurrence. Recording an absence leaves the enrollment and seat reservation intact. | `AttendanceMark.Absent` | [ATT-02][att], [ATT-06][att] |
| **Attendance correction** | Replacing one recorded mark with a different mark on the same entry. For example, the trainer can change *absent* to *late* when the participant arrives. The occurrence outcome stays the same. | `AttendanceSheet.RecordMark` | [ATT-04–05][att] |
| **Administrative correction** | An administrator replaces an existing mark with a different one and gives a confidential reason. The occurrence and enrollment identify the entry. Only the trainer supplies the first mark. After this correction only administration can change the mark again. | `AttendanceCorrection`, `AttendanceCorrectionReason` | [ADM-06–07][adm], [ATT-13][att] |
| **Correction history** | The sequence of changes to one participant's mark on one sheet. The trainer sees both marks, the time and the author's role. A first mark and a retry of the same mark leave no correction. | `AttendanceCorrection` | [ATT-05][att], [ATT-26][att] |
| **Attendance observation** | A private comment about one participant on a marked occurrence. A trainer may record a missed day or a repeated late arrival without a grade. Observations never enter calculations. | `AttendanceObservation` | [ATT-27][att] |
| **Outcome** | The final record of what happened to the occurrence as a whole. It can be *given*, *not given*, *interrupted*, or *presumed given*. A later attendance correction leaves it unchanged. | `DayOutcome` | [ATT-05][att], [ATT-09–11][att], [ATT-23][att] |
| **Given** | The trainer confirms that teaching took place by closing the sheet after the occurrence ends. The sheet can still contain missing marks.<br>*Avoid* *held* for the recorded outcome. | `DayOutcome.Given`, `AttendanceSheet.Close` | [ATT-09][att] |
| **Not given** | The trainer states that teaching did not take place and records a cause. This concerns one occurrence and leaves the rest of the session intact. | `DayOutcome.NotGiven`, `AttendanceSheet.DeclareNotGiven` | [ATT-09][att], [ATT-21][att] |
| **Interrupted** | The session was canceled at or after this occurrence's first start and before its current end. This includes a cancellation between a class that began and its replacement date. Any marks already recorded stay on the sheet. | `DayOutcome.Interrupted` | [ATT-23][att] |
| **Presumed given** | After seven days without an outcome, TrainingHub treats the occurrence as delivered. The seven days run from the scheduled end, including any reschedule. Each participant's mark stays as recorded. | `DayOutcome.PresumedGiven` | [ATT-10–11][att], [ATT-20][att] |
| **Attend, attest** | A participant *attends* an occurrence. Its trainer *attests* that it took place by closing the sheet. TrainingHub completes the session once every occurrence has an outcome. | — | [ATT-07][att], [ATT-09][att], [ATT-12][att] |

### Participant evaluation

The session trainer reads the register. Any trainer may read the participant history.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Participant history** | The latest eligible evaluations of one member across trainers, including provisional entries. Attendance remains private. Refusals will join this history under #244. | `ParticipantHistoryController` | ENR-38 |
| **Occurrence evaluation** | One attendee’s grade, comment and conduct motives for one occurrence. The sheet keeps each revision. | `OccurrenceEvaluation` | [EVA-01][eva] |
| **Evaluation window** | From the scheduled start until exactly seven days after the scheduled end. Cancellation stops edits. Completion leaves the window unchanged. | `OccurrenceEvaluation.IsOpenAt` | [EVA-02][eva] |
| **Provisional evaluation** | The trainer can still amend this evaluation. | `IsProvisional` | [EVA-02][eva] |
| **Final evaluation** | The window has closed. Nobody can change the evaluation. | `EvaluationDeadline` | [EVA-02][eva] |
| **Grade** | A whole number from 0 to 10. A grade below 3 is negative. | `EvaluationScore` | [EVA-04][eva] |
| **Evaluation comment** | An explanation required for grades below 6 or the motive Other. | `OccurrenceEvaluation.Comment` | [EVA-04][eva] |
| **Conduct motive** | A reason for a negative behavioral assessment on this occurrence, independent of the grade. A late attendance mark alone adds no motive. | `OccurrenceEvaluation.Motives` | [EVA-04][eva] |
| **Session average** | The mean of the participant’s recorded grades, one per eligible occurrence while the grade survives. No historical average is kept. Zero counts. Missing grades do not. | `EvaluationProjections` | [EVA-05][eva] |

### Time words

A class starts on Monday at 9 a.m. At 10 a.m. the trainer reschedules it for Friday at 9 a.m. On Tuesday, its **first start** is still Monday. Its **scheduled start** is now Friday. A participant can no longer withdraw because the session already began. The trainer waits until Friday at 9 a.m. to resume taking attendance. A change to a mark already recorded on Monday would be an attendance correction, even if the occurrence has moved.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Begun** | The occurrence has reached its first start. A session has begun as soon as any of its occurrences has begun. In the example, this happened on Monday. | `TrainingOccurrence.FirstStart`, `TrainingSession.HasStarted` | [ENR-11][enr], [ATT-23][att] |
| **Started** | In references to the current schedule, the scheduled start has been reached. In the example, the replacement class starts on Friday. When the difference matters, say *first start* or *scheduled start* explicitly. | `OccurrenceSchedule.StartsAt` | [ATT-08][att], [ATT-20][att] |
| **Under way** | The occurrence has begun and has yet to reach its current end. When deciding whether cancellation interrupts an occurrence, this includes the time between the original start and the replacement class. | — | [ATT-23][att] |
| **Over** | An occurrence is over when it reaches its scheduled end. A session is over once all its occurrences have ended. It may still be awaiting the outcomes required for completion. | `OccurrenceSchedule.EndsAt`, `TrainingSession.IsOver` | [SES-12][ses], [LIF-13][lif] |

## 5. Across the boundaries

Catalog describes the offer. Identity and Access describes the account. Scheduling interprets changes in either context in terms of sessions, participants, and seats.

| The Catalog or Identity says | Scheduling understands | Rules |
| --- | --- | --- |
| A training is identified by its `TrainingId`. | A session refers to that same training throughout its life. | [SES-01–02][ses] |
| A trainer is identified by their `TrainerId`. | The session trainer remains responsible for the session even if the training changes owners. | [USR-06–07][usr], [INT-02][int] |
| An account is identified by its `UserId`. | The account can identify a participant or the person who recorded a cancellation or reschedule. | [USR-01–03][usr], [CAN-01][can], [RES-08][res] |
| A training is on offer. | The trainer can publish a session once its planning requirements are met. | [PUB-03–04][pub], [LIF-03][lif] |
| A training has an indicative price. | A new session starts with that price. Existing sessions keep their own prices. | [FIN-19][fin] |
| The owner unpublishes a training or an administrator withholds it. | A reversible training withdrawal preserves drafts. Published sessions with participants close to newcomers. | [INT-03–04][int], [INT-10][int-invariants] |
| A training is deleted or transferred. | A final training withdrawal removes the original trainer's drafts without enrollment history. Sessions kept for participants stay with the original trainer. | [INT-01–02][int], [INT-10][int-invariants] |
| A trainer is suspended. | A reversible trainer withdrawal preserves drafts and cancels published sessions that have yet to end. Reinstatement leaves those cancellations in place. | [INT-06–07][int] |
| A trainer's account is erased. | A final trainer withdrawal removes drafts without enrollment history and cancels published sessions that have yet to end. | [INT-05][int] |
| A member's account is erased. | The member gives back seats in published sessions that have yet to begin. Enrollments in sessions already underway remain as history. | [ENR-20][enr], [ERA-05][era] |
| A member verifies their account email. | The member meets the email verification requirement for enrollment. Seat availability and other enrollment conditions still apply. | [VER-11][ver], [ENR-04–06][enr], [ENR-17–18][enr] |

Older drafts can have enrollment history. When a training or trainer is permanently withdrawn, Scheduling frees the trainer's time and preserves that history. It cancels the draft only if at least one occurrence has yet to end. See [INT-01–02][int], [INT-05][int] and [ADR 0165](../adr/0165-preserve-a-session-after-its-first-enrollment.md).

## 6. Words to decide

The glossary uses the meanings in the middle column. The last column identifies wording that still needs attention in screens, code, or team discussions. These notes do not change business behavior.

| Words | Current meaning | What remains to review |
| --- | --- | --- |
| *Retention period*, *alert window* | A retention period limits storage for a specific purpose. An alert window limits how long an entry can influence a warning. | [OPEN-15 and OPEN-25](../functional/participant-retention.md) ask when each ends. Keeping evidence for a refund does not justify a warning. |
| *Occurrence*, *day*, *sitting* | **Occurrence** is the agreed business term. A single date may contain a morning occurrence and an afternoon occurrence. | The screens say “Add a day” and some code uses `DayOutcome`. Align labels and comments wherever *day* could be mistaken for an entire calendar date. |
| *Withdraw* | A participant withdraws from a session. An owner unpublishes a training. Scheduling also distinguishes training withdrawal from trainer withdrawal. | Review “Withdraw this training” and the two uses of `TrainingWithdrawn` for cancellation and refusal of new enrollments. |
| *Plan* | A trainer creates a draft session and plans its occurrences. | Check whether “Plan a session” and `ScheduleOccurrence` make those two actions clear. |
| *Started*, *begun* | Use *first start* for the start that counts after a move and *scheduled start* for the current schedule. | `TrainingSession.HasStarted` checks the first start. Review labels where a reader could mistake it for the current start. |
| `EnrollmentHasBegun` | Someone has taken the first seat. Opening the enrollment period alone leaves this flag unchanged. | Consider a name that points directly to the first enrollment or the freeze. |
| *Confirmed session* | The session met its minimum. It remains published. | `EnrollmentSettled` also covers other outcomes. Decide whether the result needs a separate name in the model. |
| *Final*, *ended* | Canceled and completed sessions are final. A discarded draft is removed. | Decide whether any workflow needs one term that also covers discarded drafts. |
| *Shelf* | A topic groups trainings by subject. The public catalog contains all trainings on offer. | Review screens that use *shelf* for both meanings. |
| *Unpublish* (a session) | Taking a session back to draft preserves its calendar commitments. Unpublishing a training removes it from public view. | Review the wording of `TrainingSession.Unpublish` and “Take back to draft” together. |

## 7. What this page does not hold

| Looking for | Read |
| --- | --- |
| Conditions, deadlines, edge cases, and examples | [Functional rules](../functional/README.md) for [Identity and Access](../functional/identity-and-access-rules.md), [Catalog](../functional/catalog-rules.md), and [Scheduling](../functional/scheduling-rules.md) |
| Which context owns a concept and why | [Bounded contexts](bounded-contexts.md) and the [context map](context-map.md) |
| Events and the actions they trigger | [Event storming](event-storming.md) |
| HTTP, CQRS, the outbox, authorization policies, projects, and hosts | [Engineering reference](../../.claude/references/engineering.md) |
| The reasoning behind a design decision | [Architecture decision records](../adr/README.md) |

[acc]: ../functional/identity-and-access-rules.md#1-registration-and-the-account
[adm]: ../functional/identity-and-access-rules.md#9-the-administrator
[att]: ../functional/scheduling-rules.md#12-attendance
[auth]: ../functional/identity-and-access-rules.md#2-signing-in-and-the-token
[cal]: ../functional/scheduling-rules.md#6-trainercalendar-and-availability
[can]: ../functional/scheduling-rules.md#31-cancellation-and-its-cause
[con]: ../functional/catalog-rules.md#11-contacting-a-trainer-con
[del]: ../functional/scheduling-rules.md#7-delivery-capacity-and-access
[dsc]: ../functional/catalog-rules.md#10-public-catalog-dsc
[enr]: ../functional/scheduling-rules.md#8-enrollment-and-withdrawal
[era]: ../functional/identity-and-access-rules.md#6-erasing-ones-account
[eva]: ../functional/scheduling-rules.md#evaluation
[fin]: ../functional/scheduling-rules.md#9-price-and-refunds
[int]: ../functional/scheduling-rules.md#51-withdrawal-rules
[int-invariants]: ../functional/scheduling-rules.md#52-invariants-and-integration
[lif]: ../functional/scheduling-rules.md#3-lifecycle-of-a-training-session
[lng]: ../functional/identity-and-access-rules.md#12-languages
[min]: ../functional/scheduling-rules.md#11-minimum-of-participants-and-settlement
[not]: ../functional/scheduling-rules.md#13-notices-to-participants-and-the-trainer
[ntc]: ../functional/identity-and-access-rules.md#13-notices-to-accounts
[ntf]: ../functional/catalog-rules.md#12-notices-ntf
[own]: ../functional/catalog-rules.md#7-who-may-do-what-own
[por]: ../functional/catalog-rules.md#2-portrait-por
[prf]: ../functional/catalog-rules.md#1-trainer-becoming-one-profile-erasure-prf
[pub]: ../functional/scheduling-rules.md#4-publication-and-the-catalog
[pwd]: ../functional/identity-and-access-rules.md#5-password-recovery-and-change
[quo]: ../functional/catalog-rules.md#5-catalog-quota-quo
[res]: ../functional/scheduling-rules.md#10-rescheduling-an-occurrence
[san]: ../functional/catalog-rules.md#8-sanctions-san
[ses]: ../functional/scheduling-rules.md#2-sessions-and-occurrences
[ses-freeze]: ../functional/scheduling-rules.md#freeze-details
[sta]: ../functional/catalog-rules.md#4-training-lifecycle-sta
[sus]: ../functional/identity-and-access-rules.md#8-suspension-and-access
[trg]: ../functional/catalog-rules.md#3-training-content-trg
[trn]: ../functional/identity-and-access-rules.md#3-becoming-a-trainer
[usr]: ../functional/scheduling-rules.md#1-identity-members-and-trainers
[ver]: ../functional/identity-and-access-rules.md#4-email-verification
[xfr]: ../functional/catalog-rules.md#6-transfer-xfr
