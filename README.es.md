# AgendaClinic

[![CI](https://github.com/maocastro13/agendaclinic/actions/workflows/ci.yml/badge.svg)](https://github.com/maocastro13/agendaclinic/actions/workflows/ci.yml)
[![Deploy](https://github.com/maocastro13/agendaclinic/actions/workflows/deploy.yml/badge.svg)](https://github.com/maocastro13/agendaclinic/actions/workflows/deploy.yml)
[![codecov](https://codecov.io/github/maocastro13/agendaclinic/graph/badge.svg?token=E367TKFB2D)](https://codecov.io/github/maocastro13/agendaclinic)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Licencia: MIT](https://img.shields.io/badge/licencia-MIT-green.svg)](LICENSE)

[English](README.md) · **Español**

Agenda médica centralizada para clínicas con varias sedes y para médicos que trabajan en varias clínicas. Evita el overbooking aunque dos recepcionistas reserven el mismo horario al mismo tiempo, mantiene todas las sedes sincronizadas en tiempo real y comparte la disponibilidad del médico con clínicas que usan otro software, sin exponer datos de pacientes.

### ▶ [Demo en vivo](https://agendaclinic-jmlwanskcw6x4.azurewebsites.net/)

Entre con un clic como cualquier usuario demo (contraseña `Demo2026!`). Abra **Recepción Chicó** y **Recepción Usaquén** en dos pestañas: lo que reserve en una aparece al instante en la otra.

| Usuario demo | Rol | Qué puede hacer |
|---|---|---|
| `recepcion.chico@agendaclinic.demo` | Recepción | Agenda, pacientes, métricas y recordatorios de su sede |
| `recepcion.usaquen@agendaclinic.demo` | Recepción | Lo mismo, en Usaquén |
| `dra.perez@agendaclinic.demo` | Médico | Su propia agenda, solo lectura |
| `admin@agendaclinic.demo` | Administración | Todas las sedes y métricas de la red |

> La demo usa la capa gratuita de Azure: la primera visita después de un rato puede tardar unos segundos mientras despiertan la app y la base de datos. Los datos se reinician cada noche.

![Sincronización en tiempo real entre dos sedes](docs/capturas/web/realtime.gif)

*Izquierda: Usaquén. Derecha: Chicó reserva con la Dra. Pérez; la API rechaza el primer horario con todos los motivos y el próximo horario libre, la reserva entra y Usaquén ve "Ocupado – otra sede" sin recargar.*

> Nació como proyecto final del curso CST450 (Tiffin University), calificado con 100 %. Este repositorio es la versión extendida para portafolio; la versión entregada está en el tag [`v1.0-entrega`](https://github.com/maocastro13/agenda-clinic/tree/v1.0-entrega). Autor: **Mauricio Andrés Castro**.

---

## El problema

Lo validé con una recepcionista de una clínica de cirugía estética en Bogotá:

1. **Sedes desincronizadas:** una cita creada en la sede 1 no se ve en las demás sedes en tiempo real.
2. **Médicos que trabajan en varias clínicas:** cada clínica usa un software distinto, casi siempre cerrado. Las recepcionistas copian a mano cada cita en los otros sistemas, lo que genera retrabajo y **overbooking**.

La historia completa, con las alternativas que evalué, está en el **[caso de estudio](docs/case-study.md)** (en inglés).

## La solución

| Necesidad | Cómo la resuelve AgendaClinic |
|---|---|
| Que todas las sedes vean la misma agenda | Una base de datos central con una API. Los cambios se avisan por **SignalR**. |
| No agendar dos citas que se cruzan | Validación por **intervalos** (`A.Start < B.End && B.Start < A.End`), con **buffer** después de cada procedimiento y **tiempo de traslado** si la cita anterior o siguiente es en otra sede. |
| Que dos recepcionistas no reserven el mismo horario a la vez | Transacción con bloqueo por médico (`sp_getapplock`). La segunda reserva recibe **409** con todas las violaciones y el **siguiente horario libre**. |
| Privacidad entre clínicas (Ley 1581 de 2012) | Cada sede ve el detalle solo de sus citas. De las demás sedes solo ve "Ocupado – otra sede". |
| Clínicas externas con otros sistemas | **Exporta** un feed `.ics` de ocupados por médico, **importa** `.ics` de otras agendas y lleva una **cola de replicación** para los sistemas que no aceptan `.ics`. |
| Interoperabilidad | API **HL7 FHIR R4** de solo lectura (`Patient`, `Practitioner`, `Appointment` y búsqueda con Bundle). |
| Gestión | **Dashboard de métricas**: ocupación por médico y sede, citas por día, tasa de cancelación y procedimientos más reservados. |
| Recordatorios | Un proceso en segundo plano genera un recordatorio 24 h antes de cada cita; la demo los deja en una **bandeja de salida** en lugar de enviarlos. |
| Usuarios y roles | Inicio de sesión con **JWT** y roles Administración, Recepción y Médico; el cliente de escritorio sigue usando la clave de sede. |

## Capturas

| Agenda del día con ocupados de otra sede | Conflicto con el próximo horario libre |
|---|---|
| ![Agenda](docs/capturas/web/agenda.png) | ![Conflicto](docs/capturas/web/conflicto.png) |

| Dashboard de métricas | Bandeja de recordatorios |
|---|---|
| ![Métricas](docs/capturas/web/metricas.png) | ![Recordatorios](docs/capturas/web/recordatorios.png) |

### Cliente de escritorio (WinForms)

| Pantalla principal | Conflicto con el próximo horario libre |
|---|---|
| ![Pantalla principal](docs/capturas/01-principal.png) | ![Conflicto](docs/capturas/04-conflicto.png) |

| Disponibilidad antes de reservar | Cola de replicación | Importar `.ics` |
|---|---|---|
| ![Disponibilidad](docs/capturas/05-disponibilidad.png) | ![Replicación](docs/capturas/07-replicacion.png) | ![Importar .ics](docs/capturas/08-importar-ics.png) |

## Decisiones de ingeniería

ADRs cortos en [docs/decisions.md](docs/decisions.md):

- **[Bloqueo de aplicación por médico](docs/decisions.md#adr-005--reserva-segura-ante-concurrencia)** en lugar de `SERIALIZABLE`: sin deadlocks por rangos de clave y cubre los choques entre sedes. Una prueba de integración lanza dos reservas idénticas cinco veces y espera exactamente un ganador en cada ronda.
- **[Reglas de tiempo en un dominio puro](docs/decisions.md#adr-003--reglas-de-tiempo-del-dominio):** intervalos semiabiertos, buffers, traslados y hora local de las clínicas detrás de un reloj inyectado.
- **[Un solo 409 para toda violación de agenda](docs/decisions.md#adr-006--contrato-http-de-la-api)**, siempre con el siguiente horario libre.
- **[Federación con `.ics`](docs/decisions.md#adr-009--agenda-federada-ics):** feed de ocupados protegido por token, descargas en el cliente para evitar SSRF y sin reexportar los bloques importados.
- **[JWT junto a la clave de sede](docs/decisions.md#adr-011--usuarios-con-jwt-y-convivencia-con-la-clave-de-sede):** un *policy scheme* elige el esquema en cada request, así que el cliente de escritorio no cambió.
- **[Blazor WebAssembly hospedado por la API](docs/decisions.md#adr-012--cliente-blazor-webassembly-hospedado-por-la-api):** un solo origen, sin CORS y con los mismos DTOs.
- **[Capa gratuita de Azure con OIDC](docs/decisions.md#adr-013--despliegue-en-la-capa-gratuita-de-azure):** Bicep, despliegue solo con CI en verde y sin secretos de Azure en GitHub.
- **[FHIR R4 de solo lectura](docs/decisions.md#adr-014--fhir-r4-de-solo-lectura)** y **[recordatorios con bandeja de salida](docs/decisions.md#adr-015--recordatorios-con-bandeja-de-salida).**

## Arquitectura

| Proyecto | Framework | Rol |
|---|---|---|
| `AgendaClinic.Domain` | .NET 10 | Entidades y reglas de negocio puras |
| `AgendaClinic.Contracts` | .NET Standard 2.0 | DTOs compartidos entre la API y los dos clientes |
| `AgendaClinic.Application` | .NET 10 | Casos de uso e interfaces |
| `AgendaClinic.Infrastructure` | .NET 10 | EF Core + SQL Server, `sp_getapplock`, Ical.Net y mapeadores FHIR |
| `AgendaClinic.Api` | .NET 10 | Web API, SignalR, FHIR y procesos en segundo plano; sirve el cliente web |
| `AgendaClinic.Web` | .NET 10 | Cliente Blazor WebAssembly (MudBlazor) |
| `AgendaClinic.WinForms` | .NET Framework 4.8 | Cliente de escritorio (se abre en VS 2019, 2022 y 2026) |
| `tests/*` | .NET 10 | xUnit + FluentAssertions, integración sobre SQL Server real y bUnit |

Los diagramas de arquitectura, la secuencia de concurrencia, el ERD y el despliegue están en [docs/arquitectura.md](docs/arquitectura.md).

---

## Cómo ejecutarlo en local

### Opción A: Docker (la demo completa)

```powershell
docker compose up --build
```

Abra <http://localhost:8080> y entre con cualquier usuario demo. SQL Server 2022 corre en un contenedor y la base se crea y se siembra al arrancar. Swagger: <http://localhost:8080/swagger> · FHIR: <http://localhost:8080/fhir/metadata>. Más detalle en [docs/deploy.md](docs/deploy.md).

### Requisitos sin Docker

1. **SDK de .NET 10:** <https://dotnet.microsoft.com/download/dotnet/10.0>
2. **SQL Server LocalDB:** viene con Visual Studio, en la carga de trabajo "Almacenamiento y procesamiento de datos". También se puede instalar con SQL Server Express. Para comprobarlo: `sqllocaldb info`.
3. **.NET Framework 4.8**, solo para el cliente de escritorio: ya viene en Windows 10 y 11.

La API crea la base de datos `AgendaClinic` en LocalDB y carga datos de demostración la primera vez que arranca. No hay que ejecutar scripts SQL.

### Opción B: cliente web con el CLI

```powershell
dotnet run --project src\AgendaClinic.Api --launch-profile http
```

Abra <http://localhost:5138> y entre con cualquier usuario demo. Swagger está en <http://localhost:5138/swagger>.

### Opción C: doble clic (cliente de escritorio)

Haga doble clic en **`INICIAR.bat`**, en la carpeta de la solución. Compila, arranca la API en `http://localhost:5138` y abre **dos** clientes WinForms. En cada uno, elija una sede distinta en **"Actuar como"** para ver la sincronización en tiempo real y el filtro de privacidad. Cuando termine, pulse **Enter** en la ventana negra para detener la API.

### Opción D: Visual Studio 2026 (solución completa)

1. Abra `AgendaClinic.sln`.
2. En la lista de inicio de la barra de herramientas elija **"API + WinForms"** y pulse **F5**. Si no aparece, haga clic derecho en `AgendaClinic.WinForms` → *Establecer como proyecto de inicio* y pulse **F5**: el cliente ofrecerá arrancar la API.

`AgendaClinic.slnLaunch` es el archivo que define ese perfil; no se ejecuta como programa.

### Opción E: solo el cliente de escritorio (Visual Studio 2019, 2022 o 2026)

1. Abra `AgendaClinic.Desktop.sln`, que contiene el cliente WinForms en .NET Framework 4.8, y pulse **F5**.
2. Como la API no está en esta solución, el cliente muestra el mensaje **"Iniciar la API"**. Responda **Sí**: la API se abre en una ventana minimizada (la primera vez tarda más porque compila). Ciérrela cuando termine.

La API usa .NET 10, así que el SDK debe estar instalado aunque se use VS 2019.

### Si algo falla

| Síntoma | Solución |
|---|---|
| Error `DllNotFoundException` después de descomprimir | La ruta es demasiado larga para Windows. Descomprima en una carpeta corta, por ejemplo `C:\AgendaClinic`. |
| "La compilación falló" al usar `INICIAR.bat` | Detenga la depuración en Visual Studio y cierre las ventanas de AgendaClinic. |
| La API no arranca por la base de datos | Compruebe LocalDB con `sqllocaldb info`. Si la base ya existía en disco pero LocalDB la olvidó, la API la vuelve a adjuntar sola. |
| El cliente de escritorio dice que no hay conexión | La API no está arriba: ciérrelo, vuelva a abrirlo y acepte **"Iniciar la API"**, o use `INICIAR.bat`. |

### Configuración

- **Cliente de escritorio:** en `src/AgendaClinic.WinForms/appsettings.json` se configuran la URL de la API (`Api:BaseUrl`), las sedes con sus claves y el intervalo del polling de respaldo.
- **Claves de sede de demostración:** `chico-dev-key`, `usaquen-dev-key` y `salitre-dev-key`. Son públicas y solo sirven en local; la base de datos guarda únicamente su hash SHA-256.
- **API:** en `src/AgendaClinic.Api/appsettings.json` se configuran la cadena de conexión, la zona horaria (`Clinic:TimeZone`), los recordatorios y el JWT. En Production y Demo, `Jwt__SigningKey` es obligatoria.

### Pruebas

```powershell
dotnet test AgendaClinic.sln
```

Hay **126 pruebas**:

- **50 de dominio:** overlap, buffers, traslado, jornada laboral, fechas pasadas, disponibilidad y bloqueo de cuentas.
- **70 de integración** contra SQL Server real: CRUD, privacidad, 409, **dos reservas simultáneas donde exactamente una gana**, SignalR, `.ics`, replicación, JWT y roles, métricas, recordatorios, FHIR y zona horaria.
- **6 de componentes** con bUnit: panel de conflicto, línea de tiempo, login y métricas.

GitHub Actions las ejecuta en Linux contra SQL Server 2022 en contenedor, compila el cliente de escritorio en Windows, prueba la imagen Docker y valida la plantilla Bicep. La cobertura se publica en Codecov.

### Guion de demostración (5 minutos)

En la [demo en vivo](https://agendaclinic-jmlwanskcw6x4.azurewebsites.net/) o en local:

1. **Privacidad:** entre como **Recepción Chicó**, seleccione a la **Dra. Laura Pérez** y un día subrayado del calendario. Verá sus citas con detalle y las de Usaquén como "Ocupado – otra sede".
2. **Anti-overbooking:** en **Nueva cita**, reserve encima de una cita existente. El panel rojo explica por qué y el botón **"Usar próximo horario libre"** propone otro horario.
3. **Tiempo real:** abra otra pestaña como **Recepción Usaquén** con la misma doctora y el mismo día. Lo que reserve o cancele en Chicó aparece en Usaquén en menos de un segundo.
4. **Agenda federada:** **Copiar enlace .ics** da un feed al que se pueden suscribir Google u Outlook. **Importar .ics** bloquea la agenda con eventos externos; pruebe con [`docs/ejemplos/agenda-externa.ics`](docs/ejemplos/agenda-externa.ics), que ocupa de 4 a 5 p. m. desde el 7 de diciembre de 2026. **Réplica manual** lista lo que hay que copiar a mano en las clínicas sin integración.
5. **Gestión:** entre como **Administración** y abra **Métricas** y **Recordatorios**.

## Despliegue

Cada ejecución de CI en verde sobre `main` publica en Azure App Service (F1, Linux) con OIDC, y la base está en Azure SQL. La infraestructura está en [`infra/main.bicep`](infra/main.bicep); la configuración inicial y los límites de la capa gratuita, en [docs/deploy.md](docs/deploy.md).

## Trabajo futuro

- Escritura por FHIR (`POST /fhir/Appointment`) reutilizando `BookingService`.
- Un proveedor real de recordatorios (correo o WhatsApp) como implementación de `IReminderSender`.
- Migrar el cliente de escritorio a .NET 10.

Licencia [MIT](LICENSE).
