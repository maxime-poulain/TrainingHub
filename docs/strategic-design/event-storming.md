# Event storming

## Is this worth doing here?

Event storming earns its keep in two ways: **discovering** a domain nobody has modeled yet, and
**explaining** one that is already built. On a domain of two aggregates and fourteen events, there is
nothing left to discover — so this document makes no pretense of being a workshop record. It is here
for the second reason, and one property of this codebase makes it unusually effective:

> **The reactions are already named as policies.** `DeleteTrainingWhenTrainerDeleted`,
> `AuditWhenTrainerNameChanged`, `PublishIntegrationEventWhenTrainerCreated`.

Those are file names in `Shared.Catalog.Application/EventHandlers/`. The *when X then Y* notation of an
event storming does not have to be invented for this repository — it maps one-to-one onto files that
exist. A reader who understands the boards below can open any handler and recognize it.

What this document is **not**: exhaustive. Commands that only read are left out, and so is every
validation failure that never reaches the domain.

## Notation

| Color | Means | Where it lives in the code |
|---|---|---|
| 🟠 **Domain event** | A business fact, past tense | `…/DomainEvents/*.cs` |
| 🔵 **Command** | An intent, imperative | An application service, or a `*Command` |
| 🟡 **Aggregate** | What decides whether the command is allowed | `Trainer`, `Training` |
| 🟣 **Policy** | *When this happened, do that* | `…/EventHandlers/*.cs` |
| 🟢 **Read model** | What a screen reads | A `*Dto`, a query handler |
| 👤 **Actor** | Who starts it | — |
| 🔴 **Hotspot** | An open question | — |

---

## Board 1 — Becoming a trainer, and having a face

```mermaid
flowchart LR
    A1(["👤 Visitor"]) --> C1["🔵 Register"]
    C1 --> AG1["🟡 Trainer"]
    AG1 --> E1["🟠 TrainerCreatedDomainEvent"]
    E1 --> P1["🟣 Publish TrainerCreatedIntegrationEvent"]
    P1 --> OB["Transactional outbox"]
    OB -->|"delivery worker, post-commit"| X1["Notification context"]

    A2(["👤 Trainer"]) --> C2["🔵 Edit own profile"]
    C2 --> AG1
    AG1 --> E2["🟠 TrainerNameChangedDomainEvent"]
    AG1 --> E3["🟠 TrainerContactEmailChangedDomainEvent"]
    E2 --> P2["🟣 Write an audit entry"]
    E3 --> P3["🟣 Publish TrainerContactEmailChangedIntegrationEvent"]
    P3 --> OB

    A2 --> C3["🔵 Publish a portrait"]
    C3 --> AG1
    C3 --> X2["Media Storage context"]

    A2 --> C6["🔵 Erase the account"]
    C6 --> AG1
    AG1 --> E6["🟠 TrainerDeletedDomainEvent"]
    E6 --> P8["🟣 Delete their trainings"]
    E6 --> P9["🟣 Publish TrainerDeletedIntegrationEvent"]
    P9 --> OB
    OB -->|"delivery worker, post-commit"| X2

    A3(["👤 Administrator"]) --> C4["🔵 Suspend a trainer"]
    A3 --> C5["🔵 Reinstate a trainer"]
    C4 --> AG1
    C5 --> AG1
    AG1 --> E4["🟠 TrainerSuspendedDomainEvent"]
    AG1 --> E5["🟠 TrainerReinstatedDomainEvent"]
    E4 --> P4["🟣 Write an audit entry"]
    E5 --> P5["🟣 Write an audit entry"]
    E4 --> P6["🟣 Publish TrainerSuspendedIntegrationEvent"]
    E5 --> P7["🟣 Publish TrainerReinstatedIntegrationEvent"]
    P6 --> OB
    P7 --> OB
    OB -->|"delivery worker, post-commit"| X3["Search Indexing context"]

    classDef event fill:#ff9d4d,stroke:#c2410c,color:#000
    classDef command fill:#7cb9ff,stroke:#1d4ed8,color:#000
    classDef aggregate fill:#ffe066,stroke:#b45309,color:#000
    classDef policy fill:#c4a7f5,stroke:#6d28d9,color:#000
    classDef actor fill:#fff3bf,stroke:#a16207,color:#000
    classDef external fill:#e5e7eb,stroke:#6b7280,color:#000

    class E1,E2,E3,E4,E5,E6 event
    class C1,C2,C3,C4,C5,C6 command
    class AG1 aggregate
    class P1,P2,P3,P4,P5,P6,P7,P8,P9 policy
    class A1,A2,A3 actor
    class X1,X2,X3,OB external
```

