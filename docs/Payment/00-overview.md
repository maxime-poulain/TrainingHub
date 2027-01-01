# Payment overview

**Status — Discovery draft.** This guide describes how TrainingHub works today
and what a simulated payment could demonstrate. The example assumes a Trainer selling
their own service to the Member who attends and pays. For a company selling a course
or funding someone else's place, see [the roles in a group purchase](../EducationalServiceProvision/01-business-domain.md#56-acquisition-and-funding-actors).

## Why Payment matters

A Trainer publishes a **Training** in the catalog and schedules a **Session**
for specific dates. When a Member signs up for that Session, their **Enrollment**
records their place as a Participant and the price they agreed to pay.

Today, TrainingHub can tell the Participant that their place is confirmed or
that they qualify for a refund. It cannot tell them whether their payment went
through or whether they got their money back. The Trainer has to match any
payments collected outside TrainingHub to the corresponding Enrollments.

**Product goal.** Members can pay for a seat and follow the money from the
original payment through any refund. Trainers can see what was collected and
returned across their Sessions and trace each amount to an Enrollment.

## What people need to know

| Who | Questions Payment should help answer |
|---|---|
| Member | How much did I spend on training this year? Which payments went through? Which refunds am I still waiting for? |
| Trainer | Which Participants have paid? How much was collected and refunded for each Session? How do those figures add up across all Sessions of a Training? |
| TrainingHub operator | Which transactions need attention? Do our records agree with the payment provider’s records? |

A Member’s training history can show attendance and spending side by side.
Attendance records establish which classes the Member attended. Payment records
establish what they spent. A Member can pay for a Session and miss a class,
or attend a free Session without making a payment.

## Where responsibilities meet

A **bounded context** is the part of the business in which a set of terms and
decisions has a consistent meaning. In TrainingHub, the word *confirmed* depends
on what was confirmed. A confirmed Enrollment records a place, even while new dates are pending.
A confirmed payment means money was collected. Each fact needs its own evidence.

| Context | Decisions and records it owns |
|---|---|
| Training Catalog | What the Trainer offers and the indicative price they may suggest for a Training. |
| Scheduling | The Session price, who holds a seat, the agreed price, attendance and the right to a full or partial refund. |
| Payment (proposed) | Payment and refund attempts, their outcomes, the amounts collected and returned, and the financial history of each Enrollment. |

Scheduling currently confirms an Enrollment immediately, including for a paid
Session. It can also leave a refund decision pending when information is missing.
TrainingHub currently moves no funds. See Scheduling rules
[FIN-03](../Scheduling/business-rules/pricing-refunds-and-departure.md#session-price-and-vat),
[FIN-05](../Scheduling/business-rules/pricing-refunds-and-departure.md#indicative-and-agreed-prices) and
[FIN-10](../Scheduling/business-rules/pricing-refunds-and-departure.md#refund-calculation-and-delivery-evidence).

We propose treating payment management as a **supporting subdomain**. It supports
the work of organizing and delivering training. A payment provider can process
transactions, while TrainingHub needs to explain how each transaction relates
to a seat, a cancellation or a transfer to another Session.

## One cancellation, two decisions

Imagine a Participant pays €121 including VAT. The Trainer then cancels the
Session before the first class. Under FIN-11, Scheduling establishes a right
to a full refund. In the proposed workflow, Payment tracks the return of funds.

| What the Participant sees | Paid | Returned so far | Still owed to the Participant |
|---|---:|---:|---:|
| Payment succeeded | €121 | €0 | €0 |
| Session canceled, full refund due | €121 | €0 | €121 |
| Refund attempt failed | €121 | €0 | €121 |
| Refund succeeded on retry | €121 | €121 | €0 |

The failed attempt leaves the full amount outstanding. Once the refund succeeds,
the Member’s net spending for this Session is €0. Both transactions remain visible
in the Member’s history and in the Trainer’s totals.

Sometimes the provider has yet to confirm an outcome. If the connection drops
after a request, Payment needs to check what happened before trying again.
Otherwise, the same request could charge or refund the Participant twice.

## Scope and open decisions

The proposed scope covers payments for individual Enrollments, full and partial
refunds, and financial history by Enrollment, Session, Training and period.
Amounts collected for a Trainer’s Sessions do not establish how much the Trainer
has received. That depends on the arrangements for fees and payouts.

The following decisions remain open for refinement.

- **[Business model](notes/01-product-vision/business-model.md)** — When does the Seller receive the funds?
  How do refunds affect the Seller-funded commission and any processing fees?
- **[Enrollment timing](notes/03-business-rules/open-questions.md)** — Should a paid
  Session require payment before confirmation? If a seat is held temporarily,
  what happens when payment succeeds after the hold expires?
- **Financial history** — How should a report show a payment
  made in December and refunded in January? How should a transfer between
  Sessions appear without counting the same payment twice?

## Guide

Chapters 02–14 are reserved. The notes record discovery questions.

- [Business domain](01-business-domain.md)
- [Ubiquitous language](02-ubiquitous-language.md)
- [Bounded context](03-bounded-context.md)
- [Context mapping](04-context-mapping.md)
- [Business rules](05-business-rules.md)
- [Use cases](06-use-cases.md)
- [Domain model](07-domain-model.md)
- [Aggregates and invariants](08-aggregates-and-invariants.md)
- [Domain events](09-domain-events.md)
- [State machines](10-state-machines.md)
- [Integration contracts](11-integration-contracts.md)
- [Technical architecture](12-technical-architecture.md)
- [Acceptance criteria](13-acceptance-criteria.md)
- [Implementation plan](14-implementation-plan.md)
- [Architecture decision template](adr/ADR-XXX.md)

[Browse Payment discovery notes](notes/README.md)
