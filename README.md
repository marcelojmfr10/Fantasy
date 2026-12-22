# Fantasy

Sistema de pronósticos de fútbol por grupos de amigos ("polla", "prode"). Un administrador registra torneos, equipos y partidos; los usuarios forman grupos, pronostican marcadores y compiten en una tabla de posiciones.

- **Backend:** Web API .NET 8, EF Core 9 (SQL Server), ASP.NET Identity + JWT.
- **Frontend:** Blazor WebAssembly .NET 8, MudBlazor 7, diseño móvil primero.
- **Almacenamiento de imágenes:** Azure Blob Storage (Azurite en local).
- **Correo:** SMTP con MailKit (confirmación de cuenta y recuperación de contraseña).

## Funciones

| Rol | Qué puede hacer |
|---|---|
| Visitante | Registrarse, confirmar correo, recuperar contraseña, ver grupos y posiciones públicas. |
| Usuario | Crear grupos, unirse con código o enlace, pronosticar partidos, ver posiciones, balance y pronósticos de otros miembros. |
| Administrador | Todo lo anterior, más países, equipos, torneos, partidos, cierre de partidos y gestión de usuarios. |

Reglas de negocio:

- Un pronóstico se puede editar hasta **10 minutos antes** del partido, y solo por su dueño si está activo en el grupo.
- Solo el administrador de un grupo (o un administrador del sistema) puede editarlo, borrarlo o gestionar sus miembros.
- Al **cerrar un partido** se asignan los puntos: 10 por marcador exacto.
- Cada grupo pertenece a un torneo y tiene un código de invitación de 6 caracteres.
- Las cuentas requieren correo confirmado; 3 intentos fallidos bloquean el acceso 5 minutos.

## Estructura

```
Fantasy/
  Fantasy.sln
  nuget.config
  Fantasy.Backend/      API
    Controllers/        endpoints REST (api/[controller])
    UnitsOfWork/        orquestación entre controlador y repositorio
    Repositories/       acceso a datos (Implementatios/, Interfaces/)
    Data/               DataContext, SeedDb, scripts SQL
    Helpers/            AdminWrites/OwnerWrite, FileStorage, MailHelper, Paginate
    Migrations/         migraciones de EF Core
  Fantasy.Frontend/     Blazor WASM
    Pages/              Auth, Countries, Teams, Tournaments, Groups
    Shared/             componentes comunes (GenericList, MatchScore, Loading...)
    Repositories/       cliente HTTP genérico
    AuthenticationProviders/
    wwwroot/            css/app.css, appsettings*.json (ApiUrl)
  Fantasy.Shared/       entidades, DTOs, enums, respuestas, recursos .resx
  Fantasy.Tests/        pruebas MSTest de permisos HTTP
global.json             versión del SDK
```

### Modelo de datos

`Country` → `Team` → `TournamentTeam` ← `Tournament` → `Match`
`Group` (torneo + administrador) → `UserGroup` (miembros) → `Prediction` (usuario + partido + grupo)

`User` extiende `IdentityUser` con `UserType` (`Admin` / `User`).

## Ejecutar en local

**Requisitos:** SDK .NET indicado en `global.json` (compila `net8.0`), runtime ASP.NET Core 8, SQL Server o LocalDB, `dotnet-ef` y, para subir imágenes, Azurite.

1. Configurar secretos (no van en el repositorio):

```bash
cd Fantasy/Fantasy.Backend
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DatabaseConnection" "Server=(localdb)\MSSQLLocalDB;Database=Fantasy;Integrated Security=true;TrustServerCertificate=true"
dotnet user-secrets set "ConnectionStrings:AzureStorage" "UseDevelopmentStorage=true"
dotnet user-secrets set "jwtKey" "<clave aleatoria de 64 caracteres>"
dotnet user-secrets set "Mail:Password" "<contraseña de aplicación>"
```

> Los user-secrets tienen prioridad sobre `appsettings.json` solo en entorno `Development`.

2. Crear la base: `dotnet ef database update`. Hacerlo antes del primer arranque: al iniciar, `SeedDb` llama a `EnsureCreated` y siembra países y roles.
3. Backend: `dotnet run --launch-profile https` → `https://localhost:7135/swagger`
4. Frontend: `dotnet run --project ../Fantasy.Frontend --launch-profile https` → `https://localhost:7036`

En desarrollo el frontend usa la URL de `wwwroot/appsettings.Development.json`.

### Primer administrador

