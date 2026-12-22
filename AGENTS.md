# AGENTS.md

Guía para agentes de código que trabajen en este repositorio. La documentación para personas está en `README.md`.

## Proyecto

Pronósticos de fútbol por grupos. La solución está en `Fantasy/Fantasy.sln`; el SDK se fija en `global.json` y la fuente NuGet en `Fantasy/nuget.config`.

| Proyecto | Qué es |
|---|---|
| `Fantasy.Backend` | Web API .NET 8, EF Core 9 (SQL Server), Identity + JWT |
| `Fantasy.Frontend` | Blazor WebAssembly .NET 8, MudBlazor 7 |
| `Fantasy.Shared` | Entidades, DTOs, enums, `ActionResponse<T>`, recursos de localización |
| `Fantasy.Tests` | MSTest: pruebas HTTP de permisos (requieren LocalDB) |

## Comandos

```bash
dotnet build Fantasy/Fantasy.sln
dotnet test Fantasy/Fantasy.Tests
dotnet run --project Fantasy/Fantasy.Backend --launch-profile https    # https://localhost:7135
dotnet run --project Fantasy/Fantasy.Frontend --launch-profile https   # https://localhost:7036
dotnet ef migrations add <Nombre> --project Fantasy/Fantasy.Backend
dotnet ef database update --project Fantasy/Fantasy.Backend
```

## Dónde está cada cosa

| Necesito... | Archivo |
|---|---|
| Registrar servicios, JWT, CORS, Identity | `Fantasy.Backend/Program.cs` |
| Datos iniciales (países, roles) | `Fantasy.Backend/Data/SeedDb.cs` |
| Modelo EF, índices, relaciones | `Fantasy.Backend/Data/DataContext.cs` |
| Permisos por controlador | `Fantasy.Backend/Helpers/AdminWritesAttribute.cs` (`[AdminWrites]`, `[OwnerWrite]`) |
| Avisos en tiempo real | `Fantasy.Backend/Hubs/FantasyHub.cs`, `Helpers/RealtimeNotifier.cs`, `Fantasy.Shared/Realtime/HubEvents.cs` |
| Paginación | `Fantasy.Backend/Helpers/QueryableExtensions.cs` (`Paginate()`) |
| Login, registro, token, correo | `Fantasy.Backend/Controllers/AccountsController.cs` |
| Cierre de partido y puntos | `MatchesRepository` |
| Pronósticos, plazo de 10 min, posiciones, balance | `PredictionsRepository` |
| Textos y mensajes `ERRxxx` | `Fantasy.Shared/Resources/Literals*.resx` |
| URL del frontend para correos | `Fantasy.Shared/Resources/Parameters.resx` (`URLFront`) |
| Cliente HTTP del frontend | `Fantasy.Frontend/Repositories/Repository.cs` |
| Auth en el frontend | `Fantasy.Frontend/AuthenticationProviders/AuthenticationProviderJWT.cs` |

Para un CRUD nuevo: entidad en `Shared/Entities`, `DbSet` en `DataContext`, migración, `I<X>Repository` + implementación, `I<X>UnitOfWork` + implementación, registro en `Program.cs`, controlador y páginas en `Frontend/Pages/<X>`.

## Reglas

- **Nunca subir secretos.** No hacer commit de cadenas de conexión, claves ni contraseñas en `appsettings.json`. Usar user-secrets o variables de entorno.
- Antes de `ef database update`, confirmar a qué base apunta la cadena de conexión (puede ser la de producción).
- Textos de UI: siempre con `Localizer["..."]`, y la clave en los `.resx` de `Fantasy.Shared/Resources` (inglés en `Literals.resx`, español en `Literals.es.resx`).
- Los `*.Designer.cs` de recursos los genera Visual Studio; no editarlos a mano.

## Backend

