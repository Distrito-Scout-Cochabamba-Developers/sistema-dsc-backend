using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPriorModuleRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "prior_module_record",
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
                    approval_date = table.Column<DateOnly>(type: "date", nullable: false),
                    certificate_file_id = table.Column<long>(type: "bigint", nullable: false),
                    notes = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: true
                    ),
                    registered_by_user_id = table.Column<long>(type: "bigint", nullable: false),
                    registered_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prior_module_record", x => x.id);
                    table.ForeignKey(
                        name: "FK_prior_module_record_file_certificate_file_id",
                        column: x => x.certificate_file_id,
                        principalTable: "file",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_prior_module_record_scout_leader_person_id",
                        column: x => x.person_id,
                        principalTable: "scout_leader",
                        principalColumn: "person_id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_prior_module_record_training_module_training_module_id",
                        column: x => x.training_module_id,
                        principalTable: "training_module",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_prior_module_record_user_registered_by_user_id",
                        column: x => x.registered_by_user_id,
                        principalTable: "user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_prior_module_record_registered_by_user_id",
                table: "prior_module_record",
                column: "registered_by_user_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_prior_module_record_training_module_id",
                table: "prior_module_record",
                column: "training_module_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_prior_module_record_certificate",
                table: "prior_module_record",
                column: "certificate_file_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "ux_prior_module_record_person_module_date",
                table: "prior_module_record",
                columns: new[] { "person_id", "training_module_id", "approval_date" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "prior_module_record");
        }
    }
}
