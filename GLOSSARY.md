# Formación y especialidades scout

Vocabulario de la formación de dirigentes y de las especialidades del Programa de Jóvenes.

## Language

**TrainingLine (línea de formación)**:
Área de formación que agrupa niveles y comparte módulos con otras líneas. Existen tres líneas oficiales:
- **PJ (Programa de Jóvenes)**: Orientada a capacitar a los Dirigentes de Unidad.
- **GI (Gestión Institucional)**: Dirigida a los dirigentes que ocupan cargos de dirección, administración y gestión organizativa (como Consejos de Grupo, Comités Distritales, Directores de Grupo o Comisionados).
- **AE (Adultos en el Escultismo)**: Orientada a la capacitación de los dirigentes encargados de formar, acompañar y evaluar a otros adultos dentro del sistema educativo de la ASB.
_Avoid_: ModuleType, tipo de módulo, Adjuntos/Asesores de Formación como nombre de línea.

**TrainingLevel (nivel de formación)**:
Calificación de una línea que puede obtener un dirigente; un dirigente puede obtener varios niveles. Cada nivel pertenece estrictamente a una línea:
- Línea **PJ**:
  - `IM I-II` (Insignia de Madera I-II): Nivel único de la línea Programa de Jóvenes (PJ), no dos niveles separados.
  - `IM III` (Insignia de Madera III).
- Línea **GI**:
  - `NIVEL_GRUPO` (Nivel Grupo).
  - `NIVEL_DISTRITO` (Nivel Distrito).
- Línea **AE**:
  - `ASESOR_PERSONAL_FORMACION` (Asesor Personal de Formación).
  - `ADJUNTO_FORMACION` (Adjunto de Formación).
  - `DIRECTOR_FORMACION` (Director de Formación).

**IM I-II (Insignia de Madera I-II)**:
Nivel único de la línea Programa de Jóvenes (PJ), no dos niveles separados.
_Avoid_: IM I e IM II como niveles independientes.

**TrainingModule (módulo de formación)**:
Contenido formativo del catálogo de módulos curricular, perteneciente a una o más líneas de formación, que se imparte en una o varias sesiones.

**Programación de un módulo de formación**:
Oferta de un módulo para fechas concretas, a la que las personas pueden inscribirse. Una nueva programación del mismo módulo permite una nueva inscripción; el cupo corresponde a la programación y no puede superar la capacidad de ninguno de sus lugares. Admite inscripciones hasta que termina su última sesión no cancelada, salvo cierre anterior. La persona puede cancelar su propia inscripción, aunque la haya registrado la Secretaría o las inscripciones estén cerradas, hasta que comienza la primera sesión no cancelada y mientras no haya asistencia anotada. La programación puede cancelarse entera mientras ninguna de sus sesiones tenga asistencia anotada.
_Avoid_: Convocatoria.

**Sesión**:
Encuentro presencial o virtual que forma parte de un módulo de formación programado. Sus fechas, horarios y modalidades pueden diferir; la inscripción comprende todas sus sesiones. Puede cancelarse una sola sin afectar a las demás, salvo que ya tenga asistencia anotada; la cancelada no cuenta para aprobar el módulo.

**Lugar**:
Espacio físico registrado donde se realiza una sesión presencial. Puede tener una capacidad: la cantidad de personas que caben. Una sesión puede publicarse con el lugar por confirmar y añadir detalles para ubicarse dentro de él. Uno ya usado se desactiva en vez de eliminarse, para conservar su historial.
_Avoid_: Sede, ubicación; «cupo» para la capacidad del lugar.

**Disertante**:
Persona que imparte una sesión de formación. Cada sesión tiene un solo disertante; distintas sesiones de una programación pueden tener disertantes diferentes. Quien dicta alguna sesión no cancelada de una programación no puede inscribirse en ella, ni por su cuenta ni por la Secretaría; si ya estaba inscrito al asignarlo, su inscripción se cancela, salvo que haya asistencia anotada, que impide asignarlo.
_Avoid_: Expositor.

**MandatoryModule (módulo obligatorio)**:
Módulo de la lista reglamentaria elegible de un nivel; pertenecer a esa lista no implica que deban aprobarse todos sus módulos. Una aprobación acreditada en el historial puede reutilizarse para satisfacer requisitos de otros niveles sin repetir el módulo.

