# Dispatch Desk – delivery assignment prototype

A small, role-based slice of a dispatch workflow: see deliveries (late first), assign or reassign drivers,
move status forward, keep an assignment history, and get updates without refreshing the page.

| Layer | Tech |
|---|---|
| Frontend | Angular 21 (standalone components, signals, reactive forms, zoneless) |
| Backend | ASP.NET Core Web API on .NET 10 (controllers) |
| Data | EF Core 10, code-first, SQL Server (LocalDB by default) |
| Tests | xUnit: domain rules, concurrency (SQLite in-memory), API role tests (WebApplicationFactory) |

See **DECISIONS.md** (one page: assumptions, trade-offs, next steps) and **docs/INTERVIEW-NOTES.md**
(answers to the discussion questions).

---

## 1. Prerequisites

- .NET SDK 10 (`dotnet --version` → 10.x)
- Node.js 22 + npm 10, Angular CLI 21 (`npm i -g @angular/cli@21`)
- SQL Server: LocalDB (comes with Visual Studio), SQL Server Express/Developer, or Docker
- EF Core CLI tool: `dotnet tool install --global dotnet-ef` (or `dotnet tool update --global dotnet-ef`)

## 2. Folder structure

```
dispatch-desk/
├── backend/
│   ├── DispatchDesk.slnx
│   ├── src/Dispatch.Api/
│   │   ├── Domain/          Delivery (all business rules), Driver, AppUser, DeliveryHistoryEntry,
│   │   │                    DeliveryAssessor (late / at-risk), Result + Errors
│   │   ├── Application/     DispatchService (load → domain → save → DTO), request/response contracts
│   │   ├── Data/            DispatchDbContext (EF model), DbSeeder, DatabaseInitializer
│   │   ├── Auth/            Demo auth handler (X-User-Id → role claims) + policies
│   │   ├── Controllers/     Users, Deliveries, Drivers, Demo
│   │   └── Dispatch.Api.http   ready-made requests for every scenario
│   └── tests/Dispatch.Tests/
├── frontend/dispatch-ui/    Angular app (proxy.conf.json forwards /api → http://localhost:5080)
├── database/DispatchDesk.sql   optional: schema + sample data without EF migrations
├── README.md  DECISIONS.md  docs/INTERVIEW-NOTES.md
```

## 3. Setup and run

### 3.1 Connection string

`backend/src/Dispatch.Api/appsettings.json` → `ConnectionStrings:DispatchDb`. The default uses LocalDB:

```
Server=(localdb)\MSSQLLocalDB;Database=DispatchDesk;Trusted_Connection=True;TrustServerCertificate=True
```

Other common values:

| SQL Server | Connection string |
|---|---|
| SQL Express | `Server=.\SQLEXPRESS;Database=DispatchDesk;Trusted_Connection=True;TrustServerCertificate=True` |
| Default instance | `Server=localhost;Database=DispatchDesk;Trusted_Connection=True;TrustServerCertificate=True` |
| SQL login / Docker | `Server=localhost,1433;Database=DispatchDesk;User Id=sa;Password=<yours>;TrustServerCertificate=True` |

### 3.2 Database – pick ONE option

**Option A – EF Core code-first (recommended)**

```powershell
cd backend
dotnet restore
dotnet ef migrations add InitialCreate --project src/Dispatch.Api --output-dir Data/Migrations
dotnet ef database update --project src/Dispatch.Api
```

`Database:Initialization` is `"Migrate"` by default, so the API also applies pending migrations on startup.
On the first run it seeds 4 users, 6 drivers and 10 deliveries with times relative to *now*.

**Option B – SQL script**

1. Run `database/DispatchDesk.sql` in SSMS (creates the `DispatchDesk` database, tables and sample data).
2. In `appsettings.json` set `"Database": { "Initialization": "None" }`.

Don't mix the options: the script doesn't create `__EFMigrationsHistory`.

### 3.3 Run the API

```powershell
cd backend
dotnet run --project src/Dispatch.Api
```
API: http://localhost:5080 · OpenAPI document: http://localhost:5080/openapi/v1.json
· manual requests: open `Dispatch.Api.http` in Visual Studio / VS Code (REST Client) / Rider.

### 3.4 Run the Angular app

```powershell
cd frontend/dispatch-ui
npm install
npm start
```
Open http://localhost:4200 and pick a user. The dev server proxies `/api` to the API, so no CORS setup is needed.

### 3.5 Run the tests

