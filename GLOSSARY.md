# Formación DSC

Vocabulario del esquema de formación de dirigentes.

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
Oferta de un módulo para fechas concretas, a la que las personas pueden inscribirse. Una nueva programación del mismo módulo permite una nueva inscripción; el cupo corresponde a la programación.
_Avoid_: Convocatoria.

**Sesión**:
Encuentro presencial o virtual que forma parte de un módulo de formación programado. Sus fechas, horarios y modalidades pueden diferir; la inscripción comprende todas sus sesiones.

**Disertante**:
Persona que imparte una sesión de formación. Cada sesión tiene un solo disertante; distintas sesiones de una programación pueden tener disertantes diferentes.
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
Joven de la modalidad Rover que se inscribe a una programación. La modalidad "Rover sin cuenta" pertenece a la inscripción, no a la persona: se registra con Carnet de Identidad, nombres, apellidos y celular opcional, sin credenciales, afiliación, rama ni rol, y se rechaza si la persona ya tiene cuenta.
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

**Invitación**:
Correo con un enlace de un solo uso (vence en 24 horas) para que una persona creada por la inscripción asistida elija su contraseña y active su cuenta. Queda PENDING si el envío falla y solo se reintenta manualmente; nunca duplica la inscripción.
_Avoid_: Recuperación de contraseña, invitación a la programación.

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

**Comisión Revisora**:
Conjunto de dirigentes que aceptaron la invitación del Responsable de Formación Distrital para revisar cuadernillos; solo puede invitarse a quien tiene IM III y el nivel Asesor Personal de Formación.
_Avoid_: Comisión de revisores, panel.

**Coordinador de Adultos en el Escultismo**:
Rol que coordina la línea Adultos en el Escultismo del distrito; el Responsable de Formación Distrital depende de él.
_Avoid_: Coordinador de Recursos Adultos.

**Responsable de Formación Distrital**:
Rol que dirige la formación de dirigentes del distrito, por debajo del Coordinador de Adultos en el Escultismo: conforma la Comisión Revisora, supervisa el avance y los plazos de todos los cuadernillos y confirma el otorgamiento de niveles.
_Avoid_: Encargado de formación, APF, comisión.

**Revisor**:
Miembro de la Comisión Revisora asignado a un cuadernillo; no es su Asesor Personal de Formación y, de preferencia, es de otro grupo scout y dirige o dirigió la rama del cuadernillo. Revisa los tres envíos del mismo cuadernillo.
_Avoid_: Comisión Revisora (es el conjunto, no la persona), evaluador.

**Envío**:
Entrega de un cuadernillo a revisión que hace el Asesor Personal de Formación en nombre de uno de sus dirigentes en vías de aprobación. Hay tres envíos (primer, segundo y tercer envío); cada uno incluye el cuadernillo en PDF, el ciclo de programa en Excel y anexos opcionales.
_Avoid_: Entrega, remisión, presentación.

**Observación**:
Anotación de texto que el revisor hace sobre un archivo de un envío.
_Avoid_: Corrección, comentario.

**Checklist de revisión**:
Lista de verificación que el revisor completa en cada revisión, independiente de los archivos del envío.
_Avoid_: Rúbrica.

**Confirmación de nivel**:
Registro del nivel de formación en el historial de un dirigente que hace el Responsable de Formación Distrital tras aprobarse el tercer envío y entregarse el certificado.
_Avoid_: Aprobación automática, dictamen.

**Cuadernillo no aprobado**:
Cierre de un cuadernillo que hace el Responsable de Formación Distrital, con motivo, cuando la práctica supervisada no concluye; libera al revisor y permite iniciar uno nuevo.
_Avoid_: Abandonado, cancelado, vencido.

**Lista de asistencia**:
Registro, por sesión, de qué inscritos asistieron, con quién la anotó y cuándo. La anota el Disertante, la Secretaría Distrital o el Coordinador de Adultos en el Escultismo; solo la Secretaría Distrital la corrige.
_Avoid_: Autorregistro de asistencia, asistencia por módulo.

**Módulo aprobado**:
Módulo de formación en el que el dirigente asistió al 100% de las sesiones no canceladas de su programación; con cualquier inasistencia el módulo no se aprueba.
_Avoid_: Asistencia en firme, módulo cursado.

**Módulo presentable**:
Módulo aprobado que un dirigente puede presentar para la aprobación de un nivel: pertenece a la línea del nivel, no tiene más de 2 años al enviar el cuadernillo a revisión y, si es voluntario, no se usó en la aprobación de otro nivel. Los obligatorios pueden presentarse para varios niveles.
_Avoid_: Vigencia del requisito de nivel.

**Promoción de Rover**:
Alta como dirigente de una persona que participó como Rover sin cuenta, conservando las inscripciones y asistencias registradas con su Carnet de Identidad.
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

## Historial formativo

**Historial formativo**:
Niveles de formación vigentes y módulos de un dirigente, cada uno con su origen. Lo consulta el propio dirigente; de otros dirigentes, solo la Secretaría Distrital, el Responsable de Formación Distrital y el Coordinador de Adultos en el Escultismo. Muestra todas las apariciones de un módulo (es historial) y oculta los niveles retirados.
_Avoid_: Kárdex, historial de rama.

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
Estado de un módulo del historial que hoy cumple las condiciones de módulo presentable salvo la de línea, que depende del nivel destino. Se calcula a la fecha actual en Bolivia.
_Avoid_: Vigente, válido.
