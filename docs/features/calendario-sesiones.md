# Calendario de programaciones e inscripción

`TrainingModuleSession` es la programación inscribible, con el cupo y la inscripción. Cada `TrainingModuleSchedule` es una sesión con horario, modalidad, estado y un disertante propios.

- **Estado:** Entregado (2026-11-21)
- **Scalar:** grupo **Calendario**. Alta de programaciones en **Módulos**.
- **Frontend:** `/calendario` con `trainingCalendarApiEnabled: true`

Fecha y hora **no** viven en el catálogo de módulos ni en la sesión. El listado proyecta `training_module` + `training_module_session` + `training_module_schedule`.

## Contrato HTTP

Prefijo global `api`. JSON camelCase. Offset de horas: **America/La Paz (−04:00)**.

### `GET /api/v1/calendar/sessions?from&to`

Público. `from` / `to` opcionales (`YYYY-MM-DD`) filtran por `session_date` de cualquier bloque. Con `Authorization: Bearer`, `isEnrolled` usa el `personId` del JWT.

| | |
| - | - |
| 200 | `CalendarSessionDto[]` (puede ser `[]`) |

### `POST /api/v1/calendar/sessions/{id}/enrollments`

Cuerpo vacío. Cualquier usuario autenticado. Origen `enrollment_source.code = AUTHENTICATED_USER`.

| | |
| - | - |
| 201 | `{ enrollmentId, session }` |
| 401 | sin JWT |
| 400 | el JWT no trae `personId` |
| 404 | programación inexistente o sin horarios |
| 409 | ya inscrito, cupo agotado, inscripción cerrada, cancelada o finalizada |

Una persona no puede tener dos filas en `training_module_enrollment` para la misma sesión (índice único).

Cada inscripción guarda la condición de la persona en ese momento (`formation_condition`: `ROVER`, `LEADER` o `NULL` si se desconocía) y si ya tenía cuenta (`had_account`). Ninguno cambia si después se promueve o se crea la cuenta; de ahí sale el tipo de inscrito de listas y correcciones: `LEADER`, `ROVER`, `ROVER_WITHOUT_ACCOUNT` o `UNKNOWN`.

### Disponibilidad

`TrainingModuleSession.GetEnrollmentBlock` es el único criterio. El calendario lo publica en `isEnrollmentOpen` y la inscripción, por los dos canales, lo vuelve a validar con la programación bloqueada. No se admite inscripción si:

1. la programación está cancelada, o lo están todas sus sesiones;
2. está cerrada, o ya terminó su última sesión no cancelada (fecha y hora de fin en Bolivia);
3. la inscripción se cerró a mano;
4. alguna sesión tiene la lista de asistencia anotada;
5. no quedan plazas.

### `POST /api/v1/admin/modules/{id}/sessions`

Roles `ADMIN` o `DISTRICT_SECRETARY`.

```json
{
  "statusCode": "OPEN",
  "isRegistrationOpen": true,
  "schedules": [
    {
      "sessionDate": "2026-11-28",
      "startTime": "08:30:00",
      "endTime": "12:30:00",
      "modality": "IN_PERSON",
      "facilityId": null,
      "partNumber": 1,
      "partTitle": null,
      "instructor": { "type": "EXTERNAL", "externalName": "Elena Morales", "externalPhone": "70712345" }
    }
  ]
}
```

`statusCode` por defecto `PLANNED`. Hace falta al menos una sesión. En cada una, `modality` (`IN_PERSON` | `VIRTUAL`) y el disertante son obligatorios; `instructor` en la raíz sirve de disertante común para las que no indiquen el suyo. `facilityId` es opcional.

- Si se omite `capacity`, se guarda el cupo del primer bloque con sede (orden por parte, fecha, hora e ID/desempate por orden de alta); si esa sede no indica cupo o no hay sede, se guarda `null` (sin límite). No se recalcula si cambia la sede.
- `capacity` explícito acepta enteros no negativos (`0` = sin plazas). Secretaría puede fijar un cupo igual o menor al predeterminado. Solo `ADMIN` puede superar ese valor cuando es finito o enviar explícitamente `capacity: null`; otros reciben `403`. Con un predeterminado sin límite, un entero fija un límite.