### What the board is really saying

**Registration crosses a boundary.** `Register` creates an Identity account *and* a `Trainer`,
inside one `TransactionScope`. For a long time it was the only command in the system that wrote to
two contexts; erasure is now its mirror, in the same scope and the opposite direction — see
[context-map.md](context-map.md).

**Erasure is registration run backwards, and the fact carries what nothing can look up.** `Erase
the account` marks the trainer for deletion — the cascade deletes the trainings in the same unit
of work — deletes the Identity account, and commits two facts before the scope completes. The
policy above commits `TrainerDeletedIntegrationEvent` with the portrait's identity on it, because
its consumer, the collector that deletes the bytes, runs after the rows it could have asked are
gone. The farewell's fact belongs to Identity & Access and is committed by the endpoint itself —
see below with the recovery pair (ADR 0085).

**Editing a profile raises one event per attribute that actually changed.** `Trainer.Edit` compares
before assigning, so renaming yourself without touching your address raises one event, not two. The
events carry **both the old and the new value**, and that is what makes the two policies possible:
the audit entry is complete without loading anything, and the warning can be sent to an address the
aggregate has already forgotten.

**Warning the previous address is a security policy, not a courtesy.** If the change was not the
trainer's doing, the message reaches the person who still controls the old mailbox. It exists
because the event carries the old value — a design decision on the event, paying off in a policy.
Since the outbox landed, the policy's job is to commit the fact — both addresses, flattened into
`TrainerContactEmailChangedIntegrationEvent` — atomically with the change itself; the delivery
worker then hands it to the consumer that composes and sends the warning, for a change that is
guaranteed real.

**Publishing a portrait raises nothing at all**, and that is deliberate. A domain event would need a
handler; handlers here run *inside* the transaction the aggregate is being saved in; and deleting
the displaced bytes inside a transaction that may still roll back is the worst available moment. The
cleanup stays in the use case, after the commit.

### 🔴 Hotspots

None left on this board. The one that stood here longest — *nothing removes a trainer* — closed in
three parts, years of the board's life apart: ADR 0051 gave the administration its actor, the
administrative endpoints gave that actor its commands, and ADR 0085 opened the last door at the
account's own side. It closed the way the hotspot predicted it would: erasing a trainer is a right
the account holds, not a sanction the administration applies, and the two arrived by different
doors.

---

## Board 2 — Publishing a training

