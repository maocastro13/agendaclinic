# Case study: one agenda for clinics that don't share software

*Versión en español del contexto: [README.es.md](../README.es.md).*

## The problem

I interviewed a receptionist at an aesthetic-surgery clinic in Bogotá with three locations. Two problems took most of her day:

1. **Locations out of sync.** An appointment booked at one location wasn't visible at the others until someone called or refreshed.
2. **Doctors who work at several clinics.** Each clinic runs its own closed software. Receptionists copy every appointment by hand into the other systems, and when two people book the same doctor at the same time, the doctor ends up **double-booked**.

The second problem has two parts that look alike but need different answers: two receptionists **inside the network** racing for the same slot, and a clinic **outside the network** that has no integration at all.

## Constraints

- **No integration with the other clinics' systems.** They are closed products; the only thing almost every calendar understands is iCalendar (`.ics`).
- **Patient privacy** (Colombian Law 1581 of 2012). A location may see that a doctor is busy at another location, but not who the patient is.
- **Real scheduling rules.** A procedure is followed by a preparation buffer, and moving between locations takes travel time. "9:00–10:00 vs 9:30–10:30" is the easy case.
- **The original course requirement:** a desktop client that opens in Visual Studio 2019 (.NET Framework 4.8), talking to a modern API (.NET 10).

## Decision 1: model time as intervals, with buffers and travel

Every check is an interval test on half-open ranges, `A.Start < B.End && B.Start < A.End`, but the occupied range is wider than the appointment:

- The **buffer** after a procedure is occupied time (`End + BufferAfter`), and it is copied onto the appointment so editing the catalog never moves existing bookings.
- If the previous or next appointment is at **another location**, the travel time from `ClinicTravelTime` is added after the buffer.
- Only the procedure itself, not the buffer, must fit inside the doctor's working hours at that location.

These rules live in a pure domain layer (`SchedulingPolicy`, `AvailabilityCalculator`) with 50 unit tests. Every violation is returned together, in one **409** response that also carries the **next free start**, so the receptionist gets an answer, not just a "no". See [ADR-003](decisions.md#adr-003--reglas-de-tiempo-del-dominio) and [ADR-006](decisions.md#adr-006--contrato-http-de-la-api).

## Decision 2: lock the doctor, not the table

Validating before inserting isn't enough: two requests can both validate against the same snapshot and both insert. The options were:

| Option | Why not (or why) |
|---|---|
| `SERIALIZABLE` transaction | Key-range locks on the appointments index; deadlocks under load and hard to reason about. |
| Unique constraint | Can't express "overlaps", only "equal". |
| Optimistic concurrency (`rowversion`) | Protects an existing row, not the empty gap where a new one is about to land. |
| **Application lock per doctor** | `sp_getapplock` on `doctor:{id}` inside a `READ COMMITTED` transaction, taken **before** re-reading the agenda. |

The lock key is the **doctor**, not the location, so the same mechanism protects bookings across locations. The insert and the replication tasks for outside clinics commit together, and the lock is released on commit or rollback. A lock timeout becomes **503 with `Retry-After`** instead of a 500.

**Proof:** an integration test against a real SQL Server fires two identical bookings at the same time, five rounds in a row, and asserts exactly one `201` and one `409` each time. It runs in CI on Linux against SQL Server 2022 in a container. See [ADR-005](decisions.md#adr-005--reserva-segura-ante-concurrencia).

## Decision 3: real time with a fallback

Inside the network, every change is pushed through **SignalR** (`AgendaChanged`). The event carries no patient data: clients re-fetch the agenda and the API applies the privacy filter, so any location can subscribe to any doctor safely. If the push fails, the booking still succeeds. The web client reconnects automatically, and the desktop client also polls every 30 seconds. See [ADR-008](decisions.md#adr-008--tiempo-real-con-signalr).

## Decision 4: federate with what every calendar already speaks

For clinics outside the network there is no API to call, so AgendaClinic meets them where they are:

- **Export:** each doctor has a busy-only `.ics` feed, protected by a per-doctor token. It contains "Busy" and the time, nothing else. Google Calendar, Outlook or the other clinic's software can subscribe to it.
- **Import:** the receptionist imports the other clinic's `.ics` (file or URL). Recurrences are expanded, free and cancelled events skipped, and the blocks become part of the doctor's occupied time. The **client** downloads URLs, never the server, to avoid SSRF.
- **No echoes:** imported blocks are never re-exported, so two systems subscribed to each other don't bounce events forever.
- **Manual replication queue:** for clinics that can't consume `.ics` at all, every booking, move or cancellation creates a task ("copy this to Clínica X") that the receptionist checks off.

See [ADR-009](decisions.md#adr-009--agenda-federada-ics).

## From course project to portfolio

The course version (graded 100%) had a WinForms client and a clinic API key. To make it something anyone can open from a link, I added, one pull request per phase:

- **Production hardening:** FluentValidation, Serilog with correlation IDs, health checks, rate limiting, HSTS.
- **User accounts with roles** (Admin, Reception, Doctor) and JWT, coexisting with the API key so the desktop client still works ([ADR-011](decisions.md#adr-011--usuarios-con-jwt-y-convivencia-con-la-clave-de-sede)).
- **A Blazor WebAssembly client** hosted by the API on the same origin ([ADR-012](decisions.md#adr-012--cliente-blazor-webassembly-hospedado-por-la-api)).
- **Metrics, reminders and FHIR R4:** an occupancy dashboard, an outbox-based reminder worker ([ADR-015](decisions.md#adr-015--recordatorios-con-bandeja-de-salida)) and a read-only FHIR facade ([ADR-014](decisions.md#adr-014--fhir-r4-de-solo-lectura)).
- **Docker and Azure free tier** with Bicep and passwordless OIDC deployment ([ADR-013](decisions.md#adr-013--despliegue-en-la-capa-gratuita-de-azure)).

## What going live taught me

- **The server's clock is not the clinic's clock.** Dates are stored as clinic local time. Everything worked on my machine in Bogotá; on Azure (UTC) the demo seeded appointments a day late in the evening, and a browser date sent as `08:00-05:00` was read as 13:00. Every "now" now goes through `IClinicClock`, request dates with an offset are converted to clinic time, and the Linux CI job (UTC) has tests for both.
- **Free tiers have sharp edges.** The student subscription allowed one region with SQL and no free database offer there, university tenants block app registrations, and a crash-looping container burns the daily CPU quota of an F1 plan. Each one is documented in [deploy.md](deploy.md).

## Results

- **Zero double-bookings by construction:** the concurrency test proves exactly one winner per race, and every rule is checked server-side.
- **Changes appear at the other location in under a second**, with reconnection and polling as safety nets.
- **Interoperability without integration:** `.ics` export and import, a replication queue, and FHIR R4 for systems that speak it.
- **126 automated tests** (50 domain, 70 integration against real SQL Server, 6 bUnit), coverage on Codecov, and CI on Linux, Windows, Docker and Bicep.
- **A public demo** on Azure at no cost, redeployed automatically after every green build on `main`.
