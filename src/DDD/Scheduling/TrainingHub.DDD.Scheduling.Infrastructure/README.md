# Scheduling infrastructure in classic DDD

The [Application Services](../TrainingHub.DDD.Scheduling.Application/) load sessions and
answer reads through repositories. Both stacks use the [shared Scheduling infrastructure](../../../Shared/Scheduling/TrainingHub.Shared.Scheduling.Infrastructure/)
for those repositories, EF Core mappings, migrations and the Scheduling outbox.

This project reserves a place for infrastructure specific to classic DDD. CQRS projections
belong in [the CQRS project](../../../DDDWithCqrs/Scheduling/TrainingHub.DDDWithCqrs.Scheduling.Infrastructure/).