```mermaid
flowchart LR
    A(["👤 Trainer"]) --> C1["🔵 Create a training"]
    A --> C2["🔵 Edit a training"]
    A --> C3["🔵 Delete a training"]
    A --> C4["🔵 Transfer a training"]
    A --> C5["🔵 Unpublish a training"]
    A --> C6["🔵 Publish a training"]
    B(["👤 Recipient trainer"]) -.->|"receives"| C4

    C1 --> AG["🟡 Training"]
    C2 --> AG
    C3 --> AG
    C5 --> AG
    C6 --> AG
    C4 --> DS["TrainingTransferDomainService"]
    DS --> AG

    AG --> INV{{"⚠ A title is unique<br/>per trainer"}}
    DS --> INV2{{"⚠ The recipient has room,<br/>is free of the title<br/>and is not suspended"}}
    AG --> INV3{{"⚠ The owner is not suspended<br/>and has room among the published"}}
    INV --> E1["🟠 TrainingCreatedDomainEvent"]
    INV --> E2["🟠 TrainingEditedDomainEvent"]
    INV2 --> E4["🟠 TrainingTransferredDomainEvent"]
    INV3 --> E5["🟠 TrainingPublishedDomainEvent"]
    AG --> E6["🟠 TrainingUnpublishedDomainEvent"]
    AG --> E7["🟠 TrainingDeletedDomainEvent"]

    E1 --> P1["🟣 Publish TrainingCreatedIntegrationEvent"]
    E2 --> P2["🟣 Publish TrainingEditedIntegrationEvent"]
    E4 --> P4["🟣 Publish TrainingTransferredIntegrationEvent"]
    E5 --> P5["🟣 Publish TrainingPublishedIntegrationEvent"]
    E6 --> P6["🟣 Publish TrainingUnpublishedIntegrationEvent"]
    E7 --> P7["🟣 Publish TrainingDeletedIntegrationEvent"]
    P1 --> OB["Transactional outbox"]
    P2 --> OB
    P4 --> OB
    P5 --> OB
    P6 --> OB
    P7 --> OB
    OB -->|"delivery worker, post-commit"| SI["Search Indexing context"]

    SI -.-> RM["🟢 Future public catalog"]

    TD["🟠 TrainerDeletedDomainEvent"] --> P3["🟣 Delete the trainer's trainings"]
    P3 --> AG

    ADM(["👤 Administrator"]) --> C7["🔵 Withhold a training"]
    ADM --> C8["🔵 Release a training"]
    C7 --> AG
    C8 --> AG
    AG --> E8["🟠 TrainingWithheldDomainEvent"]
    AG --> E9["🟠 TrainingReleasedDomainEvent"]
    E8 --> P8["🟣 Write an audit entry"]
    E9 --> P9["🟣 Write an audit entry"]
    E8 --> P10["🟣 Publish TrainingWithheldIntegrationEvent"]
    P10 --> OB

    classDef event fill:#ff9d4d,stroke:#c2410c,color:#000
    classDef command fill:#7cb9ff,stroke:#1d4ed8,color:#000
    classDef aggregate fill:#ffe066,stroke:#b45309,color:#000
    classDef policy fill:#c4a7f5,stroke:#6d28d9,color:#000
    classDef actor fill:#fff3bf,stroke:#a16207,color:#000
    classDef readmodel fill:#86efac,stroke:#15803d,color:#000
    classDef external fill:#e5e7eb,stroke:#6b7280,color:#000
    classDef invariant fill:#fecaca,stroke:#b91c1c,color:#000

    class E1,E2,E4,E8,E9,TD event
    class C1,C2,C3,C4,C7,C8 command
    class AG,DS aggregate
    class P1,P2,P3,P4,P8,P9,P10 policy
    class A,B,ADM actor
    class RM readmodel
    class SI,OB external
    class INV,INV2 invariant
```

### What the board is really saying

**One rule guards both writes.** Creating and editing go through the same private method, and it
checks the same thing: a trainer may not list the same title twice. Creation is edition applied to
an empty draft — which is why `Training.CreateAsync` is asynchronous while `Trainer.Create` is not.
The trainer aggregate has no rule it cannot answer alone; the training aggregate has exactly one.

**One fact behind no aggregate at all.** `TrainerContactedIntegrationEvent` is the exception this
board could not have shown before ADR 0082: a visitor writing to a trainer changes nothing about
either aggregate, so no domain event precedes it and no handler translates one. The command
commits it directly, and the outbox row *is* the record that it happened — which is why it appears
here as a fact without a preceding blue sticky, and why the consumer that reads it,
`SendContactMessage`, resolves the trainer's published contact address at delivery rather than
carrying it on the wire.

**Four more of the same shape, one context over.** `PasswordResetRequestedIntegrationEvent`,
`EmailVerificationRequestedIntegrationEvent`, `PasswordChangedIntegrationEvent` and
`AccountErasedIntegrationEvent` belong to Identity & Access,
whose model is the framework's, so no blue sticky could ever precede them either: the recovery,
verification, and erasure endpoints commit them directly (ADR 0084, ADR 0085, ADR 0090). The first
two go further than the contact fact went — their consumers, `SendPasswordResetLink` and
`SendVerificationLink`, do not merely resolve a detail at
delivery, they *mint the secret* at delivery, so neither token ever touches the outbox row at
all. The verification fact carries `UserId` and nothing else, and the *nothing else* is ADR 0091's
correction: it carried the requester's culture until then, which let a message leave in the language
of whoever pressed the button rather than in the language of the account it was addressed to. The
address is read off the account at delivery like every notice's (ADR 0056), and the language is now
read from the same place — one authority beats two that can disagree. The other two are the owner's
alarm bells, each committed in the same transaction as the
change it announces — and the erasure's carries the address and the username on the wire, because
by delivery time the rows that held them are gone.