### `POST /api/v1/admin/sessions/{id}/schedules/{scheduleId}/cancel`

Mismos roles que la edición. Cuerpo opcional `{"reason": "…"}` (hasta 255). Cancela una sola sesión: guarda quién, cuándo y el motivo, no toca las demás y vuelve a evaluar los módulos con las sesiones no canceladas.

| | |
| - | - |
| 200 | programación actualizada (`schedules[].status`, `cancelledAt`, `cancelledBy`, `cancellationReason`) |
| 404 | programación o sesión inexistente |
| 409 | sesión ya cancelada o con asistencia anotada; programación finalizada, cerrada o cancelada |

Una sesión con asistencia anotada se realizó, así que no se puede cancelar. Al editar la programación, las sesiones canceladas no se envían: se conservan como están.

### `PUT /api/v1/admin/sessions/{id}/capacity`

Solo `ADMIN`. Cuerpo `{"capacity": 35}` para ampliar, o `{"capacity": null}` para quitar el límite. `capacity` es obligatorio, aunque puede ser `null`.

Devuelve `204` al ampliar o repetir el valor actual; `400` por cuerpo inválido, `401` sin JWT, `403` sin el rol, `404` si no existe y `409` si reduciría el cupo, incluso de sin límite a finito. No modifica inscripciones ni reabre la ventana de inscripción.

## `CalendarSessionDto`

| Campo | Origen |
| ----- | ------ |
| `id` | `training_module_session.id` |
| `moduleCode` | `training_module.id` en texto (el catálogo de módulos ya no tiene `code`) |
| `moduleName` | `training_module.name` |
| `moduleTypeCode` / `moduleTypeName` | primera línea de formación del módulo (orden por código) |
| `startsAt` / `endsAt` | inicio de la primera y fin de la última sesión no cancelada (de todas, si no queda ninguna) |
| `location` | `facility.name` del primer bloque con sede |
| `status` | ver tabla de estados |
| `capacity` | `training_module_session.capacity` o `null` (sin límite) |
| `enrolledCount` | filas de inscripción |
| `remainingSeats` | `max(0, capacity - enrolledCount)`, o `null` |
| `isEnrolled` | la persona del JWT ya está inscrita |
| `isEnrollmentOpen` | admite inscripciones ahora (ver Disponibilidad) |

### Estados

Catálogo de módulos `training_module_session_status` → JSON del calendario:

| BD | API |
| -- | --- |
| `PLANNED` | `SCHEDULED` |
| `OPEN` | `OPEN` |
| `IN_PROGRESS` | `IN_PROGRESS` |
| `CLOSED`, o ya terminó su última sesión | `FINISHED` |
| `CANCELLED`, o todas sus sesiones canceladas | `CANCELLED` |
| cupo 0 (si no está cerrada/cancelada) | `FULL` |

## Datos locales

El seeder (`tools/DSC.Seeder`) crea estados, orígenes de inscripción y tres programaciones demo (Primeros auxilios, Liderazgo, Trabajo en Equipo) ancladas a hoy, si esos módulos existen.

Sin sesiones, el GET devuelve `[]` y el calendario queda vacío (ya no usa fixtures).

## Cómo probar

1. Sembrar catálogo de módulos + usuarios.
2. `GET /api/v1/calendar/sessions`.
3. Login `pablo.rocha` / `1234`.
4. `POST /api/v1/calendar/sessions/{id}/enrollments` con Bearer.
5. Frontend: http://localhost:4200/calendario

## Fuera de alcance

- UI admin de programaciones (solo API).
- Inscripción por Secretaría (Carnet de Identidad).
- Una tarjeta de calendario por cada día de un dictado de varios bloques: la grilla usa `startsAt` (primer bloque).
