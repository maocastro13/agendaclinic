# Arquitectura de AgendaClinic

## Vista general

```mermaid
flowchart LR
    subgraph Clientes
        WEB["Blazor WebAssembly<br/>navegador (JWT)"]
        W1["WinForms<br/>escritorio (X-Clinic-Key)"]
    end

    subgraph Api["AgendaClinic.Api (ASP.NET Core, .NET 10)"]
        STATIC["Archivos del cliente web<br/>mismo origen"]
        REST["Controladores REST<br/>JWT o X-Clinic-Key"]
        HUB["SignalR Hub<br/>/hubs/agenda"]
        FHIR["FHIR R4<br/>/fhir (solo lectura)"]
        FEED["Feed busy.ics<br/>(token del médico)"]
        WORK["ReminderWorker<br/>DemoResetWorker"]
    end

    APP["Application<br/>BookingService · AgendaQueryService<br/>FederationService · MetricsQueryService<br/>ReminderDispatcher"]
    DOM["Domain<br/>SchedulingPolicy · AvailabilityCalculator"]
    INF["Infrastructure<br/>EF Core · sp_getapplock · Ical.Net<br/>Firely · OutboxReminderSender"]
    DB[("SQL Server<br/>LocalDB / contenedor / Azure SQL")]

    EXT["Otras clínicas<br/>Google / Outlook"]
    EHR["Sistemas FHIR"]

    WEB -- "descarga" --> STATIC
    WEB & W1 -- "HTTP JSON" --> REST
    HUB -- "AgendaChanged" --> WEB & W1
    REST & FHIR & WORK --> APP --> DOM
    APP --> INF --> DB
    APP -. "notifica" .-> HUB
    FEED --> APP
    EXT -- "suscripción .ics" --> FEED
    EHR -- "GET application/fhir+json" --> FHIR
```

| Capa | Proyecto | Framework | Responsabilidad |
|---|---|---|---|
| Dominio | `AgendaClinic.Domain` | .NET 10 | Entidades y reglas puras: overlap por intervalos, buffers, traslado entre sedes, jornada laboral, bloques externos y cálculo de disponibilidad. No depende de nada. |
| Contratos | `AgendaClinic.Contracts` | .NET Standard 2.0 | DTOs y nombres de eventos compartidos por la API (.NET 10) y el cliente (.NET Framework 4.8). |
| Aplicación | `AgendaClinic.Application` | .NET 10 | Casos de uso (reservar, mover, cancelar, consultar, federar, métricas y recordatorios) e interfaces (`IAgendaDbContext`, `IDoctorScheduleLock`, `ICalendarCodec`, `IAgendaNotifier`, `IReminderSender`, `IClinicClock`). |
| Infraestructura | `AgendaClinic.Infrastructure` | .NET 10 | EF Core + SQL Server, migraciones, datos semilla, bloqueo por médico con `sp_getapplock`, iCalendar con Ical.Net, mapeadores FHIR (Firely) y la bandeja de salida de recordatorios. |
| API | `AgendaClinic.Api` | .NET 10 | REST, autenticación JWT o por clave de sede, hub de SignalR, FHIR R4, trabajos en segundo plano, health checks y OpenAPI/Swagger. Sirve el cliente web. |
| Cliente web | `AgendaClinic.Web` | .NET 10 (Blazor WebAssembly) | Interfaz web con MudBlazor: agenda, pacientes, métricas, recordatorios y réplica manual. Solo consume la API. |
| Cliente de escritorio | `AgendaClinic.WinForms` | .NET Framework 4.8 | Interfaz de escritorio con la clave de sede. Solo consume la API: no contiene reglas de negocio. |

## Reserva segura ante concurrencia

Dos sedes intentan reservar al mismo médico en el mismo horario. El bloqueo es **por médico** (no por sede), así que también cubre los choques entre clínicas distintas.

