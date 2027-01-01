# Educational Service Provision overview

[Bounded context guides](../README.md) · [Documentation guide](#13-documentation-guide)

**Status — Approved strategic direction.** This chapter describes the target business model for
Educational Service Provision (ESP). For the behavior available on `master`, consult the
[functional rules and their evidence](../functional/README.md) and the [current context map](../strategic-design/context-map.md).
Later chapters in this guide are being written as discovery progresses.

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

An employer pays for a course. An employee chooses a September session. The trainer becomes
unavailable in August. Who owes the employee a place? Can the employer give it to someone else?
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

- **Before acquisition**, can this Provider offer the service on these terms, with the necessary
  authority, teaching resources and capacity?
- **After acquisition**, who may allocate, accept and exercise each right, and which conditions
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

An individual or organization can become an Educational Service Provider when it first needs
to offer a service. **Just-in-Time Provider Registration** asks the applicant to accept the
responsibilities of that role. **Progressive Onboarding** adds checks as the activity warrants
them. Publication of a paid offering requires a valid Seller Authorization.

For paid services, the Payer authorizes or executes payment. Payment handles collection, commission,
settlement and refunds. River Academy pays Alex under their separate agreement. TrainingHub
does not calculate the Trainer's external earnings or guarantee that remuneration.

### Buying capacity for a group

Under **Hybrid Volume Acquisition**, Northwind can commit to a minimum volume and add flexible
units. The accepted policy governs returns of unused flexible units. River Academy must cover
both kinds while they remain outstanding. Putting an employee's name on a unit does not increase
the number of places owed.

**Dual-Component Acquisition Pricing** distinguishes the value of guaranteed availability from
the value of teaching. For a unit priced at €1,000 under the standard 20/80 split, €200 covers
the **Capacity Reservation Fee** and €800 covers the **Educational Delivery Fee**. The Provider
earns the first component by maintaining the promised capacity and the second through delivery.
Acquisition alone earns neither component. The split applies where the offer includes a distinct
reservation commitment. It is not a universal cancellation charge.

## 6. Main Business Actors

Roles describe a party's responsibilities in a specific relationship. One Member can teach for
one Provider, acquire a course from another and receive sponsorship from an employer.
See [Business Actors and Roles](01-business-domain.md#5-business-actors-and-roles) for examples.

| Actor | Responsibility in the target model |
| --- | --- |
| Member | Holds a TrainingHub identity and can exercise different roles across services. |
| Educational Service Provider | An individual or organization accountable for the service. River Academy is the Provider even when Alex teaches every class. |
| Seller | The party authorized to sell the service and responsible for the commercial terms and refunds due. River Academy also sells this course. |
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
A refund decision must also account for who funded the acquisition and any settlement already
made between the parties.

## 7. Core Business Concepts

### From an offer to a personal right

| Concept | Meaning |
| --- | --- |
| Educational Service Offering | The Provider's published terms for a service, including content, price, eligibility, availability and remedies. Different Providers can offer the same Training. |
| Educational Service Commitment | The agreement created on acquisition. It preserves the accepted terms and subsequent agreed changes independently of the current Offering. |
| Acquisition Unit | One acquired unit of service. It can remain available while Northwind decides who will benefit. |
| Educational Service Allocation | The assignment of a unit to an intended learner under an Allocation Policy. Acceptance and activation can occur at different times. |
| Educational Service Entitlement | A right granted to an identified Member under the Commitment. An obligation identifies what a responsible party owes in return. |
| Training Participation Entitlement | The personal right to participate in one complete eligible Session. A failed enrollment attempt leaves the right available. |
| Educational Service Schedule Baseline | The schedule accepted for a Participant, against which ESP assesses later changes. A materially different schedule becomes the new baseline through explicit acceptance. |

An invitation can expire while the acquired unit remains available for another employee.
A **Conditional Allocation Acceptance Extension** protects a recipient who has started required
steps and is waiting on registration or verification. Once Maya accepts, the allocation policy
limits recovery to the agreed grounds and protects her more strongly as delivery progresses.
Funding the course gives Northwind no unrestricted right to take her place back.

### Selecting and attending a Session

A **Simple Educational Service** can cover one Training. A **Composite Educational Service**
can combine required components, electives, prerequisites and a certification. **Hybrid Session
Selection** lets a learner fix some dates at acquisition and choose others later. Each Enrollment
still covers one whole Session. If a missing prerequisite makes a promised certification
unreachable, ESP examines the effect on the entire pathway.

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
    G -->|Delivery recorded| H["ESP assesses fulfillment"]
```

Maya may cancel under a **Progressive Enrollment Cooling-Off Period**. Later cancellations
follow **Progressive Entitlement Reinstatement**. Ending an Enrollment, restoring a right
and terminating the original Commitment are separate decisions. Rights to materials may also
have their own activation, license and expiry conditions.

### Establishing fulfillment

**Hybrid Fulfillment Capacity** evaluates credible current and future capacity against compatible
outstanding obligations. The same seat cannot support two simultaneous promises. A **Genuine
Participation Opportunity** must be usable by the learner on the agreed terms. A Session
already full when Maya receives notice does not establish that she had a choice.

When an unused right reaches its deadline, ESP assesses why. It distinguishes a Provider's
failure to offer suitable opportunities, a learner's decision not to use them, exceptional
personal circumstances and external disruption. Unclear evidence calls for review. Where
**Capped Hybrid Non-Exercise Compensation** applies, only eligible losses within the agreed
limits can qualify. Recovered capacity and previous compensation count in that assessment.

## 8. Business Capabilities

A capability describes what the business can accomplish. The five families below organize
discovery. They do not prescribe aggregates, projects or Scrum backlog items.

| ID | Capability | Business outcome |
| --- | --- | --- |
| **Provider Management** | | |
| ESP-BC-001 | Provider Registration and Eligibility Management | Identify who can assume and retain responsibility for a service. |
| ESP-BC-002 | Seller Authorization Management | Control permission to offer paid services while preserving existing obligations. |
| ESP-BC-003 | Commercial Authority and Delegation Management | Check who may bind a Provider for the operation at hand. |
| **Educational Collaboration** | | |
| ESP-BC-004 | Educational Collaboration Management | Identify who may teach and arrange cover for unavailable Trainers. |
| ESP-BC-005 | Educational Delivery Authorization Management | Check that the planned delivery falls within collaboration and resource permissions. |
| **Educational Service Management** | | |
| ESP-BC-006 | Educational Service Offering Management | Define, revise and withdraw terms for an identifiable Provider. |
| ESP-BC-007 | Educational Service Composition Management | Combine services while preserving prerequisites, choices and essential components. |
| ESP-BC-008 | Educational Service Pricing Management | Set free or paid terms and explain the value of each price component. |
| ESP-BC-009 | Educational Service Publication and Availability Management | Open or restrict acquisition according to eligibility and credible capacity. |
| **Educational Service Commitments** | | |
| ESP-BC-010 | Educational Service Commitment Management | Preserve the agreement from acquisition through completion or termination. |
| ESP-BC-011 | Educational Service Entitlement Management | Grant, protect, exercise and restore individual rights. |
| ESP-BC-012 | Educational Service Fulfillment Management | Compare delivery and genuine opportunities with the promises made. |
| ESP-BC-013 | Participation Flexibility and Cancellation Management | Handle selection changes, cancellation and reinstatement consistently. |
| ESP-BC-017 | Educational Service Acquisition and Allocation Management | Support group purchases and allocation of units to Members. |
| **Service Assurance and Governance** | | |
| ESP-BC-014 | Educational Service Continuity Management | Preserve learning through substitution, rescheduling or alternative delivery. |
| ESP-BC-015 | Educational Service Dispute and Resolution Management | Review claims impartially and decide appropriate educational remedies. |
| ESP-BC-016 | Provider Compliance and Performance Management | Detect recurring failures and apply proportionate corrective measures. |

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

This map identifies needed information. Organization, community and resource responsibilities
can remain in existing modules until a separate boundary is justified. See the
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

Strategic scope spans multiple increments. Discovery remains open on subscriptions, advanced
pricing, shared distribution across Sellers, multiple Sponsors, no-shows, withdrawal after
teaching starts, cross-Provider pathways and international provision. Fully self-paced learning
needs separate analysis of what constitutes participation and completion.

A discovery topic carries no delivery commitment. Before expanding scope, identify the
business outcome, check existing ownership and reassess vocabulary, invariants and dependencies.
Each Scrum increment should deliver observable value while preserving the applicable protections.

## 13. Documentation Guide

### Purpose and structure

Use this living guide to move from a business question to observable behavior. Classic DDD
and DDD with CQRS share the business vocabulary, rules and acceptance criteria. Chapter 12
explains where implementation choices differ. The links below also identify reserved chapters
whose content is still pending.

### Where each decision belongs

| Area | Chapter | Consult it for |
| --- | --- | --- |
| Domain understanding | [00 · Overview](00-overview.md) | Mission, capabilities, boundaries and principles |
| Domain understanding | [01 · Business domain](01-business-domain.md) | How the activity works, including exceptional situations |
| Domain understanding | [02 · Ubiquitous language](02-ubiquitous-language.md) | Terms, distinctions and naming in ESP |
| Strategic design | [03 · Bounded context](03-bounded-context.md) | Decision ownership, internal cohesion and exclusions |
| Strategic design | [04 · Context mapping](04-context-mapping.md) | Dependencies, relationship patterns and translation between models |
| Business behavior | [05 · Business rules](05-business-rules.md) | Normative ESP rules, thresholds, calculations and exceptions |
| Business behavior | [06 · Use cases](06-use-cases.md) | Actors, goals, preconditions, alternatives and outcomes |
| Tactical design | [07 · Domain model](07-domain-model.md) | Entities, values, policies and relationships |
| Tactical design | [08 · Aggregates and invariants](08-aggregates-and-invariants.md) | Consistency boundaries and protection against concurrent changes |
| Tactical design | [09 · Domain events](09-domain-events.md) | Significant facts within ESP and their consequences |
| Tactical design | [10 · State machines](10-state-machines.md) | Lifecycles, permitted transitions and conditions |
| Integration and architecture | [11 · Integration contracts](11-integration-contracts.md) | Public exchanges, versions and failure handling |
| Integration and architecture | [12 · Technical architecture](12-technical-architecture.md) | Shared domain and implementation choices for both stacks |
| Validation and delivery | [13 · Acceptance criteria](13-acceptance-criteria.md) | Verifiable Given/When/Then scenarios, including refusals and boundaries |
| Validation and delivery | [14 · Implementation plan](14-implementation-plan.md) | Dependencies, increments and risks. GitHub Issues holds the working backlog. |

### Recommended reading paths

- **New contributors and domain experts** should start with 00–02 and test the terminology
  against a real acquisition in 06.
- **Business analysts and Product Owners** can follow 05 and 06 into 13 and 14 to refine stories.
- **Architects** should read 03–04, 07–08 and 11–12 with the relevant decisions.
- **Developers and AI assistants** should identify the applicable rules and use case, trace
  them through 07–11 and check 12–13 for both stacks. Flag missing or contradictory requirements
  before introducing behavior.
- **Quality engineers** can compare 05, 06 and 10 with 13 and the cited tests.

### Authority and traceability

Give each item a stable ID and retain it when wording changes. Never reuse a retired ID.
For example, trace an enrollment change from ESP-GP-008 and ESP-BC-011 through the relevant
rule and use case to its invariant, acceptance criteria, tests and issue. Use the ESP prefix
with GP, BC, BR, UC, INV, DE, SM, IC or AC for principles, capabilities, rules, use cases,
invariants, domain events, state machines, integration contracts and acceptance criteria.

Track approval separately from delivery. A proposal can become approved before either host
supports it. Follow the [functional documentation conventions](../functional/README.md)
for implementation status and test citations. Cross-reference existing rule IDs rather than
copying or renumbering rules owned by a neighboring context.

### Decisions, diagrams and maintenance

Keep the current wording of ESP business rules in chapter 05. [Local ADRs](adr/README.md)
explain architectural alternatives and trade-offs and cite the relevant rules. Record shared
architectural decisions in the [repository ADR index](../adr/README.md). Place Mermaid diagrams
near the text they explain and link reusable ones from [shared diagrams](diagrams/README.md).

During refinement, identify affected decisions and unresolved questions. With each increment,
update the relevant chapters, links, contracts and evidence together. When a rule, scenario and
implementation disagree, record the gap and resolve the intended behavior before declaring
the work complete.
