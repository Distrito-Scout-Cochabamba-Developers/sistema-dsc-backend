using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddThirdSubmissionModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "submission_module_check",
                columns: table => new
                {
                    submission_id = table.Column<long>(type: "bigint", nullable: false),
                    as_of = table.Column<DateOnly>(type: "date", nullable: false),
                    min_mandatory_modules_count = table.Column<int>(
                        type: "integer",
                        nullable: true
                    ),
                    total_modules_count = table.Column<int>(type: "integer", nullable: true),
                    meets_requirement = table.Column<bool>(type: "boolean", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_submission_module_check", x => x.submission_id);
                    table.CheckConstraint(
                        "ck_submission_module_check_requirement",
                        "num_nulls(min_mandatory_modules_count, total_modules_count, meets_requirement) IN (0, 3)"
                    );
                    table.ForeignKey(
                        name: "FK_submission_module_check_submission_submission_id",
                        column: x => x.submission_id,
                        principalTable: "submission",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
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

            migrationBuilder.CreateTable(
                name: "presented_module",
                columns: table => new
                {
                    submission_id = table.Column<long>(type: "bigint", nullable: false),
                    training_module_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(
                        type: "character varying(150)",
                        maxLength: 150,
                        nullable: false
                    ),
                    is_mandatory = table.Column<bool>(type: "boolean", nullable: false),
                    approval_date = table.Column<DateOnly>(type: "date", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey(
                        "PK_presented_module",
                        x => new { x.submission_id, x.training_module_id }
                    );
                    table.ForeignKey(
                        name: "FK_presented_module_submission_module_check_submission_id",
                        column: x => x.submission_id,
                        principalTable: "submission_module_check",
                        principalColumn: "submission_id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_presented_module_training_module_training_module_id",
                        column: x => x.training_module_id,
                        principalTable: "training_module",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_presented_module_training_module_id",
                table: "presented_module",
                column: "training_module_id"
            );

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "presented_module");

            migrationBuilder.DropTable(name: "voluntary_module_use");

            migrationBuilder.DropTable(name: "submission_module_check");
        }
    }
}
