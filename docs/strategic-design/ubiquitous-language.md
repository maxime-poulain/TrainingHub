# TrainingHub Ubiquitous Language

## 1. What is TrainingHub?

TrainingHub is a platform where trainers publish what they teach and schedule sessions. Anyone can browse the public catalog. Members can enroll in sessions, attend onsite or remotely, and become trainers themselves.

A **training** describes what a trainer teaches. A **session** is one delivery of that training to a group. An **occurrence** is one scheduled part of the session.

For example, a trainer offers *Project Management* in March and again in June. These are two sessions of the same training. The March session has two occurrences, one in the morning and one in the afternoon. A member enrolls once. The trainer takes attendance twice. If the member attended both occurrences, the trainer gives two grades. If the grades are 8 and 6, the session average is 7. If the second grade is missing, the average is 8.

## How to read this page

Read the first two columns for the business vocabulary. Use the other two when you want to check a definition against the project.

- **Term** gives the name used in the current context. The same word can have different meanings in different contexts.
- **Meaning** explains the concept. *Avoid* flags wording that could cause confusion.
- **In the code** points to a type or member that represents the concept. A dash means there is no direct equivalent. *Planned* marks a business concept whose implementation is still pending.
- **Rules** links to the relevant section of the [functional documentation](../functional/README.md). Each identifier points to a rule within that section.

