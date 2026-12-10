# CLAUDE.md

@AGENTS.md

## Notas para Claude

- Responder en español, conciso.
- Una rama por proyecto modificado (primero backend, luego frontend), commits pequeños y push. Los PR los abre el usuario en GitHub.
- `Fantasy/Fantasy.Backend/appsettings.json` suele tener cambios locales con credenciales: no incluirlo en commits.
- No tocar recursos de Azure sin que se pida.
- Antes de dar algo por terminado: `dotnet build Fantasy/Fantasy.sln` y, si se tocaron permisos o endpoints, `dotnet test Fantasy/Fantasy.Tests`.
- Si cambia el comportamiento, las reglas o la configuración, actualizar `README.md` y `AGENTS.md` en el mismo cambio.
