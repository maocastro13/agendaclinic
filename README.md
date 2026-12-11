# AgendaClinic

[![CI](https://github.com/maocastro13/agendaclinic/actions/workflows/ci.yml/badge.svg)](https://github.com/maocastro13/agendaclinic/actions/workflows/ci.yml)
[![Deploy](https://github.com/maocastro13/agendaclinic/actions/workflows/deploy.yml/badge.svg)](https://github.com/maocastro13/agendaclinic/actions/workflows/deploy.yml)
[![codecov](https://codecov.io/github/maocastro13/agendaclinic/graph/badge.svg?token=E367TKFB2D)](https://codecov.io/github/maocastro13/agendaclinic)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

**English** · [Español](README.es.md)

A shared medical agenda for clinics with several locations and for doctors who work at several clinics. It prevents double-booking, even when two receptionists book the same slot at the same moment, keeps every location in sync in real time, and shares a doctor's availability with clinics that run other software, without exposing patient data.

### ▶ [Live demo](https://agendaclinic-jmlwanskcw6x4.azurewebsites.net/)

Sign in with one click as any demo user (password `Demo2026!`). Open **Recepción Chicó** and **Recepción Usaquén** in two tabs to watch a booking appear at the other location instantly.

| Demo user | Role | Can do |
|---|---|---|
| `recepcion.chico@agendaclinic.demo` | Reception | Agenda, patients, metrics and reminders of its location |
| `recepcion.usaquen@agendaclinic.demo` | Reception | Same, for Usaquén |
| `dra.perez@agendaclinic.demo` | Doctor | Read-only view of her own agenda |
| `admin@agendaclinic.demo` | Admin | Every location, metrics across the network |

> The demo runs on Azure's free tier: the first visit after a while may take a few seconds while the app and the database wake up. Data resets every night.

![Real-time sync between two locations](docs/capturas/web/realtime.gif)

*Left: Usaquén. Right: Chicó books Dra. Pérez; the API rejects the first time with every reason and the next free slot, the booking goes through, and Usaquén sees "Busy – another location" without refreshing.*

---

## The problem

I validated it with a receptionist at an aesthetic-surgery clinic in Bogotá:

1. **Locations out of sync:** an appointment booked at one location doesn't show up at the others in real time.
2. **Doctors who work at several clinics:** each clinic runs a different, usually closed, system. Receptionists copy every appointment by hand into the others, which means rework and **double-booking**.

The full story, with the alternatives I weighed, is in the **[case study](docs/case-study.md)**.

## Features

| Need | How AgendaClinic solves it |
|---|---|
| Every location sees the same agenda | One database behind one API. Changes are pushed with **SignalR**. |
| Never book two overlapping appointments | **Interval** checks (`A.Start < B.End && B.Start < A.End`) that include the **buffer** after each procedure and the **travel time** when the previous or next appointment is at another location. |
| Two receptionists can't take the same slot at once | A transaction with a **per-doctor lock** (`sp_getapplock`). The second booking gets **409** with every violation and the **next free slot**. |
| Privacy between clinics (Colombian Law 1581) | Each location sees details only for its own appointments; the rest show as "Busy – another location". |
| Clinics with other systems | **Export** a busy-only `.ics` feed per doctor, **import** `.ics` from other calendars, and a **manual replication queue** for systems that can't read `.ics`. |
| Interoperability | Read-only **HL7 FHIR R4** API (`Patient`, `Practitioner`, `Appointment`, search Bundle). |
| Management | **Metrics dashboard** (occupancy per doctor and location, appointments per day, cancellation rate, top procedures). |
| Patient reminders | A background worker sends one reminder 24 h before each appointment; the demo keeps them in an **outbox** instead of sending them. |
| Users and roles | **JWT** sign-in with Admin, Reception and Doctor roles; the desktop client keeps using its clinic key. |

## Screenshots

| Daily agenda with another location's busy time | Conflict with the next free slot |
|---|---|
| ![Agenda](docs/capturas/web/agenda.png) | ![Conflict](docs/capturas/web/conflicto.png) |

| Metrics dashboard | Reminder outbox |
|---|---|
| ![Metrics](docs/capturas/web/metricas.png) | ![Reminders](docs/capturas/web/recordatorios.png) |

The original desktop client (WinForms, .NET Framework 4.8) still works against the same API: [desktop screenshots](docs/capturas/).

## Key engineering decisions

Short ADRs in [docs/decisions.md](docs/decisions.md) (in Spanish):

- **[Per-doctor application lock](docs/decisions.md#adr-005--reserva-segura-ante-concurrencia)** instead of `SERIALIZABLE`: no range-lock deadlocks, and it covers clashes across locations. An integration test races two identical bookings five times and expects exactly one winner each time.
- **[Time rules in a pure domain](docs/decisions.md#adr-003--reglas-de-tiempo-del-dominio):** half-open intervals, buffers, travel time, and clinic local time behind an injected clock.
- **[One 409 for every schedule violation](docs/decisions.md#adr-006--contrato-http-de-la-api)**, always with the next free start, so clients handle a single case.
- **[Federation through `.ics`](docs/decisions.md#adr-009--agenda-federada-ics):** a token-protected busy feed, client-side downloads to avoid SSRF, and no re-export of imported blocks to avoid echoes.
- **[JWT next to the clinic key](docs/decisions.md#adr-011--usuarios-con-jwt-y-convivencia-con-la-clave-de-sede):** a policy scheme picks the scheme per request, so the desktop client didn't change.
- **[Blazor WebAssembly hosted by the API](docs/decisions.md#adr-012--cliente-blazor-webassembly-hospedado-por-la-api):** one origin, no CORS, shared DTOs.
- **[Azure free tier with OIDC](docs/decisions.md#adr-013--despliegue-en-la-capa-gratuita-de-azure):** Bicep, deploy only after green CI, no Azure secrets in GitHub.
- **[Read-only FHIR R4](docs/decisions.md#adr-014--fhir-r4-de-solo-lectura)** and **[reminders through an outbox](docs/decisions.md#adr-015--recordatorios-con-bandeja-de-salida).**

## Architecture

```mermaid
flowchart LR
    WEB["Blazor WebAssembly<br/>(browser, JWT)"]
    WIN["WinForms .NET 4.8<br/>(desktop, clinic key)"]
    EXT["Other clinics<br/>Google / Outlook"]
    EHR["FHIR systems"]

    subgraph API["AgendaClinic.Api — ASP.NET Core 10"]
        REST["REST + auth"]
        HUB["SignalR hub"]
        FHIR["/fhir"]
        ICS["busy.ics feed"]
        BG["Reminder and demo-reset workers"]
    end

    APP["Application<br/>use cases"]
    DOM["Domain<br/>scheduling rules"]
    INF["Infrastructure<br/>EF Core · sp_getapplock · Ical.Net · Firely"]
    DB[("SQL Server")]

    WEB & WIN --> REST
    HUB -. "AgendaChanged" .-> WEB & WIN
    EXT --> ICS
    EHR --> FHIR
    REST & FHIR & ICS & BG --> APP --> DOM
    APP --> INF --> DB
```

| Project | Framework | Role |
|---|---|---|
| `AgendaClinic.Domain` | .NET 10 | Entities and pure business rules |
| `AgendaClinic.Contracts` | .NET Standard 2.0 | DTOs shared by the API and both clients |
| `AgendaClinic.Application` | .NET 10 | Use cases and interfaces |
| `AgendaClinic.Infrastructure` | .NET 10 | EF Core + SQL Server, `sp_getapplock`, Ical.Net, FHIR mappers |
| `AgendaClinic.Api` | .NET 10 | Web API, SignalR, FHIR, background workers; hosts the web client |
| `AgendaClinic.Web` | .NET 10 | Blazor WebAssembly client (MudBlazor) |
| `AgendaClinic.WinForms` | .NET Framework 4.8 | Desktop client from the original course project |

More diagrams (concurrency sequence, ERD, deployment) in [docs/arquitectura.md](docs/arquitectura.md).

## Run it locally

### With Docker (the whole demo)

```powershell
docker compose up --build
```

Open <http://localhost:8080> and sign in with any demo user. SQL Server 2022 runs in a container and the database is created and seeded on startup. Swagger: <http://localhost:8080/swagger> · FHIR: <http://localhost:8080/fhir/metadata>.

### With the .NET SDK or Visual Studio

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and SQL Server LocalDB (included with Visual Studio's *Data storage and processing* workload).

```powershell
dotnet run --project src/AgendaClinic.Api --launch-profile http
```

The web client is at <http://localhost:5138>. In Visual Studio, open `AgendaClinic.sln` and pick the **API + WinForms** launch profile to run the desktop client too, or double-click `INICIAR.bat`. Troubleshooting and the desktop walkthrough are in the [Spanish README](README.es.md#cómo-ejecutarlo-en-local).

### Tests

```powershell
dotnet test AgendaClinic.sln
```

126 tests: 50 domain unit tests, 70 integration tests against a real SQL Server (including the two-bookings race), and 6 bUnit component tests. CI runs them on Linux against SQL Server 2022 in a container, builds the desktop client on Windows, smoke-tests the Docker image and validates the Bicep template.

## Deployment

Every green CI run on `main` publishes to Azure App Service (F1, Linux) through OIDC, with the database on Azure SQL. Infrastructure is in [`infra/main.bicep`](infra/main.bicep); the one-time setup and the free-tier limits are in [docs/deploy.md](docs/deploy.md).

---

Started as the final project for CST450 at Tiffin University (graded 100%); this repository is the extended portfolio version. Author: **Mauricio Andrés Castro**. [MIT License](LICENSE).