**VoluntaryModule (módulo voluntario)**:
Módulo de formación electivo que el dirigente cursa para completar, junto con los obligatorios aprobados, el total exigido por el nivel.
_Avoid_: Módulo ordinario.

**LevelRequirement (requisitos de nivel)**:
Reglas y condiciones estándar necesarias para la aprobación de un nivel de formación. Es un modelo extensible para diversos tipos de criterios. Para los módulos curriculares, define:
1. La lista de módulos obligatorios elegibles.
2. El mínimo de obligatorios a aprobar.
3. El total de módulos formativos requeridos para el nivel.
No posee periodos de vigencia por fechas.
_Avoid_: CurriculumPlan con DateRange, cuota fija de voluntarios.

**Rover**:
Joven de la modalidad Rover que se inscribe a una programación. La modalidad "Rover sin cuenta" pertenece a la inscripción, no a la persona: se registra con Carnet de Identidad, nombres, apellidos y celular opcional, sin credenciales, afiliación, rama ni rol, y se rechaza si la persona ya tiene cuenta. Un Rover que ya tenía cuenta al inscribirse figura solo como "Rover".
_Avoid_: tratar al Rover sin cuenta como dirigente o como usuario.

**Secretaría (Secretaría Distrital)**:
Rol `DISTRICT_SECRETARY` que busca personas por Carnet de Identidad e inscribe de forma asistida (dirigente existente, dirigente nuevo o Rover sin cuenta) en una programación. Es el único rol autorizado para los endpoints de Secretaría; ADMIN no los usa.
_Avoid_: Administración, ADMIN.

**Administrador del sistema**:
Rol `ADMIN` que administra el catálogo de módulos y las programaciones de módulos, y puede descargar cualquier archivo. No usa los endpoints de Secretaría ni administra los requisitos de nivel.
_Avoid_: Superusuario, Secretaría.

**Director Distrital**:
Rol `DISTRICT_DIRECTOR` que dirige el distrito; administra los requisitos de nivel junto con la Secretaría y el Coordinador de Adultos en el Escultismo.
_Avoid_: Director (sin calificar), Director de grupo.

**Invitación de cuenta**:
Correo con un enlace de un solo uso (vence en 24 horas) para que una persona dada de alta por Secretaría (inscripción asistida, promoción de Rover o alta de dirigente) elija su contraseña y active su cuenta. Queda PENDING si el envío falla y solo se reintenta manualmente; nunca duplica la inscripción.
_Avoid_: Invitación (sin calificar), recuperación de contraseña, invitación a la programación, invitación a la Comisión Revisora.

**Notificación**:
Aviso dentro del sistema para una persona sobre un hecho o un plazo, con un enlace a lo que debe atender y la marca de leída. Solo la ve su destinatario y el mismo hecho no se le avisa dos veces.
_Avoid_: Correo, mensaje.

## Práctica supervisada

**Cuadernillo**:
Registro escrito de la práctica supervisada con la que un dirigente busca obtener el nivel IM I-II (un ciclo) o IM III (dos ciclos).
_Avoid_: Cuadernillo IM II, IM II suelto, Insignia de Madera Nivel II.

**Dirigente en vías de aprobación**:
Dirigente con un cuadernillo en curso para obtener un nivel de formación; se nombra junto al nivel, por ejemplo "Dirigente en vías de aprobación de IM III".
_Avoid_: Postulante, Asesorado, Aspirante, Investigador.

**Asesor Personal de Formación**:
Dirigente con el nivel de formación Asesor Personal de Formación y el nivel IM III que acompaña la práctica supervisada de otro dirigente de la línea Programa de Jóvenes.
_Avoid_: APF, asesor.

**Vínculo de asesoría**:
Relación entre un cuadernillo y el Asesor Personal de Formación que eligió el dirigente. Puede estar solicitado, aceptado, rechazado, cancelado o terminado, y conserva quién hizo cada cambio y cuándo. Un cuadernillo tiene como máximo un vínculo aceptado a la vez; solo ese asesor hace los envíos. La solicitud se cancela si, al aceptarla, el asesor ya no tiene los niveles requeridos; el dirigente puede elegir a otro.
_Avoid_: Asesoría asignada, tutoría.

