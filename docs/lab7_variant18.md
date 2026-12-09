# Laboratory 7 — variant 18 evidence

Student: Шкільнюк Дарія, group ДО-18В. Dispatch parameters: H=14:00 UTC, E=1500, X=3 business days. The private repository is `DashaSHDO/orderflow-lab7-variant18`; the tag `lab7-as-received` records the cleaned incoming source snapshot.

## Input-state note

The supplied `OrderFlow` tree already had the Humble Object split, the application `DispatchService`, pure Domain `Dispatching`, and SQLite integration tests. It did not include a pre-refactor 1.6 snapshot or Git history. I preserved that fact rather than reconstructing a fictional baseline. The report's complexity/grid comparison therefore evaluates the supplied architecture and the final test boundary; the obsolete 80-line Infrastructure implementation and intentionally ugly HTTP test are not claimed as observed evidence.

## Variant and final run

`ORDERFLOW_VARIANT=18` yields H=14, E=1500, X=3 through `VariantOptions.DispatchRulesFor`. The final run used `ORDERFLOW_DEFECTS=none` and passed 205 tests across eight projects; the exact output is in `reports/task7-final-tests.txt`.

| Test project | Passed |
|---|---:|
| Domain.Tests | 131 |
| Application.Tests | 16 |
| Smoke | 7 |
| Quote Suite A | 6 |
| Quote Suite B | 12 |
| Quote Suite C | 7 |
| Dispatch.Tests | 22 |
| Integration.Tests | 4 |

## Design and test responsibility

`Dispatching` computes parcel count, service level, domestic/international status, collection day, transit days, and a complete immutable `DispatchPlan`. `BusinessDays` handles weekend movement. `Order.CanDispatch` explains invalid states; `Order.Dispatch` enforces the precondition and mutates the paid order. `ICarrierGateway` is the business-facing port; `HttpCarrierGateway` alone translates it to the carrier HTTP contract. `DispatchService` orders read, guard, plan, carrier booking, domain transition, save, and customer notification. `EfStore` implements queue ordering and maps the unique-index conflict to a domain error.

| Component | Decision complexity after split | Domain significance | Collaborators | Predicted proof |
|---|---|---|---|---|
| DispatchService.DispatchAsync | medium | high | store, carrier, email, clock, rules | application and SQLite integration |
| DispatchService.QueueAsync | low | medium | store | unit/application |
| Dispatching.Plan | medium | high | order, time, rules | pure unit |
| Dispatching.CollectionDay | low | high | time, rules | pure boundary unit |
| Dispatching.ServiceLevel | low | high | order, rules | pure unit |
| Order.CanDispatch / Dispatch | low | high | order state, plan, time | domain unit |
| EfStore.OrdersAwaitingDispatchAsync | low | high | EF context and SQLite | integration |
| HttpCarrierGateway.BookAsync | low | low | HttpClient | adapter contract test |

The production app contains no `DbContext` in Domain or Application. `DateTime.UtcNow` remains behind `SystemClock` and the carrier sandbox clock. `HttpClient` is configured in `Program.cs` and used by `HttpCarrierGateway`.

## Domain rules and integration evidence

The 22 dispatch unit cases cover parcel boundaries 19/20/21/40/41, express threshold E and VIP, cutoff hour H before/at the boundary, Friday and weekend collection, standard/express domestic/international transit with X=3, complete plans, and order-state preconditions. They use no database, HTTP server, or mocking framework.

The four SQLite tests cover persisted shipment and shipped order read-back through a fresh context, oldest-paid-first queueing, the real unique index on `Shipments.OrderId`, and two concurrent dispatch requests. In the race, both requests reach the carrier, one domain operation succeeds, one is refused, SQLite retains one shipment, and one customer email is sent. The second carrier booking is an external side effect; production would need an idempotency key or compensation.

## Repeatability experiments

| Experiment | Evidence |
|---|---|
| Same SQLite file, two runs | 4/4 then 4/4; `reports/task5-repeatability.txt` |
| Shuffle seeds 1, 2, 3 | all 4/4; `reports/task5-shuffle-seeds.txt` |
| Disable cleanup | both runs fail from accumulated shipments; `reports/task5-clean-disabled.txt` |
| Two classes clear/seed in parallel | one class expected 40 rows but saw 80; after restoring `[Collection("Database")]`, 10/10 runs passed; probe source/logs are under `reports/` |
| Shared EF context, no save | tracked context reads Shipped while a fresh SQLite context reads Paid; `reports/task5-shared-context.txt` |
| EF InMemory provider | accepted two shipments with duplicate OrderId=18; SQLite's unique index is not modeled; `reports/task5-inmemory-probe.txt` |

The parallel classes were an experiment only; their source is retained as a `.txt` evidence file, not compiled into the final solution. The integration tests use a stable temporary database file, seed reference data, clean mutable tables by default, and create separate contexts for arrange, action, and database read-back.

## Test-smell audit across Laboratories 3–7

The audit found reflection into private `Quoting` methods and a source-text assertion in the retained Lab5 Quote Suite A. They were replaced by public promo, VIP discount, and parcel-boundary outcomes in three commits: `66139b5`, `5d5df62`, and `2b1bd1f`. Lab5 Suite A now passes 8/8, and its solution test run is in `D:\Тест\лаб5\OrderFlow\reports\lab7-audit-tests.txt`. The exact invalid-quantity message assertion remains because it is a public domain error contract; changing it would remove a useful user-visible guarantee.

## Reproduction

```powershell
$env:ORDERFLOW_VARIANT = "18"
$env:ORDERFLOW_DEFECTS = "none"
dotnet test OrderFlow.slnx --configuration Release
dotnet test tests/OrderFlow.Integration.Tests --configuration Release
```