```mermaid
sequenceDiagram
    autonumber
    participant A as Sede Chicó
    participant B as Sede Usaquén
    participant API as API (BookingService)
    participant SQL as SQL Server

    par Reserva simultánea
        A->>API: POST /api/appointments (Dr. Rincón 10:00)
    and
        B->>API: POST /api/appointments (Dr. Rincón 10:00)
    end
    API->>SQL: BEGIN TRAN + sp_getapplock 'doctor:2' (A)
    API->>SQL: BEGIN TRAN + sp_getapplock 'doctor:2' (B) — espera
    API->>SQL: Releer agenda, validar e INSERT (A)
    API->>SQL: COMMIT (A) — libera el bloqueo
    API-->>A: 201 Created
    API->>SQL: Releer agenda (B) — ya ve la cita de A
    API->>SQL: ROLLBACK (B)
    API-->>B: 409 Conflict + nextAvailableStart
    API--)A: SignalR AgendaChanged
    API--)B: SignalR AgendaChanged
```

## Modelo de datos (ERD)

```mermaid
erDiagram
    Clinic ||--o{ DoctorClinicSchedule : "tiene jornadas"
    Doctor ||--o{ DoctorClinicSchedule : "trabaja en"
    Clinic ||--o{ ClinicTravelTime : "origen"
    Clinic ||--o{ ClinicTravelTime : "destino"
    Clinic ||--o{ Patient : "registra"
    Clinic ||--o{ Appointment : "agenda"
    Doctor ||--o{ Appointment : "atiende"
    Patient ||--o{ Appointment : "asiste"
    Procedure ||--o{ Appointment : "define duración"
    Appointment ||--o{ AppointmentService : "servicios adicionales"
    Appointment ||--o{ ReplicationTask : "genera"
    Doctor ||--o{ ExternalBlock : "bloqueos importados"
    Doctor ||--o{ ExternalCalendarLink : "clínicas externas"
    Appointment ||--o{ Reminder : "recordatorios"
    Clinic ||--o{ UserAccount : "sede principal"
    Doctor |o--o| UserAccount : "cuenta del médico"

    Clinic {
        int Id PK
        string Name
        string Address
        string ApiKeyHash "SHA-256"
        string Color
    }
    Doctor {
        int Id PK
        string FullName
        string Specialty
        string PhotoUrl
        string IcsToken
    }
    DoctorClinicSchedule {
        int Id PK
        int DoctorId FK
        int ClinicId FK
        int DayOfWeek
        time Start
        time End
    }
    ClinicTravelTime {
        int FromClinicId PK
        int ToClinicId PK
        int Minutes
    }
    Patient {
        int Id PK
        int ClinicId FK
        string FullName
        string DocumentId
        string Phone
        string Email
    }
    Procedure {
        int Id PK
        string Name
        int DurationMinutes
        int BufferAfterMinutes
        string Color
    }
    Appointment {
        int Id PK
        int DoctorId FK
        int ClinicId FK
        int PatientId FK
        int ProcedureId FK
        datetime Start
        datetime End
        int BufferAfterMinutes
        string Type "InPerson | Virtual"
        bool SendReminder
        string Status "Booked | Cancelled | Fulfilled"
        rowversion RowVersion
    }
    AppointmentService {
        int Id PK
        int AppointmentId FK
        string Name
    }
    ExternalBlock {
        int Id PK
        int DoctorId FK
        datetime Start
        datetime End
        string Source
        string ExternalUid
    }
    ExternalCalendarLink {
        int Id PK
        int DoctorId FK
        string ExternalClinicName
        string Mode "Ics | Manual"
        string IcsUrl
    }
    ReplicationTask {
        int Id PK
        int AppointmentId FK
        string TargetExternalClinic
        string Action "Create | Move | Cancel"
        string Payload
        datetime CreatedAt
        bool Done
        datetime DoneAt
    }
    Reminder {
        int Id PK
        int AppointmentId FK
        datetime AppointmentStart "único con AppointmentId"
        string Channel "Email | Sms"
        string Recipient
        string Body
        datetime ProcessedAt
        string Status "Sent | Failed"
    }
    UserAccount {
        int Id PK
        string Email
        string PasswordHash "PBKDF2"
        string Role "Admin | Reception | Doctor"
        int ClinicId FK
        int DoctorId FK
        int FailedSignInCount
        datetime LockoutEndUtc
    }
```

