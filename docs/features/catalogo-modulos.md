# Catálogo de módulos de formación

JSON camelCase, prefijo global `api`. La administración está en [admin-catalogo-modulos.md](./admin-catalogo-modulos.md).

### `GET /api/v1/training-modules`

Cualquier usuario autenticado. Lista `training_module` ordenado por nombre, con sus líneas de formación.

| | |
| - | - |
| 200 | `TrainingModuleDto[]` (puede ser `[]`) |
| 401 | sin JWT |

### `TrainingModuleDto`

| Campo JSON | Origen |
| ---------- | ------ |
| `id` | `training_module.id` |
| `name` | `training_module.name` |
| `description` | `training_module.description` (nullable) |
| `trainingLines` | Líneas (`id`, `code`, `name`, `description`), ordenadas por código |
