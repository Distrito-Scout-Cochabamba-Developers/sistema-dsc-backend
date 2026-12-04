# Decisiones para reescribir las historias de los sprints 2 a 4

Resultado de la entrevista de diseño (rondas 1 a 6, diciembre de 2026). El vocabulario oficial está en `GLOSSARY.md`; este documento guarda las reglas y el mapa de historias que se usarán para reescribir las historias en Azure Boards.

Fuentes: `documentos/PROCEDIMIENTO PARA APROBACIÓN DE CUADERNILLOS DE FORMACIÓN.pdf` y las respuestas del equipo durante la entrevista.

## Convenciones de redacción

- Formato: "Como [rol con nombre completo] quiero… para…", seguido de reglas de negocio, criterios de aceptación Dado/Cuando/Entonces y huecos abiertos.
- Sin siglas: Asesor Personal de Formación (no APF), Programa de Jóvenes (no PJ), Secretaría Distrital, Responsable de Formación Distrital, Coordinador de Adultos en el Escultismo.
- Términos según el glosario: Disertante (no Expositor), módulo voluntario (no ordinario), IM I-II como nivel único, Dirigente en vías de aprobación de [nivel].

## Alcance

- Solo la línea Programa de Jóvenes (IM I-II e IM III). Gestión Institucional queda fuera.
- El formulario Kárdex se ignora.
- No se registran las reuniones del ciclo de programa.
- Las notificaciones son solo dentro del sistema: sin correo ni WhatsApp.

## Asistencia

- Se registra por sesión. La anotan el Disertante, la Secretaría Distrital o el Coordinador de Adultos en el Escultismo, y se registra quién la anotó y cuándo.
- Solo la Secretaría Distrital corrige la lista de asistencia, y se registra quién corrigió y cuándo.
- Un módulo queda aprobado con el 100% de asistencia a las sesiones no canceladas de su programación. Si el dirigente falta a una sesión, el módulo no se aprueba y debe esperar a una nueva programación del módulo.
- Se elimina el autorregistro de asistencia por token (`RegisterDigitalAttendanceCommandHandler`, `ModuleAttendance` por módulo).

## Perfil, niveles y Rover

- El dirigente mantiene en su propio perfil su historial de grupo scout, rama y cargo, con fechas. La Secretaría Distrital solo habilita la cuenta.
- El Responsable de Formación Distrital o el Coordinador de Adultos en el Escultismo pueden asignar un nivel de formación a mano (para niveles obtenidos antes del sistema o datos olvidados en la carga inicial). Se registra quién otorgó el nivel. Es prioridad alta, porque la elegibilidad de asesores y revisores depende de esos niveles.
- La carga inicial de datos base la hace el equipo al lanzar el sistema (proyecto greenfield).
- Promoción de Rover: la hace la Secretaría Distrital, que completa los datos faltantes; se conservan las inscripciones y asistencias registradas con el Carnet de Identidad.

## Cuadernillo y asesoría

- El nivel del cuadernillo lo determina el sistema, no el dirigente:
  - sin nivel de Programa de Jóvenes → IM I-II;
  - con IM I-II → IM III.
- Puede haber dos cuadernillos activos (IM I-II e IM III) solo si el tercer envío del cuadernillo IM I-II ya se hizo.
- No puede iniciar un nivel que ya tiene.
- El dirigente elige su Asesor Personal de Formación de una lista con solo elegibles: nivel Asesor Personal de Formación más IM III, de cualquier grupo scout, y nunca él mismo. Ambos ya hablaron antes; el sistema solo formaliza el vínculo.
- El asesor recibe una notificación y acepta o rechaza. Si rechaza, el dirigente elige a otro.
- El dirigente o el asesor pueden terminar el vínculo en cualquier momento; entonces el dirigente elige otro asesor, que también debe aceptar. Cada cambio queda registrado y el Responsable de Formación Distrital lo ve.
- Un asesor puede tener varios asesorados, y el sistema muestra quién asesora a quién.

## Envíos

- Hay tres envíos y los hace el Asesor Personal de Formación, indicando para cuál de sus asesorados es.
- Cada envío lleva:
  - cuadernillo en PDF (obligatorio);
  - ciclo de programa en Excel (obligatorio);
  - anexos en PDF o Word (opcionales, varios).
  - Límite propuesto: 50 MB por archivo (por confirmar).