**Nine events, nine facts, one real consumer.** `TrainingCreatedIntegrationEvent`,
`TrainingEditedIntegrationEvent`, `TrainingTransferredIntegrationEvent`,
`TrainingPublishedIntegrationEvent`, `TrainingUnpublishedIntegrationEvent`,
`TrainingDeletedIntegrationEvent`, `TrainingWithheldIntegrationEvent`,
`TrainerSuspendedIntegrationEvent` and `TrainerReinstatedIntegrationEvent` are nine distinct
integration events even though the indexer that
consumes them upserts, removes and hides, and could treat several of them alike. They are kept apart on
the wire so the reactions can diverge — an edit might one day also invalidate a cache or notify
subscribed students, a create never would, a transfer is the only one that changes which trainer
the entry is filed under, and withdrawing is not deleting however identical the removal looks from
the index — and a consumer that cares about the difference must not have to guess it back out of a
merged message.

**A training now has a life, and both directions of it are on the wire.** Publishing and
unpublishing are the everyday pair; deleting stays for the training created by mistake and for
erasure. The three arrived together with ADR 0050, and it is the removal half that made the record
worth building: an index that keeps serving a withdrawn training turns the status into a field the
write side respects and every reader ignores.

**The withheld state is the board's one closed door.** Every other transition on this board is
reversible by the trainer who owns the training — publish and unpublish are a pair, and a deletion
is final for everybody. `Withhold` is the only one that takes a decision away from the owner and
gives it to somebody else: both of the owner's exits are refused by name, and only `Release`
reopens them (ADR 0052). It is also why the board now has a second actor issuing commands rather
than a second aggregate — the administration acts on `Training` through the same aggregate, with a
permission the trainer does not hold (ADR 0051).

**Deleting a trainer reaches into another aggregate.** `TrainerDeletedDomainEvent` is handled by a
policy that deletes trainings *inside the same unit of work*. This is the strongest evidence that
`Trainer` and `Training` share a bounded context: across a real boundary this would have to be an
integration event and an eventual, compensable deletion.

**The transfer is the board's first multi-actor edge — and its one domain service.** Handing a
training over reads the *recipient's* catalog to mutate the *giver's* training, a decision no
aggregate can own: `TrainingTransferDomainService` decides through the same two ports creation uses,
and only it can reach the aggregate's internal reassignment (ADR 0036).

### 🔴 Hotspots

- **Which uniqueness wins under concurrency?** The rule is checked before the write, and a unique
  index in the database is what actually enforces it — the check produces a good message, the
  constraint produces the guarantee.

---

## Board 3 — Scheduling a session