El registro público crea usuarios normales. Solo un administrador puede registrar otros administradores, así que el primero se asigna en la base: cambiar `UserType` a `0` y añadir el rol `Admin` en `AspNetUserRoles`.

## Pruebas

```bash
dotnet test Fantasy/Fantasy.Tests
```

`SecurityTests` levanta la API con `WebApplicationFactory`, crea la base temporal `FantasyTests_Security` en LocalDB, la borra al terminar y sustituye el envío de correo. Comprueban que:

- Las escrituras de administración exigen el rol `Admin`.
- La lista de usuarios (`api/accounts/paginated` y `totalRecordsPaginated`) también.
- Un usuario solo puede editar su propio pronóstico.
- Los pronósticos ajenos solo se ven dentro del grupo y desde 10 minutos antes del partido.
- Las posiciones exigen iniciar sesión.
- El rol no se puede elegir desde el cliente.

## Tiempo real

SignalR en `/hubs/fantasy`. El servidor solo avisa que algo cambió (envía Ids) y el cliente vuelve a pedir los datos por la API, que aplica los permisos; por eso el hub admite anónimos.

| Evento | Quién lo recibe | Cuándo |
|---|---|---|
| `MembersChanged(groupId)` | quienes miran el grupo | alguien se une, se agrega o se activa/desactiva |
| `MatchChanged(tournamentId, matchId)` | quienes miran un grupo del torneo | partido creado, editado, cerrado o borrado |
| `GroupsChanged()` | el usuario afectado | un administrador lo agrega a un grupo |

En el frontend, *Mis grupos*, el detalle del grupo, los miembros y el formulario de pronóstico se actualizan solos y reconectan si se corta la conexión.

El bloqueo de 10 minutos no viaja por el hub: lo calcula el cliente con la hora del partido (el backend lo valida igual). Los avisos se guardan en memoria del proceso: con más de una instancia haría falta Azure SignalR Service.

## Seguridad

- `[AdminWrites]`: en ese controlador todo lo que no sea GET exige `Admin`.
- `[OwnerWrite]`: excepción para un endpoint de usuario; el dueño se valida con el usuario del token.
- JWT sin emisor/audiencia, con expiración validada y `ClockSkew` cero.
- CORS: `AllowedOrigins` en configuración; sin definir acepta cualquier origen.
- Los errores del API se devuelven como códigos `ERRxxx` y se traducen en `Literals*.resx`.

## Rendimiento

Medido en LocalDB con 30 miembros, 104 partidos y 3,120 pronósticos.

| Operación | Antes | Después |
|---|---|---|
| Abrir un grupo (`CheckPredictionsForAllMatches`) | 3,122 consultas, 4,168 ms | 4 consultas, 42 ms |
| Lista de torneos | 62 ms, 27.8 KB | 10 ms, 0.9 KB |
| Mis grupos | 29 ms, 5.1 KB | 7 ms, 0.6 KB |
| Lista de partidos (tamaño) | 57.8 KB | 0.7 KB |
| Cerrar partido | 7 consultas, 32 ms | 5 consultas, 20 ms |

En Azure SQL cada consulta suma latencia de red, así que la diferencia es mayor que en local.

## Publicar en Azure (pendiente)

**Antes de publicar**

- [ ] Rotar la contraseña de correo y `jwtKey` (estuvieron en el historial de git).
- [ ] Aplicar la migración `AddPerformanceIndexes` (`dotnet ef database update`).

**Backend (App Service → Configuración)**

| Nombre | Valor |
|---|---|
| `ConnectionStrings__DatabaseConnection` | cadena de Azure SQL (con `Encrypt=True`) |
| `ConnectionStrings__AzureStorage` | cadena de Storage |
| `jwtKey` | clave nueva |
| `Mail__Password` | contraseña de aplicación |
| `Url Frontend` | dominio del frontend |
| `AllowedOrigins__0` | `https://<dominio-del-frontend>` (sin `/` final) |

**Tiempo real**

- App Service → Configuración → Configuración general: activar *Web sockets* (sin ellos SignalR usa long polling).

**Frontend**

- Revisar `ApiUrl` en `wwwroot/appsettings.json` y `URLFront` en `Fantasy.Shared/Resources/Parameters.resx`.

**Para que no vaya lento**

- App Service y SQL en la misma región.
- Activar *Always On* (requiere plan Basic o superior); sin él, la primera visita tarda por el arranque en frío.
- En Azure SQL Basic (5 DTU), revisar el consumo de DTU en días de partido; si llega al 100 %, subir a S0.
- El frontend es estático: Azure Static Web Apps es una alternativa gratuita al App Service.
