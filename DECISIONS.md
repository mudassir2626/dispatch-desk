# Decision note

**Three questions I would ask the stakeholders**
1. *Ops manager + Customer support:* when a driver can't continue a delivery that is already **In Transit**, who takes it over, and who tells the customer?
2. *Product owner:* what counts as **"at risk"**, and can a driver carry several deliveries at once?
3. *Ops manager:* what must the **history** answer ("who had it, when, why, who changed it") given "no full audit system"?

**Assumptions used (no answers yet)**
- A driver can hold several deliveries. The only assignment check is availability.
- *At risk* = due within 30 min (configurable) **or** the assigned driver is unavailable. *Late* = not delivered after the promised time (the product owner's definition). Both are computed on the server from the clock and never stored.
- History = one append-only `DeliveryHistory` table (assignments + status changes, reason, who, when, name snapshots). No generic audit system.
- Roles come from the stakeholder notes: Dispatcher, Supervisor (dispatch supervisor / ops manager), Support (read-only). Authentication is mocked (pick a user) because the brief excludes it, but authorization by role is real and enforced by the API.

**The conflict: "reassign when sick" vs "never change the driver once In Transit"**

| Status | Allowed | Blocked |
|---|---|---|
| Pending / Assigned | Assign / reassign by any dispatcher. A reason is required for reassignment. | Unavailable driver |
| In Transit | **Supervisor handover only, only if the current driver is unavailable, reason required.** Status stays In Transit. | Dispatchers (always). Supervisors while the driver is still available. |
| Delivered | — | Everyone |

*Preserved:* every change is a history row (from/to driver, reason, who, role, when). A handover is its own event type, so support can see that the customer may need a new notification. A driver going unavailable never removes or silently changes a delivery: it stays on the board, flagged *Needs reassignment* or *Supervisor handover needed*, and sorted to the top.
*Why:* customer support's concern is unexpected or silent changes after the customer was told. A rare, explicit, supervisor-only exception with a recorded reason respects that, and it doesn't leave a parcel stranded with a sick driver.

**Key trade-offs**
- **Polling (10 s) instead of SignalR.** Simple, stateless, works through proxies, and enough for a handful of operators. Lateness changes as time passes, and polling picks that up for free. Cost: up to 10 s delay and some extra requests. It pauses while the tab is hidden.
- **Optimistic concurrency (`Version` column + `expectedVersion` from the client)** instead of locks. Conflicts are rare, and the losing operator gets a clear 409 with a refreshed board. An assignment also bumps the **driver's** version, so it can't race with "driver became unavailable". Side effect: two simultaneous assignments to the same driver give the second one a harmless conflict, and the operator retries.
- **Business rules in the domain entity** (`Delivery`), not in controllers or the UI. The UI only reflects `actions` sent by the API.
- **Load-all board** (fine for tens of rows). Not suitable for thousands (see next).

**What I'd do next (in order)**
1. Confirm the handover policy with ops and support, and add a "customer re-notified" checkbox to the handover.
2. Replace polling with SignalR push (`DeliveryChanged` events) and keep polling as a fallback.
3. Server-side filtering and paging, plus query-side lateness (`WHERE Status <> 'Delivered' AND PromisedAt < @now`) using the existing `(Status, PromisedAt)` index.
4. Real authentication (Entra ID/JWT) behind the same policies, and a driver app or API for status updates with idempotency keys.

**Deliberately left out:** real auth, driver app, notifications, cancel/return flows, paging, Angular unit tests, visual polish, deployment.
