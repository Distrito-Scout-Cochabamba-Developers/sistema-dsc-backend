using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBranchHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "code",
                table: "branch",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true
            );

            migrationBuilder.Sql(
                """
                UPDATE branch b SET code = v.code
                    FROM (VALUES ('CUBS', 'Lobatos'), ('SCOUTS', 'Exploradores'), ('VENTURERS', 'Pioneros'), ('ROVERS', 'Rovers')) v(code, name)
                    WHERE b.name = v.name;
                INSERT INTO branch (id, code, name) OVERRIDING SYSTEM VALUE
                    SELECT COALESCE((SELECT MAX(id) FROM branch), 0) + v.ord, v.code, v.name
                    FROM (VALUES (1, 'CUBS', 'Lobatos'), (2, 'SCOUTS', 'Exploradores'), (3, 'VENTURERS', 'Pioneros'), (4, 'ROVERS', 'Rovers')) v(ord, code, name)
                    WHERE NOT EXISTS (SELECT 1 FROM branch WHERE name = v.name)
                    ORDER BY v.ord;
                DO $$ BEGIN PERFORM setval(pg_get_serial_sequence('branch', 'id'), (SELECT MAX(id) FROM branch)); END $$;
                """
            );

            migrationBuilder.AlterColumn<string>(
                name: "code",
                table: "branch",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldNullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_branch_code",
                table: "branch",
                column: "code",
                unique: true
            );

            migrationBuilder.AlterColumn<short>(
                name: "branch_id",
                table: "scout_affiliation",
                type: "smallint",
                nullable: false,
                oldClrType: typeof(short),
                oldType: "smallint",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<short>(
                name: "scout_position_id",
                table: "scout_affiliation",
                type: "smallint",
                nullable: false,
                oldClrType: typeof(short),
                oldType: "smallint",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<string>(
                name: "description",
                table: "scout_position",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(255)",
                oldMaxLength: 255,
                oldNullable: true
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_scout_affiliation_valid_range",
                table: "scout_affiliation",
                sql: "valid_until IS NULL OR valid_until >= valid_from"
            );

            migrationBuilder.CreateIndex(
                name: "ux_scout_affiliation_person_current_primary",
                table: "scout_affiliation",
                column: "person_id",
                unique: true,
                filter: "is_primary AND valid_until IS NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_scout_affiliation_person_current_primary",
                table: "scout_affiliation"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_scout_affiliation_valid_range",
                table: "scout_affiliation"
            );

            migrationBuilder.AlterColumn<short>(
                name: "scout_position_id",
                table: "scout_affiliation",
                type: "smallint",
                nullable: true,
                oldClrType: typeof(short),
                oldType: "smallint"
            );

            migrationBuilder.AlterColumn<short>(
                name: "branch_id",
                table: "scout_affiliation",
                type: "smallint",
                nullable: true,
                oldClrType: typeof(short),
                oldType: "smallint"
            );

            migrationBuilder.AlterColumn<string>(
                name: "description",
                table: "scout_position",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(255)",
                oldMaxLength: 255
            );

            migrationBuilder.DropIndex(name: "IX_branch_code", table: "branch");

            // Las filas sembradas de branch se conservan: pueden estar referenciadas.
            migrationBuilder.DropColumn(name: "code", table: "branch");
        }
    }
}