**Comisión Revisora**:
Conjunto de dirigentes que aceptaron la invitación del Responsable de Formación Distrital para revisar cuadernillos; solo puede invitarse a quien tiene IM III y el nivel Asesor Personal de Formación.
_Avoid_: Comisión de revisores, panel.

**Invitación a la Comisión Revisora**:
Propuesta del Responsable de Formación Distrital a un dirigente para que integre la Comisión Revisora. Llega como notificación, no por correo; el invitado la acepta o la rechaza dentro del sistema, y vence a los 7 días si no responde. Si al aceptarla ya no tiene IM III y Asesor Personal de Formación vigentes, no pasa a ser miembro y la invitación queda cancelada; puede recibir otra cuando los recupere.
_Avoid_: Invitación (sin calificar), invitación de cuenta.

**Coordinador de Adultos en el Escultismo**:
Rol que coordina la línea Adultos en el Escultismo del distrito; el Responsable de Formación Distrital depende de él.
_Avoid_: Coordinador de Recursos Adultos.

**Responsable de Formación Distrital**:
Rol que dirige la formación de dirigentes del distrito, por debajo del Coordinador de Adultos en el Escultismo: conforma la Comisión Revisora, supervisa el avance y los plazos de todos los cuadernillos y confirma el otorgamiento de niveles.
_Avoid_: Encargado de formación, APF, comisión.

**Revisor**:
Miembro de la Comisión Revisora asignado a un cuadernillo; no es su Asesor Personal de Formación ni hizo ninguno de sus envíos y, de preferencia, es de otro grupo scout y dirige o dirigió la rama del cuadernillo. Revisa los tres envíos del mismo cuadernillo.
_Avoid_: Comisión Revisora (es el conjunto, no la persona), evaluador.

**Asignación de revisor**:
Designación de un miembro de la Comisión Revisora como revisor de un cuadernillo, que el sistema hace con el primer envío. El revisor la acepta o la rechaza; pasa a otro miembro si la rechaza, si es dado de baja o si se convierte en el asesor del cuadernillo. Con el tercer envío aprobado ya no pasa a otro miembro.
_Avoid_: Vínculo de asesoría, invitación a revisar.

**Revisión activa**:
Cuadernillo asignado a un revisor, aunque todavía no haya aceptado, que no tiene el nivel confirmado ni está marcado como no aprobado. Su cantidad mide la carga de cada revisor al elegir al siguiente.
_Avoid_: Envío en revisión (un cuadernillo puede ser una revisión activa sin tener un envío pendiente).

**Envío**:
Entrega de un cuadernillo a revisión que hace el Asesor Personal de Formación en nombre de uno de sus dirigentes en vías de aprobación. Hay tres envíos (primer, segundo y tercer envío); cada uno incluye el cuadernillo en PDF, el ciclo de programa en Excel y anexos opcionales.
_Avoid_: Entrega, remisión, presentación.

**Ciclo de programa**:
Período de la práctica supervisada en el que el dirigente planifica, aplica y evalúa el programa con su rama; se estima en 12 reuniones, una por semana. IM I-II exige un ciclo e IM III, dos. También nombra al archivo Excel que lo documenta en cada envío.
_Avoid_: Ciclo (sin calificar), cronograma.

**Rama confirmada**:
Rama del cuadernillo, que el asesor confirma en el primer envío a partir de la rama actual del dirigente. No cambia aunque el dirigente cambie después de rama.
_Avoid_: Rama actual (es la del dirigente y puede cambiar).

**Fecha clave**:
Fecha estimada de la práctica supervisada: fin de ciclo, segundo envío o tercer envío. Se calcula con el primer envío y solo informa y genera recordatorios; nunca bloquea un envío.
_Avoid_: Fecha límite obligatoria, plazo de revisión.

**Observación**:
Anotación de texto que el revisor hace sobre un archivo de un envío.
_Avoid_: Corrección, comentario.

**Checklist de revisión**:
Lista de verificación que el revisor completa en cada revisión, independiente de los archivos del envío.
_Avoid_: Rúbrica.

**Confirmación de nivel**:
Registro del nivel de formación en el historial de un dirigente que hace el Responsable de Formación Distrital tras aprobarse el tercer envío y entregarse el certificado. Queda unida al envío aprobado y al nivel otorgado que la respalda, aunque este ya estuviera vigente.
_Avoid_: Aprobación automática, dictamen.

