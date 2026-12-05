using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attendance_list",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    training_module_schedule_id = table.Column<long>(
                        type: "bigint",
                        nullable: false
                    ),
                    recorded_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    recorded_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attendance_list", x => x.id);
                    table.ForeignKey(
                        name: "FK_attendance_list_training_module_schedule_training_module_sc~",
                        column: x => x.training_module_schedule_id,
                        principalTable: "training_module_schedule",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_attendance_list_user_recorded_by_user_id",
                        column: x => x.recorded_by_user_id,
                        principalTable: "user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "attendance_list_entry",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    attendance_list_id = table.Column<long>(type: "bigint", nullable: false),
                    training_module_enrollment_id = table.Column<long>(
                        type: "bigint",
                        nullable: false
                    ),
                    present = table.Column<bool>(type: "boolean", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attendance_list_entry", x => x.id);
                    table.ForeignKey(
                        name: "FK_attendance_list_entry_attendance_list_attendance_list_id",
                        column: x => x.attendance_list_id,
                        principalTable: "attendance_list",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_attendance_list_entry_training_module_enrollment_training_m~",
                        column: x => x.training_module_enrollment_id,
                        principalTable: "training_module_enrollment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_list_recorded_by_user_id",
                table: "attendance_list",
                column: "recorded_by_user_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_attendance_list_schedule",
                table: "attendance_list",
                column: "training_module_schedule_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_list_entry_attendance_list_id_training_module_en~",
                table: "attendance_list_entry",
                columns: new[] { "attendance_list_id", "training_module_enrollment_id" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_attendance_list_entry_training_module_enrollment_id",
                table: "attendance_list_entry",
                column: "training_module_enrollment_id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "attendance_list_entry");

            migrationBuilder.DropTable(name: "attendance_list");
        }
    }
}
