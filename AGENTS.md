# AGENTS.md

Guía para agentes de código que trabajen en este repositorio.

## Proyecto

Pronósticos de fútbol por grupos. La solución está en `Fantasy/Fantasy.sln`.

| Proyecto | Qué es |
|---|---|
| `Fantasy.Backend` | Web API .NET 8, EF Core 9 (SQL Server), Identity + JWT |
| `Fantasy.Frontend` | Blazor WebAssembly .NET 8, MudBlazor 7 |
| `Fantasy.Shared` | Entidades, DTOs, recursos de localización |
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

## Reglas

- **Nunca subir secretos.** No hacer commit de cadenas de conexión, claves ni contraseñas en `appsettings.json`. Usar user-secrets o variables de entorno.
- Antes de `ef database update`, confirmar a qué base apunta la cadena de conexión (puede ser la de producción).
- Textos de UI: siempre con `Localizer["..."]`, y la clave en los `.resx` de `Fantasy.Shared/Resources`.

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
- Los puntos solo los asigna el cierre de partido (10 por marcador exacto).
- Controladores de administración: `[AdminWrites]` (todo lo que no sea GET exige `Admin`). Si un usuario normal debe escribir ahí, `[OwnerWrite]` y validar el dueño con el usuario del token, nunca con el DTO.
- El rol (`UserType`) nunca se toma del cliente.

## Frontend (móvil primero)

- Probar a 360 px: sin scroll horizontal.
- Tablas `MudTable`: cada `MudTd` con `DataLabel`. Si hay muchas columnas, una celda `Class="d-sm-none"` con la vista de tarjeta y el resto `Class="d-none d-sm-table-cell"`.
- Marcadores de partido: componente `Shared/MatchScore.razor`.
- Estilos en `wwwroot/css/app.css` (`toolbar-title`, `row-actions`, `mobile-row`, `score-input`). Evitar tamaños fijos en `style`.
- Diálogos: los valores por defecto están en `MudDialogProvider` (`MainLayout.razor`).
- Cargas: el spinner es solo para la primera carga y debe apagarse también en error.
- Escapar los filtros con `Uri.EscapeDataString`.
- La URL del API está en `wwwroot/appsettings*.json` (`ApiUrl`).
