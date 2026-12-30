# Catalog integration contracts

Catalog publishes changes and answers queries about its own model. See
[delivery and indexing](12-technical-architecture.md#catalog-fact-delivery)
for the outbox and the local projection.

## Exchanges with other contexts

### FCT-02 Scheduling consumers

Scheduling decides the effect on Sessions. The receiving rules are [INT-01 through INT-07](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts).

| Catalog fact | Scheduling rule |
| --- | --- |
| `TrainingDeleted` | [INT-01](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) |
| `TrainingTransferred` | [INT-02](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts), with ownership checked again at delivery |
| `TrainingUnpublished` | [INT-03](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) |
| `TrainingWithheld` | [INT-04](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) |
| `TrainerDeleted` | [INT-05](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) |
| `TrainerSuspended` | [INT-06](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) |
| `TrainerReinstated` | [INT-07](../Scheduling/business-rules/withdrawals-triggered-by-catalog.md#catalog-facts) records that Scheduling has no consumer for this published fact. |

See the [context relationship](../strategic-design/context-map.md#training-catalog--scheduling) and [ownership change](05-business-rules.md#xfr-01-change-of-owner).

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| FCT-02 | Implemented | ADR 0118, ADR 0120 | `PublishIntegrationEventWhenASanctionIsDecidedTests.Handle_ASuspension_PublishesTheTrainerAndTheReasonAsAString`, `PublishIntegrationEventWhenTrainingTransferredDomainEventHandlerTests.Handle_PublishesTheTransferredFact_CarryingBothOwners`, `PublishIntegrationEventWhenTrainerDeletedDomainEventHandlerTests.Handle_ATrainerWithAPortrait_PublishesBothIdentities` |

### FCT-04 Catalog query ports

Other contexts use these ports without reading Catalog tables.

| Port | Information returned |
| --- | --- |
| `ITrainingOwnerQuery` | Current owner of a Training. |
| `ITrainingOfferQuery` | From the write model, whether a Training is published with an unsuspended Trainer, and which of a set of Trainings are withheld. Return withheld identifiers only, never reasons. |
| `ITrainingIndicativePriceQuery` | Indicative price in any state. |
| `ITrainingTitleQuery` | Title in any state. |
| `ITrainingPrerequisitesQuery` | Prerequisites in any state. |
| `ITrainerAccountQuery` | Trainer account address and language. |
| `ITrainerIdentityQuery` | Trainer corresponding to an account. |
| `ITrainerPublicPageQuery` | Which Trainers have a public page, using the same decision as the page itself. |

| ID | Status | Source | Tests |
| --- | --- | --- | --- |
| FCT-04 | Implemented | ADR 0116, ADR 0119, ADR 0120, ADR 0187, ADR 0203, ADR 0208 | `CatalogDetailQueryTests.FindWithPublicPageAsync_NamesExactlyTheTrainersWhosePageAnswers`, `TrainingPrerequisitesQueryTests.ThePrerequisites_ComeBackAsTheyWereWritten`, `TrainingOfferQueryTests.AWithheldTraining_IsNotOnOffer`, `TrainingOfferQueryTests.APublishedTrainingOfAnActiveTrainer_IsOnOffer`, `TrainingOfferQueryTests.OfSeveralTrainings_OnlyThoseWithheldAreNamed`, `WithheldTrainingRules.AParticipant_IsToldThatTheirTrainingIsWithheld_AndNeverWhy`, `TrainingTitleQueryTests.TheTitlesAskedFor_ComeBack_AndTheUnknownAreLeftOut` |
