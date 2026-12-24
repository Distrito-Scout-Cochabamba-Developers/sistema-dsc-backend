using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CorrectTrainingModel : Migration
    {
        /// <summary>
        /// Lo que contradice las reglas no se corrige inventando revisores, cotejos o confirmaciones: se detiene.
        /// </summary>
        private const string RejectInconsistentData = """
            DO $$
            DECLARE
                problems text;
            BEGIN
                SELECT string_agg(problem || ': ' || total, '; ')
                INTO problems
                FROM (
                    SELECT 'primer envío aprobado' AS problem, count(*) AS total
                    FROM submission WHERE number = 1 AND status = 'APPROVED'
                    UNION ALL
                    SELECT 'envío terminado sin revisión', count(*)
                    FROM submission s
                    WHERE s.status IN ('APPROVED', 'OBSERVED')
                      AND NOT EXISTS (SELECT 1 FROM submission_review r WHERE r.submission_id = s.id)
                    UNION ALL
                    SELECT 'envío observado sin observaciones', count(*)
                    FROM submission s
                    WHERE s.status = 'OBSERVED'
                      AND NOT EXISTS (
                          SELECT 1 FROM submission_review r
                          JOIN file_observation o ON o.review_id = r.id
                          WHERE r.submission_id = s.id)
                    UNION ALL
                    SELECT 'tercer envío sin cotejo o cotejo en otro envío', count(*)
                    FROM submission s
                    WHERE (s.number = 3) <> EXISTS (
                        SELECT 1 FROM submission_module_check c WHERE c.submission_id = s.id)
                    UNION ALL
                    SELECT 'cuadernillo con nivel confirmado sin tercer envío aprobado o nivel otorgado', count(*)
                    FROM booklet b
                    WHERE b.status = 'LEVEL_CONFIRMED'
                      AND NOT EXISTS (
                          SELECT 1 FROM submission s
                          JOIN scout_leader_training_level l
                            ON l.person_id = b.leader_person_id
                           AND l.training_level_id = b.training_level_id
                           AND l.granted_at <= b.closed_at
                           AND (l.withdrawn_at IS NULL OR l.withdrawn_at > b.closed_at)
                          WHERE s.booklet_id = b.id AND s.number = 3 AND s.status = 'APPROVED')
                    UNION ALL
                    SELECT 'voluntario usado sin envío que lo presente', count(*)
                    FROM voluntary_module_use u
                    JOIN scout_leader_training_level l ON l.id = u.granted_level_id
                    WHERE NOT EXISTS (
                        SELECT 1 FROM booklet b
                        JOIN submission s ON s.booklet_id = b.id AND s.number = 3 AND s.status = 'APPROVED'
                        JOIN presented_module m ON m.submission_id = s.id AND NOT m.is_mandatory
                        WHERE b.status = 'LEVEL_CONFIRMED'
                          AND b.leader_person_id = u.person_id
                          AND b.leader_person_id = l.person_id
                          AND b.training_level_id = l.training_level_id
                          AND m.training_module_id = u.training_module_id)
                ) checks
                WHERE total > 0;
                IF problems IS NOT NULL THEN
                    RAISE EXCEPTION 'CorrectTrainingModel: hay datos que incumplen las reglas (%). Regenera los datos de prueba o corrígelos con evidencia antes de migrar.', problems;
                END IF;
            END $$;
            """;

        private const string Backfill = """
            UPDATE training_module_schedule
            SET status = 'SCHEDULED',
                modality = CASE
                    WHEN facility_id IS NULL AND custom_location ~* '^\s*https?://' THEN 'VIRTUAL'
                    ELSE 'IN_PERSON'
                END;

            -- El disertante asignado a toda la programación pasa a cada sesión que no tenía el suyo.
            INSERT INTO training_module_instructor (
                training_module_session_id, training_module_schedule_id, instructor_type, person_id, user_id,
                external_name, external_phone, external_institution, invited_at, is_confirmed, confirmed_at)
            SELECT DISTINCT ON (s.id)
                s.training_module_session_id, s.id, i.instructor_type, i.person_id, i.user_id,
                i.external_name, i.external_phone, i.external_institution, i.invited_at, i.is_confirmed, i.confirmed_at
            FROM training_module_schedule s
            JOIN training_module_instructor i
              ON i.training_module_session_id = s.training_module_session_id
             AND i.training_module_schedule_id IS NULL
            WHERE NOT EXISTS (
                SELECT 1 FROM training_module_instructor own WHERE own.training_module_schedule_id = s.id)
            ORDER BY s.id, i.id;

            DELETE FROM training_module_instructor WHERE training_module_schedule_id IS NULL;

            UPDATE training_module_enrollment
            SET formation_condition = 'ROVER'
            WHERE rover_without_account AND formation_condition IS NULL;

            -- La cuenta actual no prueba nada del pasado: cuenta la que ya existía al inscribirse.
            UPDATE training_module_enrollment e
            SET had_account = rover_without_account IS NOT TRUE AND (
                EXISTS (
                    SELECT 1 FROM enrollment_source s
                    WHERE s.id = e.enrollment_source_id AND s.code = 'AUTHENTICATED_USER')
                OR EXISTS (
                    SELECT 1 FROM "user" u
                    WHERE u.person_id = e.person_id AND u.created_at < e.created_at));

            DELETE FROM enrollment_source s
            WHERE s.code = 'QR_CODE'
              AND NOT EXISTS (
                  SELECT 1 FROM training_module_enrollment e WHERE e.enrollment_source_id = s.id);

            UPDATE attendance_list l
            SET training_module_session_id = s.training_module_session_id
            FROM training_module_schedule s
            WHERE s.id = l.training_module_schedule_id;

            UPDATE attendance_list_entry e
            SET training_module_session_id = l.training_module_session_id
            FROM attendance_list l
            WHERE l.id = e.attendance_list_id;

            UPDATE file_observation o
            SET submission_id = r.submission_id
            FROM submission_review r
            WHERE r.id = o.review_id;
            """;

        /// <summary>El nivel que respalda cada cierre es el que estaba vigente en ese momento.</summary>
        private const string BackfillConfirmations = """
            INSERT INTO level_confirmation (submission_id, booklet_id, person_id, training_level_id, granted_level_id)
            SELECT s.id, b.id, b.leader_person_id, b.training_level_id, l.id
            FROM booklet b
            JOIN submission s ON s.booklet_id = b.id AND s.number = 3 AND s.status = 'APPROVED'
            JOIN scout_leader_training_level l
              ON l.person_id = b.leader_person_id
             AND l.training_level_id = b.training_level_id
             AND l.granted_at <= b.closed_at
             AND (l.withdrawn_at IS NULL OR l.withdrawn_at > b.closed_at)
            WHERE b.status = 'LEVEL_CONFIRMED';

            INSERT INTO voluntary_module_use (submission_id, training_module_id)
            SELECT m.submission_id, m.training_module_id
            FROM presented_module m
            JOIN level_confirmation c ON c.submission_id = m.submission_id
            WHERE NOT m.is_mandatory;
            """;

        /// <summary>
        /// Reglas entre tablas que un CHECK no puede expresar. Se comprueban al confirmar la transacción, cuando ya
        /// están el envío, su revisión y su cotejo.
        /// </summary>
        private const string CreateIntegrityTriggers = """
            CREATE FUNCTION check_submission_integrity() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE
                target_ids bigint[];
                target_id bigint;
                current_submission submission%ROWTYPE;
            BEGIN
                IF TG_TABLE_NAME = 'submission' THEN
                    target_ids := ARRAY[NEW.id];
                ELSIF TG_OP = 'INSERT' THEN
                    target_ids := ARRAY[NEW.submission_id];
                ELSIF TG_OP = 'DELETE' THEN
                    target_ids := ARRAY[OLD.submission_id];
                ELSE
                    target_ids := ARRAY[OLD.submission_id, NEW.submission_id];
                END IF;

                FOREACH target_id IN ARRAY target_ids LOOP
                    SELECT * INTO current_submission FROM submission WHERE id = target_id;
                    CONTINUE WHEN NOT FOUND;

                    IF current_submission.status IN ('APPROVED', 'OBSERVED') AND NOT EXISTS (
                        SELECT 1 FROM submission_review WHERE submission_id = target_id)
                    THEN
                        RAISE EXCEPTION 'El envío % terminó sin revisión registrada.', target_id
                            USING ERRCODE = 'check_violation', CONSTRAINT = 'ck_submission_reviewed';
                    END IF;
                    IF current_submission.status = 'OBSERVED' AND NOT EXISTS (
                        SELECT 1 FROM file_observation WHERE submission_id = target_id)
                    THEN
                        RAISE EXCEPTION 'El envío observado % no tiene observaciones.', target_id
                            USING ERRCODE = 'check_violation', CONSTRAINT = 'ck_submission_observed';
                    END IF;
                    IF (current_submission.number = 3) <> EXISTS (
                        SELECT 1 FROM submission_module_check WHERE submission_id = target_id)
                    THEN
                        RAISE EXCEPTION 'El cotejo de módulos es obligatorio en el tercer envío y solo en él (envío %).', target_id
                            USING ERRCODE = 'check_violation', CONSTRAINT = 'ck_submission_module_check';
                    END IF;
                END LOOP;
                RETURN NULL;
            END $$;

            CREATE CONSTRAINT TRIGGER tr_submission_integrity
                AFTER INSERT OR UPDATE ON submission
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION check_submission_integrity();
            CREATE CONSTRAINT TRIGGER tr_submission_review_integrity
                AFTER UPDATE OR DELETE ON submission_review
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION check_submission_integrity();
            CREATE CONSTRAINT TRIGGER tr_file_observation_integrity
                AFTER UPDATE OR DELETE ON file_observation
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION check_submission_integrity();
            CREATE CONSTRAINT TRIGGER tr_submission_module_check_integrity
                AFTER INSERT OR UPDATE OR DELETE ON submission_module_check
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION check_submission_integrity();
            """;

        private const string DropIntegrityTriggers = """
            DROP TRIGGER tr_submission_integrity ON submission;
            DROP TRIGGER tr_submission_review_integrity ON submission_review;
            DROP TRIGGER tr_file_observation_integrity ON file_observation;
            DROP TRIGGER tr_submission_module_check_integrity ON submission_module_check;
            DROP FUNCTION check_submission_integrity();
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RejectInconsistentData);

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_list_training_module_schedule_training_module_sc~",
                table: "attendance_list"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_list_entry_attendance_list_attendance_list_id",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_list_entry_training_module_enrollment_training_m~",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_file_observation_submission_file_submission_file_id",
                table: "file_observation"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_file_observation_submission_review_review_id",
                table: "file_observation"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_training_module_instructor_training_module_session_training~",
                table: "training_module_instructor"
            );

            migrationBuilder.DropTable(name: "ModuleAttendances");

            migrationBuilder.DropIndex(
                name: "IX_training_module_session_qr_token",
                table: "training_module_session"
            );

            migrationBuilder.DropIndex(
                name: "IX_training_module_instructor_training_module_schedule_id",
                table: "training_module_instructor"
            );

            migrationBuilder.DropIndex(
                name: "IX_training_module_instructor_training_module_session_id_perso~",
                table: "training_module_instructor"
            );

            migrationBuilder.DropIndex(
                name: "IX_file_observation_review_id",
                table: "file_observation"
            );

            migrationBuilder.DropColumn(name: "qr_token", table: "training_module_session");

            migrationBuilder.AddColumn<string>(
                name: "cancellation_reason",
                table: "training_module_schedule",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "cancelled_at",
                table: "training_module_schedule",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "cancelled_by_user_id",
                table: "training_module_schedule",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "modality",
                table: "training_module_schedule",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "training_module_schedule",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.AddColumn<bool>(
                name: "had_account",
                table: "training_module_enrollment",
                type: "boolean",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "submission_id",
                table: "file_observation",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "training_module_session_id",
                table: "attendance_list",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "training_module_session_id",
                table: "attendance_list_entry",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.Sql(Backfill);

            migrationBuilder.DropColumn(
                name: "attendance_registered_at",
                table: "training_module_enrollment"
            );

            migrationBuilder.DropColumn(name: "attended", table: "training_module_enrollment");

            migrationBuilder.DropColumn(
                name: "rover_without_account",
                table: "training_module_enrollment"
            );

            migrationBuilder.DropColumn(
                name: "training_module_session_id",
                table: "training_module_instructor"
            );

            migrationBuilder.AlterColumn<long>(
                name: "training_module_schedule_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<string>(
                name: "modality",
                table: "training_module_schedule",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true
            );

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "training_module_schedule",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true
            );

            migrationBuilder.AlterColumn<bool>(
                name: "had_account",
                table: "training_module_enrollment",
                type: "boolean",
                nullable: false,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<long>(
                name: "submission_id",
                table: "file_observation",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<long>(
                name: "training_module_session_id",
                table: "attendance_list",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<long>(
                name: "training_module_session_id",
                table: "attendance_list_entry",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_training_module_schedule_id_training_module_session_id",
                table: "training_module_schedule",
                columns: new[] { "id", "training_module_session_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_training_module_enrollment_id_training_module_session_id",
                table: "training_module_enrollment",
                columns: new[] { "id", "training_module_session_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_submission_review_id_submission_id",
                table: "submission_review",
                columns: new[] { "id", "submission_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_submission_file_id_submission_id",
                table: "submission_file",
                columns: new[] { "id", "submission_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_submission_id_booklet_id",
                table: "submission",
                columns: new[] { "id", "booklet_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_scout_leader_training_level_id_person_id_training_level_id",
                table: "scout_leader_training_level",
                columns: new[] { "id", "person_id", "training_level_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_booklet_id_leader_person_id_training_level_id",
                table: "booklet",
                columns: new[] { "id", "leader_person_id", "training_level_id" }
            );

            migrationBuilder.AddUniqueConstraint(
                name: "AK_attendance_list_id_training_module_session_id",
                table: "attendance_list",
                columns: new[] { "id", "training_module_session_id" }
            );

            migrationBuilder.CreateTable(
                name: "level_confirmation",
                columns: table => new
                {
                    submission_id = table.Column<long>(type: "bigint", nullable: false),
                    booklet_id = table.Column<long>(type: "bigint", nullable: false),
                    person_id = table.Column<long>(type: "bigint", nullable: false),
                    training_level_id = table.Column<short>(type: "smallint", nullable: false),
                    granted_level_id = table.Column<long>(type: "bigint", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_level_confirmation", x => x.submission_id);
                    table.ForeignKey(
                        name: "FK_level_confirmation_booklet_booklet_id_person_id_training_le~",
                        columns: x => new
                        {
                            x.booklet_id,
                            x.person_id,
                            x.training_level_id,
                        },
                        principalTable: "booklet",
                        principalColumns: new[] { "id", "leader_person_id", "training_level_id" },
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_level_confirmation_scout_leader_training_level_granted_leve~",
                        columns: x => new
                        {
                            x.granted_level_id,
                            x.person_id,
                            x.training_level_id,
                        },
                        principalTable: "scout_leader_training_level",
                        principalColumns: new[] { "id", "person_id", "training_level_id" },
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_level_confirmation_submission_submission_id_booklet_id",
                        columns: x => new { x.submission_id, x.booklet_id },
                        principalTable: "submission",
                        principalColumns: new[] { "id", "booklet_id" },
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.DropTable(name: "voluntary_module_use");

            migrationBuilder.CreateTable(
                name: "voluntary_module_use",
                columns: table => new
                {
                    submission_id = table.Column<long>(type: "bigint", nullable: false),
                    training_module_id = table.Column<long>(type: "bigint", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey(
                        "PK_voluntary_module_use",
                        x => new { x.submission_id, x.training_module_id }
                    );
                    table.ForeignKey(
                        name: "FK_voluntary_module_use_level_confirmation_submission_id",
                        column: x => x.submission_id,
                        principalTable: "level_confirmation",
                        principalColumn: "submission_id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_voluntary_module_use_presented_module_submission_id_trainin~",
                        columns: x => new { x.submission_id, x.training_module_id },
                        principalTable: "presented_module",
                        principalColumns: new[] { "submission_id", "training_module_id" },
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_training_module_schedule_cancelled_by_user_id",
                table: "training_module_schedule",
                column: "cancelled_by_user_id"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_training_module_schedule_modality",
                table: "training_module_schedule",
                sql: "modality IN ('IN_PERSON','VIRTUAL')"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_training_module_schedule_status",
                table: "training_module_schedule",
                sql: "(status = 'SCHEDULED' AND num_nonnulls(cancelled_at, cancelled_by_user_id, cancellation_reason) = 0) OR (status = 'CANCELLED' AND num_nulls(cancelled_at, cancelled_by_user_id) = 0)"
            );

            migrationBuilder.CreateIndex(
                name: "IX_training_module_instructor_training_module_schedule_id",
                table: "training_module_instructor",
                column: "training_module_schedule_id",
                unique: true
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_training_module_enrollment_formation_condition",
                table: "training_module_enrollment",
                sql: "formation_condition IN ('ROVER','LEADER')"
            );

            migrationBuilder.CreateIndex(
                name: "ux_submission_booklet_under_review",
                table: "submission",
                column: "booklet_id",
                unique: true,
                filter: "status = 'UNDER_REVIEW'"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_submission_first_not_approved",
                table: "submission",
                sql: "number <> 1 OR status <> 'APPROVED'"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_person_formation_condition",
                table: "person",
                sql: "formation_condition IN ('ROVER','LEADER')"
            );

            migrationBuilder.CreateIndex(
                name: "IX_file_observation_review_id_submission_id",
                table: "file_observation",
                columns: new[] { "review_id", "submission_id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_file_observation_submission_file_id_submission_id",
                table: "file_observation",
                columns: new[] { "submission_file_id", "submission_id" },
                unique: true
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_booklet_closure",
                table: "booklet",
                sql: "CASE status WHEN 'LEVEL_CONFIRMED' THEN num_nulls(closed_at, closed_by_person_id) = 0 WHEN 'NOT_APPROVED' THEN num_nulls(closed_at, closed_by_person_id) = 0 AND btrim(coalesce(closure_reason, '')) <> '' ELSE num_nonnulls(closed_at, closed_by_person_id, closure_reason) = 0 END"
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_list_entry_attendance_list_id_training_module_se~",
                table: "attendance_list_entry",
                columns: new[] { "attendance_list_id", "training_module_session_id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_list_entry_training_module_enrollment_id_trainin~",
                table: "attendance_list_entry",
                columns: new[] { "training_module_enrollment_id", "training_module_session_id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_list_training_module_schedule_id_training_module~",
                table: "attendance_list",
                columns: new[] { "training_module_schedule_id", "training_module_session_id" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_level_confirmation_booklet_id",
                table: "level_confirmation",
                column: "booklet_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_level_confirmation_booklet_id_person_id_training_level_id",
                table: "level_confirmation",
                columns: new[] { "booklet_id", "person_id", "training_level_id" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_level_confirmation_granted_level_id_person_id_training_leve~",
                table: "level_confirmation",
                columns: new[] { "granted_level_id", "person_id", "training_level_id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_level_confirmation_person_id",
                table: "level_confirmation",
                column: "person_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_level_confirmation_submission_id_booklet_id",
                table: "level_confirmation",
                columns: new[] { "submission_id", "booklet_id" },
                unique: true
            );

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_list_training_module_schedule_training_module_sc~",
                table: "attendance_list",
                columns: new[] { "training_module_schedule_id", "training_module_session_id" },
                principalTable: "training_module_schedule",
                principalColumns: new[] { "id", "training_module_session_id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_list_entry_attendance_list_attendance_list_id_tr~",
                table: "attendance_list_entry",
                columns: new[] { "attendance_list_id", "training_module_session_id" },
                principalTable: "attendance_list",
                principalColumns: new[] { "id", "training_module_session_id" },
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_list_entry_training_module_enrollment_training_m~",
                table: "attendance_list_entry",
                columns: new[] { "training_module_enrollment_id", "training_module_session_id" },
                principalTable: "training_module_enrollment",
                principalColumns: new[] { "id", "training_module_session_id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_file_observation_submission_file_submission_file_id_submiss~",
                table: "file_observation",
                columns: new[] { "submission_file_id", "submission_id" },
                principalTable: "submission_file",
                principalColumns: new[] { "id", "submission_id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_file_observation_submission_review_review_id_submission_id",
                table: "file_observation",
                columns: new[] { "review_id", "submission_id" },
                principalTable: "submission_review",
                principalColumns: new[] { "id", "submission_id" },
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_training_module_schedule_user_cancelled_by_user_id",
                table: "training_module_schedule",
                column: "cancelled_by_user_id",
                principalTable: "user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.Sql(BackfillConfirmations);

            migrationBuilder.Sql(CreateIntegrityTriggers);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DropIntegrityTriggers);

            migrationBuilder.RenameTable(
                name: "voluntary_module_use",
                newName: "voluntary_module_use_new"
            );

            migrationBuilder.Sql(
                "ALTER TABLE voluntary_module_use_new RENAME CONSTRAINT \"PK_voluntary_module_use\" TO \"PK_voluntary_module_use_new\";"
            );

            migrationBuilder.CreateTable(
                name: "voluntary_module_use",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    person_id = table.Column<long>(type: "bigint", nullable: false),
                    training_module_id = table.Column<long>(type: "bigint", nullable: false),
                    granted_level_id = table.Column<long>(type: "bigint", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_voluntary_module_use", x => x.id);
                    table.ForeignKey(
                        name: "FK_voluntary_module_use_scout_leader_person_id",
                        column: x => x.person_id,
                        principalTable: "scout_leader",
                        principalColumn: "person_id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_voluntary_module_use_scout_leader_training_level_granted_le~",
                        column: x => x.granted_level_id,
                        principalTable: "scout_leader_training_level",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_voluntary_module_use_training_module_training_module_id",
                        column: x => x.training_module_id,
                        principalTable: "training_module",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.Sql(
                """
                INSERT INTO voluntary_module_use (person_id, training_module_id, granted_level_id)
                SELECT DISTINCT c.person_id, u.training_module_id, c.granted_level_id
                FROM voluntary_module_use_new u
                JOIN level_confirmation c ON c.submission_id = u.submission_id;
                """
            );

            migrationBuilder.DropTable(name: "voluntary_module_use_new");

            migrationBuilder.DropTable(name: "level_confirmation");

            migrationBuilder.CreateIndex(
                name: "IX_voluntary_module_use_granted_level_id_training_module_id",
                table: "voluntary_module_use",
                columns: new[] { "granted_level_id", "training_module_id" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_voluntary_module_use_person_id",
                table: "voluntary_module_use",
                column: "person_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_voluntary_module_use_training_module_id",
                table: "voluntary_module_use",
                column: "training_module_id"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_list_training_module_schedule_training_module_sc~",
                table: "attendance_list"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_list_entry_attendance_list_attendance_list_id_tr~",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_list_entry_training_module_enrollment_training_m~",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_file_observation_submission_file_submission_file_id_submiss~",
                table: "file_observation"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_file_observation_submission_review_review_id_submission_id",
                table: "file_observation"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_training_module_schedule_user_cancelled_by_user_id",
                table: "training_module_schedule"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_training_module_schedule_id_training_module_session_id",
                table: "training_module_schedule"
            );

            migrationBuilder.DropIndex(
                name: "IX_training_module_schedule_cancelled_by_user_id",
                table: "training_module_schedule"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_training_module_schedule_modality",
                table: "training_module_schedule"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_training_module_schedule_status",
                table: "training_module_schedule"
            );

            migrationBuilder.DropIndex(
                name: "IX_training_module_instructor_training_module_schedule_id",
                table: "training_module_instructor"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_training_module_enrollment_id_training_module_session_id",
                table: "training_module_enrollment"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_training_module_enrollment_formation_condition",
                table: "training_module_enrollment"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_submission_review_id_submission_id",
                table: "submission_review"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_submission_file_id_submission_id",
                table: "submission_file"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_submission_id_booklet_id",
                table: "submission"
            );

            migrationBuilder.DropIndex(
                name: "ux_submission_booklet_under_review",
                table: "submission"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_submission_first_not_approved",
                table: "submission"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_scout_leader_training_level_id_person_id_training_level_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_person_formation_condition",
                table: "person"
            );

            migrationBuilder.DropIndex(
                name: "IX_file_observation_review_id_submission_id",
                table: "file_observation"
            );

            migrationBuilder.DropIndex(
                name: "IX_file_observation_submission_file_id_submission_id",
                table: "file_observation"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_booklet_id_leader_person_id_training_level_id",
                table: "booklet"
            );

            migrationBuilder.DropCheckConstraint(name: "ck_booklet_closure", table: "booklet");

            migrationBuilder.DropIndex(
                name: "IX_attendance_list_entry_attendance_list_id_training_module_se~",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropIndex(
                name: "IX_attendance_list_entry_training_module_enrollment_id_trainin~",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropUniqueConstraint(
                name: "AK_attendance_list_id_training_module_session_id",
                table: "attendance_list"
            );

            migrationBuilder.DropIndex(
                name: "IX_attendance_list_training_module_schedule_id_training_module~",
                table: "attendance_list"
            );

            migrationBuilder.DropColumn(
                name: "cancellation_reason",
                table: "training_module_schedule"
            );

            migrationBuilder.DropColumn(name: "cancelled_at", table: "training_module_schedule");

            migrationBuilder.DropColumn(
                name: "cancelled_by_user_id",
                table: "training_module_schedule"
            );

            migrationBuilder.DropColumn(name: "modality", table: "training_module_schedule");

            migrationBuilder.DropColumn(name: "status", table: "training_module_schedule");

            migrationBuilder.DropColumn(name: "submission_id", table: "file_observation");

            migrationBuilder.DropColumn(
                name: "training_module_session_id",
                table: "attendance_list_entry"
            );

            migrationBuilder.DropColumn(
                name: "training_module_session_id",
                table: "attendance_list"
            );

            migrationBuilder.AddColumn<Guid>(
                name: "qr_token",
                table: "training_module_session",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()"
            );

            migrationBuilder.AlterColumn<long>(
                name: "training_module_schedule_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint"
            );

            migrationBuilder.AddColumn<long>(
                name: "training_module_session_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.Sql(
                "UPDATE training_module_instructor i SET training_module_session_id = s.training_module_session_id FROM training_module_schedule s WHERE s.id = i.training_module_schedule_id;"
            );

            migrationBuilder.AlterColumn<long>(
                name: "training_module_session_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "attendance_registered_at",
                table: "training_module_enrollment",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<bool>(
                name: "attended",
                table: "training_module_enrollment",
                type: "boolean",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.AddColumn<bool>(
                name: "rover_without_account",
                table: "training_module_enrollment",
                type: "boolean",
                nullable: true
            );

            migrationBuilder.Sql(
                "UPDATE training_module_enrollment SET rover_without_account = true WHERE formation_condition = 'ROVER' AND NOT had_account;"
            );

            migrationBuilder.DropColumn(name: "had_account", table: "training_module_enrollment");

            migrationBuilder.CreateTable(
                name: "ModuleAttendances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScoutLeaderId = table.Column<long>(type: "bigint", nullable: false),
                    TrainingModuleId = table.Column<long>(type: "bigint", nullable: false),
                    RegisteredAt = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModuleAttendances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModuleAttendances_person_ScoutLeaderId",
                        column: x => x.ScoutLeaderId,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_ModuleAttendances_training_module_TrainingModuleId",
                        column: x => x.TrainingModuleId,
                        principalTable: "training_module",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_training_module_session_qr_token",
                table: "training_module_session",
                column: "qr_token",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_training_module_instructor_training_module_schedule_id",
                table: "training_module_instructor",
                column: "training_module_schedule_id",
                unique: true,
                filter: "training_module_schedule_id IS NOT NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_training_module_instructor_training_module_session_id_perso~",
                table: "training_module_instructor",
                columns: new[] { "training_module_session_id", "person_id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_file_observation_review_id",
                table: "file_observation",
                column: "review_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ModuleAttendances_ScoutLeaderId",
                table: "ModuleAttendances",
                column: "ScoutLeaderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ModuleAttendances_TrainingModuleId_ScoutLeaderId",
                table: "ModuleAttendances",
                columns: new[] { "TrainingModuleId", "ScoutLeaderId" },
                unique: true
            );

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_list_training_module_schedule_training_module_sc~",
                table: "attendance_list",
                column: "training_module_schedule_id",
                principalTable: "training_module_schedule",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_list_entry_attendance_list_attendance_list_id",
                table: "attendance_list_entry",
                column: "attendance_list_id",
                principalTable: "attendance_list",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_list_entry_training_module_enrollment_training_m~",
                table: "attendance_list_entry",
                column: "training_module_enrollment_id",
                principalTable: "training_module_enrollment",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_file_observation_submission_file_submission_file_id",
                table: "file_observation",
                column: "submission_file_id",
                principalTable: "submission_file",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_file_observation_submission_review_review_id",
                table: "file_observation",
                column: "review_id",
                principalTable: "submission_review",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_training_module_instructor_training_module_session_training~",
                table: "training_module_instructor",
                column: "training_module_session_id",
                principalTable: "training_module_session",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }
    }
}
