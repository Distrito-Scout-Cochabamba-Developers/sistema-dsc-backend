using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubmission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "branch_id",
                table: "booklet",
                type: "smallint",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "cycle_end_date",
                table: "booklet",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "practice_start_date",
                table: "booklet",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "second_submission_due_date",
                table: "booklet",
                type: "date",
                nullable: true
            );

            migrationBuilder.AddColumn<DateOnly>(
                name: "third_submission_due_date",
                table: "booklet",
                type: "date",
                nullable: true
            );

            migrationBuilder.CreateTable(
                name: "submission",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    booklet_id = table.Column<long>(type: "bigint", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                    submitted_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    submitted_by_person_id = table.Column<long>(type: "bigint", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_submission", x => x.id);
                    table.CheckConstraint(
                        "ck_submission_sequence",
                        "number BETWEEN 1 AND 3 AND version >= 1 AND (number > 1 OR version = 1)"
                    );
                    table.CheckConstraint(
                        "ck_submission_status",
                        "status IN ('UNDER_REVIEW','OBSERVED','APPROVED')"
                    );
                    table.ForeignKey(
                        name: "FK_submission_booklet_booklet_id",
                        column: x => x.booklet_id,
                        principalTable: "booklet",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_submission_person_submitted_by_person_id",
                        column: x => x.submitted_by_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "submission_file",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    submission_id = table.Column<long>(type: "bigint", nullable: false),
                    file_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_submission_file", x => x.id);
                    table.CheckConstraint(
                        "ck_submission_file_kind",
                        "kind IN ('BOOKLET','PROGRAM_CYCLE','ATTACHMENT')"
                    );
                    table.ForeignKey(
                        name: "FK_submission_file_file_file_id",
                        column: x => x.file_id,
                        principalTable: "file",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_submission_file_submission_submission_id",
                        column: x => x.submission_id,
                        principalTable: "submission",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_booklet_branch_id",
                table: "booklet",
                column: "branch_id"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_booklet_first_submission",
                table: "booklet",
                sql: "num_nulls(branch_id, practice_start_date, cycle_end_date, second_submission_due_date, third_submission_due_date) IN (0, 5)"
            );

            migrationBuilder.CreateIndex(
                name: "IX_submission_submitted_by_person_id",
                table: "submission",
                column: "submitted_by_person_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_submission_booklet_number_version",
                table: "submission",
                columns: new[] { "booklet_id", "number", "version" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_submission_file_file_id",
                table: "submission_file",
                column: "file_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_submission_file_submission_id",
                table: "submission_file",
                column: "submission_id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_booklet_branch_branch_id",
                table: "booklet",
                column: "branch_id",
                principalTable: "branch",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_booklet_branch_branch_id", table: "booklet");

            migrationBuilder.DropTable(name: "submission_file");

            migrationBuilder.DropTable(name: "submission");

            migrationBuilder.DropIndex(name: "IX_booklet_branch_id", table: "booklet");

            migrationBuilder.DropCheckConstraint(
                name: "ck_booklet_first_submission",
                table: "booklet"
            );

            migrationBuilder.DropColumn(name: "branch_id", table: "booklet");

            migrationBuilder.DropColumn(name: "cycle_end_date", table: "booklet");

            migrationBuilder.DropColumn(name: "practice_start_date", table: "booklet");

            migrationBuilder.DropColumn(name: "second_submission_due_date", table: "booklet");

            migrationBuilder.DropColumn(name: "third_submission_due_date", table: "booklet");
        }
    }
}