**Cuadernillo no aprobado**:
Cierre de un cuadernillo que hace el Responsable de Formación Distrital, con motivo, cuando la práctica supervisada no concluye; libera al revisor y permite iniciar uno nuevo.
_Avoid_: Abandonado, cancelado, vencido.

**Lista de asistencia**:
Registro, por sesión, de qué inscritos asistieron, con quién la anotó y cuándo. Nadie la anota antes de la hora de inicio de la sesión. El Disertante anota solo las sesiones que dicta y hasta que termina la última sesión no cancelada de la programación; la Secretaría Distrital y el Coordinador de Adultos en el Escultismo anotan cualquiera, sin fecha límite. Solo la Secretaría Distrital la corrige.
_Avoid_: Autorregistro de asistencia, asistencia por módulo.

**Módulo aprobado**:
Módulo de formación en el que el dirigente asistió al 100% de las sesiones no canceladas de su programación; con cualquier inasistencia el módulo no se aprueba.
_Avoid_: Asistencia en firme, módulo cursado.

**Módulo presentable**:
Módulo aprobado que un dirigente puede presentar para la aprobación de un nivel: pertenece a la línea del nivel, no tiene más de 2 años al enviar el cuadernillo a revisión y, si es voluntario, no se usó en la aprobación de otro nivel ni va en el último tercer envío de otro cuadernillo activo del dirigente. Los obligatorios pueden presentarse para varios niveles.
_Avoid_: Vigencia del requisito de nivel.

**Cotejo**:
Comparación informativa de los módulos presentados en el tercer envío con el requisito de módulos del nivel. Se guarda con cada versión del envío, no cambia después y nunca lo bloquea.
_Avoid_: Validación, aprobación automática.

**Promoción de Rover**:
Alta como dirigente de una persona que participó como Rover sin cuenta, conservando las inscripciones y asistencias registradas con su Carnet de Identidad. Cada inscripción mantiene la condición (Rover o dirigente) que la persona tenía al inscribirse.
_Avoid_: Conversión de cuenta Rover.

**Propósito de archivo**:
Uso para el que se sube un archivo (código estable en mayúsculas que registra cada historia). Define los tipos permitidos (extensión, Content-Type y firma binaria deben coincidir) y quién puede descargarlo; por defecto, quien lo subió o un rol privilegiado.
_Avoid_: Categoría de archivo.

## Historial de rama

**Dirigente**:
Persona adulta con cuenta que lidera jóvenes en un grupo scout; mantiene su propio historial de rama. En el sistema es cualquier usuario autenticado con una persona asociada.
_Avoid_: Scout leader, jefe (sin calificar).

**Grupo Scout**:
Organización del distrito a la que pertenece un dirigente (por ejemplo La Salle o Tunari). Se identifica por su nombre; solo los activos se ofrecen al registrar el historial.
_Avoid_: Unidad, tropa.

**Rama**:
Franja de edad del programa de jóvenes que lidera un dirigente. Hay cuatro, con código estable: `CUBS` (Lobatos), `SCOUTS` (Exploradores), `VENTURERS` (Pioneros) y `ROVERS` (Rovers).
_Avoid_: Unidad, sección, identificar la rama por su id numérico.

**Cargo**:
Función del dirigente dentro de su rama, tomada del catálogo con una aclaración obligatoria: Responsable de unidad (`UNIT_LEADER`) o Asistente de unidad (`UNIT_ASSISTANT`), ambos para manada, tropa, unidad y clan. Todo cargo exige rama.
_Avoid_: Rol (los roles son permisos del sistema), cargo en texto libre.

**Historial de rama**:
Registros de un dirigente, cada uno con grupo scout, rama, cargo, fecha de inicio y fecha de fin opcional (sin fin = vigente). Ninguna fecha puede ser futura y el fin no es anterior al inicio. Solo el propio dirigente lo registra y corrige; los registros no se eliminan. En el código, cada registro es la entidad `ScoutAffiliation` (tabla `scout_affiliation`).
_Avoid_: Trayectoria.

**Rama actual**:
Rama del único registro principal vigente del historial de un dirigente; puede haber otros vigentes no principales. Los registros cerrados son las ramas que lideró.
_Avoid_: Rama principal (sin vigencia), última rama.

