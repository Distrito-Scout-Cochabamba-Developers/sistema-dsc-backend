using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceCorrection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attendance_correction",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    attendance_list_entry_id = table.Column<long>(type: "bigint", nullable: false),
                    previous_present = table.Column<bool>(type: "boolean", nullable: false),
                    new_present = table.Column<bool>(type: "boolean", nullable: false),
                    corrected_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    corrected_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    reason = table.Column<string>(
                        type: "character varying(255)",
                        maxLength: 255,
                        nullable: true
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attendance_correction", x => x.id);
                    table.ForeignKey(
                        name: "FK_attendance_correction_attendance_list_entry_attendance_list~",
                        column: x => x.attendance_list_entry_id,
                        principalTable: "attendance_list_entry",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_attendance_correction_user_corrected_by_user_id",
                        column: x => x.corrected_by_user_id,
                        principalTable: "user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_correction_attendance_list_entry_id_corrected_at",
                table: "attendance_correction",
                columns: new[] { "attendance_list_entry_id", "corrected_at" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_correction_corrected_by_user_id",
                table: "attendance_correction",
                column: "corrected_by_user_id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "attendance_correction");
        }
    }
}
