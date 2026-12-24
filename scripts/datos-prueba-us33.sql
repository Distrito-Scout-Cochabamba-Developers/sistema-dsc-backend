-- Datos de prueba manual de la historia #33 (módulos aprobados e historial formativo).
-- NO es una migración ni un seed de producción. Úsese solo en una base local o efímera.
-- Rango de ids propio: 933000–933999. Contraseña de todas las cuentas: Prueba2026!
-- Las aprobaciones y el registro manual NO se insertan aquí: los produce scripts/datos-prueba-us33.sh
-- por HTTP (listas de asistencia y registro de módulo previo).

\set ON_ERROR_STOP on
BEGIN;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM person WHERE id BETWEEN 933000 AND 933999) THEN
        RAISE EXCEPTION 'Los datos de prueba de la historia #33 ya están cargados en esta base.';
    END IF;
END $$;

INSERT INTO role (code, name)
VALUES ('DISTRICT_SECRETARY', 'Secretaría Distrital'),
       ('DISTRICT_TRAINING_MANAGER', 'Responsable de Formación Distrital'),
       ('ADULT_RESOURCES_COORDINATOR', 'Coordinador de Adultos en el Escultismo')
ON CONFLICT (code) DO NOTHING;

INSERT INTO training_line (code, name)
VALUES ('PJ', 'Programa de Jóvenes'), ('GI', 'Gestión Institucional')
ON CONFLICT (code) DO NOTHING;

INSERT INTO training_level (code, name, training_line_id)
SELECT l.code, l.name, line.id
FROM training_line line
JOIN (VALUES ('PJ_BASIC', 'Nivel Básico PJ', 'PJ'),
             ('GI_BASIC', 'Nivel Básico GI', 'GI')) AS l(code, name, line_code)
  ON line.code = l.line_code
ON CONFLICT (code) DO NOTHING;

INSERT INTO training_module_session_status (code, name)
VALUES ('PLANNED', 'Planificada')
ON CONFLICT (code) DO NOTHING;

INSERT INTO training_module (id, name)
VALUES (933101, 'Introducción al Programa de Jóvenes'),
       (933102, 'Métodos educativos'),
       (933103, 'Gestión de grupos'),
       (933104, 'Ética del dirigente');

INSERT INTO training_module_line (training_module_id, training_line_id)
SELECT m.id, line.id
FROM training_line line
JOIN (VALUES (933101, 'PJ'), (933102, 'PJ'), (933103, 'GI'), (933104, 'GI')) AS m(id, line_code)
  ON line.code = m.line_code;

INSERT INTO training_level_requirement
    (id, training_level_id, requirement_type, total_modules_count, min_mandatory_modules_count, version)
SELECT 933201, id, 'MODULES', 4, 2, gen_random_uuid() FROM training_level WHERE code = 'PJ_BASIC';

INSERT INTO training_level_mandatory_module (training_level_requirement_id, training_module_id)
VALUES (933201, 933101), (933201, 933102);

INSERT INTO person (id, id_card, first_name, first_last_name, second_last_name, person_status_id, is_profile_complete, formation_condition)
SELECT p.id, p.ci, p.first_name, p.last_name, p.second_last_name, s.id, true, p.condition
FROM person_status s,
     (VALUES (933001, '9330011', 'Ana', 'Quispe', 'Rojas', 'LEADER'),
             (933002, '9330022', 'Diego', 'Flores', 'Vargas', 'LEADER'),
             (933003, '9330033', 'Marta', 'Choque', 'Lima', 'LEADER'),
             (933004, '9330044', 'Jorge', 'Mamani', 'Torrez', 'LEADER'),
             (933010, '9330100', 'Sara', 'Vidal', 'Pinto', NULL),
             (933011, '9330111', 'Rita', 'Paz', 'Soria', NULL),
             (933012, '9330122', 'Carlos', 'Rocha', 'Arce', NULL))
         AS p(id, ci, first_name, last_name, second_last_name, condition)
WHERE s.code = 'ACTIVE';

INSERT INTO scout_leader (person_id, is_speaker_eligible)
VALUES (933001, false), (933002, false), (933003, false), (933004, false);

