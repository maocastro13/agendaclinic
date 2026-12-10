# Plan de trabajo — AgendaClinic

**Fecha límite:** domingo 6 de diciembre de 2026, 11:55 p. m. ET (en diciembre, la hora del Este coincide con la de Bogotá).
**Colchón:** sábado 5 de diciembre.
**Inicio:** martes 1 de diciembre de 2026. Quedan 5 días útiles, así que el alcance se protege así: **F0–F3 + F6 = entrega del curso**. F4 y F5 suman puntos de "aportes adicionales" y F7 es solo para el portafolio.

---

## Estado del entorno (paso 0, 1 de diciembre)

| Herramienta | Estado | Acción |
|---|---|---|
| .NET SDK | Solo 9.0.320. Runtimes 8.0.33 y 9.0.22. **.NET 8 y .NET 9 dejaron de tener soporte el 10 de noviembre de 2026.** | Instalar el SDK de .NET 10 (LTS): `winget install Microsoft.DotNet.SDK.10` (10.0.404) |
| Windows Desktop (WinForms) | Runtime presente. VS Community 2022 con la carga de trabajo "Escritorio .NET" | Para usar el Designer con .NET 10 hace falta VS 2026 (18.x). Ver la decisión D1 |
| ASP.NET (VS) | VS 2022 no tiene la carga de trabajo "ASP.NET y desarrollo web" | No es obligatoria: la API se compila con el CLI |
| SQL Server LocalDB | No está instalado | Instalarlo con el instalador de VS (carga de trabajo "Almacenamiento y procesamiento de datos") o con el MSI de SQL Server Express LocalDB |
| Docker | No está instalado | No hace falta: las pruebas de integración usan LocalDB (decisión D2) |
| git | 2.43 | OK |
| gh | No está instalado | `winget install GitHub.cli` y luego **tú** ejecutas `gh auth login` |
| az | No está instalado | Opcional, solo para F7 |

---

## Decisiones tomadas (1 de diciembre)

- **D1. Arquitectura híbrida (opción B, aprobada por Mauricio):**
  - `AgendaClinic.WinForms` → **.NET Framework 4.8**, `LangVersion 9.0` (el máximo que compila VS 2019) y proyecto de estilo SDK (VS 2019 16.8+ lo abre con el Designer clásico).
  - `AgendaClinic.Contracts` (nuevo) → **netstandard2.0**, `LangVersion 9.0`: DTOs y nombres de eventos de SignalR que comparten la API y el cliente.
  - Domain, Application, Infrastructure, Api y las pruebas → **.NET 10 LTS**.
  - Dos soluciones: `AgendaClinic.sln` (todo, VS 2022/2026) y `AgendaClinic.Desktop.sln` (WinForms + Contracts, **se abre en VS 2019**).
  - El cliente no referencia el dominio: la disponibilidad la calcula la API y el cliente solo la muestra. Así la lógica de negocio sigue fuera de la interfaz.
  - A futuro (portafolio): migrar el cliente a .NET 10 y documentar esa migración como una pieza aparte.
- **D2. Base de datos:** SQL Server LocalDB en local, en CI y en la máquina del evaluador. **Sin Docker**, por tres razones: los runners `windows-latest` no corren contenedores Linux (Testcontainers fallaría en CI), Docker Desktop en Windows Home exige WSL2 y el evaluador tendría que instalarlo.
- **D3. Instalaciones:** SDK de .NET 10, GitHub CLI y LocalDB. `gh auth login` lo haces tú.

---

## Estrategia de orquestación de modelos

Opus orquesta y es dueño de la calidad. Solo delega cuando la tarea tiene una especificación cerrada y un tamaño mediano o grande; las ediciones pequeñas se quedan en Opus, porque un subagente arranca sin contexto y eso también consume.

