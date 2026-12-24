# Altas serializadas por Carnet de Identidad, sin resolver ambigüedades

El mismo número de Carnet de Identidad puede pertenecer a varias personas con distinto complemento. Todas las altas asistidas toman un bloqueo transaccional por número (`PersonCiLock`) y vuelven a consultar la identidad. Ante una coincidencia ambigua, la API responde `409` y pide el complemento: nunca elige ni crea a una persona por su cuenta, porque mezclar dos historiales es difícil de deshacer.

## Considered Options

- **Solo el índice único `ux_person_ci_extension`:** evita duplicados exactos, pero no detecta que el número ya existe con otro complemento.

## Consequences

- Todo canal nuevo que cree personas debe usar `PersonCiLock`.
- Cada uso nuevo de `pg_advisory_xact_lock(int, int)` necesita su propio espacio de nombres.
