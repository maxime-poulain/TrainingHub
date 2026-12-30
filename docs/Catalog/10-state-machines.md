# Catalog state machines

## Training publication

```mermaid
flowchart LR
    C[Create] -->|STA-01| D[Draft]
    C -->|STA-01| P[Published]
    D -->|STA-04 or STA-09| P
    P -->|STA-03 or STA-09| D
    D -->|SAN-05| W[Withheld]
    P -->|SAN-05| W
    W -->|SAN-08| D
    D -->|STA-06| X([Deleted])
```

The diagram shows successful changes by the owner and administration. Creation
and deletion mark the boundaries of the lifecycle. See the [lifecycle rules](05-business-rules.md#training-lifecycle)
for refusals and the separate account erasure path. The [sanctions register](05-business-rules.md#sanctions)
covers withholding and release.

A Trainer’s suspension affects visibility independently of the Training’s state.
The [Training lifecycle table](../functional/catalog-rules.md#a-trainings-life)
and [Trainer lifecycle table](../functional/catalog-rules.md#a-trainers-life)
show the corresponding operations.

## Administrative actions

| Action | Trainer standing | Training state | Rule |
| --- | --- | --- | --- |
| Suspend | Active to suspended | Unchanged for every Training | [SAN-03](05-business-rules.md#san-03-suspension-effects) |
| Reinstate | Suspended to active | Unchanged for every Training | [SAN-04](05-business-rules.md#san-04-reinstatement) |
| Withhold | Unchanged | Draft or published to withheld | [SAN-05](05-business-rules.md#san-05-withholding-reason) |
| Release | Unchanged | Withheld to draft | [SAN-08](05-business-rules.md#san-08-release) |

The two state changes are independent. Reinstatement cannot release a withheld
Training. Release cannot restore a suspended Trainer’s [write access](05-business-rules.md#own-03-suspended-access).