- Primer envío: el asesor ve la rama actual del perfil del dirigente y la confirma. Si no es correcta, cancela, el sistema avisa al dirigente para que actualice su perfil y recién entonces se puede enviar.
- Contenido según el procedimiento:
  - IM I-II, 1er envío: hasta la 6ta reunión (8va en Rovers).
  - IM III, 1er envío: hasta la 6ta u 8va reunión del segundo ciclo.
  - 2do envío: hasta 21 días después del fin del ciclo.
  - 3er envío: hasta 1 año desde el inicio; incluye los certificados del curso, los módulos, los proyectos prioritarios y las actividades distritales.

## Fechas clave (estimadas, sujetas a pruebas)

- Ancla: la fecha del 1er envío se toma como la reunión límite (6ta, u 8va en Rovers), que es la lectura más generosa, y se supone una reunión por sábado (unas 12 por ciclo).
- IM I-II:
  - inicio = ancla − 5 sábados (7 en Rovers);
  - fin del ciclo = inicio + 11 sábados;
  - límite del 2do envío = fin del ciclo + 21 días;
  - límite del 3er envío = inicio + 1 año.
- IM III: el ancla cae en el segundo ciclo, así que el inicio es 17 sábados antes (19 en Rovers) y el fin del segundo ciclo es el sábado 24.
- Las fechas clave solo informan y generan alertas; nunca bloquean. No hay reprogramación automática: el Responsable de Formación Distrital hace el seguimiento.
- Ejemplo (IM I-II, Lobatos, 1er envío el 6/03/2027):
  - inicio 30/01/2027;
  - fin 17/04/2027;
  - límite del 2do envío 8/05/2027;
  - límite del 3er envío 30/01/2028.

## Comisión Revisora y asignación del revisor

- El Responsable de Formación Distrital invita a dirigentes con IM III y nivel Asesor Personal de Formación. El invitado debe aceptar. El Responsable puede dar de baja a miembros.
- La invitación vence a los 7 días (propuesta, no confirmada explícitamente).
- La asignación automática considera solo a miembros que aceptaron la invitación, excluye al Asesor Personal de Formación del cuadernillo y aplica estas prioridades (son preferencias, no requisitos, porque pueden faltar revisores de una rama):
  1. que no sea del mismo grupo scout que el dirigente en vías de aprobación;
  2. que dirija o haya dirigido la rama del cuadernillo;
  3. distribución equitativa: menos revisiones activas.
- El revisor asignado puede no aceptar; en ese caso se asigna al siguiente.
- El mismo revisor revisa los tres envíos.
- Al dar de baja a un miembro, sus revisiones en curso se reasignan automáticamente con las mismas prioridades.
- El Responsable de Formación Distrital puede reasignar a mano.

## Revisión

- Observaciones: texto por archivo (cuadernillo, Excel, anexos), sin anotar dentro del documento. Plazo de revisión: 14 días.
- Resultados:
  - 1er envío: siempre termina "Observado" y habilita el 2do envío.
  - 2do envío: "Aprobado" habilita el 3er envío; "Observado" obliga a reenviar, sin límite de reintentos.
  - 3er envío: "Aprobado" pasa a confirmación del Responsable de Formación Distrital; "Observado" obliga a reenviar, sin límite de reintentos.
- Checklist de revisión: historia bloqueada (🔴 PENDIENTE) hasta recibir el documento del checklist. No está ligado a los archivos.

## Cotejo de módulos (3er envío)

- El sistema muestra los módulos presentables del dirigente. Un módulo presentable cumple todo esto:
  - fue aprobado;
  - es de la línea del nivel;
  - no tiene más de 2 años al momento del envío;
  - si es voluntario, no se usó en otro nivel.
- Calcula si el dirigente cumple el requisito del nivel: mínimo de obligatorios y total de módulos.
- No bloquea el 3er envío: si el dirigente no cumple, el revisor ve el aviso "este dirigente en vías de aprobación no tiene la cantidad de módulos que corresponde" y puede observar el envío.
- Los módulos aprobados antes del sistema los registra a mano el Responsable de Formación Distrital, con el certificado adjunto.

## Confirmación de nivel y cierre

