# Business domain

## 1. Business Domain Definition

**Payment Management** covers the financial activity that arises when Trainers
offer Training Sessions and Members enroll in them through TrainingHub.

The domain spans the financial life of an Enrollment, from the moment an
obligation to pay arises until all related obligations have been settled.
It covers the commitments the parties make, the processing of payments and
refunds, and the financial position of each party over time.

Keeping a history of these operations allows Members to review their spending
and Trainers to track collections and refunds across their Sessions. The goal
is to make each transaction reliable, consistent, transparent and traceable.

For each Enrollment, the parties need to distinguish five financial facts.

- What the parties agreed to pay or receive.
- How much money was actually collected.
- What refund the Participant is entitled to.
- How much money was actually returned.
- What each party still owes.

These facts can change independently. For example, a Participant may become
entitled to a refund before any money is returned. If a refund attempt fails,
the amount owed to the Participant remains outstanding.

## 2. Business Activity

TrainingHub connects Trainers who offer training services with Members who wish
to benefit from those services.

A Trainer defines a Training, describes its educational content and organizes
one or more Training Sessions during which the Training is delivered.

Each Training Session represents a specific service offering, characterized by
its schedule, duration, capacity, delivery methods, participation requirements
and financial conditions.

A Training Session may be offered free of charge or at a specified price.

### 2.1. Nature of the Service

The object of the commercial transaction is the acquisition of the right to
participate in a Training Session in its entirety, under the conditions agreed
upon at enrollment.

This right covers all Occurrences included in the agreed service.

The Trainer is responsible for making the agreed service available to the
Participant. Whether the Participant actually attends each Occurrence is a
separate matter.

A Participant's personal absence from an Occurrence delivered as agreed does
not, by itself, create a refund entitlement.

Changes to the agreed service, its cancellation or its partial delivery may
have financial consequences in accordance with the applicable business rules.

### 2.2. Commercial, Operational and Financial Activities

TrainingHub's business activity encompasses three complementary dimensions.

**Commercial Activity** covers the definition, presentation and availability
of training offerings, together with the conditions under which Members may
acquire the right to participate.

**Service Delivery** covers the organization of Training Sessions, the
management of Enrollments and the actual delivery of training services.

**Financial Activity** covers the financial commitments arising from these
activities, the processing of payments and refunds, and the monitoring of each
party's financial position.

```mermaid
flowchart TD
    CA[Commercial Activity]
    EN[Enrollment]
    SD[Service Delivery]
    FA[Financial Activity]

    CA -->|Defines the offering and its conditions| EN
    EN -->|Establishes participation| SD
    EN -->|May create a payment obligation| FA
    SD -->|May give rise to refund entitlements| FA
```

Each dimension follows its own lifecycle and interacts with the others
throughout the commercial relationship.

For example, a Participant may have accepted an offering and paid the full
agreed price while the Trainer has yet to deliver the service.

### 2.3. Temporal Characteristics

The publication of a Training Session, a Participant's Enrollment, the payment
for the service and its actual delivery may occur at different points in time.

A Participant may pay for a Training Session several weeks or months before
it begins.

During this period, changes to the conditions of participation or service
delivery may have financial consequences. These changes include withdrawals,
transfers between Sessions, rescheduling and cancellations.

Financial operations may also occur after the service has been delivered,
interrupted or canceled.

| Date | Business event | Business dimension |
|---|---|---|
| January 10 | Training Session published | Commercial Activity |
| January 15 | Participant enrolled | Service Delivery |
| January 15 | Payment collected | Financial Activity |
| April 1 | Enrollment period closed | Service Delivery |
| April 12 | Training Session started | Service Delivery |
| April 16 | Training Session ended | Service Delivery |
| April 18 | Partial refund entitlement established | Service Delivery |
| April 20 | Partial refund issued | Financial Activity |

**The financial lifecycle of an Enrollment has its own timeline. It may begin
before service delivery and continue after the service has been delivered,
interrupted or canceled.**

Consequently, the financial position associated with an Enrollment may
continue to evolve independently of its operational status.

## 3. Business Model

### 3.1. Marketplace Model

TrainingHub’s business model is a **transactional marketplace for training
services**. Trainers offer their own services through the platform. Members
can discover a Training, choose a Session and enroll in it. For paid Sessions,
the model also lets Members pay through TrainingHub.

Trainers decide what to teach, how to organize their Sessions, the conditions for
participation and what price to charge. Each Trainer remains responsible for
delivering the training they offer.

TrainingHub provides the tools to publish offers, manage Enrollments and
organize Sessions. Under this model, it will coordinate payments and refunds between Members
and Trainers. This gives Members a single place to follow their payments
and Trainers a way to track the financial activity of their Sessions.

TrainingHub will earn a **commission on payments** made through the platform.
The commission rate, calculation basis, who bears the cost, when TrainingHub
earns the commission and how refunds affect it remain open for discussion
in section 3.4, Revenue Model.

## Related documentation

- [Business model](01-product-vision/business-model.md)
- [Stakeholders](01-product-vision/stakeholders.md)
