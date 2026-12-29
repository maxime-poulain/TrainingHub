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

TrainingHub is a **transactional marketplace for training services**. Sellers
offer training services through the platform. Trainers deliver those services.
A Trainer who sells training in their own name and on their own behalf also
acts as the Seller. When a training company sells a Session taught by one of
its employees or contractors, the company is the Seller.

Members can discover a Training, choose a Session and enroll in it. For paid
Sessions, the model also lets Members pay through TrainingHub.

TrainingHub provides tools to publish offers, organize Sessions and manage
Enrollments. It will coordinate payments and refunds between Members and
Sellers. Members can then follow their payments, and Sellers can track the
financial activity of the Sessions they sell.

TrainingHub will earn a **commission on payments** made through the platform.
The commission rate, calculation basis, who bears the cost, when TrainingHub
earns the commission and how refunds affect it remain open for discussion
in section 3.4, Revenue Model.

### 3.2. Commercial Responsibilities

#### 3.2.1. Seller Responsibilities

The **Seller** is the individual or legal entity that sells training services
in its own name and on its own behalf. The Seller remains commercially
responsible to Participants regardless of which Trainer delivers the Session.

**Identity and representation.** The Seller keeps its business information
accurate and up to date, supplies the evidence required for verification and
ensures that each representative acts within the authority granted to them.
The Seller may delegate tasks while retaining responsibility for the sale.

**Offer and pricing.** The Seller ensures that the description, prerequisites,
schedule, delivery arrangements and terms accurately reflect the service
offered. The Seller sets the commercial terms, decides whether to charge for
a Session and honors the price agreed at Enrollment. It may delegate all or
part of its pricing authority. A Trainer may set or change prices when acting
as the Seller or within the limits of an explicit delegation.

**Delivery and refunds.** The Seller must arrange for the agreed service to
be delivered. It bears the financial responsibility for refunds due under
the applicable terms and law, including those arising from a change,
cancellation or partial delivery. For example, if the Seller cancels a paid
Session before the first class, the Seller owes the full refund. TrainingHub
coordinates the refund and the payment service provider processes it.
How the parties handle commissions and processing fees remains open.

**Customer claims.** Participants can submit and track claims through a single
point of contact at TrainingHub. TrainingHub registers each claim, routes it
to the responsible party and follows up. The Seller handles claims about the
offer, the training delivered or the commercial terms. TrainingHub handles
claims about its own services and consults the payment service provider when
a transaction requires investigation.

**Compliance and verification.** The Seller meets the professional, commercial,
tax and legal obligations that apply to its activity, including invoicing and
consumer protection requirements. TrainingHub remains responsible for the
checks required of it as a marketplace operator.

TrainingHub uses a hybrid approach to verification. Depending on the information
and the requirements that apply, it may rely on a Seller declaration, check
an official register or engage a specialist provider. For example, TrainingHub
could check a company’s registration against a public register while a payment
service provider verifies bank account details. Each party retains its own
obligations when a provider performs a check on its behalf.

## Related documentation

- [Business model](notes/01-product-vision/business-model.md)
- [Stakeholders](notes/01-product-vision/stakeholders.md)
