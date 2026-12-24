# Integridad de los envíos con disparadores diferidos

Un envío terminado exige su revisión, uno observado exige observaciones y el tercero exige su cotejo. Son reglas entre varias tablas que un `CHECK` no puede expresar, y validarlas solo en el dominio deja pasar cargas directas. Las garantizan disparadores de PostgreSQL que se evalúan al confirmar la transacción (`check_submission_integrity`).

## Consequences

- Los disparadores solo existen en las migraciones. Una base nueva se crea con la cadena completa: `dotnet ef dbcontext script` los omite.
- Una carga directa debe insertar el envío y sus filas relacionadas en la misma transacción.