## Especialidades del Programa de Jóvenes

**Catálogo de especialidades**:
Colección pública de especialidades oficiales de la Asociación de Scouts de Bolivia, organizada por **Rama** y **Categoría**.

**Categoría**:
Agrupación temática de especialidades según la clasificación oficial de una **Rama**. Su nombre y las especialidades que incluye pueden variar entre ramas.

**Especialidad**:
Conjunto de conocimientos y habilidades que un beneficiario desarrolla en un área de interés. Pertenece a una sola **Rama** y a una sola **Categoría** de esa rama, aunque exista otra especialidad con el mismo nombre en otra rama.
_Avoid_: Competencia como sinónimo de especialidad en Lobatos y Exploradores.

**Ficha de especialidad**:
Descripción de una **Especialidad** de una **Rama** concreta, con su nombre, **Categoría**, **Insignia de especialidad** y requisitos.

**Palabra clave de especialidad**:
Palabra o expresión cotidiana que relaciona un interés del beneficiario con una **Especialidad**, aunque no figure en su nombre. Por ejemplo, «nudos» para Cabuyería.

**Especialidad relacionada**:
Otra **Especialidad** de la misma **Rama** que comparte una **Categoría** o intereses con la que se está consultando.

**Insignia de especialidad**:
Distintivo que representa una **Especialidad** obtenida por un beneficiario.

**Requisito**:
Condición, actividad o conocimiento que el manual oficial establece para obtener una **Especialidad**.

**Marca personal**:
Indicación del beneficiario de que considera cumplido un **Requisito**. Por sí sola no acredita el cumplimiento del requisito ni la obtención de la **Especialidad**.

**Progreso personal**:
Cantidad de requisitos con **Marca personal** respecto del total vigente de una **Especialidad**. «En progreso» indica que hay algunos marcados y otros pendientes; «Todos marcados» indica que se marcaron todos, sin implicar aprobación oficial.

**Prerrequisito**:
**Requisito** que exige haber obtenido otra **Especialidad**. Por ejemplo, en Lobatos se debe obtener Cabuyería antes de obtener Pionerías.

## Historial formativo

**Historial formativo**:
Niveles de formación vigentes y módulos de un dirigente, cada uno con su origen. Lo consulta el propio dirigente; de otros dirigentes, solo la Secretaría Distrital, el Responsable de Formación Distrital y el Coordinador de Adultos en el Escultismo. Muestra todas las apariciones de un módulo (es historial) y oculta los niveles retirados.
En la interfaz se llama «Mis módulos y niveles» (o «Módulos y niveles» al ver el de otro dirigente) e incluye los módulos como disertante.
_Avoid_: Kárdex, historial de rama; «historial formativo» en textos de la interfaz.

**Nivel otorgado**:
Nivel de formación registrado en el historial de un dirigente, con fecha de obtención, origen, quién lo otorgó y certificado opcional. Solo puede haber uno vigente por persona y nivel; un nivel retirado conserva motivo, quién y cuándo, y deja de contar.
_Avoid_: Nivel aprobado, nivel asignado.

**Módulo previo (registro manual)**:
Módulo aprobado antes del sistema que el Responsable de Formación Distrital registra en el historial de un dirigente con fecha de aprobación y certificado obligatorio. No se repite el mismo módulo con la misma fecha ni el mismo certificado.
_Avoid_: Módulo externo, convalidación.

**Origen**:
Procedencia de un módulo o nivel del historial, con código estable: `SYSTEM` (Sistema: módulo evaluado por asistencia), `MANUAL_REGISTRATION` (Registro manual: módulo previo o nivel asignado a mano) y `LEVEL_CONFIRMATION` (Confirmación de nivel).
_Avoid_: Fuente, tipo de registro.

**Presentable**:
Estado orientativo de un módulo del historial que hoy cumple las condiciones de módulo presentable salvo las que dependen del nivel destino (la línea y si allí es obligatorio). Un voluntario usado en un nivel vigente o reservado en el último tercer envío de un cuadernillo activo no es presentable. Se calcula a la fecha actual en Bolivia; la elegibilidad para un nivel concreto la determina el tercer envío.
_Avoid_: Vigente, válido.
