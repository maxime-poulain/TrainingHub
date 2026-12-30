# Scheduling acceptance criteria

The guide holds 328 entries across [actors, roles and access](acceptance-criteria/actors-roles-and-access.md),
[occurrences and recurrence](acceptance-criteria/occurrences-and-recurrence.md),
[availability, travel and calendars](acceptance-criteria/availability-travel-and-calendars.md),
[delivery, capacity, rooms and closures](acceptance-criteria/delivery-capacity-rooms-and-closures.md),
[Session lifecycle, publication and freeze](acceptance-criteria/session-lifecycle-publication-and-freeze.md),
[cancellation and shared notifications](acceptance-criteria/cancellation-and-shared-notifications.md),
[withdrawals triggered by Catalog](acceptance-criteria/withdrawals-triggered-by-catalog.md),
[Trainer replacement and continuity](acceptance-criteria/trainer-replacement-and-continuity.md),
[Enrollment, withdrawal and history](acceptance-criteria/enrollment-withdrawal-and-history.md),
[Seats, prerequisites and accommodations](acceptance-criteria/seats-prerequisites-and-accommodations.md),
[Waiting lists, invitations and transfers](acceptance-criteria/waiting-lists-invitations-and-transfers.md),
[Minimum enrollment and confirmation](acceptance-criteria/minimum-enrollment-and-confirmation.md),
[Pricing, refunds and departure](acceptance-criteria/pricing-refunds-and-departure.md),
[Rescheduling and pending dates](acceptance-criteria/rescheduling-and-pending-dates.md),
[Refusals, discipline and exclusions](acceptance-criteria/refusals-discipline-and-exclusions.md),
[Reminders and reconfirmation](acceptance-criteria/reminders-and-reconfirmation.md),
[Attendance and completion](acceptance-criteria/attendance-and-completion.md),
[Pauses and make-up sessions](acceptance-criteria/pauses-and-make-up-sessions.md),
[Evaluations and retention](acceptance-criteria/evaluations-and-retention.md),
[Surveys and responses](acceptance-criteria/surveys-and-responses.md) and
[Public reviews and moderation](acceptance-criteria/public-reviews-and-moderation.md).
The [original register](../functional/scheduling-rules.md) preserves historical links. See the [migration plan](14-implementation-plan.md) for the completed reconciliation.

## 02 · Actors, roles and access

