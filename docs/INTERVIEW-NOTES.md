# Prepared answers for the discussion

### 1. Which requirement was most ambiguous, and how did I handle it?
"Reassign when a driver is sick" vs "don't change the driver once In Transit". The notes don't say whether
"sick" can happen mid-trip. I made the normal path strict (dispatchers can never change an In Transit
driver) and added one narrow exception: a **supervisor handover**, only when the current driver is marked
unavailable, with a mandatory reason, recorded as a separate `Handover` history event. It's one `case` in
`Delivery.AssignDriver`, so it's easy to remove if support says "never". Second most ambiguous: "at risk"
isn't defined. I used "due within 30 min or driver unavailable", configurable via `Dispatch:AtRiskWindowMinutes`.

### 2. Two operators assign the same delivery or driver at nearly the same time?
- Every delivery has a `Version` column configured as an EF Core concurrency token. The client sends the
  version it saw (`expectedVersion`).
- If it's already stale, the API returns **409** immediately. If both read the same version, both pass that
  check, but EF generates `UPDATE ... WHERE Id=@id AND Version=@old`, so the second update affects 0 rows
  → `DbUpdateConcurrencyException` → **409** "Someone else changed this record". The UI shows that and
  refreshes the board. Nothing is silently overwritten.
- Same **driver**: assigning bumps the driver's `Version` too, so an assignment that races with "driver became
  unavailable" also fails with 409 (see `ConcurrencyTests`). If drivers ever become one-delivery-at-a-time,
  the same mechanism already serialises their assignments.

### 3. How do I stop an old or delayed update overwriting a newer status?
Two layers: (a) the **version check** above rejects any write based on stale data, and (b) the **state machine
only moves forward** (Assigned → In Transit → Delivered), so a late "In Transit" message can never turn
"Delivered" back. On the UI side, polling uses `switchMap`, so an older in-flight response is cancelled when
a newer refresh starts. With a real driver app I'd add an event timestamp or sequence number plus an idempotency key.

### 4. Thousands of active deliveries?
- Server-side filtering, sorting and paging. Compute "late" in SQL (`PromisedAt < @now AND Status <> 'Delivered'`)
  using the `(Status, PromisedAt)` index, and return only what's on screen.
- Push instead of poll: SignalR groups per region or team sending small `DeliveryChanged` messages; clients patch one row.
- Delta queries (`?changedSince=`) as the fallback, and virtual scrolling in Angular (CDK).
- Split read and write paths if needed (a board read model updated on change), and archive delivered rows.
- Concurrency stays the same (per-row versions scale fine).

### 5. With another half-day?
SignalR push plus the handover follow-up (a "customer re-notified" step agreed with support). Then server-side
paging. After that, a driver-facing status endpoint with idempotency keys.

### Where to look in the code during the live session
| Topic | File |
|---|---|
| All dispatch rules | `backend/src/Dispatch.Api/Domain/Delivery.cs` |
| Late / at risk / flags / sort priority | `Domain/DeliveryAssessment.cs` |
| Concurrency + 409 mapping | `Application/DispatchService.cs` (`TrySaveAsync`), `Controllers/ApiControllerBase.cs` |
| Roles | `Auth/DemoUserAuthenticationHandler.cs`, `Auth/Policies.cs`, `Program.cs` |
| EF model | `Data/DispatchDbContext.cs` |
| Polling | `frontend/dispatch-ui/src/app/features/board/board.store.ts` |
| Assign / reassign / handover form | `features/board/assign-panel.ts` |
