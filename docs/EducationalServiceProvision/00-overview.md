# Educational Service Provision overview

[Bounded context guides](../README.md) · [Documentation guide](#13-documentation-guide)

**Status — Approved strategic direction.** This chapter describes the target business model for
Educational Service Provision (ESP). For the behavior available on `master`, consult the
[functional rules and their evidence](../functional/README.md) and the [current context map](../strategic-design/context-map.md).
TrainingHub illustrates the same decisions in two application styles. Start with a free
workshop and add a group purchase to see why a right to training can precede a seat.
The target model describes business decisions. It requires no live payments, verification
services or separate application for each capability.

## Contents

1. [Introduction](#1-introduction)
2. [Business Context](#2-business-context)
3. [Purpose](#3-purpose)
4. [Strategic Importance](#4-strategic-importance)
5. [Business Model](#5-business-model)
6. [Main Business Actors](#6-main-business-actors)
7. [Core Business Concepts](#7-core-business-concepts)
8. [Business Capabilities](#8-business-capabilities)
9. [Responsibilities and Boundaries](#9-responsibilities-and-boundaries)
10. [Relationships with Other Bounded Contexts](#10-relationships-with-other-bounded-contexts)
11. [Guiding Business Principles](#11-guiding-business-principles)
12. [Scope and Non-Goals](#12-scope-and-non-goals)
13. [Documentation Guide](#13-documentation-guide)

## 1. Introduction

An employer pays for a course. An employee chooses a September session. The Trainer becomes
unavailable after the fourth class. Who owes the employee a place? Can the employer give it to someone else?
If the course cannot go ahead, who decides whether a refund is due?

Educational Service Provision is the **Bounded Context** in which TrainingHub answers those
questions. A bounded context gives business terms a precise meaning and identifies who can make
each decision. ESP tracks what a Provider promised, who holds the resulting rights, what the
Provider delivered and what the parties can do when circumstances change.

This guide follows one example throughout. Northwind buys places for its employees from River
Academy. Maya accepts one place and later chooses a session taught by Alex.

## 2. Business Context

A **Training** describes what someone teaches. A **Training Session** is one delivery of that
Training to a group. An **Occurrence** is one scheduled part of the Session. Under
[Scheduling rule ENR-01](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#eligibility-and-uniqueness), a Member enrolls in the whole Session.

The marketplace also needs to account for the time before enrollment. Northwind may know how
many people it wants to train months before it knows their names. Maya may need a choice of dates.
River Academy may engage several Trainers and license teaching materials from another organization.
A seat count alone cannot tell Northwind which opportunities River Academy owes its employees.

The same questions arise when a volunteer teaches a free workshop. People still set aside time,
places are limited and a cancellation can disrupt a learning path. Free and paid services share
the same standards of accountability and protection.

## 3. Purpose

ESP lets the parties answer three questions throughout the life of a service.

- **Before commitment**, can the Provider offer the service on these terms, with the necessary
  authority, teaching resources and capacity?
- **Once a commitment exists**, who may allocate, accept and exercise each right, and which conditions
  did each party accept?
- **During and after delivery**, which obligations did the Provider fulfill, which remain open
  and what remedy is appropriate if delivery falls short?

A reviewer should be able to reconstruct the answer for Maya even after River Academy changes
its public offer, replaces Alex or stops accepting new customers.

## 4. Strategic Importance

TrainingHub operates as a **Managed Educational Marketplace**. The platform sets participation
standards, protects acquired rights and provides a route to review. Each Provider remains
accountable for its own service. TrainingHub acts as Platform Operator and does not become
the Seller merely by facilitating a transaction.

Governing educational commitments is part of the **Core Domain**. A key measure of success is
whether a learner had a real opportunity to complete the service as agreed. That requires
a history of available dates, accepted changes, prerequisites and delivery across components.
It also gives Providers a way to demonstrate that they honored their promises.

## 5. Business Model

A volunteer can offer and teach a free workshop. A paid course adds a Seller, the
Contracting Provider authorized to sell it. Both Providers accept responsibility when
they first offer a service. Further checks depend on their activity.

River Academy can arrange teaching itself or delegate it to one Delivering Provider.
That partner can engage Trainers but cannot delegate delivery again. River Academy
still owes the course to Northwind and its learners. Payment would handle collection,
commission and refunds. Alex and River Academy handle Alex's pay separately.

### Two ways to establish a commitment

A direct Enrollment can establish the commitment for a free workshop. A purchase or
a right that must survive independently of enrollment needs a separate acquisition.
See [the two paths](01-business-domain.md#64-acquisition-relationship).

### Buying capacity for a group

Northwind buys 50 units. Allocating one to Maya leaves 49 to allocate. It creates
neither another sale nor a seat on a particular date. Scheduling confirms the seat.
The [pricing example](01-business-domain.md#33-what-the-seller-earns) shows when
River Academy earns the fees for availability and teaching.

## 6. Main Business Actors

Roles describe a party's responsibilities in a specific relationship. One Member can teach for
one Provider, acquire a course from another and receive sponsorship from an employer.
See [Business Actors and Roles](01-business-domain.md#5-business-actors-and-roles) for examples.

| Actor | Responsibility in the target model |
| --- | --- |
| Member | Holds a TrainingHub identity and can exercise different roles across services. |
| Educational Service Provider | An individual or organization accountable for the service. River Academy is the Provider even when Alex teaches every class. |
| Seller | The Contracting Provider acting under its authorization to sell its own service. It honors the sale terms and bears responsibility for refunds due. |
| Trainer | Delivers instruction and exercises the agreed teaching responsibilities. Alex can collaborate with several Providers. |
| Rights Holder | Controls specified rights over a resource. An authorized Licensor can grant usage rights within that authority. |
| Acquirer / Purchaser | Acquires a service for itself or others. Northwind is the Acquirer and, because this service is paid, the Purchaser. |
| Payer | Executes or authorizes payment. Northwind can pay directly, or Maya can pay and seek reimbursement. |
| Sponsor | Undertakes to fund a third party. Northwind remains the Sponsor in either payment arrangement. |
| Participant | Holds a confirmed Enrollment for a particular Session in Scheduling. Maya can hold an entitlement before becoming a Participant. |
| Member acting for another party | Acts within verified authority. Northwind remains responsible for a purchase its manager makes on its behalf. |
| Community | Can bring Members together around an educational activity. An authorized party must be able to contract for the group. |
| Platform Operator | Sets marketplace safeguards, oversees compliance and provides independent review where needed. |

Funding alone gives Northwind no general permission to read Maya's results or medical evidence.
Payment follows the authorized refund route. An employer reimbursement outside TrainingHub
does not redirect a refund or change the recorded Payer.

## 7. Core Business Concepts

### From an offer to a personal right

| Concept | Meaning |
| --- | --- |
| Educational Service Offering | The Provider's published terms for a service, including content, price, eligibility, availability and remedies. Different Providers can offer the same Training. |
| Educational Service Commitment | The promise established by a confirmed acquisition or direct Enrollment. It preserves the accepted terms and records agreed changes independently of the current Offering. |
| Acquisition Unit | One acquired unit of service. It can remain available while Northwind decides who will benefit. |
| Educational Service Allocation | The assignment of a unit to an intended learner under an Allocation Policy. Acceptance and activation can occur at different times. |
| Educational Service Entitlement | A right granted to an identified Member under the Commitment. An obligation identifies what a responsible party owes in return. |
| Training Participation Entitlement | A right covering a whole eligible Session. A failed attempt to enroll leaves it available. An agreed substitution can change who attends the remaining classes. |
| Educational Service Schedule Baseline | The schedule accepted for a Participant, against which ESP assesses later changes. A materially different schedule becomes the new baseline through explicit acceptance. |

An invitation can expire while the acquired unit remains available for another employee.
An extension can protect a recipient who started registration or verification in time. Once Maya accepts, the allocation policy
limits recovery to the agreed grounds and protects her more strongly as delivery progresses.
Funding the course gives Northwind no unrestricted right to take her place back.

### Selecting and attending a Session

A service may cover one Training or a pathway of several. A learner may choose some
dates now and others later. Each Enrollment covers a whole Session. If a missing
prerequisite blocks a promised certification, assess the effect on the entire pathway.

```mermaid
flowchart TD
    A["Northwind acquires a unit"] --> B["Northwind invites Maya"]
    B -->|Declined or expired| C["Unit available for reassignment"]
    B -->|Accepted| D["Check activation conditions"]
    D -->|Satisfied| E["Maya can exercise her entitlement"]
    E --> F["Maya chooses an eligible Session"]
    F -->|No place available| E
    F -->|Scheduling confirms Enrollment| G["Maya is a Participant"]
    G -->|Eligible cancellation and reinstatement| E
    G -->|Maya signs the Session agreement| I["Maya may attend"]
    I -->|Delivery recorded| H["ESP assesses fulfillment"]
```

Ending an Enrollment, restoring a right and ending the original Commitment are separate
decisions. Timing can affect which remedies remain available. A materials license can
outlast participation.

### Establishing fulfillment

Compare current and credible future capacity with outstanding promises. The same seat cannot support two simultaneous promises. A **Genuine
Participation Opportunity** must be usable by the learner on the agreed terms. A Session
already full when Maya receives notice does not establish that she had a choice.

When an unused right reaches its deadline, ESP assesses why. It distinguishes a Provider's
failure to offer suitable opportunities, a learner's decision not to use them, exceptional
personal circumstances and external disruption. Unclear evidence calls for review. If the terms allow compensation,
apply the agreed limits and deduct recovered losses and earlier compensation.

## 8. Business Capabilities

A capability describes what the business can accomplish. This inventory defines all 17 identifiers.
[Business Capabilities](01-business-domain.md#7-business-capabilities) connects the five
families to decisions and outcomes. The groupings leave implementation choices open.

| ID | Capability | Business outcome |
| --- | --- | --- |
| **Provider Management** | | |
| ESP-BC-001 | Provider Registration and Eligibility Management | Identify who can assume and retain responsibility for a service. |
| ESP-BC-002 | Seller Authorization Management | Check whether the Contracting Provider may sell its own service. Preserve existing obligations. |
| ESP-BC-003 | Commercial Authority Verification | Verify authority to bind the Provider for this action, using the mandate established by its owner. |
| **Educational Collaboration** | | |
| ESP-BC-004 | Educational Collaboration Management | Agree who teaches and who arranges cover. External employment and pay stay with the parties. |
| ESP-BC-005 | Educational Delivery Authorization Management | Check that the planned delivery falls within collaboration and resource permissions. |
| **Educational Service Management** | | |
| ESP-BC-006 | Educational Service Offering Management | Define, revise and withdraw terms for an identifiable Provider. |
| ESP-BC-007 | Educational Service Composition Management | Combine services while preserving prerequisites, choices and essential components. |
| ESP-BC-008 | Educational Service Pricing Management | Define free or paid terms and preserve the price agreed at acquisition. |
| ESP-BC-009 | Educational Service Publication and Availability Management | Decide when to offer the service. Scheduling alone confirms Session capacity. |
| **Educational Service Commitments** | | |
| ESP-BC-010 | Educational Service Commitment Management | Preserve the terms accepted at acquisition or direct enrollment and track what remains due. |
| ESP-BC-011 | Educational Service Entitlement Management | Protect individual rights when they need to exist independently of enrollment. |
| ESP-BC-012 | Educational Service Fulfillment Management | Compare delivery and genuine opportunities with the promises made. |
| ESP-BC-013 | Participation Flexibility and Cancellation Management | Handle selection changes, cancellation and reinstatement consistently. |
| ESP-BC-017 | Educational Service Acquisition and Allocation Management | Verify authority to acquire or allocate. Support individual purchases, gifts and group orders when a separate acquisition is needed. |
| **Service Assurance and Governance** | | |
| ESP-BC-014 | Educational Service Continuity Management | Preserve learning through substitution, rescheduling or alternative delivery. |
| ESP-BC-015 | Educational Service Dispute and Resolution Management | Review claims impartially and decide appropriate educational remedies. |
| ESP-BC-016 | Provider Compliance and Performance Management | Distinguish verified failures from untested claims and respond proportionately to recurring problems. |

## 9. Responsibilities and Boundaries

ESP owns decisions about Provider qualification, collaboration authority, offers, acquisition
and allocation, educational rights, fulfillment and remedies. A useful boundary test is to
ask **which decision would change if the accepted terms changed but the facts stayed the same?**

Suppose Alex cannot teach in September. Scheduling reports the affected dates. Educational
Content Management determines whether the substitute can use Alex's materials. ESP checks
the collaboration agreement and compares the proposed delivery with Maya's accepted terms.

- If an authorized substitute can deliver the promised service, River Academy can preserve
  continuity. Authorization to teach and permission to use the manual must both hold.
- If the change amounts to **Material Rescheduling**, Maya decides whether to accept it.
  Her refusal follows the protection for changed terms. Treating it as a voluntary late
  cancellation would assign responsibility to the wrong party.
- If continuity fails, ESP decides whether Maya can exercise a restored right or whether
  the parties are entitled to a refund. Payment determines the amount, recipients and
  settlement under the applicable financial obligations.

Provider Management, Educational Service Management and Educational Service Fulfillment are
useful internal groupings. Their boundaries can evolve as the team discovers which decisions
must stay consistent together.

## 10. Relationships with Other Bounded Contexts

This map identifies needed information. Organization, Community and content labels
identify sources of authority. A worked example can state those facts directly. See the
[current context map](../strategic-design/context-map.md) for implemented ownership.

The arrows in this **target context map** show the main direction of business information.
The two-way links indicate decisions that depend on feedback from delivery or settlement.
The map does not prescribe a network topology.

```mermaid
flowchart TD
    IA["Identity & Access"] -->|Identity status| ESP["Educational Service Provision"]
    OM["Organization Management"] -->|Representation| ESP
    CA["Catalog"] -->|Training definitions| ESP
    CO["Community"] -->|Membership| ESP
    EC["Educational Content Management"] -->|Usage rights| ESP
    ESP -->|Participation authority| SC["Scheduling"]
    SC -->|Enrollment and delivery| ESP
    ESP -->|Terms and remedies| PA["Payment"]
    PA -->|Settlement status| ESP
```

| Context | Authoritative facts or decisions | How ESP uses them |
| --- | --- | --- |
| Identity & Access | Member identity, verification and account protection | Determine eligibility without collecting identity documents again. |
| Organization Management | Legal identity, membership and representation | Check whether a person can act for an organization before applying commercial permissions. |
| Catalog | Training definitions, learning objectives and Trainer profiles | Describe what a Provider may include in an offer. |
| Community | Community status, membership and governance | Apply eligibility conditions for a community program. |
| Educational Content Management | Resources, versions, rights claims, licenses and collaborative agreements | Check whether the service can be delivered and reassess affected promises when rights change. |
| Scheduling | Sessions, Occurrences, calendars, operational assignments, seats, Enrollments and attendance | Relate a personal right to a real place and assess actual delivery. |
| Payment | Financial obligations, transactions, commissions, reserves, payouts and refunds | Apply funding conditions and follow the outcome of an authorized remedy. |

Each context interprets facts in its own language. A suspended Seller may retain personal
participation rights. A withdrawn Offering leaves historical Commitments intact. Integration
contracts must preserve these independent lifecycles and distinguish decisions that need
immediate confirmation, such as seat allocation, from updates that can arrive later.

## 11. Guiding Business Principles

Use these principles to explain a rule or resolve a new scenario. Detailed thresholds,
exceptions and calculations belong in [Business rules](05-business-rules.md).

| ID | Principle | How it guides a decision |
| --- | --- | --- |
| **Educational Accessibility and Autonomy** | | |
| ESP-GP-001 | Equal Recognition of Free and Paid Educational Services | Protect quality, accountability and access to remedies regardless of price. |
| ESP-GP-002 | Freedom of Educational Service Provision | Allow multiple collaborations within professional, legal and contractual limits. |
| ESP-GP-003 | Learner Autonomy and Informed Consent | Obtain informed consent for material changes to personal rights or obligations. |
| **Responsibility and Governance** | | |
| ESP-GP-004 | Explicit and Accountable Responsibilities | Identify one responsible Provider even when others perform the work. |
| ESP-GP-005 | Explicit Authority and Controlled Delegation | Limit each representative to the scope, purpose and duration of the authority granted. |
| ESP-GP-006 | Proportional and Risk-Based Governance | Scale verification, review and restrictions to the risk of the activity. |
| **Educational Commitments and Protection** | | |
| ESP-GP-007 | Protection of Acquired Educational Rights | Preserve accepted terms against unauthorized or retroactively adverse changes. |
| ESP-GP-008 | Integrity of Educational Participation | Protect the right to a complete Session and the coherence of a learning pathway. |
| ESP-GP-009 | Effective Fulfillment of Educational Commitments | Require evidence of genuine opportunities and delivery before closing an obligation. |
| **Economic Fairness and Transparency** | | |
| ESP-GP-010 | Transparent Educational and Commercial Conditions | Explain prices, restrictions, deadlines and possible charges before commitment. |
| ESP-GP-011 | Economic Consideration for Effective Commitments | Recognize delivery, guaranteed availability or eligible losses once for each economic commitment. |
| ESP-GP-012 | Proportionate and Equitable Remedies | Weigh responsibility, timing, avoided losses and exceptional circumstances. |
| **Trust, Collaboration and Continuity** | | |
| ESP-GP-013 | Respect for Intellectual Property and Authorized Use | Verify that rights cover the actual use, including by a substitute. |
| ESP-GP-014 | Educational Service Continuity | Seek reasonable ways to preserve the learning objective when delivery changes. |
| ESP-GP-015 | Impartiality, Traceability and Right to Review | Record material decisions, explain them to affected parties and offer independent review. |

### Principle precedence and conflict resolution

When principles compete, consider the interests in this order.

1. Mandatory legal obligations, safety and protection of people.
2. Fundamental rights, confidentiality and legal permissions.
3. Contractual commitments and acquired educational rights.
4. Educational continuity and pedagogical integrity.
5. Fairness and legitimate economic interests.
6. Commercial freedom and operational flexibility.
7. Administrative and technical efficiency.

For example, continuity cannot authorize use of an unlicensed manual. Find an authorized
alternative and assess the effect on the learner. Where interests have equal priority,
document the circumstances, explain the decision and preserve the right to review.

## 12. Scope and Non-Goals

### Business scope and supported models

ESP covers the life of a service from Provider qualification through fulfillment, resolution
or termination. A Provider can offer public or private instruction, in person, online with
a Trainer, or in a hybrid or blended format. The model accommodates simple and composite
services, fixed and deferred choices, free participation, paid purchases and shared funding.

Scenarios include individual purchases, gifts, employer programs, collective orders, sponsored
places, institutional training and community workshops. The parties' actual roles determine
their obligations. An organization can fund learning without providing it.

### Explicit exclusions

The responsibilities in [the context map](#10-relationships-with-other-bounded-contexts)
remain with their owners. ESP also excludes the following activities.

- **Human resources administration.** Employment status may affect eligibility. Payroll,
  leave administration and employment disputes remain outside ESP.
- **Academic evaluation and certification.** ESP can promise access to an exam and act on
  its outcome. Examiners determine grades, competence and the award of credentials.
- **Legal adjudication.** Platform review governs use of TrainingHub. Courts and competent
  authorities retain their jurisdiction.
- **General commerce and accounting.** Materials can support instruction. Unrelated retail,
  general banking, accounting and enterprise administration fall outside the educational mission.
- **Specialist finance.** External specialists handle credit assessment, lending, insurance
  and debt collection where needed. A paid course does not imply a platform payment guarantee.
- **Internal affairs.** Organizations resolve ownership, succession and employment disputes.
  ESP needs an authorized contact and a response to interrupted teaching.

### Deferred work and scope evolution

The examples leave subscriptions, shared funding arrangements, international provision
and fully self-paced learning for later discovery. The effect of absence or departure
on a separate purchase also needs a decision. Scheduling already distinguishes
[withdrawal before the first start](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#withdrawal-and-enrollment-history)
from [permanent departure after teaching begins (ENR-58)](../Scheduling/business-rules/pricing-refunds-and-departure.md#permanent-departure).
Personal absence alone creates no refund under [FIN-13](../Scheduling/business-rules/pricing-refunds-and-departure.md#refund-calculation-and-delivery-evidence).

## 13. Documentation Guide

Read [chapter 01](01-business-domain.md) for the worked examples and
[the current map](../strategic-design/context-map.md) for what both stacks implement.
Chapters 02–14 are reserved. Use the [shared chapter guide](../conventions/documentation-structure.md)
to find where future decisions belong.

Keep the existing principle and capability IDs. For example, ESP-GP-008 explains why
ESP-BC-011 protects a whole Session. [ENR-01](../Scheduling/business-rules/enrollment-withdrawal-and-history.md#eligibility-and-uniqueness)
describes the existing Enrollment rule. It stays in Scheduling.

The [business rule registry](../conventions/artifact-identification.md#permanent-business-rule-ids)
requires a recorded decision before assigning a permanent rule ID here. Educational
Service Provision and Educational Content Management both yield `EDU`.
Follow [traceability conventions](../conventions/traceability.md) to distinguish approval
from implementation and link rules to their scenarios, tests and issues.
