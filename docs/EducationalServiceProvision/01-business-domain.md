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

A Provider can include extra support or offer an optional guarantee for a separate price.
The Acquirer needs to know the guarantor, covered event, exclusions, duration, cost, remedy
and limits before agreeing. Existing protections remain available without an extra purchase.
An optional guarantee requires explicit acceptance. A later purchase depends on remaining
educational value, progress and known risks. A temporary reservation of terms alone cannot
cover an event that has already occurred. If confirmation arrives late, the assessment uses
evidence of when the financial commitment became binding.

TrainingHub normally acts as **Commitment Protector**. It coordinates continuity, explains
remedies and provides independent review. It acts as **Service Guarantor** only for an
explicit promise backed by available educational capacity, dedicated funds or enforceable
external coverage. The promise specifies a fallback if the first remedy fails. Financial
guarantees require legal assessment and, where necessary, an authorized partner. The initial
scope excludes independent underwriting of insurance by TrainingHub.

A platform error creates a separate remediation question, even for someone without extra
coverage. If a processing failure costs Maya a valid opportunity, TrainingHub first seeks
to restore her right or obtain equivalent delivery. A willing Provider can reserve capacity
under a Remediation Capacity Agreement. The parties distinguish compensation for availability
from payment for teaching and account for recovered capacity if the place sells again.
A single loss cannot justify two recoveries.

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
| Shared distribution | Several Contracting Providers can offer the same Session on different terms. Each answers for its own commitments. One Delivering Provider coordinates that Session. |
| Composite service | A Provider promises a pathway with required components, choices or prerequisites. A missing component can affect the value of the whole pathway. |

A Session Distribution Agreement distinguishes exclusive allocations, a shared pool and
capacity reserved for protected purposes. For a Session with 30 places, two allocations of
10 and a shared pool of 10 exhaust the capacity. Both partners may advertise access to the
pool. Neither can independently promise all ten places once another partner has used one.
Scheduling confirms operational availability. ESP assesses which outstanding promises the
remaining capacity can support. A quota or favorable commission never creates an extra seat.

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

Suppose Maya pays €1,200 herself. Northwind later reimburses €700 externally and a foundation
contributes €300. Maya remains the original Payer and bears €200. A **Funding Substitution**
replaces an existing share of the burden. A **Funding Contribution** adds a share to the
arrangement. Neither operation creates another place, changes the Enrollment or grants access
to Maya's grades.

The initial external model records declarations, confirmation and disputes. Platform-managed
contributions would require authorized payment arrangements. Until replacement funding is
confirmed, the original arrangement remains visible. Three decisions remain separate.

| Decision | Example |
| --- | --- |
| Service Refund | If €600 is due and proportional allocation applies, the economic shares are €100 for Maya, €350 for Northwind and €150 for the foundation. |
| Refund execution | An external reimbursement alone gives no authority to redirect the payment. The authorized circuit may return €600 to Maya, leaving the parties to settle their external shares. |
| Funding Recovery | A funding condition may require a separate repayment. Credit amounts the Funder already recovered against that obligation and allow review of disputed responsibility. |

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
component. Neither split establishes an automatic cancellation charge. A Completion Reserve
temporarily delays part of a payout while exposure remains. It is separate from coverage for
a specific guarantee. Releasing either reserve creates no second commission.

Payment handles collection, financial reconciliation, refunds and progressive payouts under
the applicable terms. In the initial External Compensation model the Seller pays the Trainer
under a separate agreement. TrainingHub can assist with a dispute without guaranteeing that
external remuneration.

### 3.4. Commission, risk and commercial continuity

The Seller bears the commission once for each eligible economic consideration. Free services
generate no transaction commission. The standard design starts at 10% and decreases marginally
to 5% as the same legal Seller earns eligible turnover over its annual period. Crossing a
threshold affects the next tranche. The earlier tranches keep their rates.

