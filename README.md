# AgendaClinic

[![CI](https://github.com/maocastro13/agendaclinic/actions/workflows/ci.yml/badge.svg)](https://github.com/maocastro13/agendaclinic/actions/workflows/ci.yml)

Agenda médica centralizada para clínicas con varias sedes y para médicos que trabajan en varias clínicas.

- **Evita el overbooking:** valida intervalos completos e incluye en el cálculo los buffers de preparación y los tiempos de traslado entre sedes. La reserva es segura aunque dos sedes reserven al mismo tiempo.
- **Sincroniza en tiempo real:** las sedes ven los cambios al instante gracias a SignalR.
- **Agenda federada:** comparte la disponibilidad del médico con otras clínicas mediante iCalendar (`.ics`), sin exponer datos de pacientes.

> Nació como proyecto final del curso CST450 (Tiffin University), calificado con 100 %. Este repositorio es la versión extendida para portafolio; la versión entregada está en el tag [`v1.0-entrega`](https://github.com/maocastro13/agenda-clinic/tree/v1.0-entrega). Autor: **Mauricio Andrés Castro**.

![Pantalla principal](docs/capturas/01-principal.png)

---

## El problema

Lo validé con una recepcionista de una clínica de cirugía estética en Bogotá:

1. **Sedes desincronizadas:** una cita creada en la sede 1 no se ve en las demás sedes en tiempo real.
2. **Médicos que trabajan en varias clínicas:** cada clínica usa un software distinto, casi siempre cerrado. Las recepcionistas copian a mano cada cita en los otros sistemas, lo que genera retrabajo y **overbooking**.

## La solución

| Necesidad | Cómo la resuelve AgendaClinic |
|---|---|
| Que todas las sedes vean la misma agenda | Una base de datos central con una API. Los cambios se avisan por **SignalR**, y si se cae la conexión un `Timer` actualiza cada 30 s. |
| No agendar dos citas que se cruzan | Validación por **intervalos** (`A.Start < B.End && B.Start < A.End`), con **buffer** después de cada procedimiento y **tiempo de traslado** si la cita anterior o siguiente es en otra sede. |
| Que dos recepcionistas no reserven el mismo horario a la vez | Transacción con bloqueo por médico (`sp_getapplock`). La segunda reserva recibe **409** con el **siguiente horario libre**. |
| Privacidad entre clínicas (Ley 1581 de 2012) | Cada sede ve el detalle solo de sus citas. De las demás sedes solo ve "Ocupado – otra sede". |
| Clínicas externas con otros sistemas | **Exporta** un feed `.ics` de ocupados por médico, **importa** `.ics` de otras agendas y lleva una **cola de replicación** para los sistemas que no aceptan `.ics`. |

Más detalle en [docs/arquitectura.md](docs/arquitectura.md), donde están los diagramas de arquitectura, el ERD y la secuencia de concurrencia, y en [docs/decisions.md](docs/decisions.md), con las decisiones de diseño.

---

## Capturas

| Nueva cita | Conflicto con el próximo horario libre |
|---|---|
| ![Nueva cita](docs/capturas/02-nueva-cita.png) | ![Conflicto](docs/capturas/04-conflicto.png) |

| Confirmación | Disponibilidad antes de reservar |
|---|---|
| ![Confirmación](docs/capturas/03-confirmacion.png) | ![Disponibilidad](docs/capturas/05-disponibilidad.png) |

| Cola de replicación | Importar `.ics` | Nuevo paciente |
|---|---|---|
| ![Replicación](docs/capturas/07-replicacion.png) | ![Importar .ics](docs/capturas/08-importar-ics.png) | ![Paciente](docs/capturas/06-paciente.png) |

---

## Cómo ejecutarlo en local

### Requisitos

1. **SDK de .NET 10:** <https://dotnet.microsoft.com/download/dotnet/10.0>
2. **SQL Server LocalDB:** viene con Visual Studio, en la carga de trabajo "Almacenamiento y procesamiento de datos". También se puede instalar con SQL Server Express. Para comprobarlo: `sqllocaldb info`.
3. **.NET Framework 4.8:** ya viene en Windows 10 y 11.

La API crea la base de datos `AgendaClinic` en LocalDB y carga datos de demostración la primera vez que arranca. No hay que ejecutar scripts SQL.

### Opción A: doble clic (recomendada)

Haga doble clic en **`INICIAR.bat`**, en la carpeta de la solución. Compila, arranca la API en `http://localhost:5138` y abre **dos** clientes. En cada uno, elija una sede distinta en **"Actuar como"** para ver la sincronización en tiempo real y el filtro de privacidad. Cuando termine, pulse **Enter** en la ventana negra para detener la API.

### Opción B: Visual Studio 2026 (solución completa)

1. Abra `AgendaClinic.sln`.
2. En la lista de inicio de la barra de herramientas elija **"API + WinForms"** y pulse **F5**. Si no aparece, haga clic derecho en `AgendaClinic.WinForms` → *Establecer como proyecto de inicio* y pulse **F5**: el cliente ofrecerá arrancar la API.

`AgendaClinic.slnLaunch` es el archivo que define ese perfil; no se ejecuta como programa.

### Opción C: solo el cliente (Visual Studio 2019, 2022 o 2026)

1. Abra `AgendaClinic.Desktop.sln`, que contiene el cliente WinForms en .NET Framework 4.8, y pulse **F5**.
2. Como la API no está en esta solución, el cliente muestra el mensaje **"Iniciar la API"**. Responda **Sí**: la API se abre en una ventana minimizada (la primera vez tarda más porque compila). Ciérrela cuando termine.

La API usa .NET 10, así que el SDK debe estar instalado aunque se use VS 2019. También se puede arrancar a mano:

```powershell
dotnet run --project src\AgendaClinic.Api --launch-profile http
```

### Si algo falla

| Síntoma | Solución |
|---|---|
| Error `DllNotFoundException` después de descomprimir | La ruta es demasiado larga para Windows. Descomprima en una carpeta corta, por ejemplo `C:\AgendaClinic`. |
| "La compilación falló" al usar `INICIAR.bat` | Detenga la depuración en Visual Studio y cierre las ventanas de AgendaClinic. |
| La API no arranca por la base de datos | Compruebe LocalDB con `sqllocaldb info`. Si la base ya existía en disco pero LocalDB la olvidó, la API la vuelve a adjuntar sola. |
| El cliente dice que no hay conexión | La API no está arriba: ciérrelo, vuelva a abrirlo y acepte **"Iniciar la API"**, o use `INICIAR.bat`. |

### Configuración

- **Cliente:** en `src/AgendaClinic.WinForms/appsettings.json` se configuran la URL de la API (`Api:BaseUrl`), las sedes con sus claves y el intervalo del polling de respaldo.
- **Claves de demostración:** `chico-dev-key`, `usaquen-dev-key` y `salitre-dev-key`. Son públicas y solo sirven en local; la base de datos guarda únicamente su hash SHA-256.
- **API:** en `src/AgendaClinic.Api/appsettings.json` se configuran la cadena de conexión y la zona horaria. Swagger está en <http://localhost:5138/swagger>.

### Pruebas

```powershell
dotnet test AgendaClinic.sln
```

Hay **76 pruebas**:

- **48 de dominio:** overlap, buffers, traslado, jornada laboral, fechas pasadas y disponibilidad.
- **28 de integración** contra SQL Server LocalDB real: CRUD, privacidad, 409, **dos reservas simultáneas donde exactamente una gana**, SignalR, `.ics` y replicación.

GitHub Actions las ejecuta en cada push.

### Guion de demostración (5 minutos)

Las citas de demostración se crean con fechas relativas al día en que se ejecuta; los días con citas aparecen en negrita en el calendario.

1. **Privacidad:** en la sede Chicó, seleccione a la **Dra. Laura Pérez** y el **primer día en negrita después de hoy**. Verá sus citas con detalle y una cita de Usaquén como "Ocupado – otra sede" (en gris).
2. **Anti-overbooking:** en **Nueva cita**, intente reservar a las 9:00. La API responde con conflicto, el panel rojo explica por qué y el botón **"Usar próximo horario libre"** propone otro horario.
3. **Disponibilidad:** con **Ver disponibilidad…** se ven los horarios libres antes de reservar.
4. **Tiempo real:** abra un segundo cliente como Usaquén con la misma doctora. Lo que reserve o cancele en una sede aparece en la otra en menos de un segundo.
5. **Agenda federada:** con **Copiar enlace .ics del médico** obtiene un feed al que se pueden suscribir Google u Outlook. **Importar .ics…** bloquea la agenda con eventos externos (pruebe con [`docs/ejemplos/agenda-externa.ics`](docs/ejemplos/agenda-externa.ics), que ocupa de 4 a 5 p. m. desde el 7 de diciembre de 2026; se ve en gris rayado), y **Cola de replicación** lista lo que hay que copiar a mano en las clínicas sin integración.

---

## Arquitectura

| Proyecto | Framework | Rol |
|---|---|---|
| `AgendaClinic.Domain` | .NET 10 | Entidades y reglas de negocio puras |
| `AgendaClinic.Contracts` | .NET Standard 2.0 | DTOs compartidos entre la API y el cliente |
| `AgendaClinic.Application` | .NET 10 | Casos de uso e interfaces |
| `AgendaClinic.Infrastructure` | .NET 10 | EF Core + SQL Server, `sp_getapplock` e Ical.Net |
| `AgendaClinic.Api` | .NET 10 | Web API, SignalR y OpenAPI/Swagger |
| `AgendaClinic.WinForms` | .NET Framework 4.8 | Cliente de escritorio (se abre en VS 2019, 2022 y 2026) |
| `tests/*` | .NET 10 | xUnit + FluentAssertions, con integración sobre LocalDB |

El cliente usa .NET Framework 4.8 para cumplir el requisito de Visual Studio 2019, y la API usa .NET 10 LTS. Ver ADR-001 y ADR-007 en [docs/decisions.md](docs/decisions.md).

## Trabajo futuro

- **HL7 FHIR R4:** el modelo ya usa nombres compatibles (Practitioner, Schedule, Slot, Appointment). El mapeo está en [docs/arquitectura.md](docs/arquitectura.md#trabajo-futuro-hl7-fhir-r4).
- Despliegue en Azure App Service + Azure SQL con GitHub Actions.
- Autenticación de usuarios con JWT, para no depender solo de la clave por sede.
- Recordatorios reales por correo o WhatsApp (hoy solo se guarda la preferencia).
