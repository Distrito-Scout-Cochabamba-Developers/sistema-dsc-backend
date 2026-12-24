# La invitación se envía después de confirmar la inscripción

La inscripción asistida de un dirigente nuevo guarda en una sola transacción su perfil, inscripción, cuenta pendiente e invitación `PENDING`; el correo se intenta una vez, ya confirmada la transacción. Así un fallo de SMTP nunca revierte una inscripción válida. Si el envío falla, solo la Secretaría Distrital lo reintenta, a mano.

## Considered Options

- **Enviar dentro de la transacción:** un servidor de correo lento o caído impediría inscribir.

## Consequences

- No hay reintento automático: la invitación queda `PENDING` hasta que alguien la reenvíe.
- La entrega es "al menos una vez": si el correo sale pero falla la confirmación en la base, el reintento envía otro enlace e invalida el anterior.
