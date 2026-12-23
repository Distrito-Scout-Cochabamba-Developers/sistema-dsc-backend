using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSubmissionReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "submission_review",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    submission_id = table.Column<long>(type: "bigint", nullable: false),
                    reviewer_person_id = table.Column<long>(type: "bigint", nullable: false),
                    finished_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_submission_review", x => x.id);
                    table.ForeignKey(
                        name: "FK_submission_review_person_reviewer_person_id",
                        column: x => x.reviewer_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_submission_review_submission_submission_id",
                        column: x => x.submission_id,
                        principalTable: "submission",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "file_observation",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    review_id = table.Column<long>(type: "bigint", nullable: false),
                    submission_file_id = table.Column<long>(type: "bigint", nullable: false),
                    text = table.Column<string>(
                        type: "character varying(4000)",
                        maxLength: 4000,
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_file_observation", x => x.id);
                    table.CheckConstraint("ck_file_observation_text", "btrim(text) <> ''");
                    table.ForeignKey(
                        name: "FK_file_observation_submission_file_submission_file_id",
                        column: x => x.submission_file_id,
                        principalTable: "submission_file",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_file_observation_submission_review_review_id",
                        column: x => x.review_id,
                        principalTable: "submission_review",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_file_observation_review_id",
                table: "file_observation",
                column: "review_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_file_observation_submission_file_id",
                table: "file_observation",
                column: "submission_file_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_submission_review_reviewer_person_id",
                table: "submission_review",
                column: "reviewer_person_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_submission_review_submission_id",
                table: "submission_review",
                column: "submission_id",
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "file_observation");

            migrationBuilder.DropTable(name: "submission_review");
        }
    }
}
