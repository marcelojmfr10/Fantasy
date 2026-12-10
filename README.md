# Fantasy

Sistema de predicciones futboleras: Web API (.NET 8) y Blazor WebAssembly (MudBlazor).

## Funciones

- Torneos, equipos, países y partidos (administrador).
- Grupos con código de invitación.
- Pronósticos por partido, editables hasta 10 minutos antes.
- Cierre de partido: 10 puntos por marcador exacto.
- Tabla de posiciones y resumen de predicciones.

## Estructura

```
Fantasy/
  Fantasy.Backend    API, EF Core, migraciones
  Fantasy.Frontend   Blazor WASM
  Fantasy.Shared     entidades, DTOs, textos
  Fantasy.Tests      pruebas
```

## Ejecutar en local

Requisitos: SDK .NET 9 (compila `net8.0`), runtime .NET 8, SQL Server o LocalDB, `dotnet-ef`.

1. Configurar secretos (no van en el repositorio):

```bash
cd Fantasy/Fantasy.Backend
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DatabaseConnection" "Server=(localdb)\MSSQLLocalDB;Database=Fantasy;Integrated Security=true;TrustServerCertificate=true"
dotnet user-secrets set "ConnectionStrings:AzureStorage" "UseDevelopmentStorage=true"   # requiere Azurite para subir imágenes
dotnet user-secrets set "jwtKey" "<clave aleatoria de 64 caracteres>"
dotnet user-secrets set "Mail:Password" "<contraseña de aplicación>"
```

> Los user-secrets tienen prioridad sobre `appsettings.json` solo en entorno `Development`.

2. Crear la base: `dotnet ef database update`
3. Backend: `dotnet run --launch-profile https` → `https://localhost:7135/swagger`
4. Frontend: `dotnet run --project ../Fantasy.Frontend --launch-profile https` → `https://localhost:7036`

En desarrollo el frontend usa la URL de `wwwroot/appsettings.Development.json`.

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

Si `AllowedOrigins` no está definido, la API acepta cualquier origen.

**Frontend**

- Revisar `ApiUrl` en `wwwroot/appsettings.json` y `URLFront` en `Fantasy.Shared/Resources/Parameters.resx`.

**Para que no vaya lento**

- App Service y SQL en la misma región.
- Activar *Always On* (requiere plan Basic o superior); sin él, la primera visita tarda por el arranque en frío.
- En Azure SQL Basic (5 DTU), revisar el consumo de DTU en días de partido; si llega al 100 %, subir a S0.
- El frontend es estático: Azure Static Web Apps es una alternativa gratuita al App Service.
