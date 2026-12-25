# Sistema DSC — Backend

API en .NET 10 con PostgreSQL. Las capas se explican en [ARCHITECTURE.md](./ARCHITECTURE.md).

## Arranque local

1. Copia `.env.example` a `.env` y completa la conexión.
2. Restaura las herramientas con `dotnet tool restore`.
3. Crea la base con sus catálogos y usuarios de desarrollo: `npm run db:reset`.
4. Arranca la API: `dotnet run --project src/DSC.Api`.

La API escucha en http://localhost:5090. En desarrollo, el contrato HTTP está en http://localhost:5090/scalar/v1.

## Base de datos

`npm run db:reset` **borra todos los datos** y solo acepta bases locales. Detén la API antes de ejecutarlo.

`dotnet run --project tools/DSC.Seeder` carga lo que falte sin borrar nada. Pide la contraseña de los usuarios o la lee de `DSC_SEED_PASSWORD`. Los usuarios están en [dev-users.json](./tools/DSC.Seeder/dev-users.json). Con `-- --reset-all-passwords` reemplaza la contraseña de **todas** las cuentas.

`npm run db:demo:modulos` programa 13 módulos para revisar la interfaz: hoy, con varias sesiones, cupo lleno, inscrito, cancelado, etc. El primero empieza una hora después de ejecutarlo. Se puede repetir: reemplaza los suyos y no toca los demás. Solo acepta bases locales y no pide contraseña.

En desarrollo la API aplica las migraciones al arrancar. En producción se ejecuta a mano el script revisado, con un respaldo previo:

```powershell
dotnet ef migrations script --idempotent --project src/DSC.Infrastructure --startup-project src/DSC.Infrastructure --context ScoutDbContext --output schema.sql
```

## Correo de invitaciones

`bash scripts/setup-correo.sh` configura Gmail paso a paso. Las variables están en [.env.example](./.env.example). Sin configuración, las invitaciones quedan `PENDING` y se pueden reintentar.

## Pruebas

```powershell
dotnet test tests/DSC.UnitTests
```

Requieren PostgreSQL 17. Si no está en `C:\Program Files\PostgreSQL\17\bin`, indica la ruta en `DSC_TEST_PG_BIN`.

## Documentación

| Qué | Dónde |
| --- | --- |
| Specs, tickets y avance | Azure DevOps Boards |
| Vocabulario | [GLOSSARY.md](./GLOSSARY.md) |
| Decisiones | [docs/adr/](./docs/adr/) |
| Despliegue | [docs/guia-despliegue.md](./docs/guia-despliegue.md) |
| Módulos del distrito | [docs/training-modules-reference.md](./docs/training-modules-reference.md) |