- [`AC-USR-01`](acceptance-criteria/actors-roles-and-access.md#ac-usr-01)
- [`AC-USR-02`](acceptance-criteria/actors-roles-and-access.md#ac-usr-02)
- [`AC-ACC-01`](acceptance-criteria/actors-roles-and-access.md#ac-acc-01)

## 03 · Occurrences and recurrence

- [`AC-SES-01`, `AC-SES-02`](acceptance-criteria/occurrences-and-recurrence.md#creation-and-overlap)
- [`AC-SES-03`, `AC-SES-04`, `AC-SES-05`](acceptance-criteria/occurrences-and-recurrence.md#calendar-conflicts)
- [`AC-SES-08`, `AC-SES-11`](acceptance-criteria/occurrences-and-recurrence.md#eligible-dates)
- [`AC-SES-09`, `AC-SES-10`, `AC-SES-13`](acceptance-criteria/occurrences-and-recurrence.md#local-time-and-midnight)
- [`AC-SES-12`](acceptance-criteria/occurrences-and-recurrence.md#confirmation-after-preview)

## 04 · Availability, travel and calendars

- [`AC-SES-06`, `AC-SES-07`](acceptance-criteria/availability-travel-and-calendars.md#calendar-reservations)
- [`AC-USR-09`, `AC-USR-10`](acceptance-criteria/availability-travel-and-calendars.md#attendance-and-teaching)
- [`AC-CAL-01`, `AC-CAL-02`](acceptance-criteria/availability-travel-and-calendars.md#trainer-travel-and-unavailability)
- [`AC-ENR-55`](acceptance-criteria/availability-travel-and-calendars.md#participant-travel)
- [`AC-CAL-03`, `AC-CAL-04`](acceptance-criteria/availability-travel-and-calendars.md#my-commitments)
- [`AC-CAL-05`, `AC-CAL-06`, `AC-CAL-07`, `AC-CAL-08`, `AC-CAL-09`](acceptance-criteria/availability-travel-and-calendars.md#calendar-downloads)

## 05 · Delivery, capacity, rooms and closures

- [`AC-DEL-01`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#delivery-modes)
- [`AC-DEL-02`, `AC-DEL-03`, `AC-DEL-05`, `AC-DEL-06`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#capacity-and-occupancy)
- [`AC-DEL-07`, `AC-DEL-08`, `AC-DEL-09`, `AC-DEL-10`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#joining-details)
- [`AC-DEL-04`, `AC-NOT-13`, `AC-NOT-14`, `AC-NOT-15`, `AC-NOT-16`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#remote-access-changes)
- [`AC-SES-14`, `AC-SES-15`, `AC-NOT-27`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#room-bookings-and-venue-changes)
- [`AC-SES-16`, `AC-SES-17`, `AC-SES-18`, `AC-NOT-51`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#room-closures)
- [`AC-SES-19`](acceptance-criteria/delivery-capacity-rooms-and-closures.md#return-to-draft-after-a-replacement-request)

## 06 · Session lifecycle, publication and freeze

- [`AC-PUB-01`, `AC-PUB-02`, `AC-PUB-03`](acceptance-criteria/session-lifecycle-publication-and-freeze.md#publishing-a-draft)
- [`AC-PUB-09`, `AC-PUB-10`, `AC-PUB-11`, `AC-PUB-12`](acceptance-criteria/session-lifecycle-publication-and-freeze.md#enrollment-timing)
- [`AC-PUB-04`, `AC-PUB-05`, `AC-PUB-07`](acceptance-criteria/session-lifecycle-publication-and-freeze.md#first-enrollment-and-withdrawal)
- [`AC-PUB-06`, `AC-PUB-08`, `AC-PUB-13`, `AC-PUB-14`](acceptance-criteria/session-lifecycle-publication-and-freeze.md#unpublishing-and-cancellation)

## 07 · Cancellation and shared notifications

- [`AC-CAN-01`, `AC-CAN-02`, `AC-CAN-03`, `AC-CAN-04`](acceptance-criteria/cancellation-and-shared-notifications.md#canceling-a-session-or-discarding-a-draft)
- [`AC-CAN-05`](acceptance-criteria/cancellation-and-shared-notifications.md#enrollment-after-cancellation)
- [`AC-CAN-06`](acceptance-criteria/cancellation-and-shared-notifications.md#canceling-one-occurrence)
- [`AC-NOT-01`, `AC-NOT-02`, `AC-NOT-03`, `AC-NOT-05`, `AC-NOT-07`](acceptance-criteria/cancellation-and-shared-notifications.md#recipients-and-confidentiality)
- [`AC-NOT-06`, `AC-NOT-08`, `AC-NOT-31`](acceptance-criteria/cancellation-and-shared-notifications.md#notice-content)
- [`AC-NOT-09`](acceptance-criteria/cancellation-and-shared-notifications.md#retry-after-partial-delivery)
- [`AC-NOT-24`, `AC-NOT-25`](acceptance-criteria/cancellation-and-shared-notifications.md#postponement-and-interruption)

## 08 · Withdrawals triggered by Catalog

- [`AC-INT-01`, `AC-INT-02`](acceptance-criteria/withdrawals-triggered-by-catalog.md#training-deletion-and-transfer)
- [`AC-INT-03`](acceptance-criteria/withdrawals-triggered-by-catalog.md#unpublishing-and-withholding)
- [`AC-INT-04`, `AC-INT-05`](acceptance-criteria/withdrawals-triggered-by-catalog.md#trainer-deletion-and-suspension)
- [`AC-INT-06`](acceptance-criteria/withdrawals-triggered-by-catalog.md#trainer-reinstatement)
- [`AC-NOT-32`, `AC-NOT-33`](acceptance-criteria/withdrawals-triggered-by-catalog.md#notice-of-continued-delivery)

## 09 · Trainer replacement and continuity

- [`AC-USR-03`, `AC-USR-04`](acceptance-criteria/trainer-replacement-and-continuity.md#accepting-future-occurrences)
- [`AC-USR-05`, `AC-USR-07`](acceptance-criteria/trainer-replacement-and-continuity.md#gaps-in-cover)
- [`AC-USR-08`](acceptance-criteria/trainer-replacement-and-continuity.md#access-during-an-assignment)
- [`AC-SES-20`, `AC-SES-21`, `AC-SES-22`](acceptance-criteria/trainer-replacement-and-continuity.md#withdrawing-an-absence-and-returning-a-class)
- [`AC-USR-06`, `AC-NOT-28`, `AC-NOT-30`](acceptance-criteria/trainer-replacement-and-continuity.md#participant-notices-and-teaching-methods)
- [`AC-NOT-54`, `AC-NOT-55`](acceptance-criteria/trainer-replacement-and-continuity.md#postponement-and-cancellation)

## 10 · Enrollment, withdrawal and history

- [`AC-ENR-01`, `AC-ENR-02`, `AC-ENR-06`, `AC-ENR-10`, `AC-ENR-11`, `AC-ENR-12`, `AC-ENR-19`](acceptance-criteria/enrollment-withdrawal-and-history.md#admission-and-enrollment-deadlines)
- [`AC-ENR-03`, `AC-ENR-13`](acceptance-criteria/enrollment-withdrawal-and-history.md#room-capacity-and-concurrent-requests)
- [`AC-ENR-04`, `AC-ENR-07`, `AC-ENR-08`, `AC-ENR-09`, `AC-ENR-20`](acceptance-criteria/enrollment-withdrawal-and-history.md#withdrawal-and-a-new-episode)
- [`AC-ENR-14`, `AC-ENR-15`](acceptance-criteria/enrollment-withdrawal-and-history.md#account-erasure-and-cancellation)
- [`AC-ENR-16`, `AC-ENR-17`, `AC-ENR-18`](acceptance-criteria/enrollment-withdrawal-and-history.md#public-offers-and-private-lists)
- [`AC-ENR-30`](acceptance-criteria/enrollment-withdrawal-and-history.md#reading-a-completed-session)
- [`AC-ENR-41`, `AC-ENR-42`, `AC-ENR-43`](acceptance-criteria/enrollment-withdrawal-and-history.md#training-title-in-my-enrollments)
- [`AC-NOT-10`, `AC-NOT-11`, `AC-NOT-12`](acceptance-criteria/enrollment-withdrawal-and-history.md#who-receives-a-notice)

## 11 · Seats, prerequisites and accommodations

- [`AC-ENR-70`, `AC-ENR-71`, `AC-ENR-72`, `AC-ENR-73`, `AC-ENR-74`](acceptance-criteria/seats-prerequisites-and-accommodations.md#confirming-the-current-prerequisites)
- [`AC-ENR-05`, `AC-ENR-21`, `AC-ENR-22`, `AC-ENR-23`, `AC-ENR-24`](acceptance-criteria/seats-prerequisites-and-accommodations.md#seat-availability-and-deadlines)
- [`AC-ENR-25`, `AC-ENR-26`, `AC-NOT-22`, `AC-NOT-23`](acceptance-criteria/seats-prerequisites-and-accommodations.md#seat-display-and-notifications)
- [`AC-ENR-65`, `AC-ENR-66`, `AC-ENR-67`, `AC-ENR-68`](acceptance-criteria/seats-prerequisites-and-accommodations.md#sharing-and-deleting-requests)
- [`AC-ENR-69`, `AC-NOT-45`, `AC-NOT-46`](acceptance-criteria/seats-prerequisites-and-accommodations.md#moving-to-another-room)

## 12 · Waiting lists, invitations and transfers

- [`AC-WAI-01`, `AC-WAI-03`, `AC-WAI-04`, `AC-WAI-05`](acceptance-criteria/waiting-lists-invitations-and-transfers.md#queue-order-and-reserved-capacity)
- [`AC-WAI-02`, `AC-WAI-06`, `AC-WAI-09`](acceptance-criteria/waiting-lists-invitations-and-transfers.md#deadlines-and-invitations)
- [`AC-WAI-07`, `AC-WAI-08`, `AC-WAI-10`, `AC-WAI-11`, `AC-WAI-12`, `AC-WAI-13`, `AC-WAI-14`](acceptance-criteria/waiting-lists-invitations-and-transfers.md#priority-across-sessions)
- [`AC-ENR-56`](acceptance-criteria/waiting-lists-invitations-and-transfers.md#inviting-a-member-after-closing)
- [`AC-ENR-57`](acceptance-criteria/waiting-lists-invitations-and-transfers.md#moving-an-enrollment)

## 13 · Minimum enrollment and confirmation

- [`AC-MIN-01`, `AC-MIN-02`, `AC-MIN-03`, `AC-MIN-05`](acceptance-criteria/minimum-enrollment-and-confirmation.md#settlement-at-closing)
- [`AC-MIN-04`, `AC-MIN-10`](acceptance-criteria/minimum-enrollment-and-confirmation.md#departures-and-repeat-checks)
- [`AC-MIN-06`, `AC-MIN-08`, `AC-MIN-11`, `AC-MIN-12`](acceptance-criteria/minimum-enrollment-and-confirmation.md#settlement-after-the-first-start)
- [`AC-MIN-07`, `AC-MIN-09`](acceptance-criteria/minimum-enrollment-and-confirmation.md#cancellation-and-the-trainer-view)

## 14 · Pricing, refunds and departure

- [`AC-FIN-01`, `AC-FIN-03`, `AC-FIN-04`, `AC-FIN-05`, `AC-FIN-06`](acceptance-criteria/pricing-refunds-and-departure.md#setting-and-freezing-a-price)
- [`AC-FIN-02`, `AC-FIN-07`, `AC-FIN-08`, `AC-FIN-09`](acceptance-criteria/pricing-refunds-and-departure.md#delivered-time-and-rounding)
- [`AC-FIN-10`, `AC-FIN-11`, `AC-FIN-12`, `AC-FIN-13`, `AC-FIN-15`, `AC-FIN-16`, `AC-FIN-17`, `AC-FIN-18`](acceptance-criteria/pricing-refunds-and-departure.md#withdrawal-at-the-deadline)
- [`AC-FIN-14`, `AC-FIN-19`](acceptance-criteria/pricing-refunds-and-departure.md#transfers-between-sessions)
- [`AC-ENR-53`](acceptance-criteria/pricing-refunds-and-departure.md#leaving-after-teaching-begins)

## 15 · Rescheduling and pending dates

- [`AC-RES-01`, `AC-RES-02`, `AC-RES-03`, `AC-RES-05`, `AC-RES-06`](acceptance-criteria/rescheduling-and-pending-dates.md#notice-periods-and-the-new-slot)
- [`AC-RES-04`](acceptance-criteria/rescheduling-and-pending-dates.md#reading-the-history)
- [`AC-NOT-04`, `AC-NOT-29`, `AC-NOT-35`](acceptance-criteria/rescheduling-and-pending-dates.md#schedule-and-travel-notices)
- [`AC-ENR-38`, `AC-ENR-39`, `AC-ENR-40`, `AC-ENR-46`, `AC-ENR-80`](acceptance-criteria/rescheduling-and-pending-dates.md#withdrawal-and-refusal-before-teaching-starts)
- [`AC-ENR-45`, `AC-ENR-47`, `AC-ENR-48`, `AC-ENR-49`](acceptance-criteria/rescheduling-and-pending-dates.md#access-and-activity-while-dates-are-pending)
- [`AC-ENR-50`, `AC-NOT-36`](acceptance-criteria/rescheduling-and-pending-dates.md#following-up-on-missing-dates)
- [`AC-ENR-58`](acceptance-criteria/rescheduling-and-pending-dates.md#declining-one-class)
- [`AC-ENR-51`](acceptance-criteria/rescheduling-and-pending-dates.md#withheld-training-in-my-enrollments)

## 16 · Refusals, discipline and exclusions

- [`AC-ENR-27`, `AC-ENR-88`](acceptance-criteria/refusals-discipline-and-exclusions.md#refusal-and-notice)
- [`AC-ENR-28`, `AC-ENR-29`, `AC-ENR-36`](acceptance-criteria/refusals-discipline-and-exclusions.md#access-to-prior-decisions)
- [`AC-ENR-31`, `AC-ENR-32`, `AC-ENR-33`, `AC-ENR-34`](acceptance-criteria/refusals-discipline-and-exclusions.md#reprimands-and-exclusion)
- [`AC-ENR-35`, `AC-ENR-86`](acceptance-criteria/refusals-discipline-and-exclusions.md#signature-and-decision-dates)
- [`AC-ENR-37`](acceptance-criteria/refusals-discipline-and-exclusions.md#restoring-an-omitted-entry)

## 17 · Reminders and reconfirmation

- [`AC-NOT-17`, `AC-NOT-18`, `AC-NOT-19`, `AC-NOT-21`](acceptance-criteria/reminders-and-reconfirmation.md#recipients-and-timing)
- [`AC-NOT-20`](acceptance-criteria/reminders-and-reconfirmation.md#retry-after-failure)
- [`AC-NOT-34`, `AC-ENR-54`](acceptance-criteria/reminders-and-reconfirmation.md#invitation-and-replies)
- [`AC-ENR-89`](acceptance-criteria/reminders-and-reconfirmation.md#concurrent-withdrawal)

## 18 · Attendance and completion

- [`AC-ATT-01`, `AC-ATT-03`](acceptance-criteria/attendance-and-completion.md#taking-attendance)
- [`AC-ATT-02`, `AC-ATT-07`, `AC-ATT-14`, `AC-ATT-16`](acceptance-criteria/attendance-and-completion.md#changing-a-mark)
- [`AC-ATT-11`, `AC-ATT-12`](acceptance-criteria/attendance-and-completion.md#support-and-reported-absences)
- [`AC-ATT-15`](acceptance-criteria/attendance-and-completion.md#time-on-site)
- [`AC-ATT-04`, `AC-ATT-05`, `AC-ATT-06`](acceptance-criteria/attendance-and-completion.md#closing-and-completing)
- [`AC-ATT-09`, `AC-ATT-10`](acceptance-criteria/attendance-and-completion.md#interrupted-and-missing-sheets)
- [`AC-ATT-08`, `AC-ENR-44`, `AC-ENR-52`](acceptance-criteria/attendance-and-completion.md#personal-evidence-and-statements)

## 19 · Pauses and make-up sessions

- [`AC-ENR-59`, `AC-ENR-60`](acceptance-criteria/pauses-and-make-up-sessions.md#approval-and-early-return)
- [`AC-ATT-17`, `AC-NOT-37`](acceptance-criteria/pauses-and-make-up-sessions.md#attendance-and-notices-on-break)
- [`AC-ENR-61`, `AC-ENR-82`, `AC-ENR-87`](acceptance-criteria/pauses-and-make-up-sessions.md#eligibility-and-repeat-requests)
- [`AC-ENR-62`, `AC-ENR-63`, `AC-ENR-83`, `AC-ENR-84`, `AC-ENR-85`, `AC-ENR-90`](acceptance-criteria/pauses-and-make-up-sessions.md#reserving-a-place)
- [`AC-ENR-64`](acceptance-criteria/pauses-and-make-up-sessions.md#a-changed-host-class)
- [`AC-ATT-18`, `AC-ATT-19`](acceptance-criteria/pauses-and-make-up-sessions.md#guest-attendance)
- [`AC-NOT-38`, `AC-NOT-39`](acceptance-criteria/pauses-and-make-up-sessions.md#proposal-and-class-notices)

## 20 · Evaluations and retention

- [`AC-RET-01`, `AC-RET-02`](acceptance-criteria/evaluations-and-retention.md#session-history-and-individual-deadlines)
- [`AC-RET-03`, `AC-RET-04`](acceptance-criteria/evaluations-and-retention.md#discipline-and-warning-expiry)

## 21 · Surveys and responses

- [`AC-NOT-26`, `AC-NOT-49`, `AC-NOT-50`, `AC-ENR-75`, `AC-ENR-79`](acceptance-criteria/surveys-and-responses.md#opening-and-thanking-participants)
- [`AC-NOT-56`, `AC-NOT-57`, `AC-NOT-58`, `AC-NOT-59`, `AC-NOT-61`](acceptance-criteria/surveys-and-responses.md#delivering-a-reminder-once)
- [`AC-ENR-76`, `AC-ENR-78`, `AC-ENR-91`, `AC-ENR-92`, `AC-ENR-93`](acceptance-criteria/surveys-and-responses.md#submitting-and-changing-an-answer)
- [`AC-ENR-94`, `AC-ENR-95`, `AC-ENR-96`](acceptance-criteria/surveys-and-responses.md#privacy-and-account-erasure)
- [`AC-ENR-77`](acceptance-criteria/surveys-and-responses.md#withdrawn-scenario)

## 22 · Public reviews and moderation

- [`AC-ENR-110`, `AC-ENR-111`, `AC-ENR-112`, `AC-ENR-113`, `AC-ENR-114`, `AC-ENR-115`, `AC-ENR-119`](acceptance-criteria/public-reviews-and-moderation.md#ratings-and-public-visibility)
- [`AC-ENR-116`, `AC-ENR-117`, `AC-ENR-118`](acceptance-criteria/public-reviews-and-moderation.md#comment-order-and-pages)
- [`AC-ENR-97`, `AC-ENR-105`, `AC-ENR-106`, `AC-ENR-107`, `AC-ENR-108`](acceptance-criteria/public-reviews-and-moderation.md#reports-and-limits)
- [`AC-ENR-98`, `AC-ENR-99`, `AC-ENR-101`, `AC-ENR-102`, `AC-ENR-103`, `AC-ENR-104`, `AC-ENR-124`](acceptance-criteria/public-reviews-and-moderation.md#moderation-and-author-records)
- [`AC-ENR-100`, `AC-ENR-120`, `AC-ENR-121`, `AC-ENR-122`, `AC-ENR-123`, `AC-ENR-125`, `AC-ENR-126`, `AC-ENR-127`, `AC-NOT-60`](acceptance-criteria/public-reviews-and-moderation.md#warnings-and-restrictions)