| Business question | Commercial treatment |
| --- | --- |
| What can a Seller budget for? | Acquisition fixes a protected maximum schedule. More favorable rates can apply as value is earned. A temporary improvement does not permanently lower the original ceiling. |
| Can future work affect a quote? | A risk-weighted share of eligible outstanding work can improve the projection for a new acquisition. As delivery earns turnover, the corresponding reservation falls. The same value enters the projection once. |
| What happens at year-end? | Annual recognized turnover starts again. Reassess outstanding reservations under a transitional cap. Keep existing protections and recognize subsequent delivery in its actual period. |
| What happens after a refund? | Reverse the affected commission on its historical terms. Responsibility and conforming delivery limit retention, capped by the eligible value the Seller keeps. A full price refund leaves no commission. Correct future tier eligibility while protecting unrelated good-faith commitments. |
| What if a new policy costs more? | Give notice, explain the impact and obtain explicit acceptance from an authorized representative. A Seller who declines can finish existing services and collect amounts due while winding down affected sales. |

An adverse policy change also affects the economics of places already advertised. A snapshot
at announcement limits transitional protection to genuine published capacity and its original
value. For Sellers accepting the new policy, eligible unsold places retain limited protection
for up to 90 calendar days from activation. Sales during notice consume that capacity.
Increasing the room size cannot expand the historical allowance.

Shared distribution combines individual access to protection with a common pool. Equal
opportunity carries more weight than relevant sales history. A newcomer receives neutral
treatment. Unused allocations return progressively to the pool. A Seller that runs out of
protection can still sell an available place on current terms. Every allocation remains
subject to actual commercial capacity.

### 3.5. Accessibility and institutional partnerships

TrainingHub absorbs ordinary processing and scheduled payout costs. Only a disclosed,
authorized exceptional cost can give rise to an additional Seller contribution. Multiple
legitimate Funders do not create multiple commercial commissions. The economics of small
payments may justify grouped purchases or budgeted support for low-cost workshops.

Educational Accessibility Support can cover processing costs, reduce commission or waive it.
Reserve the approved support before confirming the acquisition. An exhausted budget affects
future offers. Waiving commission gives TrainingHub no authority over the learner. Funding
the acquisition itself would create a separate Funder role.

An Institutional Seller, Acquirer, Funder or Distribution Network can negotiate a time-limited
agreement. Document its scope, authorization, review and exit terms. Concessions cannot waive
identity checks, personal rights, impartial review or protection against double recovery.
A rate below the ordinary institutional floor of 3% requires an explicit strategic case,
independent approval and sustainable economics or identified funding for the exposure.

A forecast informs negotiations. A best-efforts undertaking concerns the actions promised.
Only a firm volume commitment supports the agreed shortfall calculation. Assess responsibility,
neutralize justified disruption and allow review. A capped adjustment recovers part of the
benefit actually granted. Separately documented, unrecovered investments may have their own
remedy. Neither mechanism permits charging twice for a loss or diverting protected funds.

These examples explain the commercial choices. Detailed thresholds, exceptions, calculation
rules and evidence belong in the chapters assigned by the
[documentation conventions](../conventions/documentation-structure.md).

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
| Beneficiary | Accept or decline a right, understand its conditions and exercise it without surrendering control to a Sponsor. |
| Trainer | Choose authorized assignments across Providers, retain resource rights and carry a personal teaching history across collaborations. |
| Educational Service Provider | Organize direct or delegated teaching and demonstrate what was delivered. |
| Seller | Forecast costs, understand reserves and reconcile proceeds with earned value. |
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

Standard Protection, Enhanced Protection, Guaranteed Continuity and Comprehensive Protection
describe progressively broader contractual coverage. A cap of €5,000 on a €12,000 exposure
must be visible as partial financial protection. Free services can qualify on applicable
dimensions. Protection cannot buy higher educational ratings or organic placement.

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
Commission, guarantee, funding and reputation management are candidates for further analysis.
Their complexity alone does not justify separate Bounded Contexts. Current ownership remains
in force until a separate decision changes it.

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