```mermaid
flowchart LR
    A(["👤 Trainer"]) --> C1["🔵 Cancel a session"]
    A --> C2["🔵 Reschedule a day"]
    A --> C7["🔵 Change the remote room"]
    C7 --> AG
    M(["👤 Member"]) --> C5["🔵 Enroll in a session"]
    M --> C6["🔵 Withdraw from a session"]
    M --> C9["🔵 Change seat for one day"]
    C5 --> ES["EnrollmentDomainService"]
    C6 --> ES
    C9 --> ES
    ES --> EN["🟡 Enrollment"]
    EN --> E3["🟠 ParticipantEnrolledDomainEvent"]
    EN --> E4["🟠 ParticipantWithdrewDomainEvent"]
    EN --> E5["🟠 ParticipantChangedSeatDomainEvent"]
    E3 --> P3["🟣 Publish ParticipantEnrolledIntegrationEvent"]
    E4 --> P4["🟣 Publish ParticipantWithdrewIntegrationEvent"]
    E5 --> P5["🟣 Publish ParticipantChangedSeatIntegrationEvent"]
    P3 --> OB
    P4 --> OB
    P5 --> OB
    W(["⏱ Settlement worker"]) --> C3["🔵 Settle a closed enrollment"]
    RW(["⏱ Reminder worker"]) --> C8["🔵 Stage the reminders owed"]
    C8 --> P6["🟣 Record in the ledger, publish TrainingOccurrenceReminderDueIntegrationEvent"]
    P6 --> OB
    CF["Catalog's facts"] --> C4["🔵 Withdraw a training or a trainer"]
    C1 --> DS["TrainingSessionPlanningDomainService"]
    C2 --> DS
    C3 --> DS
    C4 --> DS
    DS --> AG["🟡 TrainingSession"]
    DS --> CAL["🟡 TrainerCalendar"]

    AG --> INV{{"⚠ Published and not over;<br/>a day moved keeps its length<br/>and its notice"}}
    INV --> E1["🟠 TrainingSessionCanceledDomainEvent"]
    INV --> E2["🟠 TrainingOccurrenceRescheduledDomainEvent"]
    AG --> INV2{{"⚠ Published, and somebody<br/>holds a seat"}}
    INV2 --> E5["🟠 RemoteAccessChangedDomainEvent"]
    E5 --> P5["🟣 Publish TrainingSessionRemoteAccessChangedIntegrationEvent"]
    P5 --> OB

    E1 --> P1["🟣 Publish TrainingSessionCanceledIntegrationEvent"]
    E2 --> P2["🟣 Publish TrainingOccurrenceRescheduledIntegrationEvent"]
    P1 --> OB["Scheduling's transactional outbox"]
    P2 --> OB
    OB -->|"delivery worker, post-commit"| NO["Notification"]

    classDef event fill:#ff9d4d,stroke:#c2410c,color:#000
    classDef command fill:#7cb9ff,stroke:#1d4ed8,color:#000
    classDef aggregate fill:#ffe066,stroke:#b45309,color:#000
    classDef policy fill:#c4a7f5,stroke:#6d28d9,color:#000
    classDef actor fill:#fff3bf,stroke:#a16207,color:#000
    classDef external fill:#e5e7eb,stroke:#6b7280,color:#000
    classDef invariant fill:#fecaca,stroke:#b91c1c,color:#000

    class E1,E2,E3,E4,E5 event
    class C1,C2,C3,C4,C5,C6,C7,C8 command
    class AG,CAL,DS,ES,EN aggregate
    class P1,P2,P3,P4,P5,P6 policy
    class A,W,M,RW actor
    class CF,OB,NO external
    class INV,INV2 invariant
```

Scheduling raises six events. Three are about sessions that already exist. A session becomes
canceled one way, `TrainingSession.Cancel`, whoever decides it: the trainer, the settlement of a
session below its minimum (ADR 0121), or a training or a trainer leaving the catalog (ADR 0118).
So `TrainingSessionCanceledDomainEvent` reaches every road at once. A day moves through
`RescheduleOccurrence`, which raises `TrainingOccurrenceRescheduledDomainEvent`. Each is
translated into a fact staged in Scheduling's own outbox, written by the save that decided it, and
the notices to the participants, and to the trainer when the system decided a cancellation, wait
on it (ADR 0132). Both carry the cause or the reason, never the note a trainer wrote: the note is
confidential, and a notice reads the category. The other three are a member's: `ParticipantEnrolledDomainEvent` when they take a seat,
`ParticipantWithdrewDomainEvent` when they give it back by their own choice, and
`ParticipantChangedSeatDomainEvent` when they change the seat they hold for one day. A seat given
back for an erased account raises nothing, because the member chose nothing, and a request for the
seat already held raises nothing, because nothing changed. Each fact carries the seats as the
change left them — the room's, on that day, for a change of seat — and the trainer is told and the
member gets a confirmation (ADR 0136, ADR 0143). The
third about a session is `RemoteAccessChangedDomainEvent`, raised by `ChangeDelivery` when the
address or the instructions of the remote room change once a published session has a seat taken:
its fact names the session and nothing of the room, and the consumer reads the room when it writes,
to the participants who follow at least one day remotely, until the session's last day ends
(ADR 0139, ADR 0142).

One fact has no domain event behind it. `TrainingOccurrenceReminderDueIntegrationEvent` is staged
because time passed, not because an aggregate changed: a worker finds each confirmed enrollment whose
session has an occurrence a day away, records it in a ledger and stages the fact in the same save,
and a consumer reminds the participant (ADR 0140). A reminder is bookkeeping about a delivery, so
no aggregate holds it. The
design-level table and its counts below are the catalog's.

