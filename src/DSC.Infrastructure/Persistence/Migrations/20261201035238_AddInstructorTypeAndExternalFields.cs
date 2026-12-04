using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInstructorTypeAndExternalFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_training_module_instructor_training_module_session_id_perso~",
                table: "training_module_instructor"
            );

            migrationBuilder.AlterColumn<long>(
                name: "person_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint"
            );

            migrationBuilder.AddColumn<string>(
                name: "external_institution",
                table: "training_module_instructor",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "external_name",
                table: "training_module_instructor",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "external_phone",
                table: "training_module_instructor",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "instructor_type",
                table: "training_module_instructor",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "INTERNAL"
            );

            migrationBuilder.AddColumn<long>(
                name: "training_module_schedule_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "user_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.Sql(
                """
                UPDATE training_module_instructor AS instructor
                SET user_id = account.id
                FROM "user" AS account
                WHERE instructor.user_id IS NULL
                  AND instructor.person_id IS NOT NULL
                  AND account.person_id = instructor.person_id;
                """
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
                name: "IX_training_module_instructor_user_id",
                table: "training_module_instructor",
                column: "user_id"
            );

            migrationBuilder.AddCheckConstraint(
                name: "CK_training_module_instructor_fields",
                table: "training_module_instructor",
                sql: "(instructor_type = 'INTERNAL' AND person_id IS NOT NULL AND external_name IS NULL AND external_phone IS NULL AND external_institution IS NULL) OR (instructor_type = 'EXTERNAL' AND person_id IS NULL AND user_id IS NULL AND external_name IS NOT NULL AND length(btrim(external_name)) > 0 AND external_phone IS NOT NULL AND length(btrim(external_phone)) > 0)"
            );

            migrationBuilder.AddCheckConstraint(
                name: "CK_training_module_instructor_type",
                table: "training_module_instructor",
                sql: "instructor_type IN ('INTERNAL', 'EXTERNAL')"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_training_module_instructor_training_module_schedule_trainin~",
                table: "training_module_instructor",
                column: "training_module_schedule_id",
                principalTable: "training_module_schedule",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_training_module_instructor_user_user_id",
                table: "training_module_instructor",
                column: "user_id",
                principalTable: "user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_training_module_instructor_training_module_schedule_trainin~",
                table: "training_module_instructor"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_training_module_instructor_user_user_id",
                table: "training_module_instructor"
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
                name: "IX_training_module_instructor_user_id",
                table: "training_module_instructor"
            );

            migrationBuilder.DropCheckConstraint(
                name: "CK_training_module_instructor_fields",
                table: "training_module_instructor"
            );

            migrationBuilder.DropCheckConstraint(
                name: "CK_training_module_instructor_type",
                table: "training_module_instructor"
            );

            migrationBuilder.DropColumn(
                name: "external_institution",
                table: "training_module_instructor"
            );

            migrationBuilder.DropColumn(name: "external_name", table: "training_module_instructor");

            migrationBuilder.DropColumn(
                name: "external_phone",
                table: "training_module_instructor"
            );

            migrationBuilder.DropColumn(
                name: "instructor_type",
                table: "training_module_instructor"
            );

            migrationBuilder.DropColumn(
                name: "training_module_schedule_id",
                table: "training_module_instructor"
            );

            migrationBuilder.DropColumn(name: "user_id", table: "training_module_instructor");

            migrationBuilder.AlterColumn<long>(
                name: "person_id",
                table: "training_module_instructor",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_training_module_instructor_training_module_session_id_perso~",
                table: "training_module_instructor",
                columns: new[] { "training_module_session_id", "person_id" },
                unique: true
            );
        }
    }
}
