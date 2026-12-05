using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddModuleApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "module_approval",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    training_module_enrollment_id = table.Column<long>(
                        type: "bigint",
                        nullable: false
                    ),
                    approved = table.Column<bool>(type: "boolean", nullable: false),
                    approval_date = table.Column<DateOnly>(type: "date", nullable: true),
                    evaluated_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_module_approval", x => x.id);
                    table.CheckConstraint(
                        "ck_module_approval_date",
                        "(approved AND approval_date IS NOT NULL) OR (NOT approved AND approval_date IS NULL)"
                    );
                    table.ForeignKey(
                        name: "FK_module_approval_training_module_enrollment_training_module_~",
                        column: x => x.training_module_enrollment_id,
                        principalTable: "training_module_enrollment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_module_approval_training_module_enrollment_id",
                table: "module_approval",
                column: "training_module_enrollment_id",
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "module_approval");
        }
    }
}