| Modelo | Uso | Por qué |
|---|---|---|
| **Opus** (orquestador) | Arquitectura, reglas de dominio (overlap, buffers, traslado, disponibilidad), transacción con `sp_getapplock` y 409, privacidad por clínica, hub de SignalR, revisión de los diffs de lo delegado, depuración de pruebas en rojo y `docs/decisions.md` | Son las piezas en las que un error cuesta puntos o rompe la concurrencia |
| **Sonnet** | Implementación a partir de una especificación de Opus: configuraciones de EF y datos semilla, controladores CRUD, los formularios WinForms (código del Designer + eventos), exportación e importación `.ics`, pantalla de replicación, README y diagramas Mermaid | Es código de volumen con un patrón claro y se verifica de forma barata compilando y probando |
| **Haiku** | Tareas mecánicas: barrido de comentarios XML en las clases públicas, revisión de ortografía de los textos de la interfaz en español, empaquetado del zip, búsquedas de solo lectura | Es la opción de menor costo para trabajo sin juicio de diseño |

Control de calidad de lo delegado: compilación sin advertencias nuevas, todas las pruebas en verde y revisión de Opus del diff en las partes críticas (dominio, concurrencia y privacidad).

---

## Fases

### F0 — Setup (martes 1 dic, ~2 h)
- Solución `AgendaClinic.sln` con los 6 proyectos de `src/` (los 5 de la sección 4 de `CLAUDE.md` más `Contracts`) y los 2 de `tests/`, y `AgendaClinic.Desktop.sln` para VS 2019 (ADR-001).
- `.gitignore` de .NET, `README.md` inicial, `docs/decisions.md`, `Directory.Build.props` (nullable, advertencias como errores en Domain, generación de documentación XML).
- Repositorio público `agenda-clinic` creado con `gh` y primer push.
- CI en GitHub Actions (`windows-latest`): restore, build y test.

**Criterios de aceptación:** `dotnet build` y `dotnet test` pasan en local; el workflow aparece en verde en GitHub; no hay secretos en el repositorio.

### F1 — Dominio + pruebas TDD (martes 1 dic, ~4 h)
- Entidades de la sección 6 y reglas de la sección 5: overlap por intervalos, `End + BufferAfter`, `TravelMinutes` entre sedes, horario laboral por clínica (`DayOfWeek[]`), fechas pasadas, `ExternalBlock` y cálculo de slots disponibles.
- Reloj inyectable (`TimeProvider`) para que las pruebas de "fecha pasada" sean deterministas.

**Criterios de aceptación:** pruebas xUnit + FluentAssertions en verde, incluida la de 9:00–10:00 contra 9:30–10:30 (debe chocar) y los bordes (10:00–11:00 justo después de 9:00–10:00 no choca sin buffer, pero sí choca con buffer); el 100 % de las ramas de las reglas de overlap y validación queda cubierto (se mide con coverlet).

### F2 — API + SQL (miércoles 2 dic, ~7 h)
- EF Core + SQL Server, migración inicial y datos semilla (3 clínicas, 4 médicos de los cuales 2 son compartidos, pacientes, y procedimientos con duración, buffer y color).
- Endpoints CRUD de citas, `GET /api/doctors/{id}/availability`, catálogos (clínicas, médicos y procedimientos).
- Middleware `X-Clinic-Key` → `ClinicId`; las citas de otra clínica salen como `BusyBlock` con la etiqueta "Ocupado – otra sede".
- Reserva en una transacción con `sp_getapplock` (`doctor:{id}`); si hay conflicto, devuelve **409** con `nextAvailableStart`.
- Swagger/OpenAPI con el encabezado `X-Clinic-Key` documentado. La cadena de conexión va en `appsettings.Development.json` (LocalDB, sin secretos).

**Criterios de aceptación:** pruebas de integración con `WebApplicationFactory` + LocalDB: CRUD, filtro de privacidad, 401 sin clave, 409 con el siguiente horario y **dos reservas simultáneas → exactamente una 201 y una 409**. El CI sigue en verde.