- Capas: `Controller → UnitOfWork → Repository`. Las respuestas internas usan `ActionResponse<T>` y códigos `ERRxxx`.
- Lecturas: `AsNoTracking()` y proyección con `Select`. El tracking sigue activo por defecto porque los métodos de escritura lo necesitan.
- No usar `Include` de colecciones solo para contar: proyectar los Ids (ver `GroupsRepository.SelectGroup`).
- Nada de consultas dentro de bucles. Traer lo existente en una consulta y comparar en memoria (ver `CheckPredictionsForAllMatchesAsync`).
- Actualizaciones masivas con `ExecuteUpdateAsync`.
- Las transacciones propias van dentro de `CreateExecutionStrategy()` (está activo `EnableRetryOnFailure`).
- Paginar siempre con `Paginate()` (máximo 200 registros) y con un `OrderBy`.
- Filtros: `Contains(filtro)` sin `ToLower()` (la collation ya ignora mayúsculas).
- `User` es un `IdentityUser`: los campos sensibles llevan `[JsonIgnore]`. No exponer nuevos.
- Si una escritura cambia miembros o partidos, avisar desde el controlador con `IRealtimeNotifier`, solo tras `WasSuccess`. El hub envía Ids, nunca datos. Reconoce al usuario porque JWT es el `DefaultAuthenticateScheme` en `Program.cs`: no quitarlo.
- Los puntos solo los asigna el cierre de partido (10 por marcador exacto).
- Los pronósticos ajenos se ocultan en el API hasta que el partido se bloquea, y solo los ven los miembros del grupo o un `Admin` (`MatchPredictionsQuery`). `GET api/predictions/{id}` solo responde al dueño.
- Un pronóstico solo se edita hasta 10 minutos antes del partido, y solo si su dueño está activo en el grupo.
- Un grupo y sus miembros solo los gestiona el administrador del grupo (o un `Admin`): `GroupsController` y `UserGroupsController` usan `[AdminWrites]` + `[OwnerWrite]`.
- Controladores de administración: `[AdminWrites]` (todo lo que no sea GET exige `Admin`). Si un usuario normal debe escribir ahí, `[OwnerWrite]` y validar el dueño con el usuario del token, nunca con el DTO.
- La lista de usuarios (datos personales) solo la lee un `Admin`.
- `GroupsController` no admite anónimos: las respuestas incluyen el código de invitación y los Id son consecutivos.
- El rol (`UserType`) nunca se toma del cliente. Solo un administrador puede registrar administradores.
- Al arrancar, `SeedDb` ejecuta `EnsureCreated` y siembra países y roles; no añadir usuarios ni datos de prueba ahí.

## Frontend (móvil primero)

- Probar a 360 px: sin scroll horizontal.
- Tablas `MudTable`: cada `MudTd` con `DataLabel`. Si hay muchas columnas, una celda `Class="d-sm-none"` con la vista de tarjeta y el resto `Class="d-none d-sm-table-cell"`.
- Marcadores de partido: componente `Shared/MatchScore.razor`.
- Estilos en `wwwroot/css/app.css` (`toolbar-title`, `row-actions`, `mobile-row`, `score-input`). Evitar tamaños fijos en `style`.
- Diálogos: los valores por defecto están en `MudDialogProvider` (`MainLayout.razor`).
- Tiempo real: suscribirse a `IRealtimeService`, recargar con `InvokeAsync` (también en `Reconnected`) y desuscribirse en `Dispose`. El bloqueo por hora usa `Helpers/LockTimer.cs`.
- Cargas: el spinner es solo para la primera carga y debe apagarse también en error.
- Escapar los filtros con `Uri.EscapeDataString`.
- La URL del API está en `wwwroot/appsettings*.json` (`ApiUrl`).

## Pruebas

- `Fantasy.Tests/SecurityTests.cs` crea y borra la base `FantasyTests_Security` en LocalDB y reemplaza `IMailHelper`. Configura la conexión con variables de entorno y aborta si no apunta a esa base.
- Todo endpoint nuevo de escritura necesita una prueba de permisos ahí (usuario normal rechazado, administrador o dueño aceptado).