```powershell
cd backend
dotnet test
```
The tests don't need SQL Server (they use SQLite in-memory).

---

## 4. Users and roles

The brief says *no authentication*, so there are no passwords: you pick a user on the sign-in screen and the
app sends `X-User-Id`. The API loads that user, turns the **role** into claims and applies real
`[Authorize(Policy = ...)]` rules. Swapping the demo handler for JWT/Entra ID later changes no controller.

| User | Role | Can do |
|---|---|---|
| Sara Khan, Hamza Ali | Dispatcher | View board/history, create delivery, assign, reassign (reason), unassign (reason), start trip, mark delivered |
| Ahmed Raza | Supervisor | Everything a dispatcher can, **plus** change driver availability, **in-transit handover** (only if the driver is unavailable, reason required), reset demo data |
| Ayesha Noor | Support | Read-only: board, drivers, history |

The UI only shows buttons the user is allowed to use (the API returns `actions` for each row), and the API
checks everything again: hidden buttons are not the security layer.

## 5. Statuses and rules

```
Pending ──assign──► Assigned ──start trip──► In Transit ──mark delivered──► Delivered
   ▲                  │  ▲                       │
   └────unassign──────┘  └── reassign (reason)   └── supervisor handover only if driver unavailable (reason)
```

| Status | Change driver? |
|---|---|
| Pending | Assign (any dispatcher) |
| Assigned | Reassign (any dispatcher, reason required, old driver kept in history) |
| In Transit | Dispatcher: **blocked**. Supervisor: handover **only if the current driver is unavailable**, with a reason |
| Delivered | Blocked for everyone |

Status only moves forward, so an old or delayed "In Transit" update can't overwrite "Delivered".

**Timeliness (computed, never stored):** *Late* = not delivered and past the promised time. *At risk* = due
within 30 minutes (`Dispatch:AtRiskWindowMinutes`) or the assigned driver is unavailable. Delivered rows show
*Delivered on time* or *Delivered late*. Board order: late → driver unavailable → at risk → by promised time.

## 6. End-to-end test script

Start with fresh data: sign in as **Ahmed (Supervisor)** → **Reset demo data**.

| # | Sign in as | Do this | Expected |
|---|---|---|---|
| 1 | Sara (Dispatcher) | Open the board | DLV-0001 and DLV-0002 are red **Late** at the top; DLV-0005 shows "Usman Tariq unavailable – reassign"; summary counts on top |
| 2 | Sara | Assign DLV-0003 → open the driver list | Usman and Fahad are greyed out (unavailable) |
| 3 | Sara | Assign DLV-0003 to Zainab | Toast; status **Assigned**; history shows "Assigned to Zainab Malik" |
| 4 | Sara | Reassign DLV-0005 without a reason | Form error: reason required |
| 5 | Sara | Reassign DLV-0005 to Bilal, reason "Usman called in sick" | Flag disappears; history shows Usman → Bilal with the reason and "by Sara Khan" |
| 6 | Sara | Look at DLV-0006 (In Transit) | No Reassign button, 🔒 icon explains why |
| 7 | Ahmed (Supervisor) | Drivers panel → Sana → **Mark unavailable** | Within 10 s, DLV-0006 jumps up with "Sana Iqbal unavailable – supervisor handover needed" |
| 8 | Sara | Look at DLV-0006 again | Still locked for a dispatcher |
| 9 | Ahmed | DLV-0006 → **Handover** to Ali with a reason | Status stays In Transit; history shows a "In-transit handover" event by Ahmed (Supervisor) |
| 10 | Sara | DLV-0004 → Start trip → Mark delivered | Status moves forward; row moves to the **Delivered** tab |
| 11 | Sara | + New delivery, promised time 2–3 minutes from now | Shows "At risk", then turns **Late** on its own without a refresh |
| 12 | Sara | + New delivery with a past time / 3-letter destination | Form errors; the API also returns 400 |
| 13 | Sara (tab 1) + Hamza (tab 2, private window) | Both open Assign on the same pending delivery, both submit | First succeeds; second gets "Someone else changed this record…" and the board refreshes |
| 14 | Ayesha (Support) | Open the board | Read-only banner, no action buttons, history still works |
| 15 | Any | Stop the API | Red banner "Cannot reach the server…"; recovers on its own when the API is back |

The same scenarios as raw HTTP calls (including 401/403/409/422) are in `backend/src/Dispatch.Api/Dispatch.Api.http`.

## 7. API