INSERT INTO "user" (id, person_id, username, email, password, user_status_id, is_email_verified)
SELECT u.id, u.person_id, u.username, u.username || '@dsc.example.test',
       '$2a$11$00JZ8LoPVhe4OHF9z7bimO/hOrmPIUNxOuzo.J.WlqTVyvTbhSiSS', s.id, true
FROM user_status s,
     (VALUES (933501, 933001, 'ana.quispe'),
             (933502, 933002, 'diego.flores'),
             (933503, 933003, 'marta.choque'),
             (933510, 933010, 'sara.vidal'),
             (933511, 933011, 'rita.paz'),
             (933512, 933012, 'carlos.rocha')) AS u(id, person_id, username)
WHERE s.code = 'ACTIVE';

INSERT INTO user_role (user_id, role_id, valid_from)
SELECT u.user_id, r.id, DATE '2026-01-01'
FROM role r
JOIN (VALUES (933510, 'DISTRICT_SECRETARY'),
             (933511, 'DISTRICT_TRAINING_MANAGER'),
             (933512, 'ADULT_RESOURCES_COORDINATOR')) AS u(user_id, role_code)
  ON r.code = u.role_code;

-- Nivel otorgado por Registro manual (lo otorgó Rita, Responsable de Formación Distrital).
INSERT INTO scout_leader_training_level
    (id, person_id, training_level_id, origin, granted_on, granted_by_user_id, granted_at)
SELECT 933601, 933001, id, 'MANUAL_REGISTRATION', DATE '2025-08-10', 933511, TIMESTAMPTZ '2025-08-11 12:00:00Z'
FROM training_level WHERE code = 'PJ_BASIC';

-- Programaciones ya finalizadas: no admiten inscripción, así que se insertan aquí; las listas se hacen por HTTP.
-- 933401: Introducción al Programa de Jóvenes, 3 sesiones de noviembre de 2026 (Ana asiste a todas, Diego falta a la 2.ª).
-- 933402: Métodos educativos, 1 sesión de junio de 2024 (Marta asiste: aprobado hace más de 2 años).
-- 933403: Gestión de grupos, 2 sesiones de noviembre de 2026 sin inscritos (ya finalizada).
INSERT INTO training_module_session (id, training_module_id, training_module_session_status_id, is_registration_open)
SELECT s.id, s.module_id, st.id, true
FROM training_module_session_status st,
     (VALUES (933401, 933101), (933402, 933102), (933403, 933103)) AS s(id, module_id)
WHERE st.code = 'PLANNED';

INSERT INTO training_module_schedule (id, training_module_session_id, part_number, session_date, start_time, end_time, modality, status)
SELECT s.*, 'IN_PERSON', 'SCHEDULED' FROM (
VALUES (933411, 933401, 1, DATE '2026-11-14', TIME '09:00', TIME '12:00'),
       (933412, 933401, 2, DATE '2026-11-21', '09:00', '12:00'),
       (933413, 933401, 3, DATE '2026-11-28', '09:00', '12:00'),
       (933421, 933402, 1, DATE '2024-06-15', '09:00', '12:00'),
       (933431, 933403, 1, DATE '2026-11-22', '09:00', '12:00'),
       (933432, 933403, 2, DATE '2026-11-29', '09:00', '12:00')) AS s;

INSERT INTO training_module_instructor (training_module_schedule_id, instructor_type, external_name, external_phone)
SELECT id, 'EXTERNAL', 'Elena Disertante', '70000033'
FROM training_module_schedule WHERE id BETWEEN 933411 AND 933432;

INSERT INTO enrollment_source (code, name)
VALUES ('AUTHENTICATED_USER', 'Usuario autenticado')
ON CONFLICT (code) DO NOTHING;

INSERT INTO training_module_enrollment
    (id, training_module_session_id, person_id, enrollment_source_id, formation_condition, had_account, registered_by_user_id)
SELECT e.id, e.session_id, e.person_id, s.id, 'LEADER', true, e.user_id
FROM enrollment_source s,
     (VALUES (933701, 933401, 933001, 933501),
             (933702, 933401, 933002, 933502),
             (933703, 933402, 933003, 933503)) AS e(id, session_id, person_id, user_id)
WHERE s.code = 'AUTHENTICATED_USER';

COMMIT;