One thing on Scheduling's side is the kind a board exists to show. Planning an occurrence changes
two aggregates — the `TrainingSession` that holds it and the `TrainerCalendar` that keeps its
trainer out of two rooms at once — and neither can see the other's rule.
`TrainingSessionPlanningDomainService` is where they meet: it asks the session, then the calendar,
and changes both or neither. Planning, moving, removing and rescheduling an occurrence, canceling
and discarding a session all go through it, and through nothing else (ADR 0117).
`EnrollmentDomainService` is the second meeting point: taking a seat or giving it back changes the
session that counts it and the `Enrollment` that says whose it is, and neither moves without the
other (ADR 0127). A change of seat for one occurrence goes the same way (ADR 0142), and the
enrollment announces it once it is recorded (ADR 0143).

Scheduling does sit at the end of the catalog's board, as a policy that reacts to its facts.
`TrainingDeleted` and `TrainingTransferred` withdraw a training for good, `TrainingUnpublished` and
`TrainingWithheld` for now; `TrainerDeleted` and `TrainerSuspended` withdraw a trainer, for good and
for now. Each reaches the sessions of that training or that trainer through the same service, which
keeps a session somebody joined when only its training goes, cancels every published session when
its trainer goes, discards or keeps the drafts, and frees the calendar (ADR 0118). A session it
cancels that way is announced like any other, through the board above.

---

## Design level — every event, in one table

| Command | Aggregate | Rule it must satisfy | Event raised | Policy | Handler |
|---|---|---|---|---|---|
| Register | `Trainer` | Username and account email unique *(Identity)* | `TrainerCreatedDomainEvent` | Commit `TrainerCreatedIntegrationEvent` to the outbox; the worker sends the welcome email after the commit | `PublishIntegrationEventWhenTrainerCreatedDomainEventHandler` |
| Edit own profile | `Trainer` | Name and address valid by construction | `TrainerNameChangedDomainEvent` | Record the change | `AuditWhenTrainerNameChangedDomainEventHandler` |
| Edit own profile | `Trainer` | — | `TrainerContactEmailChangedDomainEvent` | Commit `TrainerContactEmailChangedIntegrationEvent` to the outbox; the worker warns the old address after the commit | `PublishIntegrationEventWhenTrainerContactEmailChangedDomainEventHandler` |
| Erase the account | `Trainer` | The caller's own password is correct *(Identity)* | `TrainerDeletedDomainEvent` | Delete their trainings | `DeleteTrainingWhenTrainerDeletedDomainEventHandler` |
| Erase the account | `Trainer` | — | `TrainerDeletedDomainEvent` | Commit `TrainerDeletedIntegrationEvent` to the outbox; the worker collects the portrait's bytes after the commit | `PublishIntegrationEventWhenTrainerDeletedDomainEventHandler` |
| Create a training | `Training` | Title unique per trainer; the trainer publishes fewer than ten | `TrainingCreatedDomainEvent` | Commit `TrainingCreatedIntegrationEvent` to the outbox; the worker indexes after the commit | `PublishIntegrationEventWhenTrainingCreatedDomainEventHandler` |
| Edit a training | `Training` | Title unique per trainer | `TrainingEditedDomainEvent` | Commit `TrainingEditedIntegrationEvent` to the outbox; the worker reindexes after the commit | `PublishIntegrationEventWhenTrainingEditedDomainEventHandler` |
| Transfer a training | `Training`, decided by `TrainingTransferDomainService` | Recipient publishes fewer than ten; recipient free of the title | `TrainingTransferredDomainEvent` | Commit `TrainingTransferredIntegrationEvent` to the outbox; the worker reindexes under the new owner after the commit | `PublishIntegrationEventWhenTrainingTransferredDomainEventHandler` |
| Publish a portrait | `Trainer` | ≤ 5 MiB, PNG/JPEG/WebP, content matches the declared type | *(none, deliberately)* | — | — |
| Remove a portrait | `Trainer` | — | *(none, deliberately)* | — | — |
| Delete a training | `Training` | Caller owns it | `TrainingDeletedDomainEvent` | Commit `TrainingDeletedIntegrationEvent` to the outbox; the worker removes it from the index after the commit | `PublishIntegrationEventWhenTrainingDeletedDomainEventHandler` |
| Unpublish a training | `Training` | It is not already withdrawn | `TrainingUnpublishedDomainEvent` | Commit `TrainingUnpublishedIntegrationEvent` to the outbox; the worker removes it from the index after the commit | `PublishIntegrationEventWhenTrainingUnpublishedDomainEventHandler` |
| Publish a training | `Training` | It is withdrawn; the owner is not suspended and publishes fewer than ten | `TrainingPublishedDomainEvent` | Commit `TrainingPublishedIntegrationEvent` to the outbox; the worker indexes it after the commit | `PublishIntegrationEventWhenTrainingPublishedDomainEventHandler` |
| Suspend a trainer | `Trainer` | The trainer is not already suspended | `TrainerSuspendedDomainEvent` | Record the sanction | `AuditWhenTrainerSuspendedDomainEventHandler` |
| Suspend a trainer | `Trainer` | — | `TrainerSuspendedDomainEvent` | Commit `TrainerSuspendedIntegrationEvent` to the outbox; the worker notifies the account and hides the catalog after the commit | `PublishIntegrationEventWhenTrainerSuspendedDomainEventHandler` |
| Reinstate a trainer | `Trainer` | The trainer is suspended | `TrainerReinstatedDomainEvent` | Record the lifting | `AuditWhenTrainerReinstatedDomainEventHandler` |
| Reinstate a trainer | `Trainer` | — | `TrainerReinstatedDomainEvent` | Commit `TrainerReinstatedIntegrationEvent` to the outbox; the worker notifies the account and shows the catalog again after the commit | `PublishIntegrationEventWhenTrainerReinstatedDomainEventHandler` |
| Withhold a training | `Training` | It is not already withheld | `TrainingWithheldDomainEvent` | Record the decision and its reason | `AuditWhenTrainingWithheldDomainEventHandler` |
| Withhold a training | `Training` | — | `TrainingWithheldDomainEvent` | Commit `TrainingWithheldIntegrationEvent` to the outbox; the worker notifies the owner and removes the entry after the commit | `PublishIntegrationEventWhenTrainingWithheldDomainEventHandler` |
| Release a training | `Training` | It is withheld | `TrainingReleasedDomainEvent` | Record the lifting | `AuditWhenTrainingReleasedDomainEventHandler` |