All endpoints except `GET /api/users` need the `X-User-Id` header.

| Method | Route | Roles | Notes |
|---|---|---|---|
| GET | `/api/users` | anonymous | Users for the sign-in screen |
| GET | `/api/me` | all | Current user and permissions |
| GET | `/api/deliveries?view=active\|delivered\|all` | all | Board: summary + rows with timeliness, flags, allowed actions |
| GET | `/api/deliveries/{id}` | all | |
| GET | `/api/deliveries/{id}/history` | all | Timeline |
| POST | `/api/deliveries` | Dispatcher, Supervisor | `{ destination, promisedAt }` |
| POST | `/api/deliveries/{id}/assign` | Dispatcher, Supervisor | `{ driverId, reason?, expectedVersion }`: assign, reassign or handover |
| POST | `/api/deliveries/{id}/unassign` | Dispatcher, Supervisor | `{ reason, expectedVersion }` |
| POST | `/api/deliveries/{id}/status` | Dispatcher, Supervisor | `{ status, expectedVersion }`, forward only |
| GET | `/api/drivers` | all | With active delivery count |
| PUT | `/api/drivers/{id}/availability` | Supervisor | `{ availability, expectedVersion }` |
| POST | `/api/demo/reset` | Supervisor | Re-seed drivers and deliveries |

Errors use RFC 7807 ProblemDetails with a machine-readable `code`:

| HTTP | When | Example `code` |
|---|---|---|
| 400 | Invalid input | field errors, `REASON_REQUIRED`, `PROMISED_TIME_IN_PAST` |
| 401 | No or unknown user | `NOT_AUTHENTICATED` |
| 403 | Role not allowed | `FORBIDDEN_FOR_ROLE` |
| 404 | Not found | `DELIVERY_NOT_FOUND` |
| 409 | Someone else changed it first | `CONCURRENCY_CONFLICT` |
| 422 | Valid request that breaks a dispatch rule | `DRIVER_UNAVAILABLE`, `DELIVERY_IN_TRANSIT_LOCKED`, `INVALID_STATUS_TRANSITION` |

## 8. Database structure

```
Users (Id PK, Name, Role)
Drivers (Id PK, Name, Phone, Availability, AvailabilityChangedAt, Version*)
Deliveries (Id PK, Destination, PromisedAt, Status, AssignedDriverId FK→Drivers, CreatedAt, UpdatedAt, DeliveredAt, Version*)
     index (Status, PromisedAt)
DeliveryHistory (Id PK, DeliveryId FK→Deliveries cascade, EventType, FromStatus, ToStatus,
                 FromDriverId FK, FromDriverName, ToDriverId FK, ToDriverName, Reason,
                 PerformedByUserId FK→Users, PerformedByName, PerformedByRole, OccurredAt)
     index (DeliveryId, OccurredAt)
* Version = optimistic concurrency token (EF: UPDATE ... WHERE Id = @id AND Version = @original)
```
All times are stored in UTC and shown in the browser's local time. Enums are stored as readable strings.

## 9. Troubleshooting

| Problem | Fix |
|---|---|
| `No EF Core migrations found` on startup | Run the `dotnet ef migrations add` command in 3.2, or use Option B |
| `dotnet ef` not found | `dotnet tool install --global dotnet-ef`, then open a new terminal |
| Cannot connect to `(localdb)\MSSQLLocalDB` | Run `sqllocaldb start MSSQLLocalDB`, or switch to SQL Express in the connection string |
| SSL / certificate error | Keep `TrustServerCertificate=True` in the connection string |
| UI says "Cannot reach the server" | Start the API first; it must listen on http://localhost:5080 (see `proxy.conf.json`) |
| Port 5080 in use | Change it in `Properties/launchSettings.json` **and** `frontend/dispatch-ui/proxy.conf.json` |

## 10. Deliberately left out (time-box)

Real authentication (passwords/JWT), a driver mobile app (status changes are made from the desk), push
notifications (SignalR), paging/filtering on the server, a generic audit log, customer notifications,
cancelling deliveries, Angular unit tests (business rules are tested in the backend), visual polish, deployment.

## 11. AI usage disclosure

*(Edit this section so it describes your own process before you submit.)*
An AI assistant (Claude) was used to draft the code skeleton, seed data, tests and documentation from my
design decisions (rules table, roles, concurrency approach). I reviewed and changed: … I verified by: running
`dotnet test`, going through the end-to-end script above, and checking the generated migration against
`database/DispatchDesk.sql`.
