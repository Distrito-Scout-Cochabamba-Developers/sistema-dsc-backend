# Inicialización y migraciones

Un solo `ScoutDbContext` y un solo `__EFMigrationsHistory`. No se reemplaza la migración inicial histórica ni se modifica el arranque de la aplicación.

## Correcciones del modelo de formación

`20261224055747_CorrectTrainingModel` retira de una vez el modelo antiguo de asistencia y lleva a PostgreSQL reglas que solo validaba el dominio.

**Elimina** la tabla `ModuleAttendances`, `training_module_enrollment.attended`, `attendance_registered_at` y `rover_without_account`, `training_module_session.qr_token`, `training_module_instructor.training_module_session_id`, `voluntary_module_use.id`, `person_id` y `granted_level_id`, y el origen `QR_CODE` si nadie lo usa. Las presencias por módulo de `ModuleAttendances` y `attended` **no se conservan**: no identifican la sesión.

**Añade**

- `training_module_enrollment.had_account` y CHECK de `formation_condition` en inscripción y persona.
- En `training_module_schedule`: `modality`, `status` y quién, cuándo y por qué se canceló. `training_module_instructor` pertenece siempre a una sesión.
- `training_module_session_id` en `attendance_list` y su detalle, con claves compuestas: sesión, lista e inscripción son de la misma programación.
- `file_observation.submission_id`, con claves compuestas: la observación es de un archivo del envío revisado.
- `level_confirmation`: envío aprobado, cuadernillo y nivel otorgado de cada confirmación. `voluntary_module_use` cuelga de ella y de su `presented_module`. Quién y cuándo están en el cierre del cuadernillo.
- `ck_submission_first_not_approved`, `ux_submission_booklet_under_review` y `ck_booklet_closure`.
- Disparadores diferidos `tr_*_integrity` (función `check_submission_integrity`): al confirmar la transacción, todo envío terminado tiene revisión, todo observado tiene una observación y todo tercer envío, y solo él, tiene su cotejo. En una carga directa hay que insertar esas filas en la misma transacción.

**Datos existentes.** Rellena solo lo demostrable: `had_account` según las cuentas anteriores a la inscripción, el disertante general en las sesiones que no tenían el suyo, la modalidad virtual cuando la ubicación era un enlace sin sede, y cada confirmación con el nivel vigente al cerrar el cuadernillo. Si hay envíos sin revisión o cotejo, primeros envíos aprobados o confirmaciones sin respaldo, **se detiene sin cambiar nada** y dice cuántos son. Las semillas de prueba anteriores a esta migración caen en ese caso: recrea la base local con `npm run db:reset`.

`dbcontext script` no reproduce los disparadores; una base nueva se crea con la cadena completa de migraciones. Rollback: recrea las estructuras antiguas vacías (salvo los usos de voluntarios, que se derivan) y pierde cancelaciones por sesión, modalidades y el vínculo exacto de las confirmaciones; respaldar antes.

## Revisión de envíos (#290)

`20261223133107_AddSubmissionReview` crea `submission_review` (una por envío y versión, con revisor y fecha UTC en que terminó; el resultado es `submission.status`) y `file_observation` (texto de hasta 4000 caracteres, no vacío, uno por archivo de envío). Los índices únicos sobre `submission_id` y `submission_file_id` impiden dos revisiones del mismo envío y dos observaciones del mismo archivo. Todas las FK son `RESTRICT`. Es aditiva. Rollback: elimina ambas tablas con las observaciones, por lo que deben respaldarse antes.

## Notificaciones (#245)

`20261223105215_AddNotification` crea `notification`: persona destinataria, tipo, texto, enlace interno, clave de evento, fecha UTC de creación y de lectura (nula si no se leyó). El índice único `ux_notification_recipient_event_key` sobre (`recipient_person_id`, `event_key`) impide repetir un evento para el mismo destinatario, aun con publicaciones concurrentes. La FK hacia `person` es `RESTRICT`. Es aditiva. Rollback: elimina las notificaciones.