Fourteen events, eighteen handlers, and two commands that raise nothing — both by decision.
Publishing and removing a portrait are as informative as the fourteen that do raise something: the
bytes live in a store a rollback could not put back, so the aggregate says nothing and the caller
cleans up after the commit. Of the eighteen reactions, six act inside the transaction — the
cascade and five audit lines, ADR 0002's *domain* side — and twelve commit an integration event
into the outbox, to be acted on after the commit.

No row carries *(no command yet)* any longer: the trainer-deletion row waited years for its
command and got it at the account's own door rather than the administration's (ADR 0085). Four
other commands changed hands along the way: suspending a trainer, reinstating one, withholding a
training and releasing it are administrative decisions, and they are issued by the four endpoints
under `/Administration`. Three of the four have since earned an integration event as well
(ADR 0056): the excuse ADR 0050 recorded — no surface raises the sanction, no context consumes it
— was retired by those endpoints and by the consumers now waiting, the notice to the trainer and
the index that has to stop offering what was taken down.

**One of the four will never earn one, and that is a decision rather than a delay.** Withholding has
consumers waiting — the owner to notify, the index entry to drop. Releasing has none: the training
lands on `Unpublished`, where it was not indexed and where nobody was listening. Same test, opposite
answer (ADR 0052).

## What the boards show that the code does not

Reading the aggregates tells you what is allowed. Reading the boards tells you three things the code
never states in one place:

1. **The system's cross-context writes are two, and they are mirrors.** Registration creates an
   Identity account and a `Trainer` in one ambient transaction; erasure removes both in another
   (ADR 0085). You would have to open several files to notice either, and nothing but these boards
   puts the two beside each other.
2. **Every reaction is a side effect the domain must not know about.** Outbox rows, audit entries,
   the emails and index updates the worker delivers — none of them is a business rule, and none of
   them lives in an aggregate.
3. **The events were designed for their policies.** Carrying the old *and* the new value looks like
   redundancy until you see the two policies that would be impossible without it.
