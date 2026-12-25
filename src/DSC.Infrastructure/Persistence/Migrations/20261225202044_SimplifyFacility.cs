using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SimplifyFacility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_facility_facility_parent_facility_id",
                table: "facility"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_facility_facility_type_facility_type_id",
                table: "facility"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_training_module_schedule_facility_facility_id",
                table: "training_module_schedule"
            );

            migrationBuilder.DropTable(name: "facility_type");

            migrationBuilder.DropIndex(name: "IX_facility_code", table: "facility");

            migrationBuilder.DropIndex(name: "IX_facility_facility_type_id", table: "facility");

            migrationBuilder.DropIndex(name: "IX_facility_parent_facility_id", table: "facility");

            migrationBuilder.DropColumn(name: "code", table: "facility");

            migrationBuilder.DropColumn(name: "description", table: "facility");

            migrationBuilder.DropColumn(name: "facility_type_id", table: "facility");

            migrationBuilder.DropColumn(name: "parent_facility_id", table: "facility");

            migrationBuilder.DropColumn(name: "physical_address", table: "facility");

            migrationBuilder.AddColumn<string>(
                name: "normalized_name",
                table: "facility",
                type: "character varying(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: ""
            );

            // Mismo criterio que Facility.NormalizeName.
            const string normalizeNames = """
                UPDATE facility SET normalized_name = lower(regexp_replace(
                    normalize(btrim(regexp_replace(name, '\s+', ' ', 'g')), NFD), '[\u0300-\u036f]', '', 'g'));
                """;
            migrationBuilder.Sql(normalizeNames);
            migrationBuilder.Sql(
                """
                UPDATE facility SET name = left(name, 125) || ' (' || id || ')'
                WHERE id IN (
                    SELECT id FROM (
                        SELECT id, row_number() OVER (PARTITION BY normalized_name ORDER BY id) AS copy
                        FROM facility) AS numbered
                    WHERE copy > 1);
                """
            );
            migrationBuilder.Sql(normalizeNames);

            migrationBuilder.CreateIndex(
                name: "IX_facility_normalized_name",
                table: "facility",
                column: "normalized_name",
                unique: true
            );

            migrationBuilder.AddForeignKey(
                name: "FK_training_module_schedule_facility_facility_id",
                table: "training_module_schedule",
                column: "facility_id",
                principalTable: "facility",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_training_module_schedule_facility_facility_id",
                table: "training_module_schedule"
            );

            migrationBuilder.DropIndex(name: "IX_facility_normalized_name", table: "facility");

            migrationBuilder.DropColumn(name: "normalized_name", table: "facility");

            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "facility",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "facility",
                type: "text",
                nullable: true
            );

            migrationBuilder.AddColumn<short>(
                name: "facility_type_id",
                table: "facility",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0
            );

            migrationBuilder.AddColumn<long>(
                name: "parent_facility_id",
                table: "facility",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "physical_address",
                table: "facility",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "facility_type",
                columns: table => new
                {
                    id = table
                        .Column<short>(type: "smallint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    code = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                    description = table.Column<string>(
                        type: "character varying(255)",
                        maxLength: 255,
                        nullable: true
                    ),
                    name = table.Column<string>(
                        type: "character varying(60)",
                        maxLength: 60,
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facility_type", x => x.id);
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_facility_code",
                table: "facility",
                column: "code",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_facility_facility_type_id",
                table: "facility",
                column: "facility_type_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_facility_parent_facility_id",
                table: "facility",
                column: "parent_facility_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_facility_type_code",
                table: "facility_type",
                column: "code",
                unique: true
            );

            migrationBuilder.Sql(
                """
                INSERT INTO facility_type (code, name) VALUES ('SEDE', 'Sede distrital');
                UPDATE facility SET facility_type_id = (SELECT id FROM facility_type WHERE code = 'SEDE');
                """
            );

            migrationBuilder.AddForeignKey(
                name: "FK_facility_facility_parent_facility_id",
                table: "facility",
                column: "parent_facility_id",
                principalTable: "facility",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_facility_facility_type_facility_type_id",
                table: "facility",
                column: "facility_type_id",
                principalTable: "facility_type",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_training_module_schedule_facility_facility_id",
                table: "training_module_schedule",
                column: "facility_id",
                principalTable: "facility",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull
            );
        }
    }
}