## Comisión Revisora (#261)

`20261223044431_AddReviewCommissionMembership` crea `review_commission_membership` (una fila por invitación: dirigente, estado `PENDING` | `ACCEPTED` | `REJECTED` | `EXPIRED` | `REMOVED`, fecha de invitación y de vencimiento en UTC) y `review_commission_membership_change` (historial: estado, usuario, fecha UTC y motivo opcional de hasta 255 caracteres). El índice único parcial `ux_review_commission_membership_open` sobre `person_id` `WHERE status IN ('PENDING','ACCEPTED')` impide dos invitaciones o membresías abiertas por persona, aun con peticiones concurrentes; las cerradas se conservan. Los CHECK validan los estados, que el vencimiento sea posterior a la invitación y que solo el vencimiento carezca de usuario. Todas las FK son `RESTRICT`. Es aditiva. Rollback: elimina ambas tablas con las membresías y su historial, por lo que deben respaldarse antes.

## Módulo previo al sistema (#227)

`20261205153049_AddPriorModuleRecord` crea `prior_module_record`: dirigente (`scout_leader.person_id`), módulo, fecha de aprobación, certificado (`file`), notas opcionales de hasta 500 caracteres, usuario que lo registró y fecha UTC del registro. Todas las FK son `RESTRICT`. El índice único `ux_prior_module_record_certificate` impide reutilizar un certificado y `ux_prior_module_record_person_module_date` impide registrar dos veces el mismo módulo con la misma fecha para un dirigente. Es aditiva. Rollback: elimina los registros manuales, por lo que deben respaldarse antes.

## Nivel otorgado (#199)

`20261205152415_AddGrantedTrainingLevel` convierte `scout_leader_training_level` en el nivel otorgado a un dirigente: `origin` (`MANUAL_REGISTRATION` | `LEVEL_CONFIRMATION`, CHECK `ck_scout_leader_training_level_origin`), `granted_on` (renombra `status_date`), `granted_by_user_id` y `granted_at` (UTC), `certificate_file_id` opcional hacia `file` (único: un certificado respalda un solo otorgamiento) y retiro (`withdrawal_reason` ≤ 255, `withdrawn_by_user_id`, `withdrawn_at`; el CHECK `ck_scout_leader_training_level_withdrawal` exige los tres o ninguno, con motivo no vacío). El índice único parcial `ux_scout_leader_training_level_current` sobre (`person_id`, `training_level_id`) `WHERE withdrawn_at IS NULL` impide tener dos veces el mismo nivel vigente; los retirados se conservan. Todas las FK son `RESTRICT`. Elimina `status_id`, `created_at`, `updated_at` y la tabla `leader_training_status` (ATTENDED/APPROVED/APPOINTED), que no tenían uso ni semilla. La tabla no tenía uso: si hubiera filas, la migración falla (origen y otorgante obligatorios) y hay que completarlas antes. Rollback: recrea `leader_training_status` vacía y las columnas eliminadas, y borra origen, otorgante, certificado y retiro; con filas existentes falla por la FK de `status_id`, así que hay que respaldar y vaciar los niveles otorgados antes.

## Módulo aprobado (#224)

`20261205051553_AddModuleApproval` crea `module_approval`, una evaluación por inscripción, con estado, fecha de aprobación nullable y fecha de evaluación UTC. La inscripción es única y su FK es `RESTRICT`; un CHECK exige fecha solo para aprobaciones. Es aditiva. Rollback: elimina las evaluaciones, por lo que deben respaldarse antes.

## Correcciones de asistencia (#234)

`20261205045733_AddAttendanceCorrection` crea `attendance_correction`: entrada y usuario con FK `RESTRICT`, valores anterior y nuevo, fecha UTC y motivo opcional de hasta 255 caracteres. El índice compuesto por entrada y fecha facilita la consulta del historial. Es aditiva; revertirla elimina el historial de correcciones, por lo que debe respaldarse antes.

## Lista de asistencia por sesión (#214)