[Across the boundaries](#5-across-the-boundaries) connects the vocabulary of different contexts. [Terminology decisions](#6-terminology-decisions) separates agreed meanings from terminology still under review.

## Contents

1. [What is TrainingHub?](#1-what-is-traininghub)
2. [Accounts and actors](#2-accounts-and-actors)
3. [Catalog](#3-catalog) · [Trainers](#trainers) · [Trainings](#trainings)
4. [Scheduling](#4-scheduling)
   - [Sessions and occurrences](#sessions-and-occurrences) · [Delivery, place and seats](#delivery-place-and-seats)
   - [Price, period and minimum](#price-period-and-minimum) · [The trainer's calendar](#the-trainers-calendar)
   - [Enrollment](#enrollment) · [Cancellation and withdrawal](#cancellation-and-withdrawal)
   - [Attendance](#attendance) · [Participant evaluation](#participant-evaluation)
   - [Participant history and retention](#participant-history-and-retention) · [Time words](#time-words)
5. [Across the boundaries](#5-across-the-boundaries)
6. [Terminology decisions](#6-terminology-decisions)
7. [What this page does not hold](#7-what-this-page-does-not-hold)

## 2. Accounts and actors

Identity and Access identifies the person using TrainingHub. Catalog and Scheduling describe what that person does. A trainer can teach one session and attend another trainer's session as a member.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Visitor** | Anyone using the public catalog, whether signed in or not. Visitors can browse offered sessions and contact trainers who have a training on offer. | — | [DSC-01][dsc], [CON-01][con] |
| **Account** | A person's identity for signing in to TrainingHub. The account identifies them as a participant and has its own identifier, separate from any trainer profile.<br>*Avoid* *user* when referring to the account. | `UserId`, `AccountHttpResponse` | [ACC-01–03][acc], [USR-01–02][usr] |
| **Registration** | A visitor opens a member account and receives an invitation to verify their email. Signing in, becoming a trainer, and enrolling are separate steps. | `AuthControllerBase.Register` | [ACC-01–03][acc], [TRN-01][trn] |
| **Member** | Anyone with a TrainingHub account except an administrator. A trainer remains a member and can enroll in another trainer's session. | `MemberPolicy` | [ACC-01][acc], [USR-04][usr], [USR-13][usr] |
| **Administrator** | A person whose account can suspend trainers, withhold trainings, correct a recorded mark for a confidential reason, act on one occurrence, and close rooms. They cannot edit a session or view rosters or attendance sheets. | `IdentityRoles.Administrator` | [ADM-04–07][adm] |
| **Administration** | The administrators as a whole, whoever answers. Documents say *the administration* when any administrator can act, for example to decide a justification request, review a mark or close a room.<br>*Avoid* using it for the trainer, who runs their own sessions, or for one named person, who is an *administrator*. | `AdministratorPolicy` | [ADM-04][adm], [ADM-06][adm], [ATT-30–31][att] |
| **Username** | The unique name an account holder enters with their password to sign in. Capitalization makes no difference. | `LoginHttpRequest.Username` | [ACC-05][acc], [AUTH-01][auth] |
| **Sign in** | Use a username and password to access an account. Unverified members and suspended trainers can still sign in. | `AuthControllerBase.Login` | [AUTH-01][auth], [AUTH-04–05][auth] |
| **Password** | The secret an account holder enters with their username. It must be at least 12 characters long, with no required mix of letters, numbers, or symbols. | `LoginHttpRequest.Password` | [ACC-07–08][acc], [AUTH-01][auth] |
| **Lockout** | A five-minute block on signing in after five wrong passwords in a row. A wrong current password during a password change or account erasure also counts. A password reset clears the lockout. | `IdentityExtensions.AddApiIdentity` | [AUTH-03][auth], [PWD-07][pwd], [PWD-11][pwd], [ERA-10][era] |
| **Account email** | The address that receives verification links, password reset links, and notices about the account. Each address belongs to at most one account, even if the capitalization differs.<br>*Avoid* *contact address* for the account email. | `AccountHttpResponse.Email` | [ACC-06][acc], [VER-01–02][ver], [PWD-03][pwd], [TRN-09][trn] |
| **Verification link** | A link sent to the account email to prove access to that address. The latest link stays valid until used or replaced. | `EmailVerificationToken`, `AuthControllerBase.VerifyEmail` | [VER-02–05][ver], [NTC-01][ntc] |
| **Verified** | The account holder has proved access to the account email. Members need a verified address to enroll. Verification says nothing about a trainer's qualifications or contact address.<br>*Avoid* *confirmed* for email verification. | `AccountHttpResponse.EmailVerified` | [VER-01][ver], [VER-08–11][ver] |
| **Password reset link** | A link sent to the account email to replace a forgotten password. Only the latest link works. It expires after 15 minutes or one use, whichever comes first. | `PasswordResetToken`, `AuthControllerBase.ResetPassword` | [PWD-02–07][pwd], [NTC-02][ntc] |
| **Change a password** | A signed-in account holder, including an administrator, supplies their current password and chooses a new one. TrainingHub emails the account holder after the change. | `AuthControllerBase.ChangePassword` | [PWD-10–12][pwd], [NTC-03][ntc] |
| **Account name** | The *account holder name* is the first and last name a member gives at registration. Rosters and attendance sheets use the participant’s current account name. Participant history uses it for both the participant and the author of an evaluation, even when the trainer uses a different public name in the catalog. | Identity stores `AccountName`. `IAccountNameStore` returns `AccountHolderName`. | [ACC-03][acc], [USR-14][usr], [ENR-38][enr] |
| **Account language** | The language TrainingHub uses for the account holder's notices. Any account holder, an administrator included, can choose English, French, or Russian. English is the default. | `AccountLanguage` | [LNG-06–08][lng] |
| **Erase one's account** | A member enters their current password to permanently remove their account, any trainer profile, and all trainings they own. Scheduling then releases their seats in published sessions that have yet to begin and closes their open make-ups.<br>*Avoid* *delete* for an account. | `AuthControllerBase.EraseAccount` | [ERA-01–05][era], [ENR-20][enr], [ENR-84][enr] |
| **Notice** | An email TrainingHub sends in the recipient's language about their account, a training, or a session. For example, each participant receives a notice when their session is canceled.<br>*Avoid* *notice* alone when describing a *notice period*. | `INotificationComposer` | [NTC-01–07][ntc], [NTF-01–08][ntf], [NOT-01–06][not] |

## 3. Catalog

The catalog describes what trainers offer. A training can appear here before the trainer has planned a single session.

### Trainers

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Trainer** | A member who chooses to offer trainings and manages their own catalog. A new trainer can set up their profile before verifying their account email. | `Trainer`, `TrainerId` | [TRN-01][trn], [USR-05][usr], [OWN-05][own] |
| **Become a trainer** | A member creates a trainer profile by giving a trainer name and a contact address. They can do this once per account. The profile lasts until they erase the account. | `AuthControllerBase.BecomeTrainer` | [TRN-01–05][trn], [PRF-12][prf] |
| **Trainer profile** | The professional details a trainer maintains separately from their account. A trainer starts with a name and a contact address and can add a bio and a photo later. | `Trainer` | [PRF-01][prf], [PRF-04–07][prf], [POR-01–09][por] |
| **Public trainer page** | The catalog page visitors can see while the trainer has at least one training on offer. It lists those trainings alongside the trainer's name and any bio or photo they share. | `CatalogTrainerDto`, `CatalogTrainerHttpResponse` | [DSC-02][dsc], [DSC-11–12][dsc] |
| **Trainer name** | The first and last name a trainer uses in the catalog. A trainer can change this name without changing the account name that identifies them as a participant. | `Trainer.Name` | [PRF-04][prf], [TRN-08][trn], [USR-14][usr] |
| **Contact address** | The email address where a trainer receives catalog inquiries. It can match the account email, and several trainers can share it. TrainingHub neither verifies it nor shows it to visitors.<br>*Avoid* *professional address* and *business address*. | `Trainer.ContactEmail` | [PRF-05–06][prf], [TRN-08–09][trn], [CON-01][con] |
| **Bio** | An optional introduction a trainer writes about themselves in up to 500 characters. | `Bio` | [PRF-07][prf] |
| **Photo** | A trainer's optional profile picture. TrainingHub removes embedded details such as the camera location before storing the photo. Only photos processed this way can appear in the public catalog.<br>*Avoid* *portrait* as a second label for the same photo. | `TrainerPhoto`, `PhotoId` | [POR-01–09][por] |
| **Sanction** | An administrative restriction that requires a written reason. A suspension hides a trainer's entire catalog. Withholding removes one training from public view. | `Trainer.Suspend`, `Training.Withhold` | [SAN-01–05][san], [SAN-07–09][san] |
| **Standing** | Whether a trainer is active or suspended. Changing a trainer's standing affects their whole catalog while each training keeps its publication status.<br>*Avoid* *state* for a trainer's standing. | `TrainerStatus` | [SAN-01–04][san] |
| **Active** | The standing every trainer starts with. An active trainer can edit their profile, and their published trainings are on offer. | `TrainerStatus.Active` | [SAN-03][san] |
| **Suspended** | The trainer's catalog is hidden. They can still read their records and participate as a member. They cannot edit their profile, change trainings or sessions, or take attendance. | `TrainerStatus.Suspended`, `SuspensionReason` | [SAN-01–04][san], [SUS-01–05][sus] |
| **Suspension reason** | The administrator's written explanation for suspending a trainer. The trainer receives it at their account email and can read it on their profile until reinstatement. | `Trainer.SuspensionReason` | [SAN-01][san], [SAN-09][san], [PRF-11][prf], [NTF-03][ntf] |
| **Suspend, reinstate** | An administrator suspends a trainer for a stated reason. Scheduling keeps drafts and cancels published sessions that have yet to end. Reinstatement puts published trainings back on offer. Canceled sessions stay canceled. | `Trainer.Suspend`, `Trainer.Reinstate` | [SAN-01–04][san], [INT-06–07][int] |
| **Verified trainer** | A trainer whose account email is verified. To create a training, even as a draft, or receive one by transfer, the trainer must be both verified and active. | `ITrainerVerification` | [TRN-07][trn], [VER-09–10][ver] |

### Trainings

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Training** | A catalog entry describing what a trainer teaches. Each training belongs to one trainer and can have zero, one, or several sessions. Each session has its own schedule, delivery mode, and price.<br>*Avoid* *course* and *session* for the catalog entry. | `Training`, `TrainingId` | [TRG-01–07][trg], [SES-01–02][ses] |
| **Title** | The name of a training. It must be unique within its owner's catalog, regardless of capitalization. Drafts and withheld trainings keep their titles. Other trainers can use the same title. | `TrainingTitle` | [TRG-02–03][trg] |
| **Description, prerequisites, acquired skills** | Three parts every published training has, and a draft can leave for later. The description explains what it covers. Prerequisites tell participants what they need beforehand. Acquired skills describe what they should be able to do afterward. | `TrainingDescription`, `TrainingPrerequisites`, `AcquiredSkills` | [TRG-05][trg], [TRG-14–15](../Catalog/05-business-rules.md#training-content) |
| **Topic** | A subject a trainer selects from a fixed list. The trainer chooses at least one topic before publishing and can list a training under several, such as *Databases* and *Security*.<br>*Avoid* *shelf*. | `Topic` | [TRG-06–07][trg], [DSC-06][dsc] |
| **Indicative price** | The trainer's optional estimate of the usual price for one participant. A new session starts with this price if available. Later changes to the estimate leave existing session prices unchanged.<br>*Avoid* an unqualified *price* for this estimate. | `IndicativePrice` | [TRG-08–10][trg], [FIN-19–20][fin] |
| **VAT rate** | The percentage of value-added tax applied to the price before tax. TrainingHub accepts the Belgian rates of 0%, 6%, 12%, and 21%. For example, €100 at 21% VAT gives a total of €121. | `IndicativePrice.VatRate`, `Price.VatRate` | [TRG-08–09][trg], [FIN-02][fin] |
| **Edit (a training)** | The owner updates the training's content. The same action can publish a draft or take a published training back to a draft; otherwise the status stays the same. Each edit replaces the topic list and removes the indicative price if the owner leaves it blank. | `Training.EditAsync`, `TrainingEdition.ApplyAsync` | [TRG-07][trg], [TRG-10–15][trg], [STA-09–10][sta] |
| **Status (of a training)** | The publication status of one catalog entry. A training can be a draft, published, or withheld. Deletion removes the entry altogether.<br>*Avoid* *state*. | `TrainingStatus` | [STA-01][sta], [STA-06][sta], [SAN-05–08][san] |
| **Draft (training)** | A training its owner keeps to themselves, never finished or taken back from the public. It needs a title alone and stays outside the quota. An active owner can edit, transfer, publish, or delete it. A session has [drafts of its own](#sessions-and-occurrences).<br>*Avoid* *unpublished* and *withdrawn* for this status. | `TrainingStatus.Draft`, `Training.CreateDraftAsync` | [TRG-14](../Catalog/05-business-rules.md#training-content), [STA-01–06][sta], [QUO-04][quo], [XFR-07][xfr], [SAN-08][san], [OWN-03][own] |
| **Published (training)** | A complete training its owner offers to the public: it has a title, a description, prerequisites, acquired skills, and at least one topic. Suspending the owner hides the training from the public catalog while leaving it published. | `TrainingStatus.Published` | [TRG-15](../Catalog/05-business-rules.md#training-content), [STA-01][sta], [DSC-02][dsc], [SAN-03][san] |
| **Withheld** | A training an administrator has barred from publication. An active owner can edit the content but cannot publish the training, take it back to a draft, transfer it, or delete it. The reason is the owner's to read: a person enrolled in one of its sessions reads that the training is withheld, and never why. | `TrainingStatus.Withheld`, `WithholdingReason` | [SAN-05–09][san], [TRG-13][trg], [OWN-03][own], [INT-04][int], [ENR-50][enr] |
| **Withholding reason** | The explanation an administrator must give in writing when withholding a training. The owner can read it in *My trainings* until the training is released. | `Training.WithholdingReason` | [SAN-05][san], [SAN-08–09][san], [STA-08][sta] |
| **Publish, take back to draft (a training)** | Publishing offers a complete draft to the public and takes a place in the owner's quota. Taking a training back to a draft, *unpublish* in the code, removes it from public view and frees that place. The owner keeps the training, its title, and its content. | `Training.PublishAsync`, `Training.Unpublish` | [STA-03–05][sta], [STA-09–10][sta], [QUO-01–03][quo] |
| **First publication** | The moment a training was first offered to the public. It never changes, even when the training goes back to a draft and is published again. A draft that was never published has none.<br>*Avoid* *creation date*, which is when its trainer started writing. | `Training.FirstPublishedOn` | [STA-04][sta], [DSC-07][dsc] |
| **Withhold, release** | An administrator can withhold a published training or a draft. Only an administrator can release it. Release always leaves a draft so the owner can decide whether to publish it. | `Training.Withhold`, `Training.Release` | [SAN-05–08][san] |
| **On offer** | A training is on offer when it is published and its trainer is active. Visitors can find it in the public catalog even if no sessions are scheduled.<br>*Avoid* *visible* as a substitute for this business condition. | `TrainingOfferQuery.IsOnOfferAsync`, `ITrainingOffer` | [DSC-02][dsc], [PUB-03–04][pub] |
| **Owner** | The trainer who currently controls a training in the catalog. A transfer changes the owner. Any sessions that continue after the transfer keep their original trainer. | `Training.TrainerId` | [OWN-02][own], [XFR-01][xfr], [USR-07][usr] |
| **Quota** | Each trainer has a quota of ten trainings. Published and withheld trainings count toward it, and drafts do not. A trainer at or above the quota cannot publish or receive a training, and can still write as many drafts as they like.<br>*Avoid* *capacity*, *limit*, or *slot* as the name of the catalog quota. | `Training.MaximumPerTrainer`, `TrainingCountsTowardTheQuotaSpecification` | [QUO-01–04][quo] |
| **Transfer** | A change of ownership between two active trainers. A published training or a draft keeps its content and status when it changes hands. | `TrainingTransferDomainService` | [XFR-01][xfr], [XFR-04][xfr], [XFR-07–08][xfr], [INT-02][int] |
| **Giver, recipient (transfer)** | The giver transfers ownership to the recipient. The recipient must have a verified account and no training with the same title. They need room under the quota even for a draft. | `TrainingTransferredDomainEvent.FormerTrainerId`, `TrainingTransferredDomainEvent.NewTrainerId` | [XFR-01][xfr], [XFR-03–07][xfr] |
| **Delete (a training)** | An owner can permanently remove only a draft. Erasing a trainer's account removes all trainings they own, including published and withheld ones.<br>*Avoid* *erase* for a training. | `Training.MarkForDeletion`, `Training.EraseWithItsTrainer` | [STA-06–07][sta], [PRF-13][prf] |
| **My trainings** | The owner's private list of all their trainings, the one changed last first. Publishing, transferring, withholding, and releasing count as changes. It includes drafts and withheld entries.<br>*Avoid* *portfolio*. | `TrainingController.GetMineAsync` | [STA-08][sta], [STA-11](../Catalog/13-acceptance-criteria.md#sta-11-draft-appearance) |
| **Public catalog** | The trainings on offer, the trainers who offer them, and their offered sessions. Anyone can browse the catalog without signing in.<br>*Avoid* *shelf*. | `CatalogController` | [DSC-01–02][dsc], [ENR-22][enr] |
| **Search index** | The information the public catalog uses to find trainings and decide which ones to show. Changes may take a moment to appear in search results. | `TrainingSearchEntry` | [DSC-02–03][dsc] |
| **Search term** | The text a visitor enters to search training titles. Search uses the first ten distinct words of at least two characters. Each must match the start of a title word. For example, *proj man* matches *Project Management*. | `CatalogSearchHttpRequest.Term`, `SearchTerms.Of` | [DSC-04–05][dsc] |
| **Topic filter** | A visitor can select several topics. Results include each training once if it matches the search term and at least one selected topic. | `CatalogSearchHttpRequest.Topics` | [DSC-06][dsc] |
| **Topic facet** | A topic and the number of trainings on offer under it that match the search term. The count ignores the selected topics. Topics with no matches disappear. | `TopicFacetDto`, `ITrainingSearchQuery.FacetsAsync` | [DSC-09][dsc] |
| **Catalog order** | The catalog lists trainings by their first publication by default, the latest first. Publishing a training again does not move it up the list. Visitors can also sort alphabetically by title. | `CatalogOrder.Newest`, `CatalogOrder.Title` | [DSC-07][dsc] |
| **Public training page** | The page where visitors can read about a training on offer, see its trainer and any indicative price, find its offered sessions and read what earlier participants thought of it. | `CatalogTrainingDetailDto`, `OfferedSessionDto`, `PublicReviewsDto` | [DSC-10][dsc], [ENR-22][enr], [ENR-125][enr] |
| **Contact message** | A visitor's inquiry to a trainer with at least one training on offer. It can name a training that trainer offers. TrainingHub hides the trainer's contact address and lets the trainer reply directly to the visitor. | `TrainerContact.AdmitAsync`, `TrainerContactedIntegrationEvent` | [CON-01–03][con] |

## 4. Scheduling

Scheduling covers when a training takes place, who teaches it, who joins it, and what happens during each occurrence.

### Sessions and occurrences

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Session** | One planned delivery of a training with one responsible trainer, with its own schedule, price, and seats. A member's enrollment covers every occurrence in that session.<br>*Avoid* *course* or *training* for a scheduled delivery. | `TrainingSession`, `TrainingSessionId` | [SES-01–03][ses], [USR-07][usr], [ENR-01][enr] |
| **Session trainer** | The trainer who owned the training when they created the session. They plan its occurrences, take attendance, and grade attendees at each occurrence. Transferring the training leaves the session with this trainer. | `TrainingSession.TrainerId` | [USR-06–07][usr], [INT-02][int], [ATT-04][att], [EVA-01][eva] |
| **Occurrence** | One scheduled part of a session. A morning class and an afternoon class on the same date can be separate occurrences, each with its own schedule and attendance sheet. Changing the schedule preserves the occurrence's identity.<br>*Avoid* *day* and *sitting* when naming an occurrence. | `TrainingOccurrence`, `TrainingOccurrenceId` | [SES-03–05][ses], [SES-09][ses], [SES-22][ses-freeze], [ATT-01][att] |
| **Class** | The everyday word for one occurrence, as the people who teach and attend it say it: “the Tuesday class”. A session of three occurrences gives three classes. The code and the rules about schedules say *occurrence*, and French screens say *séance* or *cours*.<br>*Avoid* it for the whole *session* or for the *training*. | `TrainingOccurrence` | [SES-03–05][ses] |
| **Personal calendar** | A private view of the classes a member attends or teaches, including those awaiting a date. | `IPersonalCalendarQuery`, `PersonalCalendarEntryDto` | [CAL-12][cal] |
| **Calendar file** | A copy of the personal calendar a member downloads and imports into their own calendar application. A later file corrects an earlier one. TrainingHub does not know where it was imported.<br>*Avoid* *subscription* and *synchronization*: nothing reaches the copy by itself. | `CommitmentCalendarFile`, `PersonalCalendarExportDto` | [CAL-13–18][cal] |
| **Schedule** | When one occurrence starts and ends. The trainer enters one date and two times in Brussels time. The end must be later that day or exactly at the following midnight. For example, Saturday from 21:00 to 00:00 lasts three hours. | `OccurrenceSchedule` | [SES-04][ses], [SES-06–07][ses], [SES-22][ses-freeze] |
| **Repetition** | A planning aid for adding independent occurrences to one session on consecutive eligible dates or the same weekday each week. A count of three includes the first occurrence and skips Sundays and Belgian statutory holidays. Changing one saved occurrence leaves the others unchanged. | `OccurrenceRepetition`, `BelgianCalendar` | [SES-08][ses], [SES-23–27][repetition] |
| **Status (of a session)** | The stage a session has reached. A saved session is draft, published, canceled, or completed. A draft becomes discarded only as TrainingHub removes it. | `TrainingSessionStatus` | [LIF-08–09][lif] |
| **Draft** | A session the trainer is preparing. It starts without occurrences. Each occurrence the trainer adds reserves time on their calendar. Members cannot enroll in a draft. | `TrainingSessionStatus.Draft` | [LIF-01][lif], [SES-03][ses], [CAL-03][cal] |
| **Publish (a session)** | The trainer makes a draft public. The training must be on offer. The draft needs one or more occurrences, all in the future, plus delivery details, a minimum, a price, and an enrollment period that has yet to close. | `TrainingSession.PublishAsync` | [LIF-02–04][lif], [PUB-03–04][pub], [PUB-06–09][pub] |
| **Published (session)** | A session the trainer has made available for enrollment. It can stay published before enrollment opens, after it closes, or while only existing participants can attend. | `TrainingSessionStatus.Published` | [LIF-02–04][lif], [PUB-08][pub], [INT-10][int-invariants] |
| **Offered session** | A published session anyone can see in the catalog until enrollment closes. The list includes sessions that have yet to open for enrollment and sessions with full rooms. It excludes sessions kept for existing participants. | `OfferedSessionDto` | [ENR-22][enr], [INT-10][int-invariants] |
| **Kept for its participants** | When a training is withdrawn while people hold seats, their session stays published with its original trainer and permanently closes to newcomers. Participants can still withdraw before the session begins. If unpublishing or withholding the training causes this change, confirmed participants receive an email that the session continues unless a postponed occurrence still needs a new date. The email is the same for both causes and names neither. | `TrainingSession.KeptForItsParticipants`, `TrainingSessionMaintainedIntegrationEvent` | [NOT-12][not], [INT-01–04][int], [INT-10–11][int-invariants], [MIN-08][min] |
| **Canceled (session)** | A session called off before its last occurrence ends, even if teaching has already begun. TrainingHub keeps the session and the details of its cancellation on record. | `TrainingSessionStatus.Canceled` | [LIF-06][lif], [LIF-12][lif], [CAN-01][can], [CAN-06][can] |
| **Completed** | A published session that TrainingHub closes automatically once every occurrence has an outcome. An occurrence declared *not given* counts toward completion. Individual attendance marks can still be missing. | `TrainingSessionStatus.Completed` | [LIF-13][lif], [ATT-07][att], [ATT-12][att] |
| **Discarded** | A temporary status for a draft that nobody ever joined. TrainingHub removes the draft and frees its reserved time in the same operation. | `TrainingSessionStatus.Discarded` | [LIF-07][lif], [LIF-09][lif] |
| **Ended** | A session’s lifecycle has ended after cancellation, completion, or the removal of a discarded draft. The last scheduled end alone only means the session is *over*. | `TrainingSessionStatus` | [LIF-07][lif], [LIF-12–14][lif] |
| **Final** | A canceled or completed session. Its schedule, terms, and seats can no longer change. Attendance corrections have their own deadlines. | `TrainingSession.IsFinal`, `TrainingSession.EnsureNotFinal` | [LIF-12–14][lif], [ATT-13][att], [ATT-26][att] |
| **Take back to draft** | The trainer returns a published session to preparation before it begins and before anyone has ever enrolled. Calendar commitments stay in place. Even a withdrawn enrollment prevents this change, and so does a colleague who may still answer, who teaches an occurrence, or who lost or gave up one that is now in nobody's calendar (SES-35). | `TrainingSession.Unpublish` | [LIF-05][lif], [SES-15–16][ses-freeze] |
| **Plan an occurrence** | Before the first enrollment, the trainer adds a future occurrence to a draft or published session and reserves that time on their calendar.<br>*Avoid* *schedule* as a competing name for this action. | `TrainingSessionPlanningDomainService.PlanOccurrence` | [SES-10–11][ses], [CAL-03–04][cal] |
| **Move an occurrence** | Before the first enrollment, the trainer edits an occurrence's schedule. In a published session the occurrence must not have begun. The calendar reservation moves with it. This edit leaves no entry in the reschedule history. After a colleague was asked in vain, it gives the occurrence back to its trainer (SES-35).<br>*Avoid* *reschedule* for an ordinary edit. | `TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule` | [RES-12][res], [SES-16][ses-freeze] |
| **Remove an occurrence** | Before the first enrollment, the trainer takes an occurrence out of the session and frees its reserved time. A published session must keep at least one occurrence, and each one that has begun. | `TrainingSessionPlanningDomainService.RemoveOccurrence` | [RES-13][res], [CAL-04][cal] |
| **Reschedule** | A recorded change to the schedule of one occurrence in a published session, even before anyone enrolls. The new start must be in the future. The occurrence keeps its duration, seats, and attendance records. Confirmed participants receive both schedules and the reason.<br>*Avoid* *move* alone when a formal reschedule is meant. | `OccurrenceReschedule`, `RescheduleReason` | [RES-01–08][res], [RES-11][res], [ATT-20][att], [NOT-05][not] |
| **Planned reschedule** | A change the trainer decides on in advance. The trainer must record it at least 48 hours before the start on the schedule they are replacing. | `RescheduleReason.Planned`, `TrainingSession.PlannedRescheduleNotice` | [RES-02][res], [RES-15][res] |
| **Unforeseen reschedule** | An unexpected event forces the trainer to change the schedule. No minimum notice period applies. The trainer can still reschedule an occurrence under way until just before its scheduled end. | `RescheduleReason.Unforeseen` | [RES-03–04][res], [RES-15][res] |
| **Notice period** | How far in advance someone must act. A planned reschedule requires 48 hours before the current scheduled start. A seat change requires 48 hours before the first start. | `TrainingSession.PlannedRescheduleNotice`, `TrainingSession.SeatChangeNotice` | [RES-02–03][res], [ENR-26][enr] |
| **Reschedule history** | The trainer's record of changes to one occurrence, oldest first. Each entry gives the previous and new schedules, the reason, who recorded the change, when, and any private note. | `TrainingOccurrence.Reschedules`, `OccurrenceReschedule` | [SES-05][ses], [RES-08–09][res], [RES-14][res] |
| **Occurrence held elsewhere** | An occurrence moved to another place because its room was lost. Its schedule, the session's own place and the other occurrences stay as they are. The organizers alone read the reason and the former places.<br>*Avoid* *reschedule*, which changes a time. | `OccurrenceVenue`, `VenueChange`, `VenueChangeReason` | [SES-29][ses], [ENR-63][enr], [NOT-30][not] |
| **First start** | The time that determines whether an occurrence has begun. It follows the schedule until the occurrence begins. Rescheduling it then preserves that start, so participants still cannot withdraw from the session or change seats for that occurrence. | `TrainingOccurrence.FirstStart` | [ENR-11][enr], [ENR-26][enr], [ATT-23][att] |
| **Scheduled start** | The start time on the current schedule. If the trainer reschedules an occurrence under way, they must wait until the new scheduled start to resume taking attendance. | `OccurrenceSchedule.StartsAt` | [SES-04–05][ses], [ATT-08][att], [ATT-20][att] |
| **Freeze** | The first enrollment fixes the price, delivery mode, place, enrollment period, and minimum, even if everyone later withdraws. The trainer can still reschedule existing occurrences, adjust room capacity within its limits, and update remote access. | `TrainingSession.HasEverHadAnEnrollment` | [SES-15–20][ses-freeze], [FIN-18][fin] |

### Delivery, place and seats

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Delivery** | The arrangements the trainer makes for every occurrence of a session. They include a place and room capacity, a remote room, or both. | `DeliveryConfiguration` | [DEL-01–04][del] |
| **Delivery mode** | The attendance options the trainer offers for the whole session. The mode can be onsite, remote, or hybrid. | `DeliveryMode` | [DEL-01–04][del] |
| **Onsite** | Participants meet in person. An onsite session requires a place and a room capacity. Each onsite seat counts toward that limit. | `DeliveryMode.Onsite`, `DeliveryChoice.Onsite` | [DEL-02][del], [DEL-05–06][del] |
| **Remote** | Participants join online. A remote session requires a remote room. In a hybrid session, remote seats take up no space in the physical room. | `DeliveryMode.Remote`, `DeliveryChoice.Remote` | [DEL-03][del], [DEL-05–06][del] |
| **Hybrid** | The trainer offers the same occurrences in person and online. Participants can still choose remote seats when the physical room is full. | `DeliveryMode.Hybrid` | [DEL-04–05][del], [ENR-06][enr] |
| **Place** | Where participants meet in person. A place includes a postal address and may include a venue name and access instructions.<br>*Avoid* *location* and *venue* as competing labels for the whole place. | `TrainingLocation` | [DEL-02][del], [DEL-16][del] |
| **Postal address** | The street, postal code, and city of the place. The public offer shows the city. Members with an active enrollment and at least one onsite seat see the full address. | `PostalAddress` | [DEL-11][del], [DEL-16][del], [ENR-22][enr] |
| **Venue name** | An optional name for the building, training center, or room. It can appear alongside the city in the public offer. | `VenueName` | [DEL-16][del], [ENR-22][enr] |
| **Room** | The physical space where onsite participants meet. Only onsite seats count toward its capacity. A room code identifies a managed room independently of its postal address. | `RoomCode` | [DEL-05][del], [SES-28][ses] |
| **Room closure** | The days during which one or more managed rooms cannot be booked, recorded by the administration. The classes already booked there stay until somebody moves or cancels them.<br>*Avoid* *cancellation*, which ends a class, and *closing* alone, which is said of an enrollment and of a sheet. | `RoomClosure`, `ClosurePeriod` | [SES-30–34][ses], [NOT-51][not] |
| **Remote room** | The online meeting space for a remote or hybrid session. Participants join through an HTTPS link. The room has no seat limit. | `RemoteAccess` | [DEL-03][del], [DEL-05][del], [DEL-10][del] |
| **Remote access** | The meeting link and any instructions for joining online. If the trainer changes either, TrainingHub emails the updated details to active participants who hold a remote seat for at least one occurrence. | `RemoteAccess`, `RemoteAccessChangedDomainEvent` | [DEL-10–12][del], [SES-20][ses-freeze], [NOT-19][not] |
| **Access instructions** | Optional directions for entering the physical or remote room, such as a floor number or a meeting passcode. Participants see the instructions for the seats they hold while their enrollment is active. | `AccessInstructions` | [DEL-11][del], [DEL-13][del], [DEL-16][del] |
| **Capacity** | The maximum number of onsite participants the room can hold at one occurrence. A trainer cannot lower it below the highest number of onsite seats taken for any occurrence, guests included.<br>*Avoid* *capacity* for a trainer's catalog quota. | `Capacity` | [DEL-05][del], [DEL-08][del], [SES-19][ses-freeze] |
| **Seat** | A participant's reservation for the whole session. It gives them a place at every occurrence, onsite or remotely. | — | [ENR-01][enr], [DEL-06][del] |
| **Seat kind** | The way one participant plans to attend. Each seat is either onsite or remote, even in a hybrid session.<br>*Avoid* *delivery choice* outside the code. | `DeliveryChoice` | [DEL-05–06][del], [ENR-13][enr] |
| **Initial seat** | The seat kind a member chooses for all occurrences when enrolling. The enrollment keeps this choice even if the participant later switches seats for an occurrence. | `Enrollment.Seat` | [ENR-05][enr], [ENR-15][enr], [ENR-30][enr] |
| **Held seat** | The seat that applies to one occurrence. It follows the participant's latest change for that occurrence, or their initial seat if they made no change. | `OccurrenceSeatChange.SeatOn` | [ENR-13][enr], [ENR-30][enr], [ENR-32][enr] |
| **Counted seats** | The session counts participants by their initial seat kind. Each occurrence counts the seats held for it, those of guests and those held for a make-up proposal included. Canceling the session preserves both counts.<br>*Avoid* *held seats* for this count. | `SeatOccupancy`, `OccurrenceOccupancy` | [DEL-06][del], [ENR-16][enr], [ENR-21][enr], [ENR-100][enr] |
| **Seats left** | How many more participants can enroll onsite for the whole session. In a room of eight, five onsite reservations on Monday and seven on Tuesday leave one seat for the session. The training's page shows no number before enrollment opens. | `OfferedSessionDto.OnsiteSeatsLeft` | [ENR-06][enr], [ENR-22][enr], [ENR-27][enr] |

### Price, period and minimum

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Price** | The cost in euros of one seat for the whole session, the same onsite and remotely. A session needs a price before publication. The first enrollment freezes it. Zero means the session is free. | `Price` | [FIN-01–02][fin], [FIN-17–18][fin] |
| **Price excluding VAT** | The amount before tax. The trainer can enter any amount from €0 to €100,000 in whole cents. | `Price.AmountExcludingVat` | [FIN-02][fin] |
| **Price including VAT** | The total cost for one participant. TrainingHub rounds VAT to the nearest cent before adding it. At 6% VAT, a price of €10.10 comes to €10.71. | `Price.Vat`, `Price.AmountIncludingVat` | [FIN-01–02][fin] |
| **Starting price** | The training's indicative price, copied once when the trainer creates a draft. If the suggestion is missing or invalid, the draft starts without a price. Later catalog edits leave the session price unchanged. | `StartingPriceFactory` | [FIN-19][fin], [TRG-10][trg] |
| **Agreed price** | The session price a member accepts at enrollment. The enrollment keeps that amount through seat changes, withdrawal, and cancellation. | `Enrollment.AgreedPrice` | [ENR-15][enr], [FIN-05–06][fin] |
| **Enrollment period** | The time a trainer sets for accepting new enrollments. It includes the opening instant and excludes the close. For a published session, it must end by the start of the first occurrence. | `EnrollmentPeriod` | [PUB-06][pub], [PUB-08–09][pub], [ENR-04][enr] |
| **Opening** | The first instant of the enrollment period, when a session opens to everybody. If the trainer publishes after opening and before close, members can enroll as soon as the session is published. Before it, only a member with a waiting list priority can take the seat held for them. | `EnrollmentPeriod.OpensAt` | [PUB-08–09][pub], [ENR-04][enr] |
| **Close** | The instant the session stops accepting new enrollments. Releasing a seat at or after close neither reopens enrollment nor changes the count used to check the minimum. | `EnrollmentPeriod.ClosesAt` | [ENR-12][enr], [MIN-03][min], [MIN-07][min] |
| **Minimum** | The fewest participants the trainer requires at enrollment close. Each person counts once, regardless of seat kind. The minimum must be at least one and, for onsite sessions only, cannot exceed room capacity or be set above that of an occurrence held elsewhere. There, until settlement, the places of guests must leave it within reach on every date. | `MinimumParticipants` | [MIN-01–02][min], [DEL-06][del], [DEL-09][del], [ENR-101][enr] |
| **Settlement** | The one-time check of whether the session met its minimum at close. A participant who withdraws at the exact closing instant still counts. TrainingHub records the decision even when it checks later.<br>*Avoid* *settle* alone when the type of check is unclear. | `TrainingSession.SettleEnrollment`, `TrainingSession.EnrollmentSettled` | [MIN-03–07][min], [MIN-12][min] |
| **Below minimum** | The cause of an automatic cancellation when too few participants held seats at close. TrainingHub can cancel for this reason only if the session has yet to begin when it checks. | `CancellationCause.BelowMinimum` | [MIN-05][min], [MIN-12–13][min] |
| **Confirmed session** | A session that met its minimum at close and stays published. A member can have a confirmed enrollment before the session reaches its minimum. | — | [MIN-06][min], [LIF-11][lif], [ENR-15][enr] |

### The trainer's calendar

On Monday, the same trainer teaches *Domain-Driven Design* to Team A from 9 a.m. to noon and *Clean Architecture* to Team B from 1 to 4 p.m. These are two occurrences of two different sessions. They share a trainer and a date. Each has its own participants and attendance sheet.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Calendar** | Each trainer has one calendar for all their sessions and trainings. It prevents double booking. When an occurrence changes time, its calendar commitment changes with it. | `TrainerCalendar` | [CAL-01–04][cal] |
| **Commitment** | The time a trainer reserves for one occurrence of a specific session, even in a draft. Each occurrence can have only one commitment on the calendar.<br>*Avoid* *slot* or *hours* for the commitment itself. | `CalendarCommitment` | [CAL-03][cal], [CAL-07][cal] |
| **Commitment conflict** | Time shared by two appointments for the same member, whether attending or teaching. Adjacent classes share no time. | `MemberCommitments.Check`, `TrainingSessionErrorCodes.CommitmentConflict` | [USR-17][usr], [CAL-12][cal] |
| **Calendar conflict** | A proposed occurrence overlaps another commitment on the same trainer's calendar. In the example above, starting the second class at 11 a.m. would conflict with the morning class. Starting at noon passes the current overlap check. The travel rule also checks whether the trainer must change locations. | `OccurrenceSchedule.Overlaps`, `TrainerCalendar.Reserve` | [CAL-02][cal], [SES-09][ses] |
| **Participant travel warning** | A private reminder when fewer than 60 minutes separate two appointments at different physical addresses. The participant can accept the trip or keep the original plans. | `MemberAppointment`, `MemberCommitments.CheckAttendance` | [ENR-60][enr], [NOT-35][not] |
| **Travel time** | The 60 minutes a trainer needs to move between teaching locations. | `TrainerCalendar.TravelTime` | [CAL-08][cal] |
| **Unavailability** | A period the trainer blocks against new bookings. An existing occurrence in that period stays on the calendar and needs to be rescheduled. Medical evidence stays with reception. | `Unavailability`, `UnavailabilityId` | [CAL-09–11][cal] |
| **Free the trainer** | Canceling or discarding a session frees the time reserved for all its occurrences. Removing one occurrence frees only its time. Taking a session back to draft keeps every commitment.<br>*Avoid* *release* alone when the trainer's time is meant. | `TrainerCalendar.ReleaseSession` | [CAL-04][cal], [LIF-05–07][lif] |

### Enrollment

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Enrollment** | A record of one member joining a whole session at an agreed price. A member can have only one confirmed enrollment per session. Enrolling again after withdrawal creates a new record.<br>*Avoid* *registration* and *booking* for joining a session. | `Enrollment`, `EnrollmentId` | [ENR-01–03][enr], [ENR-14–15][enr] |
| **Enrollment transfer** | A participant gives up one group only when they secure a seat in another open group of the same training at their agreed price. A transfer links the two enrollments. Each keeps its own history. The transfer refunds nothing, and one made after the refund deadline loses the refund of a later withdrawal. | `EnrollmentTransferId`, `Enrollment.RefundLostByTransfer` | [ENR-62][enr], [FIN-28][fin] |
| **Agreed title** | The title a training carried when a member took their seat. The enrollment keeps it when the training is renamed, transferred, unpublished or deleted, and when the enrollment itself ends. Only the participant reads it, beside the training's present title. An enrollment taken before titles were kept has none.<br>*Avoid* *title* alone for it: a training's title is the Catalog's present one. | `Enrollment.AgreedTitle`, `AgreedTitle` | [ENR-49–50][enr] |
| **Prerequisites declaration** | A participant's own statement, made before taking a seat, that they meet the prerequisites their training states. The enrollment keeps the text they confirmed and when. It proves no competence, and nobody verifies it.<br>*Avoid* *verified* or *validated* for it. | `PrerequisitesDeclaration`, `StatedPrerequisites.Confirm` | [ENR-90–94][enr] |
| **Participant** | A member enrolled in a particular session, identified by their account. A trainer can participate only in another trainer's session. | `Enrollment.Participant` | [USR-03][usr], [USR-09][usr], [ENR-17][enr] |
| **Enroll** | A member with a verified email address joins a published session while enrollment is open. They choose a seat kind available for every occurrence. | `EnrollmentDomainService.EnrollAsync` | [ENR-04–06][enr], [ENR-18][enr] |
| **Status (of an enrollment)** | An enrollment starts as confirmed. Withdrawal, voluntary departure, cancellation and refusal are final. Only administration can reverse an exclusion made in error. | `EnrollmentStatus` | [ENR-14–15][enr] |
| **Voluntary departure** | A participant permanently leaves after teaching begins. The decision takes effect immediately, even during a class. It carries no conduct judgment. | `EnrollmentStatus.Left`, `Enrollment.LeftAt` | [ENR-58][enr] |
| **Declined occurrence** | A moved occurrence whose seat a participant gave back before its new start, keeping the enrollment and the other occurrences. It is final, and it is no absence.<br>*Avoid* *withdrawal*, which ends the enrollment. | `DeclinedOccurrence`, `EnrollmentDomainService` | [ENR-64–66][enr], [FIN-22][fin] |
| **Participation break** | The classes in a row a participant misses with their trainer’s approval, keeping every seat and naming the class they come back for. Those classes are *on break*: neither present nor absent. The participant may return early.<br>*Avoid* *break* alone where the hours of one class are meant, *absence* and *departure*. | `ParticipationBreak`, `EnrollmentDomainService` | [ENR-67–73][enr], [ATT-33][att] |
| **Accommodation request** | The practical needs a participant agrees to share with the organizers of one session in order to attend, and the consent that covers them. It is deleted when it is withdrawn or when the enrollment or the session ends.<br>*Avoid* *medical request* and *disability*: it never says why. | `AccommodationRequest`, `Enrollment` | [ENR-85–89][enr] |
| **Accommodation need** | One thing to arrange, out of five: step-free access, adapted seating, captions or written support, large print, extra breaks during a class. | `AccommodationNeed` | [ENR-85][enr] |
| **Accommodation consent** | The participant's explicit agreement to share the needs they chose, and its instant. Another choice takes another consent. | `AccommodationConsent` | [ENR-85][enr] |
| **Make-up class** | One class a participant follows in another session of the same training, for one they are marked absent from. They must have reported that absence before the class began. The absence stays recorded.<br>*Avoid* *replacement*, which is a colleague teaching, and *transfer*, which changes session for good. | `MakeUp`, `EnrollmentDomainService` | [ENR-74–84][enr], [ENR-100–104][enr], [ATT-35][att] |
| **Guest** | A participant who comes to one class of a session they are not enrolled in, to make up another. Their place counts from the proposal on.<br>*Avoid* *participant of the session*: a guest counts in the room of that class and nowhere else. | `AttendanceEntry.IsGuest`, `HostClass`, `OccurrenceOccupancy.OnsiteGuests` | [ENR-78][enr], [ENR-100][enr], [ATT-34][att] |
| **Host session** | The session whose class receives a guest. Its trainer designates that class. | `HostClass.TrainingSessionId` | [ENR-76][enr] |
| **Missed class** | The class a participant is marked absent from and asks to make up. It belongs to the session they are enrolled in. | `MakeUp.MissedOccurrenceId` | [ENR-74][enr] |
| **Make-up request** | The participant asks to make up a missed class. They may name the class they would like or leave the choice to the trainer. A request holds no place, and taking it back before any proposal costs nothing. | `MakeUpStatus.Requested` | [ENR-74–75][enr], [ENR-103][enr] |
| **Make-up proposal** | The trainer of the host session names one of its classes as equivalent to the missed one. It holds one place in that class for three days, never past its start, while the participant answers. They have one place in a class at most. A missed class gives three at most: one refused or left unanswered counts, and so does a class confirmed and then given up or missed. Nothing counts while the class has no date or no trainer, nor when the answer refused is to a date the trainer moved it to.<br>*Avoid* *seat offer*, which holds a seat at every occurrence for a waiting member. | `MakeUpStatus.Proposed`, `SpentProposals` | [ENR-76–77][enr], [ENR-100–104][enr] |
| **Confirmed (enrollment)** | The member secures a seat immediately, without payment or trainer approval. The enrollment stays confirmed after completion regardless of attendance.<br>*Avoid* *verified* for an enrollment. | `EnrollmentStatus.Confirmed` | [FIN-03][fin], [ENR-15][enr], [ATT-01][att] |
| **Active enrollment** | A confirmed enrollment in a published session before its last scheduled end. It stays active between occurrences and becomes inactive at that end, even if completion comes later. A former slot is no scheduled end. | `EnrollmentStatus.IsActiveAt`, `TrainingSession.LastScheduledEnd` | [ENR-42][enr], [ENR-52][enr], [DEL-13][del] |
| **Awaiting new dates** | A confirmed enrollment in a published session with nothing left scheduled while an occurrence awaits a new date. The seat is held, no joining details are shown, and the participant can still withdraw if no occurrence has begun. A new date makes the enrollment active again. My enrollments says “New dates pending”.<br>*Avoid* *over* and *inactive* for this state. | `EnrollmentStatus.AwaitsNewDatesAt` | [ENR-52–54][enr] |
| **Participation** | Whether a member attended each occurrence, as shown by their mark and the occurrence outcome. A missing mark leaves attendance unknown. An occurrence declared *not given* never counts as an absence. | `AttendanceMark`, `OccurrenceOutcome` | [ENR-43][enr], [ATT-01–03][att] |
| **Attendance statement** | A dated record of the classes a participant attended, including late arrivals. Its revision identifies the evidence used. Only verified minutes appear. The statement makes no claim about achievement. | `AttendanceStatementDto` | [ENR-51][enr] |
| **Participation summary** | The current counts for one enrollment. Unknown means the retained evidence cannot establish a mark. | `ParticipationSummaryDto` | [ENR-57][enr] |
| **Withdraw** | A participant chooses to leave the whole session before its first occurrence starts. They give back the seat held for each occurrence, and are owed a full refund when they do so by the refund deadline. Rescheduling after the start cannot reopen withdrawal.<br>*Avoid* *cancel* for a participant's own decision to leave. | `EnrollmentDomainService.Withdraw` | [ENR-07][enr], [ENR-10–11][enr], [ENR-23][enr], [FIN-14][fin], [FIN-26–29][fin] |
| **Withdrawn** | An enrollment that ended when the participant withdrew or account erasure released their seat before the session began. A later session cancellation leaves this status unchanged. | `EnrollmentStatus.Withdrawn` | [ENR-07][enr], [ENR-20–21][enr] |
| **Canceled (enrollment)** | A confirmed enrollment that ended at the instant the session was canceled. The seat stays counted for the historical roster, and the participant loses access to joining details. | `EnrollmentStatus.Canceled` | [ENR-21][enr], [ENR-24][enr], [DEL-13][del] |
| **Seat change** | A participant switches between onsite and remote attendance for one occurrence of a hybrid session. Switching to onsite requires a free seat in the room for that occurrence. The agreed price and seats for other occurrences stay the same. | `OccurrenceSeatChange` | [ENR-13][enr], [ENR-26–31][enr] |
| **Enrollment history** | The record of who enrolled and what happened to each enrollment. Entries disappear from operational views 24 months after withdrawal, refusal, exclusion, cancellation or, for a confirmed enrollment, the latest occurrence end on record, a former slot included. The nightly review counts retained enrollments without identifying people. TrainingHub keeps each enrollment and its agreed price, and unlinks it from its participant 31 days after it leaves those views. | `EnrollmentVisibility.VisibleEnrollments`, `ParticipantRetention.EnrollmentMonths` | [ENR-14–15][enr], [RET-01][ret], [RET-05][ret] |
| **Roster** | The session trainer's list of confirmed participants and the seats they hold. After cancellation it shows who held a seat at that instant. It omits anyone who withdrew earlier. | `SessionParticipantDto` | [ENR-24][enr], [ENR-32][enr], [RET-01][ret] |
| **My enrollments** | The member's view of their confirmed, withdrawn, and canceled enrollments, newest first. Each entry shows the agreed title, with the training's present title when it differs, the agreed price and the seat for each occurrence. An occurrence that awaits a new date reads as its former slot. Opening an entry shows each missed class with its make-up. | `EnrollmentDto` | [ENR-14][enr], [ENR-23][enr], [ENR-34][enr], [ENR-50][enr], [ENR-52][enr], [ENR-81][enr], [RET-01][ret] |
| **Session access** | The joining details a member with an active enrollment can see for the seats they hold on the occurrences that still have a date. A participant attending onsite on Monday and remotely on Tuesday can see both the venue directions and the meeting link. If Tuesday is postponed without a date, they see the venue directions alone. A guest sees the details of the class they booked alone (ENR-81). | `SessionAccess` | [DEL-11][del], [DEL-13][del], [ENR-32][enr], [ENR-52][enr] |
| **Confirmation email** | A message confirming the seat a member took, changed, or gave back. TrainingHub sends no confirmation for seats released through account erasure. | `NotificationComposer.EnrollmentConfirmed`, `NotificationComposer.WithdrawalConfirmed`, `NotificationComposer.SeatChangeConfirmed` | [NOT-16–17][not], [NOT-25][not] |
| **Waiting list** | The order in which eligible members asked for an onsite seat in a full room. Each session has its own list. Waiting gives the member no seat and leaves the participant count unchanged. A member who never gets a seat keeps a priority for the next sessions of the training. | `TrainingSession.WaitingEntries` | [WAI-01–08][wai] |
| **Waiting list priority** | The right of a member still waiting for a training to be offered an onsite seat in a new session during the ten days before it opens to everybody, in the order of the requests. It lasts until twelve months after the start of the session they asked for. It ends sooner when they enroll, leave the list, decline an onsite seat of the training or let its deadline pass. Without at least twenty-four hours to answer before the opening, no seat is offered and the priority stays. | `IWaitingEntryQuery.GetPriorityAsync` | [WAI-12–14][wai], [WAI-16][wai] |
| **Late admission** | A member accepts the session owner’s private invitation after enrollment closes but before teaching starts. An onsite place goes to waiting members first. Consent covers the displayed dates, place, seat and price. | `TrainingSession.InviteAfterClose`, `LateApproval` | [ENR-61][enr] |
| **Seat offer** | A temporary offer of a seat on every occurrence to one member. An onsite offer reserves room capacity. While enrollment is open, it goes to the next waiting member and ends after three days or at the close, whichever comes first. Before the opening, it goes to a member with a priority: the first members served have seven days, never past the opening, and those served after them have until the opening. A late invitation ends after 24 hours or at the first start, whichever comes first. Accepting in time creates an enrollment. Declining an onsite offer, or not answering it, ends all the member's requests for the training, unless enrollment closes first. An offer already made in another session stays until its own answer or deadline. | `WaitingEntry.ExpiresAt` | [WAI-01–08][wai], [WAI-13][wai], [WAI-15–16][wai], [ENR-61][enr] |
| **Invitation** | The private email telling a member that a seat offer is available and when it expires. The member still needs to accept. When the seat is held before the opening, it also gives the opening and says that declining or not answering ends all the member's requests for the training. Once enrollment is open, it says that declining or three days of silence end all the member's requests for the training, unless enrollment closes first. After the close, an onsite invitation says that declining or silence ends the invitation and, for a member who was waiting for the training, all their requests for it. | `SeatOfferedIntegrationEvent` | [WAI-10–11][wai], [WAI-16][wai], [ENR-61][enr] |
| **Reconfirmation** | An optional reply from a confirmed participant during the week before the first class. It concerns the current first class schedule. Silence leaves the seat occupied and the minimum unchanged. | `FirstScheduleId`, `EnrollmentReconfirmationDueIntegrationEvent` | [ENR-59][enr], [NOT-34][not] |
| **Reminder** | An email due 24 hours before each occurrence. It gives the start time and joining details for the participant's seat on that occurrence. For a seat taken less than 24 hours before the start, the confirmation email serves as the reminder. A later reschedule triggers a reminder for the new start. A guest receives one for the class they make up (NOT-43). | `TrainingOccurrenceReminderDueIntegrationEvent` | [NOT-20–23][not] |

### Cancellation and withdrawal

A participant can withdraw from a session. A trainer can cancel a session. Scheduling also uses *withdrawal* when a training or trainer becomes unavailable.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Refusal** | Before the first occurrence starts, the session trainer ends a confirmed enrollment and records a conduct motive. The participant cannot rejoin that session and is entitled to a refund of the full agreed price. | `EnrollmentStatus.Refused`, `Enrollment.RefusalRefundDue` | [ENR-35–37][enr], [FIN-23][fin] |
| **Reprimand** | A justified warning for a minor or serious incident. Three minor warnings, two serious warnings or one of each meet the threshold. Reaching the threshold permits an explicit decision. | `Reprimand`, `ReprimandSeverity` | [ENR-45][enr] |
| **Exclusion** | From the first start until the session ends, the principal, an assigned replacement or administration can end a participant's enrollment immediately. The session continues for everyone else. | `EnrollmentStatus.Excluded`, `ExclusionMotive`, `CorrectedExclusion` | [ENR-44][enr], [FIN-24][fin] |
| **Exclusion document** | States when the session began and when the exclusion was decided, never an end of the session. Staff record the individual handover and the response. A timely signature permits payment of an established amount. | `ExclusionDocument` | [ENR-47, ENR-105](../functional/scheduling-rules.md) |
| **Consumed hours** | Hours of instruction delivered before exclusion, including any the participant missed. Breaks and gaps between occurrences do not count. | `EnrollmentStatus.RefundDueOnExclusion` | [FIN-13][fin], [FIN-24][fin] |
| **Full refund due** | The entire agreed price including VAT owed after a refusal, after a withdrawal made by the refund deadline or when no teaching was delivered. Zero means the session was free. | `EnrollmentStatus.RefundDue`, `Enrollment.RefusalRefundDue`, `Enrollment.WithdrawalRefundDue` | [FIN-07][fin], [FIN-10–12][fin], [FIN-23][fin], [FIN-26][fin] |
| **Refund deadline** | The last instant at which a withdrawal gives a full refund: seven times 24 hours before the first occurrence that has a date. None can be counted while every occurrence awaits a new date, and a withdrawal is then refunded unless a late transfer lost the refund. | `Enrollment.RefundDeadlineOf`, `Enrollment.IsBeforeRefundDeadline` | [FIN-27–28][fin] |
| **Prorated refund** | The share of the agreed price including VAT owed for teaching left undelivered at cancellation or completion. One third of €100 gives €33.34. The exclusion policy considers the time remaining at exclusion. | `RefundEntitlement.AmountDue` | [FIN-07–09][fin], [FIN-12–13][fin], [FIN-16][fin], [FIN-24][fin] |
| **Lost teaching** | The occurrences one participant was promised and no longer has: canceled since they enrolled, or declined after a move. Each counts once as undelivered to them. | `LostTeaching` | [FIN-22][fin], [FIN-25][fin] |
| **Pending refund** | Scheduling cannot establish an amount yet, for example when a started occurrence has no outcome or an interruption has no attested duration. A free session never has one: nothing is owed for it. | `RefundEntitlement.IsPending` | [FIN-11–12][fin] |
| **Teaching time** | The minutes of instruction given, excluding breaks. A trainer declares them after interruption. An administrator may correct that declaration or a disputed presumption without replacing the outcome. | `TeachingRecord`, `OccurrenceOutcome.TaughtMinutes` | [FIN-12][fin], ATT-11, ATT-23 |
| **Cancel (a session)** | The session trainer or TrainingHub calls off a published session before its last occurrence ends. Confirmed enrollments end, previous withdrawals stand, and the trainer's time becomes available.<br>*Avoid* *discard* or *delete* for a published session. | `TrainingSessionPlanningDomainService.Cancel`, `SessionCancellation` | [LIF-06][lif], [CAN-01–03][can], [ENR-21][enr] |
| **Cancel (an occurrence)** | The responsible trainer or the administration calls off one occurrence for good while the session goes on. Another one must have been given or be still to come.<br>*Avoid* *postpone*, which keeps the occurrence and awaits a date. | `CanceledOccurrence`, `TrainingSession.CanceledOccurrences` | [CAN-07–09][can], [FIN-25][fin], [NOT-36][not] |
| **Automatic cancellation** | TrainingHub can call off a session when a training or trainer is withdrawn. It also cancels a session below its minimum at enrollment close if the session has yet to start when the check runs. | `SessionCancellation.ByTheSystem`, `CancellationCause.BelowMinimum` | [CAN-03][can], [MIN-05][min], [MIN-12][min] |
| **Postponement without a date** | A decision that an occurrence cannot take place at the scheduled time while the new date is still unknown. The trainer or an administrator can confirm this decision early. A pending replacement proposal stays private. If nobody accepts by the scheduled start, the decision is due then. Confirmed participants are told to skip the trip or connection. | `TrainingOccurrencePostponedIntegrationEvent` | [NOT-27][not], [NOT-31][not] |
| **Pending-date follow-up** | One reminder to the responsible trainer fourteen days after a postponement without a date, then one alert to the administration seven days later. A date or a cancellation ends it. | `NewDateReminderDueIntegrationEvent`, `NewDateEscalationDueIntegrationEvent` | [NOT-38][not] |
| **Former slot** | The schedule a postponed occurrence keeps for reference until a new date is set. It is no appointment: it keeps no enrollment active, ends none, gives no way in and is announced to nobody as a date. The offer, the waiting list and My enrollments say “Was planned for …”.<br>*Avoid* *date* and *scheduled* for a former slot. | `TrainingOccurrence.AwaitsNewDate` | [ENR-52][enr], [ENR-55][enr] |
| **Simulated SMS** | A text message kept in memory during delivery of a dated move, a canceled occurrence or a postponement without a date. No text reaches a phone. | `ISmsSender`, `SimulatedSmsSender` | [NOT-32][not] |
| **Thank-you email** | A message sent to confirmed participants at administrative completion, even if every occurrence was declared not given. It makes no claim about who attended or what was delivered. Participants who attended also find the invitation to the feedback survey in it. | `NotificationComposer.SessionCompleted` | [NOT-29][not], [ATT-12][att] |
| **Feedback survey** | The invitation to rate the trainer and the training of a completed session, open for 14 days to the participants who attended a class.<br>*Avoid* *evaluation*, which is a trainer's assessment of a participant. | `FeedbackSurvey` | [ENR-95][enr], [NOT-49–50][not] |
| **Survey reminder** | The one email sent the day before a feedback survey closes to the participants it invites who have not answered. | `FeedbackReminderDueIntegrationEvent` | [NOT-56][not] |
| **Answer (to a survey)** | What one participant thinks of the trainer and of the training: from 1 to 5 stars for each, and a comment on each if they wish. It counts as soon as it is written. Its author changes it until the survey closes and deletes it at any time.<br>*Avoid* *anonymous*: the platform keeps the author and shows them to nobody. | `FeedbackAnswer`, `SubjectReview` | [ENR-96][enr], [ENR-109–112][enr] |
| **Author (of an answer)** | The member who gave an answer. No screen, notice or event names them, except the member ID that an author search answers. A trainer can still guess in a small group. | `FeedbackAnswer.Author` | [ENR-111][enr], [ENR-113–114][enr] |
| **Average (of a survey)** | The mean stars of the trainer or of the training, to one decimal, that the session's trainer and the administration read from the first answer on. No answer yet is never 0.<br>*Avoid* *session average*, which is the mean of a participant's grades. | `FeedbackAverages` | [ENR-98][enr] |
| **Report (of a comment)** | What anybody says to the administration of a comment they find insulting or discriminatory. The comment stays readable until an administrator keeps it or removes its answer.<br>*Avoid* *complaint*: a low rating is no reason to report. | `CommentReport`, `ReportGround` | [ENR-115–117][enr] |
| **Removed answer** | An answer the administration took away for one of its comments, both ratings and both comments together. The administration alone still reads it.<br>*Avoid* *deleted answer*, which its own author took back and which nobody reads any more. | `RemovedAnswer` | [ENR-117][enr], [ENR-119–120][enr] |
| **Warning** | What a removed answer costs its author, who is told by email. It lasts 90 days. A removal during a suspension gives none.<br>*Avoid* *reprimand*, which a trainer gives a participant for their conduct. | `Warning` | [ENR-117–118][enr], [NOT-57][not] |
| **Active warning** | A warning that has not reached its end. Three of them suspend the right to answer. | `FeedbackRight.ActiveWarnings` | [ENR-118][enr], [ENR-129][enr] |
| **Right to answer** | What lets a member answer surveys, with stars and with comments alike. It can be suspended, never ended.<br>*Avoid* *right to comment*: the stars follow the same rule. | `FeedbackRight` | [ENR-118][enr], [ENR-129][enr] |
| **Feedback suspension** | The 90 days without the right to answer that the third active warning starts. The member still reads and deletes their earlier answers, and the right comes back by itself.<br>*Avoid* *suspended* alone, which is said of a trainer under a sanction. | `FeedbackRight.SuspendedUntil` | [ENR-118][enr], [NOT-49][not], [NOT-56–57][not] |
| **Author search** | An administrator's recorded look at who wrote a removed comment: who asked, when and why. It answers a member ID to that administrator alone. | `AuthorSearch` | [ENR-121][enr] |
| **Public reviews** | What anybody reads on the public page of a training or of a trainer: the average of its ratings with a range, and the comments, five at a time. They say neither who wrote, when, nor about which session. | `PublicReviewsDto`, `PublishedReviews` | [ENR-125][enr], [ENR-127–128][enr] |
| **Range (of ratings)** | How many ratings stand behind a public average: fewer than 5, 5 or more, 20 or more, or 100 or more. The exact number is never told. | `RatingRange`, `PublicRating` | [ENR-126][enr] |
| **Cancellation notice** | An email explaining the cancellation to participants who still held seats when the session was called off. The trainer receives a separate notice only for an automatic cancellation. A colleague who was still to teach one of the classes receives one that lists them. No notice reveals a sanction or the trainer's private note. | `NotificationComposer.SessionCanceled`, `NotificationComposer.SessionCanceledForItsTrainer`, `NotificationComposer.HeldClassesCanceled` | [NOT-01–04][not], [NOT-06][not], [NOT-13][not], [NOT-55][not] |
| **Discard** | Remove a draft without enrollment history and release the time it reserved on the trainer's calendar. | `TrainingSessionPlanningDomainService.Discard` | [LIF-07][lif], [LIF-09][lif] |
| **Cause** | The category explaining a session cancellation or an occurrence declared *not given*. For example, an unavailable venue can explain either event.<br>*Avoid* *reason* as a substitute for a cancellation cause. | `CancellationCause`, `NotGivenCause` | [CAN-01–03][can], [ATT-09][att], [ATT-21][att] |
| **Reason** | For a reschedule, the trainer chooses *planned* or *unforeseen*. For a suspension, withholding, or administrative correction of an attendance mark, the administrator writes an explanation.<br>*Avoid* *cause* for these explanations. | `RescheduleReason`, `SuspensionReason`, `WithholdingReason`, `AttendanceCorrectionReason` | [RES-15][res], [SAN-01][san], [SAN-05][san], [ATT-13][att] |
| **Note** | An optional, private explanation the trainer adds when canceling a session, rescheduling an occurrence, or declaring it *not given*. Participants receive no copy. | `CancellationNote`, `RescheduleNote` | [CAN-04][can], [RES-09][res], [ATT-09][att], [NOT-03][not] |
| **Training withdrawal** | The original trainer stops offering a training. Unpublishing or withholding is reversible. Deletion or transfer is final for that trainer. Published sessions with participants keep their trainer and close to newcomers. Scheduling cancels empty published sessions unless they are already over. | `TrainingWithdrawal` | [INT-01–04][int], [INT-10–11][int-invariants] |
| **Trainer withdrawal** | Suspension or account erasure makes the trainer unavailable. Scheduling cancels their published sessions that have yet to end, even those with participants. Suspension preserves drafts. Account erasure removes drafts without enrollment history. | `TrainerWithdrawal` | [INT-05–07][int], [INT-12][int-invariants] |

### Attendance

A **mark** answers “Did this participant attend?” An **outcome** answers “Did this occurrence take place?” The two answers are independent.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Attendance sheet** | The session trainer's record of attendance and the outcome for one occurrence. Each occurrence has at most one sheet. After cancellation, missing sheets stay missing. Two classes on the same date have separate sheets in Planning. | `AttendanceSheet` | [ATT-01][att], [ATT-04][att], [ATT-15–17][att], [ATT-24][att] |
| **Absence report** | A participant expects to miss one occurrence. They can still attend. The trainer records actual attendance independently. Only a reported absence can lead to a make-up class. | `AbsenceReport` | [ATT-29][att] |
| **Justification request** | The participant asks administration to excuse an anticipated absence. The decision carries the reviewer and time. No medical record is collected. | `AbsenceReport.JustificationRequested` | [ATT-30][att] |
| **Support prompt** | A private suggestion to contact a participant after two recorded absences with the same trainer in one enrollment. It has no disciplinary effect. | `AttendanceSupport.SecondAbsences` | [ATT-28][att] |
| **Justified absence** | An absence the administration agreed to excuse after a justification request. It stays an absence on the sheet, and opens no refund by itself.<br>*Avoid* confusing it with an *absence report*, which excuses nothing. | `AbsenceReport.Accepted` | [ATT-30][att] |
| **Entry** | One line for each enrollment that held a seat for the occurrence, and for each guest who made up a class there. It shows the onsite or remote seat, the current mark, any corrections, and the trainer's private observations. | `AttendanceEntry` | [ATT-01–02][att], [ENR-32][enr] |
| **Mark** | One participant's attendance status for one occurrence. Only the active session trainer can record the first mark by choosing *present*, *late*, or *absent*. Once that trainer's window is over, the administration can supply a missing mark by accepting the participant's request (ATT-31). | `AttendanceMark` | [ATT-02][att], [ATT-04][att], [ATT-08][att] |
| **Recording window** | The trainer can record marks, corrections, and observations from the current scheduled start until exactly seven days after the scheduled end. An interruption or a declaration of *not given* closes it early. Cancellation leaves the window intact for occurrences that already ended. | `AttendanceMark.CanRecord`, `AttendanceSheet.RecordingClosesAt` | [ATT-20][att], [ATT-26–27][att] |
| **Not recorded** | Attendance is unknown. Every entry starts this way. Closing the sheet leaves missing marks unchanged, and nobody can reset a recorded mark to *not recorded*. | `AttendanceMark.NotRecorded` | [ATT-02][att], [ATT-09–10][att], [ATT-14][att] |
| **Present** | The participant attended from the start of the occurrence. | `AttendanceMark.Present` | [ATT-02][att] |
| **Late** | The participant arrived after the occurrence began. For evaluation, a late arrival counts as attendance. | `AttendanceMark.Late` | [ATT-02–03][att] |
| **Absent** | The participant missed this occurrence. An absence leaves the seat reserved and triggers no automatic refund. | `AttendanceMark.Absent` | [ATT-02][att], [ATT-06][att] |
| **Absence** | A class that was given and that a participant is marked *absent* from. The trainer records it once the class has begun. An *absence report* only announces it beforehand, and a class missed on an approved *participation break* or declined after a move is not one. | `AttendanceMark.Absent` | [ATT-02][att], [ATT-29][att], [ATT-33][att], [ENR-67][enr] |
| **Attendance correction** | A change from one recorded mark to another. For example, the trainer can change *absent* to *late* when the participant arrives. The occurrence outcome stays the same. | `AttendanceSheet.RecordMark` | [ATT-04–05][att] |
| **Administrative correction** | An administrator replaces a recorded mark and gives a confidential reason. This remains possible after the trainer's deadline until attendance expires, except for occurrences marked *interrupted* or *not given*. | `AttendanceCorrection`, `AttendanceCorrectionReason` | [ADM-06–07][adm], [ATT-13][att] |
| **Attendance review** | A participant asks administration to check one mark. A missing mark needs follow-up with the trainer, and an accepted request supplies it once the recording window has closed. The participant can appeal a refusal once. The administrator decides on the revision they reviewed. | `AttendanceReview` | [ATT-31][att] |
| **Locked mark** | A mark corrected by an administrator. Only an administrator can change it again. The trainer can still add private observations during the recording window. | `AttendanceEntry.IsMarkLocked` | [ATT-13][att], [ATT-26–27][att] |
| **Correction history** | The changes to one participant's mark, in order. The trainer sees both marks, the time, and the author's role for each change. A trainer’s first mark or an identical submission adds nothing. | `AttendanceCorrection` | [ATT-05][att], [ATT-26][att] |
| **Attendance time** | The participant’s observed visits minus the portions of known breaks spent in class. Missing times or unknown breaks prevent an exact duration. Teaching time for refunds is independent. | `AttendanceTime`, `AttendanceInterval` | [ATT-32][att] |
| **Attendance observation** | A private note the trainer adds to a participant's entry after recording a mark, even for an absence. It survives corrections and has no effect on grades. | `AttendanceObservation` | [ATT-27][att] |
| **Attendance expiry** | Marks and corrections become unavailable 24 calendar months after the scheduled end or interruption. Administrative corrections stop then. The occurrence outcome remains. | `ParticipantRetention.AttendanceExpired` | [ATT-13][att], [RET-03][ret] |
| **Outcome** | The final record of what happened to the occurrence as a whole. It can be *given*, *not given*, *interrupted*, or *presumed given*. A later attendance correction leaves it unchanged. | `OccurrenceOutcome` | [ATT-05][att], [ATT-09–11][att], [ATT-23][att] |
| **Given** | The trainer closes the sheet at or after the scheduled end to confirm delivery. Session completion leaves the recording window intact.<br>*Avoid* *held* for the recorded outcome. | `OccurrenceOutcome.Given`, `AttendanceSheet.Close` | [ATT-09][att] |
| **Not given** | Once the occurrence ends, the trainer reports that teaching did not take place, selects a cause, and may add a private note. The other occurrences are unaffected. | `OccurrenceOutcome.NotGiven`, `AttendanceSheet.DeclareNotGiven` | [ATT-09][att], [ATT-21][att] |
| **Interrupted** | The session was canceled at or after the occurrence's first start and before its current scheduled end. This includes the gap between a class that began and its replacement. Existing marks stay on the sheet. | `OccurrenceOutcome.Interrupted` | [ATT-23][att] |
| **Presumed given** | If an occurrence still has no outcome seven days after its current scheduled end, TrainingHub assumes it took place. Each participant's mark stays as recorded. | `OccurrenceOutcome.PresumedGiven` | [ATT-10–11][att], [ATT-20][att] |
| **Attendance settlement** | TrainingHub automatically records overdue outcomes as *presumed given* and completes published sessions once every occurrence has an outcome. Canceled sessions stay canceled. | `AttendanceSettlement` | [ATT-07][att], [ATT-10–12][att], [ATT-15][att] |
| **Attend, attest** | A participant *attends* an occurrence. Its trainer *attests* that it took place by closing the sheet. TrainingHub completes the published session once every occurrence has an outcome. | — | [ATT-07][att], [ATT-09][att], [ATT-12][att] |

### Participant evaluation

The session trainer uses the evaluation register for one session. [Participant history](#participant-history-and-retention) covers entries across sessions.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Occurrence evaluation** | The session trainer's assessment of one attendee for one occurrence. The trainer must grade each eligible attendee and may add a comment and conduct motives. | `OccurrenceEvaluation` | [EVA-01][eva] |
| **Evaluation register** | The session trainer's list of eligible attendees by occurrence, including those awaiting a grade. It shows each attendee's latest evaluation and session average. A suspended trainer can still read it. | `SessionEvaluationsDto` | [EVA-01][eva], [EVA-03][eva], [EVA-05][eva] |
| **Evaluation eligibility** | A participant marked *present* or *late* qualifies unless the occurrence was *interrupted* or *not given*. A correction to *absent* excludes the grade. If the participant qualifies again, the latest unexpired grade counts again. | `OccurrenceEvaluation.Accepts` | [ATT-03][att], [EVA-03][eva] |
| **Evaluation revision** | A dated version of an attendee's evaluation. Changing the grade, comment, or motives adds a revision. Submitting the same evaluation again adds none. | `AttendanceSheet.Evaluations`, `OccurrenceEvaluation.RecordedAt` | [EVA-01–02][eva] |
| **Evaluation window** | The time to submit or revise an evaluation. It opens at the current scheduled start and closes exactly seven days after the scheduled end. Cancellation ends it immediately. Completion leaves it unchanged. | `OccurrenceEvaluation.IsOpenAt` | [EVA-02][eva] |
| **Provisional evaluation** | An evaluation the active session trainer can still revise during the evaluation window. Its grade already counts toward the average while the attendee remains eligible. | `ParticipantEvaluationDto.IsProvisional` | [EVA-02–03][eva], [EVA-05][eva] |
| **Final evaluation** | An evaluation that nobody can revise because the deadline passed or the session was canceled. A later attendance correction can still affect whether the grade counts. | `AttendanceSheet.EvaluationDeadline`, `OccurrenceEvaluation.IsOpenAt` | [EVA-02–03][eva] |
| **Grade** | A whole number from 0 to 10. A grade below 3 is negative. | `EvaluationScore` | [EVA-04][eva] |
| **Missing grade** | The trainer has yet to grade an eligible attendee. If the deadline passes, the grade stays missing. It never counts as zero or delays session completion. | `ParticipantEvaluationDto.Score` | [EVA-02][eva], [EVA-05][eva] |
| **Evaluation comment** | The trainer's explanation of an evaluation. A grade below 6 or the conduct motive *Other* requires a comment. | `OccurrenceEvaluation.Comment` | [EVA-04][eva] |
| **Conduct motive** | A reason chosen from a closed list. A refusal requires one motive, with an explanation only for Other. An evaluation can have several. A *late* mark alone adds no motive. | `ConductMotive`, `OccurrenceEvaluation.Motives` | [ENR-35][enr], [EVA-04][eva] |
| **Negative evaluation** | An evaluation with a grade below 3 or at least one conduct motive. For example, a trainer can give an attendee 8 out of 10 and flag disruptive behavior. | `OccurrenceEvaluation.IsNegative` | [EVA-04][eva] |
| **Grade count** | The number of occurrences that contribute a grade to one participant's session average. Zero counts as a grade. Missing, ineligible, and expired grades are excluded. | `ParticipantEvaluationDto.GradeCount` | [EVA-03][eva], [EVA-05][eva], [RET-02][ret] |
| **Session average** | The mean for one enrollment, using the latest unexpired grade from each eligible occurrence and rounding to two decimal places. With no grades to count, there is no average. TrainingHub keeps no past averages. | `EvaluationProjections` | [EVA-05][eva], [RET-02][ret] |
| **Evaluation expiry** | All evaluation revisions, private observations, and outcome notes become unavailable 12 calendar months after the scheduled end or interruption. The session average then uses only the remaining grades. | `ParticipantRetention.EvaluationExpired` | [EVA-05][eva], [RET-02][ret] |

### Participant history and retention

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Participant history** | Any trainer can look up a participant by first and last name while an enrollment remains visible, even after withdrawal, refusal or cancellation. The history shows the latest eligible evaluation for each occurrence across sessions, with the training, author and provisional status. Attendance marks and private observations stay on the sheet. A refusal shows the motive and the explanation for Other for 12 calendar months. | `ParticipantHistoryController`, `ParticipantHistoryEntryDto` | [ENR-38][enr], [USR-14][usr], [EVA-03][eva], [RET-01–02][ret] |
| **Negative record** | A participant has a negative record when at least one eligible entry from another session is a refusal or a negative evaluation. A provisional evaluation can count as soon as the trainer saves it. | `NegativeRecordSpecification` | [ENR-39][enr], [EVA-03–04][eva] |
| **Negative record alert** | An additional email to the session trainer when someone enrolls with a negative record. It names the participant, counts qualifying entries and links to the history. Grades, comments, and motives stay out of the email. | `AlertTrainerWhenParticipantEnrolledIntegrationEventHandler` | [ENR-39][enr] |
| **Alert window** | The period during which an entry can count toward a negative record alert. Each evaluation or refusal counts for at most 12 calendar months, matching the history deadline. An exclusion counts for 12 calendar months from its effective instant. | `ParticipantRetention` | [OPEN-25](../functional/participant-retention.md#what-a-trainer-can-learn) |
| **Retention period** | How long a record remains available for a particular purpose. Access ends at the deadline even if cleanup has yet to run. A correction does not restart the clock. | `ParticipantRetention` | [RET-01–03][ret] |
| **Retention hold** | A temporary pause in the removal of expired data and in unlinking for a particular session. The original access deadlines still apply. | `ParticipantRetentionOptions.HeldSessionIds` | [RET-04][ret] |
| **Unlinking** | What cleanup does to an enrollment 31 calendar days after its 24-month operational window: its participant becomes the enrollment's own key, which names no account, and its discipline details and prerequisites declaration go. Its seat, seat changes, agreed price, agreed title and refunds stay. Not a deletion, and not account erasure, which keeps the account's identifier. | `Enrollment.UnlinkExpiredParticipant`, `ParticipantRetention.UnlinkingGraceDays` | [RET-04][ret] |

### Time words

A class starts on Monday at 9 a.m. At 10 a.m. the trainer reschedules it for Friday at 9 a.m. On Tuesday, its **first start** is still Monday. Its **scheduled start** is now Friday. A participant can no longer withdraw because the session already began. The trainer waits until Friday at 9 a.m. to resume taking attendance or grading. A change to a mark already recorded on Monday would be an attendance correction, even if the occurrence has moved.

| Term | Meaning | In the code | Rules |
| --- | --- | --- | --- |
| **Begun** | An occurrence has begun at its first start. The session begins as soon as any occurrence does. An occurrence postponed without a date has not begun, whatever its former slot says. In the example, participants can no longer withdraw as of Monday at 9 a.m. | `TrainingOccurrence.FirstStart`, `TrainingSession.HasBegun` | [ENR-10–11][enr], [ATT-23][att] |
| **Started** | For attendance, the occurrence has reached its current scheduled start. In the example, the trainer can resume taking attendance on Friday at 9 a.m. Use *first start* or *scheduled start* when the distinction matters. | `OccurrenceSchedule.StartsAt` | [ATT-08][att], [ATT-20][att] |
| **Interrupted start** | The start time preserved when the trainer reschedules an occurrence that has already begun. In the example, Monday at 9 a.m. remains the first start even if the trainer moves Friday's class again. | `TrainingOccurrence.InterruptedStart` | [ENR-11][enr], [ENR-32][enr], [ATT-23][att] |
| **Scheduled end** | The end time on the current schedule. After a reschedule, the new end determines when the trainer can close the attendance sheet and when TrainingHub can presume the occurrence was given. An occurrence that awaits a new date has none: its session's last scheduled end is that of the occurrences that still have a date. | `OccurrenceSchedule.EndsAt`, `TrainingSession.LastScheduledEnd` | [ATT-09–10][att], [ATT-20][att], [ENR-52][enr] |
| **Duration** | The time between an occurrence's scheduled start and end. A reschedule must preserve it. | `OccurrenceSchedule.Duration` | [SES-04][ses], [RES-06][res] |
| **Seat change deadline** | The last instant a participant can switch seats for one occurrence, exactly 48 hours before its first start. Moving an occurrence after it begins leaves that deadline in place. | `TrainingSession.SeatChangeNotice`, `EnrollmentOccurrenceDto.SeatChangesUntil` | [ENR-26][enr], [ENR-32][enr] |
| **Under way** | For cancellation, the time from the occurrence's first start up to, but excluding, its current scheduled end. This includes the gap between a class that began and its replacement. | — | [ATT-23][att] |
| **Over** | An occurrence is over at its scheduled end. A session is over at its last scheduled end, and never while an occurrence awaits a new date. Completion also requires an outcome for every occurrence. | `OccurrenceSchedule.EndsAt`, `TrainingSession.IsOver` | [SES-12][ses], [LIF-13][lif], [ENR-52][enr] |
| **Brussels time** | The local time trainers use for occurrences and enrollment periods. TrainingHub accounts for daylight saving time and rejects times that the clocks skip or repeat. | `BrusselsTime.Resolve`, `OccurrenceSchedule.CreateInBrusselsTime`, `EnrollmentPeriod.CreateInBrusselsTime` | [SES-06–07][ses] |

## 5. Across the boundaries

Catalog describes the offer. Identity and Access describes the account. Scheduling interprets changes in either context in terms of sessions, participants, and seats.

| The Catalog or Identity says | Scheduling understands | Rules |
| --- | --- | --- |
| A training is identified by its `TrainingId`. | A session refers to that same training throughout its life. | [SES-01–02][ses] |
| A trainer is identified by their `TrainerId`. | The session trainer remains responsible for the session even if the training changes owners. | [USR-06–07][usr], [INT-02][int] |
| An account is identified by its `UserId`. | The account identifies a participant or the author of an attendance correction, cancellation or reschedule. A trainer acting as a participant uses the same account. | [USR-01–04][usr], [ATT-05][att], [CAN-01][can], [RES-08][res] |
| A training is on offer. | Scheduling checks the current offer directly with the Catalog before publishing a session. A listing in search results alone is insufficient. | [PUB-03–05][pub], [LIF-03][lif] |
| A training has an indicative price. | A new session starts with that price. Existing sessions keep their own prices. | [FIN-19][fin] |
| A training has a title. | Each enrollment keeps the title of the moment its seat is taken. Scheduling reads the present title for everything else, and a member reads both when they differ. | [ENR-49–50][enr], [NOT-09][not] |
| The owner unpublishes a training or an administrator withholds it. | Drafts keep their reserved hours. A published session with participants closes to newcomers. An empty published session is canceled if it has yet to end. | [INT-03–04][int], [INT-10][int-invariants] |
| A training is deleted or transferred. | Scheduling removes the former owner's drafts without enrollment history. Published sessions with participants stay with the original trainer and close to newcomers. Empty published sessions are canceled unless already over. | [INT-01–02][int], [INT-10][int-invariants] |
| A trainer is suspended. | A reversible trainer withdrawal preserves drafts and cancels published sessions that have yet to end. Reinstatement leaves those cancellations in place. | [INT-06–07][int] |
| A trainer's account is erased. | A final trainer withdrawal removes drafts without enrollment history and cancels published sessions that have yet to end. | [INT-05][int] |
| A member's account is erased. | Scheduling withdraws the member from published sessions that have yet to start, refunded as a withdrawal at that instant would be, and closes their open make-ups. An enrollment in a session that already started keeps its status. | [ENR-20][enr], [FIN-26][fin], [ERA-05][era] |
| A member verifies their account email. | The member meets the email verification requirement for enrollment. Seat availability and other enrollment conditions still apply. | [VER-11][ver], [ENR-04–06][enr], [ENR-17–18][enr] |

Older drafts can have enrollment history. When a training or trainer is permanently withdrawn, Scheduling frees the trainer's time and preserves that history. It cancels the draft only if at least one occurrence has yet to end. See [INT-01–02][int], [INT-05][int] and [ADR 0165](../adr/0165-preserve-a-session-after-its-first-enrollment.md).

## 6. Terminology decisions

### Agreed Scheduling terms

[ADR 0174](../adr/0174-clarify-the-language-of-scheduling.md) records these seven
choices. The HTTP fields and public error codes keep their original spelling.

| Words | Example | Agreed wording |
| --- | --- | --- |
| *Opening*, *first enrollment* | Enrollment opens on Monday. The first member joins on Wednesday and withdraws on Thursday. | `EnrollmentPeriod.HasOpenedAt` answers the time question. `HasEverHadAnEnrollment` becomes true on Wednesday and stays true. The HTTP field is `enrollmentHasBegun`. |
| *Started*, *begun* | In the [Monday to Friday example](#time-words), participants lose the right to withdraw on Monday. Attendance resumes on Friday. | `TrainingSession.HasBegun` checks the first start. *Started* refers to the current scheduled start. |
| *Kept for participants*, *canceled* | The owner unpublishes a training with two upcoming published sessions. Scheduling cancels the empty one and keeps the other for its participants. | `CancellationCause.TrainingWithdrawn` describes the cancellation. `TrainingSessionErrorCodes.SessionKeptForParticipants` prevents new enrollments in the kept session. Clients receive `TrainingSession.TrainingWithdrawn`. |
| *Withdraw*, *take back to draft* | A participant gives back a seat. An owner removes a training from public view. | A participant withdraws from a session. An owner takes a training back to a draft, which the code calls `Training.Unpublish`. |
| *Draft* (a training), *draft* (a session) | A trainer keeps the description of a training for later. They also prepare a session before they publish it. | `TrainingStatus.Draft` is a status in the catalog and reserves nothing. `TrainingSessionStatus.Draft` is a stage of a session whose occurrences reserve time on the trainer's calendar. Say which one when both can be meant. |
| *Occurrence*, *day* | Monday morning and Monday afternoon can be two occurrences of one session, each with its own attendance sheet. | Each occurrence has its own `OccurrenceOutcome`. A day is a calendar date or a duration. |
| *Create*, *plan* | A new draft reserves no time. Planning a Monday morning occurrence reserves those hours on the trainer’s calendar. | Create a session. Plan an occurrence with `PlanOccurrence`. |
| *Final*, *ended*, *over* | A published session can be over and still await an outcome. | `IsFinal` covers canceled and completed sessions. The lifecycle also ends when a draft is discarded. A session is over at its last scheduled end. |

### Words still under review

| Words | Current meaning | What remains to review |
| --- | --- | --- |
| *Retention period*, *alert window* | An alert stops counting an entry when its 12-month history window ends. | [OPEN-15](../functional/participant-retention.md) settled the enrollment's own lifetime: *unlinking* follows 31 days after it (RET-04). Keep *retention period* for access deadlines and *unlinking* for the end of the link. |
| *Confirmed session* | The session met its minimum at close and stays published. A later withdrawal does not trigger a second check. | `EnrollmentSettled` also covers other outcomes. Decide whether the result needs a separate name in the model. |
| *Shelf* | A topic groups trainings by subject. The public catalog contains all trainings on offer. | Review screens that use *shelf* for both meanings. |
| *Unpublish* | A trainer returns a published session with no enrollment history to draft before the first start, and a published training to a draft at any time. The screens say “Take back to draft” for both. | Review the names `TrainingSession.Unpublish` and `Training.Unpublish` together. |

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
[att]: ../Scheduling/05-business-rules.md#18--attendance-and-completion
[auth]: ../functional/identity-and-access-rules.md#2-signing-in-and-the-token
[cal]: ../functional/scheduling-rules.md#6-trainercalendar-and-availability
[can]: ../Scheduling/business-rules/cancellation-and-shared-notifications.md
[con]: ../Catalog/05-business-rules.md#visitor-contact
[del]: ../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md
[dsc]: ../Catalog/05-business-rules.md#public-catalog
[wai]: ../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md
[enr]: ../functional/scheduling-rules.md#8-enrollment-and-withdrawal
[era]: ../functional/identity-and-access-rules.md#6-erasing-ones-account
[eva]: ../functional/scheduling-rules.md#evaluation
[fin]: ../Scheduling/business-rules/pricing-refunds-and-departure.md
[int]: ../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts
[int-invariants]: ../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#integration-and-concurrency
[lif]: ../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#session-transitions
[lng]: ../functional/identity-and-access-rules.md#12-languages
[min]: ../Scheduling/business-rules/minimum-enrollment-and-confirmation.md
[not]: ../functional/scheduling-rules.md#13-notices-to-participants-and-the-trainer
[ntc]: ../functional/identity-and-access-rules.md#13-notices-to-accounts
[ntf]: ../Catalog/05-business-rules.md#notices
[own]: ../Catalog/05-business-rules.md#permissions
[por]: ../Catalog/05-business-rules.md#trainer-portraits
[prf]: ../Catalog/05-business-rules.md#trainer-profiles
[pub]: ../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#publication-and-the-catalog
[pwd]: ../functional/identity-and-access-rules.md#5-password-recovery-and-change
[quo]: ../Catalog/05-business-rules.md#catalog-quota
[res]: ../Scheduling/business-rules/rescheduling-and-pending-dates.md
[ret]: ../functional/scheduling-rules.md#participant-retention
[san]: ../Catalog/05-business-rules.md#sanctions
[ses]: ../functional/scheduling-rules.md#2-sessions-and-occurrences
[repetition]: ../functional/scheduling-rules.md#planning-repeated-occurrences
[ses-freeze]: ../Scheduling/business-rules/session-lifecycle-publication-and-freeze.md#freeze-after-first-enrollment
[sta]: ../Catalog/05-business-rules.md#training-lifecycle
[sus]: ../functional/identity-and-access-rules.md#8-suspension-and-access
[trg]: ../Catalog/05-business-rules.md#training-content
[trn]: ../functional/identity-and-access-rules.md#3-becoming-a-trainer
[usr]: ../functional/scheduling-rules.md#1-identity-members-and-trainers
[ver]: ../functional/identity-and-access-rules.md#4-email-verification
[xfr]: ../Catalog/05-business-rules.md#transfers

### Temporary replacement

The **responsible trainer** manages the session. The **assigned trainer** teaches
an occurrence and records its attendance and evaluations. A **replacement invitation**
names selected classes and requires the colleague's consent before any commitment moves.
To **take back an absence** is to teach a class after all while no colleague agreed to (SES-36).
A **return request** asks the colleague who agreed to give the class back. They keep it unless
they agree before it starts (SES-37).
A colleague **holds** a class from their acceptance until it is over or leaves them. Meanwhile nobody
else is asked to teach it. To **give up a class** is, for that colleague, to say before it starts that
they can no longer teach it, without a reason. It then awaits cover, held by nobody (SES-38). To **give
it back** is another act: the trainer asked for the class, and teaches it.
A **postponed occurrence** keeps its identity and its former slot for reference until
a future slot is agreed. It has not been delivered (ADR 0183), and its former slot is no
appointment: it keeps no enrollment active and gives no way in (ADR 0186).