## Reglas de negocio implementadas

| Regla | Dónde | Pruebas |
|---|---|---|
| Overlap por intervalos `A.Start < B.End && B.Start < A.End` (9:00–10:00 contra 9:30–10:30 choca) | `Domain/Scheduling/SchedulingPolicy` | `Domain.Tests`, `AppointmentTests.NineToTen_Versus_NineThirty…` |
| Buffer `End + BufferAfter` | `Domain` (`OccupiedEnd`) | `Domain.Tests` |
| Traslado entre sedes (`ClinicTravelTime`) | `SchedulingPolicy` | `Domain.Tests` |
| Jornada laboral por sede, fechas pasadas y bloques externos | `SchedulingPolicy` | `Domain.Tests`, `FederationTests` |
| Concurrencia: exactamente una de dos reservas simultáneas gana | `BookingService` + `SqlDoctorScheduleLock` | `AppointmentTests` (5 rondas) |
| 409 con el siguiente horario libre | `AvailabilityCalculator.FindNextAvailable` | `AppointmentTests` |
| Privacidad: otras sedes solo ven "Ocupado – otra sede" | `AgendaQueryService` | `AppointmentTests` |
| Tiempo real | `AgendaHub` + `SignalRAgendaNotifier` | `AgendaHubTests` |
| Feed e importación `.ics`, cola de replicación | `FederationService` + `IcalNetCalendarCodec` | `FederationTests` |

## Autenticación

| Credencial | Quién la usa | Qué obtiene |
|---|---|---|
| JWT (`Authorization: Bearer`, o `access_token` en `/hubs/agenda`) | Cliente web | El rol del usuario (Admin, Recepción o Médico) en la sede elegida |
| `X-Clinic-Key` | Cliente WinForms | Recepción de esa sede |

Un *policy scheme* elige el esquema según el encabezado, y los dos emiten el mismo claim de sede. Ver ADR-011.

## Despliegue

```mermaid
flowchart LR
    DEV["Push / merge a main"] --> CI["CI (GitHub Actions)<br/>Linux + SQL Server 2022 · Windows · Docker · Bicep"]
    CI -- "verde" --> CD["deploy.yml<br/>dotnet publish"]
    CD -- "OIDC (sin secretos)" --> AZ["Azure App Service F1<br/>Linux, .NET 10"]
    AZ --> SQL[("Azure SQL")]
    USER["Navegador"] -- "HTTPS + WebSockets" --> AZ
```

- `docker compose up --build` levanta lo mismo en local: la API con el cliente web y SQL Server 2022.
- Las migraciones se aplican al arrancar. La zona horaria de las clínicas es configurable (`Clinic:TimeZone`), así que el servidor puede correr en UTC.
- Pasos y límites del plan gratuito en [deploy.md](deploy.md). Decisiones en ADR-012 y ADR-013.

## HL7 FHIR R4 (solo lectura)

La API expone una fachada FHIR en `/fhir` (ADR-014):

| AgendaClinic | Recurso FHIR R4 | Endpoint |
|---|---|---|
| `Patient` | `Patient` | `GET /fhir/Patient/{id}` |
| `Doctor` | `Practitioner` | `GET /fhir/Practitioner/{id}` |
| `Appointment` | `Appointment` | `GET /fhir/Appointment/{id}` y `GET /fhir/Appointment?date=yyyy-MM-dd&practitioner=Practitioner/{id}` (Bundle) |
| Capacidades del servidor | `CapabilityStatement` | `GET /fhir/metadata` (público) |

Siguen como trabajo futuro, con el mismo mapeo de nombres:

| AgendaClinic | Recurso FHIR R4 |
|---|---|
| `Clinic` | `Location` / `Organization` |
| `DoctorClinicSchedule` | `Schedule` (+ `PractitionerRole`) |
| Horarios libres de `availability` | `Slot` (`status = free`) |
| `BusyBlock`, `ExternalBlock` | `Slot` (`status = busy`) |
| `Procedure` | `HealthcareService` / `ActivityDefinition` |

La escritura (`POST /fhir/Appointment`) reutilizaría `BookingService` para no duplicar las reglas.