`20261205042721_AddAttendanceList` crea `attendance_list` (una por sesión `training_module_schedule`, con `recorded_by_user_id` y `recorded_at` en UTC) y `attendance_list_entry` (una fila por inscripción, `present` `NOT NULL`). El índice único `ux_attendance_list_schedule` impide anotar dos veces la misma sesión, aun con peticiones concurrentes, y otro índice único sobre (`attendance_list_id`, `training_module_enrollment_id`) evita duplicar un inscrito. Las FK hacia la sesión, el usuario y la inscripción son `RESTRICT`: no se puede borrar una sesión, inscripción o usuario con asistencia anotada. Las entradas se borran en cascada con su lista. Es aditiva y no migra `training_module_enrollment.attended`. Rollback: elimina ambas tablas y con ellas las listas anotadas, así que hay que respaldarlas antes.

## Historial de rama (AB#207)

`20261204172226_AddBranchHistory` añade `branch.code` (`varchar(30)`, `NOT NULL`, único) y siembra las cuatro ramas por nombre: `CUBS` (Lobatos), `SCOUTS` (Exploradores), `VENTURERS` (Pioneros) y `ROVERS` (Rovers). Si una rama ya existía con ese nombre solo recibe el código; si hay otra fila sin código, la migración falla al exigir `NOT NULL`. En `scout_affiliation` exige `branch_id` y `scout_position_id` (`NOT NULL`; la tabla no tenía uso), agrega el CHECK `ck_scout_affiliation_valid_range` (`valid_until IS NULL OR valid_until >= valid_from`) y el índice único parcial `ux_scout_affiliation_person_current_primary` sobre `person_id` `WHERE is_primary AND valid_until IS NULL` (un solo registro principal vigente por persona). `scout_position.description` pasa a `NOT NULL` (la aclaración del cargo es obligatoria). Los grupos scout y los cargos no se siembran aquí: los carga `tools/DSC.Seeder` desde `scout-catalogs.json`. Rollback: elimina el índice, el CHECK y `branch.code`, y vuelve a permitir nulos en las columnas que exigió; conserva las filas de `branch`.

## Propósito de archivo (AB#195)

`20261204033248_AddFileAssetPurpose` añade `file.purpose` (`varchar(50)`, `NOT NULL`, valor por defecto `''` solo para filas previas). Es aditiva: no toca datos ni otras tablas y se aplica por la ruta incremental habitual. Rollback: elimina la columna.

## Cupo de convocatoria (AB#155)

`20261124060541_AddTrainingModuleSessionCapacity` añade `training_module_session.capacity`, entero nullable no negativo. Conserva las inscripciones y congela el cupo efectivo anterior: usa la primera sede en orden de parte, fecha y hora (ID de bloque para desempatar). Si esa sede tiene cupo `NULL`, no busca otra; si no hay sede o bloques, queda `NULL`. Un cupo histórico negativo ya implicaba cero plazas y se normaliza a `0`. Si hay más inscritos que plazas, se conservan todos y quedan cero plazas libres. No se vuelve a copiar el valor al cambiar la sede.

**Producción (Run SQL):** respaldar la base y detener las escrituras de convocatorias, sedes e inscripciones. Generar y revisar desde la raíz el script completo idempotente, que cubre tanto una base vacía como una base con historial EF desde la migración inicial. Ejecutarlo antes de publicar la nueva API, sin dejar escritores de la versión anterior activos tras el backfill:

```powershell
dotnet ef migrations script --idempotent --project src/DSC.Infrastructure --startup-project src/DSC.Infrastructure --context ScoutDbContext --output .\schema.sql
```

En la ruta incremental local, `dotnet ef database update` aplica la misma migración; no hay un SQL de cupo independiente. Verificar el historial y una muestra de cupos comparados con los bloques originales. No importar un baseline en una base existente. Los scripts de baseline limpio descritos abajo no están versionados en esta rama: para base nueva usar la cadena completa de migraciones, no marcar manualmente AB#155 como aplicada.