- Después de que se aprueba el 3er envío, y una vez confirmados en un evento quiénes aprobaron, el Responsable de Formación Distrital confirma por lotes. Puede marcar a cada dirigente como confirmado o como "todavía no" (por ejemplo, si falta entregar el certificado).
- Al confirmar:
  - el nivel se registra en el historial del dirigente;
  - los módulos voluntarios presentados quedan como usados.
- Cuadernillo no aprobado: lo marca solo el Responsable de Formación Distrital, con un motivo, nunca el sistema de forma automática. Libera al revisor y permite iniciar un cuadernillo nuevo.

## Panel del Responsable de Formación Distrital

- Ve todos los cuadernillos:
  - envíos;
  - días transcurridos;
  - estado de la revisión;
  - vínculos de asesoría y sus cambios;
  - fechas clave.
- Ve alertas de revisiones con más de 14 días y de fechas clave vencidas.

## Notificaciones (solo dentro del sistema)

| Evento | Destinatarios |
|---|---|
| Solicitud de asesoría | Asesor Personal de Formación |
| Asesoría aceptada o rechazada; vínculo terminado | Dirigente (y la otra parte) |
| Invitación a la Comisión Revisora | Invitado |
| Revisión asignada | Revisor |
| Envío realizado | Dirigente y revisor |
| Revisión terminada (observado o aprobado) | Asesor y dirigente |
| Revisión con más de 14 días | Revisor y Responsable de Formación Distrital |
| Fecha clave próxima (7 días antes) o vencida | Asesor y dirigente |
| Nivel otorgado | Dirigente y asesor |

## Mapa de historias (publicado en Azure Boards el 03/12/2026)

Numeración por épica, como en el Sprint 1. Cada épica contiene la especificación (problema, solución, decisiones de implementación y de pruebas, fuera de alcance). Todas llevan la etiqueta `ready-for-agent`, salvo la 6.5 (`needs-info`).

| Sprint | Épica | Historia | ID |
|---|---|---|---|
| 2 - Niveles, Perfil y Asistencia | #64 Asistencia, niveles e historial formativo | 3.1 Registro manual de niveles (prioridad alta) | #168 |
| | | 3.2 Historial de grupo scout, rama y cargo | #169 |
| | | 3.3 Lista de asistencia por sesión | #146 |
| | | 3.4 Corrección de la lista de asistencia | #170 |
| | | 3.5 Módulos aprobados e historial formativo | #33 |
| | | 3.6 Promoción de Rover | #147 |
| 3 - Cuadernillo, Asesoria y Revision | #67 Cuadernillo y asesoría | 4.1 Inicio del cuadernillo y solicitud de asesor | #68 |
| | | 4.2 Aceptación, rechazo y fin del vínculo de asesoría | #171 |
| | | 4.3 Fechas clave y recordatorios | #69 |
| | #120 Envíos y revisión de cuadernillos | 5.1 Comisión Revisora por invitación | #172 |
| | | 5.2 Primer envío | #148 |
| | | 5.3 Asignación automática del revisor | #173 |
| | | 5.4 Revisión con observaciones por archivo | #71 |
| | | 5.5 Segundo envío y reenvíos | #153 |
| | | 5.6 Notificaciones dentro del sistema | #174 |
| 4 - Aprobacion Final y Supervision | #121 Aprobación final y supervisión | 6.1 Tercer envío con cotejo informativo | #150 |
| | | 6.2 Confirmación de nivel por lotes | #152 |
| | | 6.3 Panel de seguimiento y alertas | #175 |
| | | 6.4 Reasignación manual y cuadernillo no aprobado | #176 |
| | | 6.5 🔴 Checklist de revisión (pendiente) | #177 |

Eliminadas (papelera de Azure, restaurables): #149 redacción digital y #151 cotejo automático (integrado en 6.1).

## Huecos abiertos

- Documento del checklist de revisión.
- Límite de tamaño de archivo (se propuso 50 MB) y vencimiento de la invitación a la Comisión Revisora (se propusieron 7 días).
- Validar el cálculo de fechas clave con pruebas reales.
- Matriz de visibilidad del historial formativo con los roles nuevos.
- Los glosarios del backend y del frontend divergieron antes de esta sesión; conviene unificarlos.