### F3 — Cliente WinForms (jueves 3 dic, ~8 h)
- Formularios hechos con el Designer: Principal, Cita, Disponibilidad y Replicación (son 4, y la actividad pide al menos 3).
- Todos los controles de la tabla de la sección 7: `Font`, `LinkLabel`, colores, `PictureBox`, `ListBox` con dibujo propio, `CheckedListBox`, `ComboBox`, `MonthCalendar` con `BoldedDates`, `DateTimePicker`, `CheckBox` y `RadioButton`.
- `ApiClient` con `HttpClient`; la URL de la API y la clave de la clínica se leen de `appsettings.json`. Se muestra la disponibilidad antes de reservar, se piden confirmaciones para crear, mover y cancelar, y el 409 aparece en rojo con el siguiente horario sugerido.
- **Checkpoint de seguridad (jueves por la noche):** zip provisional que ya se podría entregar.

**Criterios de aceptación:** recorrido manual documentado con capturas (crear, ver el conflicto, mover y cancelar); los 11 controles son visibles y funcionales; la lógica de negocio queda fuera de los formularios.

### F4 — Tiempo real (viernes 4 dic, ~3 h)
- Hub de SignalR con grupos por médico y por clínica que emite `AppointmentCreated/Changed/Cancelled`.
- El cliente refresca el `ListBox` y los `BoldedDates`; si la conexión cae, un `Timer` hace polling cada 30 s y el estado se ve en la barra de estado.

**Criterios de aceptación:** con dos instancias del cliente (dos sedes), la cita creada en una aparece en la otra en menos de 2 s; al detener el hub, el polling sigue funcionando. Hay una prueba de integración del hub.

### F5 — Agenda federada (viernes 4 dic, ~4 h)
- `GET /api/doctors/{id}/busy.ics?token=` (Ical.Net) que solo expone bloques de ocupado.
- Importación de `.ics` (archivo o URL) → `ExternalBlocks`, que bloquean la disponibilidad.
- `ReplicationTask` se genera al crear, mover o cancelar si el médico tiene un `ExternalCalendarLink` en modo `Manual`; en WinForms se ve en un `CheckedListBox` con el botón "Copiar datos" y la opción de marcar como hecha.

**Criterios de aceptación:** el `.ics` exportado se valida volviéndolo a importar en una prueba; un bloque importado impide reservar (prueba); la cola se marca como hecha y se guarda `DoneAt`.
**Recorte si el tiempo no alcanza:** primero se sacrifica la importación por URL (queda solo la de archivo).

### F6 — Entrega del curso (sábado 5 dic, ~4 h)
- README con capturas, diagramas Mermaid (arquitectura y ERD), pasos para ejecutar en local (LocalDB y varios proyectos de inicio en VS), mapa de controles contra requisitos y enlace al repositorio.
- Comentarios XML en las clases públicas (barrido con Haiku) y ortografía de la interfaz revisada.
- Zip `Final project_Castro.zip` sin `bin/`, `obj/` ni `.vs/`, probado con una descompresión limpia y una compilación.

**Criterios de aceptación:** al descomprimir el zip en una carpeta nueva, `dotnet build` y `dotnet test` pasan, la API arranca y crea la base de datos, y el cliente se conecta. Todo esto queda listo el sábado; el domingo solo se sube a Moodle.

### F7 — Portafolio (opcional, después de entregar)
- Azure App Service (con WebSockets) + Azure SQL y CD con GitHub Actions; requiere `az` y revisar los créditos de Azure for Students.
- Badge de CI y la sección "Trabajo futuro: HL7 FHIR R4" (Schedule, Slot y Appointment).

---

## Calendario

| Día | Fases | Hito |
|---|---|---|
| Mar 1 | F0, F1 | Dominio probado y CI en verde |
| Mié 2 | F2 | API con concurrencia probada |
| Jue 3 | F3 | **Zip provisional que ya se puede entregar** |
| Vie 4 | F4, F5 | Aportes adicionales |
| Sáb 5 | F6 | **Entregable final listo** (colchón) |
| Dom 6 | Subir a Moodle antes de las 11:55 p. m. | — |

## Riesgos

- **Instrucción de VS 2019** → decisión D1.
- **El evaluador no tiene LocalDB** → el README trae los pasos de instalación y el zip incluye capturas y un enlace a un video corto opcional.
- **Calendario apretado** → hay un checkpoint entregable el jueves y el orden de recorte es F5 import URL → F4 → F5.