El rollback elimina los cupos propios, incluidas las ampliaciones posteriores: respaldarlos antes de revertir. Para #156, leer `TrainingModuleSession.Capacity` en la operación común de inscripción y coordinarla con las escrituras de esa misma fila. La disponibilidad publicada por el calendario no garantiza el último cupo.

## Base nueva y vacía: SQL limpio

Requiere PowerShell 5.1+, SDK, herramientas locales y paquetes ya instalados/restaurados. Desde la raíz del repositorio:

```powershell
.\tools\New-DatabaseBaseline.ps1 -OutputPath .\baseline.sql
```

El directorio de salida debe existir. Una salida existente se rechaza; `-Force` permite reemplazarla atómicamente, únicamente después de generar todo correctamente. Cualquier fallo de compilación, EF o escritura deja la salida anterior intacta. SQL UTF-8 sin BOM; el script devuelve la ruta absoluta del archivo generado.

El generador **no conecta ni aplica SQL**: compila Infrastructure con `--no-restore`, usa la fábrica de diseño de Infrastructure (sin arrancar la API ni cargar `.env`), comprueba `migrations has-pending-model-changes`, enumera `migrations list --no-connect --json` y genera `dbcontext script`. EF usa `--project src/DSC.Infrastructure --startup-project src/DSC.Infrastructure --context ScoutDbContext --no-build`. Si modelo y snapshot divergen, se detiene sin publicar SQL. No instala dependencias ni maneja credenciales.

El SQL crea directamente el modelo actual (`training_line`, `training_level`, `training_module_line`), no reproduce `module_type` ni la cadena de ALTER históricos. Tras crear todo el esquema, crea el historial y registra **todos** los IDs enumerados; `ProductVersion` procede del snapshot, no de la versión de la herramienta `dotnet-ef`.

**Límite revisado:** la última migración debe ser `20261111050951_IntroduceTrainingLines`; cualquier migración posterior bloquea la generación antes de publicar SQL. `dbcontext script` no reproduce operaciones fuera del modelo, como `migrationBuilder.Sql`, `InsertData`, triggers o transformaciones de datos. Solo actualizar este límite tras revisar deliberadamente esas operaciones y su representación en la inicialización limpia. La cadena actual está revisada para una base vacía: el enum inicial está incluido en el modelo y la transferencia incremental no tiene filas que transferir. Un baseline ya importado admite futuras migraciones por la ruta incremental habitual, sin cambiar este límite.

1. Preparar una base PostgreSQL **dedicada, vacía**, sin aplicación ni otros escritores concurrentes. No usar esta ruta en una base existente, aunque no tenga historial. Solo se admite el esquema `public` vacío, además de los objetos del sistema.
2. Revisar el SQL generado. Importarlo **antes del primer arranque de la aplicación**, mediante una conexión elegida y autenticada fuera del generador:

   ```powershell
   psql -X -v ON_ERROR_STOP=1 --file .\baseline.sql
   ```

   Seleccionar previamente la base correcta mediante la configuración normal de `psql`. No guardar credenciales en comandos ni archivos versionados. `-X` evita personalizaciones de `psql`; `ON_ERROR_STOP=1` es obligatorio.
3. Solo tras una importación correcta, iniciar la aplicación o usar el comando incremental siguiente para futuras migraciones. Las migraciones registradas no vuelven a ejecutarse.

La importación es una transacción: fija `search_path` a `public, pg_catalog`, rechaza esquemas de usuario distintos de `public` y objetos no sistémicos (incluye tablas, vistas, secuencias y enums). Una base con solo un enum o un esquema de usuario vacío también se rechaza. Un error aborta la transacción; no queda esquema ni historial parcialmente aplicado. El generador no borra objetos ni convierte una base existente.

El arranque conserva su lógica heredada de marcado de historial y `Migrate`; **no sustituye esta inicialización limpia**. No arrancar primero para luego importar el baseline.

## Base existente: ruta incremental

