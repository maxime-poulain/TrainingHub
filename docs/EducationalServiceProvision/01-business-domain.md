# Educational Service Provision business domain

[Context guides](../README.md) · [ESP overview](00-overview.md) · [Feature #624](https://github.com/maxime-poulain/TrainingHub/issues/624)

## Part I — Business Foundations

**Status — Target business model.** This chapter gives business analysts, Providers and
contributors to both application styles a shared account of the activity. The
[current context map](../strategic-design/context-map.md) and
[functional rules and evidence](../functional/README.md) describe what TrainingHub supports
today. The examples below illustrate design decisions. They make no offer of coverage, set no
live prices and report no production results.

1. [Business Domain Definition](#1-business-domain-definition)
2. [Business Activity](#2-business-activity)
3. [Business Model](#3-business-model)
4. [Business Value Proposition](#4-business-value-proposition)

Continue with [Part II — Business Ecosystem](#part-ii--business-ecosystem) and
[5. Business Actors and Roles](#5-business-actors-and-roles).

## 1. Business Domain Definition

Northwind buys 50 places from River Academy before it knows which employees will attend.
Maya later accepts one place and chooses a September Session. Alex, the Trainer, becomes
unavailable after the fourth class. **What does River Academy still owe Maya?**

Educational Service Provision (ESP) covers how people and organizations offer, acquire,
provide and protect educational services. Its central concept is the **Educational Service
Commitment**. On acquisition, the Contracting Provider undertakes to make an agreed service
available and deliver it under the accepted conditions. The Commitment preserves those terms,
the parties' responsibilities and any later changes they accept. Editing or withdrawing the
public Offering leaves existing promises in force.

### 1.1. What the Provider promises

For Maya, River Academy owes access to the agreed content, a usable opportunity to participate
and delivery of the remaining instruction. It can meet that obligation through a qualified
replacement. Evidence of payment, a published date or an attendance record alone cannot
establish fulfillment. If the only available Session was full when Maya received notice,
River Academy has yet to offer her a genuine opportunity.

The same reasoning applies to a free Community workshop. A volunteer Provider owes the
promised instruction and an explanation of available remedies if the workshop falls through.
Price affects settlement. It does not determine whether an educational obligation exists.

A Provider can promise access to an exam, suitable instruction and an additional attempt
under stated conditions. Learning, passing the exam, receiving a credential and finding a job
depend on other decisions and circumstances. None follows automatically from acquisition.
An examiner retains authority over academic results.

### 1.2. Additional guarantees and responsibility for failure

If River Academy promises a second attempt at an assessment, the Offering identifies who
provides it, the conditions, cost and limits. Learners keep the remedies already included
in the service. Access to an exam does not guarantee a passing grade.

TrainingHub acts as **Commitment Protector**. It coordinates continuity and helps resolve
claims. It acts as **Service Guarantor** only for an additional promise it explicitly makes
and can fulfill. If a platform error costs Maya a place, TrainingHub seeks to restore her
right or arrange equivalent delivery. A single loss cannot justify two recoveries.

## 2. Business Activity

### 2.1. Who can make and fulfill the promise?

Designing a Training, holding the rights to teaching materials, undertaking a service and
teaching it are independent activities. Alex can license a resource to several Providers.
Each license specifies the permitted use, including whether another Trainer may use it.
Contributors to a shared resource agree who can authorize changes and reuse. A change of
Trainer calls for a check of both teaching authority and resource rights.

An individual or organization registers as a Provider when it first needs to offer a service
and explicitly accepts the responsibilities. Progressive checks reflect the activity.
Publishing a paid Offering requires Seller authorization. An individual Provider can engage
another Trainer. A collaboration agreement or scoped scheduling consent determines who may
assign work. Authority to teach conveys no general authority to bind the Seller financially.

### 2.2. Provision and distribution models

| Arrangement | Who owes what? |
| --- | --- |
| Direct provision | River Academy contracts with Northwind and organizes teaching itself. |
| Delegated delivery | River Academy delegates some or all instruction to an eligible Delivering Provider. River Academy remains accountable to Northwind and Maya. |
| Group acquisition | Northwind buys places before naming employees. Each allocation draws on the original purchase. |
| Composite service | A Provider promises a pathway with required components, choices or prerequisites. A missing component can affect the value of the whole pathway. |

Scheduling confirms actual seats. ESP checks which commitments the available capacity can
support. Sharing a Session across independent Sellers would require coordinated allocation
of that capacity. This is a future scenario.

### 2.3. From an Offering to closure

| Stage | Business decision | Evidence in Maya's case |
| --- | --- | --- |
| 1. Provider qualification | Who can undertake the service? | River Academy accepts Provider responsibilities and qualifies as a Seller. |
| 2. Service design | What does the learner receive? | A complete course with twelve Occurrences and licensed materials. |
| 3. Offering | On what terms can someone acquire it? | Published eligibility, compatible dates, price, capacity and remedies. |
| 4. Acquisition | What has the Acquirer secured? | Northwind accepts terms for 50 Acquisition Units. Some employees remain unidentified. |
| 5. Allocation | Who may use one unit? | Northwind invites Maya. Her acceptance and any activation conditions determine when she receives the right. |
| 6. Entitlement management | How can Maya exercise her right? | She selects an eligible Session. Scheduling confirms one Enrollment for the entire Session. |
| 7. Fulfillment | What has the Provider delivered? | Alex teaches four Occurrences. River Academy still owes the remainder. |
| 8. Continuity and remediation | Can the parties preserve the service? | A qualified substitute teaches the remaining eight Occurrences under the agreed conditions. |
| 9. Settlement and closure | Which obligations remain open? | The parties establish delivery, settle amounts due and track any outstanding remedy separately. |

These stages describe business decisions. A learner may select dates at purchase or later.
A failed enrollment attempt leaves the right available. A free workshop can reach closure
without a payment. An outstanding refund can survive the end of instruction.

### 2.4. Independent lifecycles and changes

- **Provider and Offering.** A Provider can leave the marketplace or stop selling an Offering
  while accepted Commitments still need delivery, transfer or resolution.
- **Commitment and allocation.** An expired invitation may release a unit for reassignment.
  Once Maya accepts, the agreed allocation conditions limit revocation. A pending identity
  check can justify an extension. Northwind cannot reclaim her place solely because it paid.
- **Entitlement and Enrollment.** A Training Participation Entitlement covers a whole Session.
  A composite pathway can involve several such rights. Two valid rights for the same learner
  and Session still permit only one active Enrollment and one occupied place. An authorized
  substitution preserves the original right until the replacement is secured and Maya accepts
  the consequences. It does not restart withdrawal periods.
- **Participation and settlement.** Cancellation, reinstatement, refund and access to licensed
  materials can have different outcomes. At expiry, examine usable opportunities, notice,
  personal circumstances and responsibility before assigning any loss. Account for resold
  capacity and earlier compensation.

### 2.5. When delivery changes

Maya's accepted schedule establishes the baseline for assessing a change. A replacement
Trainer can preserve the agreement. Moving the remaining classes to another language or
removing a required certification component changes what Maya can obtain. A material change
requires informed acceptance. The assessment considers objectives, level, language, modality,
location, schedule, accessibility, certification and additional costs.

If Maya declines a materially different alternative, River Academy examines reinstatement,
another equivalent opportunity or a refund under the accepted terms. A financial remedy can
resolve the dispute while leaving the educational objective unmet. Section 4 measures both
outcomes separately.

## 3. Business Model

### 3.1. Managed Educational Marketplace

Providers design and offer services, Trainers teach, and Acquirers secure opportunities for
themselves or others. TrainingHub coordinates the commitments and protects the parties when
circumstances change. Free workshops, direct purchases, gifts, employer programs, sponsored
places and group acquisitions all use this model. A Community can organize demand while an
identified Provider assumes responsibility for the service.

The target revenue model centers on Seller-funded commission. Institutional agreements can
also support the educational mission. Subscriptions, membership access and optional professional
services remain possible extensions. TrainingHub's educational project can model these flows
without operating a live financial marketplace.

### 3.2. Acquisition, funding and payment

The Acquirer accepts the Offering. For a paid acquisition the Acquirer is also the Purchaser.
A Payer authorizes a particular transaction. A Funder bears some of its economic cost.
A Sponsor undertakes to support someone else. These roles can belong to different parties.

Maya pays €1,200 and Northwind reimburses €700 outside TrainingHub. Maya remains the Payer.
Northwind bears part of the cost. That arrangement neither creates another seat nor gives
Northwind access to Maya's grades. If a refund becomes due, Payment follows the authorized
payment route. The parties handle any adjustment to their external reimbursement separately.

### 3.3. What the Seller earns

A volume agreement can combine a firm minimum with flexible units. Naming employees consumes
existing units. The terms determine whether unused capacity remains available, transferable or
refundable. Where the Seller undertakes a distinct reservation obligation, the standard pricing
model separates availability from teaching.

| Illustrative €1,000 acquisition | Value | Evidence |
| --- | ---: | --- |
| Capacity Reservation Fee | €200 | The Provider maintained the promised availability. |
| Educational Delivery Fee | €800 | The Provider delivered the agreed instruction. |
| Total Seller-funded commission at a flat illustrative 10% | €100 | €20 relates to acquisition and €80 to fulfillment under the corresponding recognition conditions. |
| Seller proceeds after full performance | €900 | Before taxes, other agreed costs and the Seller's own compensation arrangements. |

The two 20/80 splits apply to different amounts. Acquisition alone earns neither price
component. Neither split establishes an automatic cancellation charge.

Payment handles collection, reconciliation, refunds and payouts under the applicable terms.
The Provider and Trainer settle external remuneration under their own agreement.

### 3.4. Commission, risk and commercial continuity

The Seller knows the applicable terms before a sale. A later policy change preserves existing
commitments. Payment reconciles the commission when a refund changes the amount earned.
Tier projections, protection of unsold places and shared commercial pools remain outside the
initial model.

### 3.5. Accessibility and institutional partnerships

A free workshop carries the same duty to provide the promised instruction as a paid course.
An institution may buy places for a group or sponsor a learner under agreed terms. The parties
identify who can allocate places and what evidence of delivery the institution may receive.
A specialist partner would need to assume any credit or insurance risk under a separate
arrangement. TrainingHub makes no blanket promise to cover unpaid invoices.

## 4. Business Value Proposition

### 4.1. Strategic value

TrainingHub helps independent parties make a promise they can understand, deliver and protect
when circumstances change. Northwind can secure places before naming employees. Maya can
choose a suitable Session and keep control of material changes. River Academy can demonstrate
what it delivered even when someone else taught the final eight classes.

### 4.2. Seven pillars of value

| Pillar | What someone should be able to establish |
| --- | --- |
| Trust | Who undertakes the service, who teaches it and who can act for each party? |
| Accessibility | Can someone use a free, shared, sponsored or accessible alternative? |
| Autonomy | Who chooses the Session, accepts a change or authorizes reuse of materials? |
| Protection | What rights survive cancellation, failure or a change of terms? |
| Continuity | Can the learner still reach the agreed educational objective after disruption? |
| Collaboration | Can several parties deliver together without duplicating places or losing accountability? |
| Transparency | Can each party understand the terms, costs, evidence and available review without seeing another party's private information? |

### 4.3. Value by business actor

| Actor | Outcome the actor needs |
| --- | --- |
| Participant | Attend a complete Session, understand changes and seek a remedy. |
| Member receiving an offer of a place | Accept or decline a right, understand its conditions and exercise it without surrendering control to a Sponsor. |
| Trainer | Choose authorized assignments across Providers, retain resource rights and carry a personal teaching history across collaborations. |
| Educational Service Provider | Organize direct or delegated teaching and demonstrate what was delivered. |
| Seller | Know the agreed terms and reconcile proceeds with delivery and refunds. |
| Acquirer | Allocate a group purchase progressively and account for unused units. |
| Funder or Sponsor | Trace contributions and legitimate recovery without acquiring general access to learner records. |
| Community | Express collective demand and collaborate with a responsible Provider while retaining independent governance. |
| Institutional Partner | Coordinate volume, funding, reporting and continuity under explicit authority and limits. |

### 4.4. Strategic differentiation

A learner comparing two offers needs four separate answers. Combining them in one public score
would hide whether a problem belongs to the content, the teaching, the organizer or the
commercial protection.

| Question | Evidence and interpretation |
| --- | --- |
| What happens if delivery fails? | Show included protection, available options and effective coverage separately. Display the guarantor, covered events, limits and exclusions. Preserve a snapshot of acquired rights. |
| How reliably does the Provider deliver? | Separate contractual and delivery responsibilities. Compare fulfillment, attributable cancellations, schedule adherence, continuity, responsiveness and dispute handling. Count a failure once and explain external causes. |
| How did learners experience the course? | Verified Participants assess the version of the content, each Trainer they experienced and Session organization separately. A poor room rating belongs to the organizer. |
| What does the Trainer's history show? | Show general and subject-specific feedback across Providers. Attribute a substitute's intervention to that substitute. Protect reviewers from retaliation and support correction and review. |

An offer can include replacement teaching or a right to reschedule. Show the remedy and its
limits directly. Extra protection cannot buy higher educational ratings or organic placement.

A new Provider with 10 deliveries in 10 Sessions can publish that fact alongside the size
of the sample. Withhold a summary classification until the history is representative.
Insufficient history is neutral. It carries no automatic ranking, pricing or access penalty.
An operational incident needs evidence before it affects reliability, even if a Participant
has already described it in a review.

### 4.5. Contribution to the Core Domain

ESP is the primary **Core Subdomain**. Its five strategic capabilities work together around
the Educational Service Commitment. Their value lies in preserving an individual opportunity
across changes in funding, allocation, teaching and delivery. They provide a business view
across the [capability inventory](00-overview.md#8-business-capabilities).

This classification guides investment. It leaves aggregate and deployment boundaries open.
A new responsibility can stay within its existing context. Revisit the boundary only when
the decisions and language of the activity warrant independent ownership.

### 4.6. Expected business outcomes

Our North Star metric, **Successfully Fulfilled Educational Service Commitments**, counts
individual obligations fulfilled for learners. One **Educational Service Fulfillment Unit** represents
one such obligation for the agreed service. An order for 50 people can yield 50 units. A
Trainer replacement, transfer, additional Funder or second payment creates no additional
outcome. For a composite pathway define the counting unit at acquisition and avoid counting
both the complete pathway and its components.

The primary measure is the number of successfully fulfilled units. Pair it with the share
of eligible units due that the Provider fulfilled as agreed or through an accepted alternative.
A valid substitute who completes Maya's course preserves one outcome. Offering a substitute
without completing the service leaves the outcome open. A refund alone counts as financial resolution
only. Attendance and academic success remain separate observations.

### 4.7. Business value measurement

| Strategic capability | Primary measure and population | What to investigate |
| --- | --- | --- |
| Educational Service Commitment Management | **Commitment Fulfillment Rate** — fulfilled units divided by eligible units due. | Open obligations, established breaches, responsibility and time to resolution. |
| Training Participation Entitlement Management | **Entitlement Exercise Rate** — exercised rights divided by eligible rights reaching a final outcome. | Expiry without a usable opportunity, voluntary non-exercise and recovered rights. |
| Flexible Educational Service Acquisition | **Successful Acquisition Rate** — confirmed commitments divided by eligible acquisition attempts with explicit intent. | Abandonment, processing delays, failed funding and acceptance of allocations. |
| Multi-Actor Educational Service Provision | **Collaborative Service Fulfillment Rate** — fulfilled units divided by eligible units due with multiple provision actors. | Assignment failures, unused shared capacity and disputes compared with similar direct services. |
| Educational Service Continuity | **Educational Continuity Success Rate** — threatened units ultimately fulfilled divided by eligible threatened units. | Time to restore delivery, replacement outcomes and permanent interruption. |

**Worked example.** Of 100 threatened units, 45 reach completion with another Trainer, 20
after accepted rescheduling, 15 through a transfer and 5 through another equivalent service.
Ten more receive a full refund and five remain unresolved.

| Outcome | Units | Share of threatened units |
| --- | ---: | ---: |
| Educational continuity | 45 + 20 + 15 + 5 = 85 | 85% |
| Educational or financial resolution | 85 + 10 = 95 | 95% |
| Still unresolved | 5 | 5% |

Count each learner obligation once in the outcome breakdown. Keep open cases in provisional
reports and record revisions when decisions arrive. Show legitimate exclusions separately.
Distinguish inability to obtain a place from a voluntary decision to decline one. Compare
similar services and segment results by funding, modality, access needs and provision model
where confidentiality permits.

For each measure, record the owner, definition version, observation period, numerator,
denominator, exclusions, evidence, refresh schedule and correction history. Pair outcomes
with safeguards for trust and protection, learning experience, accessibility, Provider and
Trainer sustainability, and financial exposure. A higher completion rate warrants scrutiny
if complaints rise or access to free services falls.

Use the evidence to test Product Goals. For example, a replacement feature can meet its
acceptance criteria when a substitute accepts an assignment. Its value hypothesis is that
more threatened services reach completion without imposing unwanted changes. Compare that
outcome with a baseline, review remaining unmet needs and examine how quickly the team can
test improvements. Numerical targets remain hypotheses until representative observations
support them. Both application styles use the same definitions. Reporting projections draw
on the owning contexts' evidence and leave operational decisions with those contexts.

## Part II — Business Ecosystem

## 5. Business Actors and Roles

[Feature #626](https://github.com/maxime-poulain/TrainingHub/issues/626) · [Actor overview](00-overview.md#6-main-business-actors)

**Status — Target responsibilities.** The examples describe who can make a promise, exercise
a right or resolve a failure. References to current rules mark where implementation already
exists and where a change would be needed.

### 5.1. People and roles

Alex runs a free three-hour Git workshop. Alex offers the workshop as Provider and teaches it
as Trainer. Maya enrolls as Participant. These three roles explain who owes the workshop and
who may attend. The workshop needs no Seller, Sponsor or separate teaching team.

A **Member** uses a TrainingHub account. Identity & Access supplies the account identity.
The same person can teach one Session and attend another, subject to Scheduling's
[eligibility rules](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#eligibility-and-uniqueness)
(ENR-09 and ENR-17). Teaching a Session gives Alex no right to enroll in it.

### 5.2. Organizations and communities

An organization can promise a service, buy places or sponsor learning. A Community can
organize demand for a workshop. Before accepting a commitment, identify the individual or
organization responsible for it and establish who can act for that party.

If Northwind's training manager leaves, Northwind still owns its purchase. Its next
authorized manager can allocate the remaining units. Northwind resolves internal disputes
and succession. TrainingHub checks the authority presented for the next action.

### 5.3. Trading names and rights

An Offering can display a brand alongside the identity of the responsible party. Sharing
a brand gives a Provider no authority to sell another Provider's course or reuse its
materials. A Rights Holder or authorized Licensor determines permitted use. ESP checks
whether the proposed service can still be delivered when a permission changes.

### 5.4. Providers and Sellers

River Academy offers a paid course that Northwind buys for its employees. Before purchase,
Northwind and its learners should be able to answer three questions.

| Question | Role | Responsibility |
| --- | --- | --- |
| Who owes the course? | Contracting Provider | River Academy remains accountable for the promised service, including when it delegates teaching. |
| Who organizes instruction? | Delivering Provider | River Academy or its delivery partner arranges the teaching team and continuity. |
| Who sells the course? | Seller | River Academy acts as the authorized Seller in this example. It honors the sale terms and bears responsibility for refunds due. |

An individual Provider may engage another Trainer. When different parties undertake the
sale and the educational commitment, the Offering identifies each party and explains where
to raise a claim. TrainingHub provides one entry point and routes the claim to the responsible
party. The learner should not have to resolve a disagreement between the parties first.

### 5.5. Educational professionals

The **Trainer** delivers instruction. Responsibilities depend on the teaching arrangement.

| Responsibility | When it matters |
| --- | --- |
| Principal Trainer | Coordinates the educational work and the handover when teaching changes. A solo Trainer covers this responsibility. |
| Co-Trainer | Teaches an agreed part of the course and remains accountable for that contribution. |
| Replacement Trainer | Takes over assigned teaching with the qualifications, permissions and information needed to continue. |
| Additional contributions | A guest contributes expertise, an assistant supports activities and an authorized assessor evaluates work. Availability for cover alone grants no teaching access. |

If Alex becomes unavailable after four classes, River Academy checks whether a qualified
replacement can use the materials and teach the remaining classes. Scheduling confirms the
assignment and availability. ESP assesses whether the change preserves the promise made to
Maya. The participants need a continuity decision. Alex's private circumstances and any pay
dispute with River Academy remain outside that decision.

### 5.6. Acquisition and funding actors

| Role | Decision in Northwind's purchase | Limit |
| --- | --- | --- |
| Acquirer | Northwind accepts the Offering and allocates its units. For a paid acquisition it is also the Purchaser. | Allocation follows the agreed conditions and respects rights already granted. |
| Payer | Northwind authorizes payment for the order. | Payment alone confers no authority to reassign a place. |
| Sponsor | Northwind undertakes to cover the cost for its employees. | Sponsorship alone gives no access to individual grades. |
| Participant | Maya holds a confirmed Enrollment for the Session she selected. | Participation alone creates no obligation to pay Northwind's invoice. |

**Before enrollment.** Northwind can buy 50 units before naming anyone. An invitation can
await registration. Once granted, the right belongs to the identified Member. Maya may
hold it before choosing dates. Scheduling confirms the Enrollment for the whole Session
(ENR-01) and checks [calendar conflicts](../Scheduling/business-rules/availability-travel-and-calendars.md)
(USR-17). A rejected attempt leaves the right available.

**Before attendance.** The target model requires one signed, immutable Participant Agreement
per person and Session. It explains conduct, resource use, assessment criteria and any
authorized reporting to the Sponsor, including recipients. Maya can hold a confirmed
Enrollment while signature is pending. She may attend only after signing. Employment
decisions stay with Northwind.

This requires coordination with Scheduling. Today [DEL-11 and DEL-14](../Scheduling/business-rules/delivery-capacity-rooms-and-closures.md)
make joining details available through active enrollment and confirmation. A signature check
would have to cover both routes. The existing Enrollment remains the source of participation.

**During delivery.** If the terms permit it, Northwind can substitute another eligible
employee once per acquired place after the Session starts. Preserve Maya's place until the
replacement is secured and Maya accepts the consequences. The replacement signs
a separate agreement and can attend only the remaining classes. The change is final. Maya
cannot return to that Session. Each person's attendance and assessments remain their own,
and the agreed price stands. This target operation differs from [ENR-62](../Scheduling/business-rules/waiting-lists-invitations-and-transfers.md),
where the same learner transfers to another Session before teaching starts.

### 5.7. Acting on behalf of another party

A Member can act personally or for an organization or another person. For each consequential
decision, identify the acting Member, the party bound, the authority in force and the outcome.
Authority may follow from a verified legal capacity or an explicit delegation. A delegate
cannot pass it on. The scope of each power is independent.

For example, Sophie can buy places for Northwind. Thomas can allocate them. Neither action
authorizes access to Maya's results or allows either manager to sign her personal agreement.
If Sophie leaves after purchase, the order stands. Anyone requesting a change must have
authority at the time of that decision. ESP uses the authority established by its owner
and applies the conditions of the educational commitment.

### 5.8. Platform Operator

TrainingHub operates the marketplace. It makes the responsible parties, qualifications,
terms and remedies visible. A course listing should distinguish a Trainer's declared
experience from a verified credential. TrainingHub may teach people how to use the platform
and meet its requirements. Independent Providers remain responsible for their own courses.

When delivery fails, TrainingHub can prevent further harm, coordinate a replacement or
review a claim. If the responsible party cannot act, intervention stays within the authority
granted by the marketplace terms. TrainingHub answers for its own errors. A claim involving
its own interests requires impartial review. Teaching professionals retain responsibility
for academic judgments.

**Who decides what happens to Maya?** If the proposed replacement cannot teach in the agreed
language, Maya can decline the change. River Academy still owes a remedy. Scheduling supplies
the facts about the affected classes. ESP determines whether an alternative or refund is due
under the accepted conditions. Payment calculates and executes the authorized settlement.
A refund may resolve the claim even when Maya never finishes the course.

A **Platform Administrator** acts for the operator within assigned powers. An administrator
with a personal stake must step aside. Decisions requiring independent approval cannot be
self-approved. The current [administration rules](../IdentityAndAccess/business-rules/administration.md)
(ADM-01 and ADM-05) separate administrative accounts from teaching and personal enrollment.
This model preserves those restrictions.