Conservar el historial y los datos; no importar el baseline ni borrar/recrear la base. Respaldar y revisar el SQL de migración antes de aplicar. Antes de `IntroduceTrainingLines`, clasificar los niveles con `training_level.module_type_id IS NULL`; no se asigna una línea arbitraria y esos datos hacen fallar la migración.

```powershell
dotnet ef database update --project src/DSC.Infrastructure --startup-project src/DSC.Infrastructure --context ScoutDbContext --connection "<conexion-seleccionada-fuera-del-repo>"
```

El marcador no es una conexión real: proporcionar la conexión del entorno por un mecanismo seguro, sin versionar secretos. La fábrica de diseño no toma la conexión de producción automáticamente.

`IntroduceTrainingLines` conserva filas, renombra `module_type` y transfiere las pertenencias a la tabla de unión dentro de la transacción de EF. El rollback exige exactamente una línea por módulo: con cero o varias, falla sin perder pertenencias. No forzar la reversión descartando datos. Las migraciones futuras usan este mismo historial, tanto tras el baseline como tras la ruta incremental.

## Verificación independiente

Desde la raíz del repositorio, con los binarios nativos de PostgreSQL ya instalados y las herramientas/paquetes .NET restaurados:

```powershell
.\tests\Test-DatabaseMigrationPaths.ps1
```

Si los binarios están en otra ubicación, indicar opcionalmente `-PgBin`:

```powershell
.\tests\Test-DatabaseMigrationPaths.ps1 -PgBin "C:\Program Files\PostgreSQL\17\bin"
```

La comprobación crea exclusivamente un clúster PostgreSQL nativo, aislado y efímero. No acepta una cadena de conexión ni utiliza la base configurada de la aplicación; no instala PostgreSQL. Verifica las rutas de migración independientemente de la suite xUnit. Los fallos de tickets de esa suite se siguen por separado; no son resultados de esta comprobación de migraciones.

## Catálogos de persona e índice único de Carnet de Identidad (AB#158)

`20261124180000_SecretariatCatalogs` agrega, sin alterar ids existentes, los códigos `ACTIVE` (`person_status`), `PERSONAL` (`contact_purpose_type`), `EMAIL` y `CELLPHONE` (`contact_mechanism_type`), y crea el índice único `ux_person_ci_extension` sobre `person (id_card, COALESCE(id_card_extension, ''))`. La asistencia digital, la inscripción asistida y el alta de Rover resuelven estos catálogos **por código**, nunca por id fijo.

**Paso previo de despliegue (obligatorio, antes de migrar o ejecutar el script idempotente):** respaldar la base y comprobar que no hay personas con el mismo Carnet de Identidad y complemento. La consulta devuelve solo cantidades; no imprime Carnet de Identidad ni nombres:

```sql
SELECT count(*) AS grupos_duplicados FROM (
    SELECT 1 FROM person GROUP BY id_card, COALESCE(id_card_extension, '') HAVING count(*) > 1
) d;
```

Si es mayor que cero, fusionar o corregir los duplicados desde un canal controlado (no en este log) y repetir. La migración repite la comprobación y **falla con un mensaje claro** (`grupo(s) de personas con Carnet de Identidad duplicados`) sin crear el índice ni mostrar Carnet de Identidad. También falla, sin omitirlo en silencio, si ya existe un objeto llamado `ux_person_ci_extension` que no sea un índice único válido con la definición esperada (por ejemplo un índice homónimo no único): eliminarlo o renombrarlo tras revisarlo y reintentar. Un índice ya existente y correcto se acepta (idempotente).

**Bloqueo por Carnet de Identidad.** El alta de personas se serializa con `pg_advisory_xact_lock(158001, hashtext('person-ci:' || ci))` (forma de dos enteros; el primero es el espacio de nombres reservado, constante `PersonCiLock.Namespace`). Es el mismo bloqueo en los tres canales de alta. Otras funcionalidades que usen advisory locks deben elegir otro espacio de nombres. Una colisión de `hashtext` solo serializa de más dos Carnet de Identidad distintos; la unicidad la garantiza el índice.
