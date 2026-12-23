using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "review_assignment",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    booklet_id = table.Column<long>(type: "bigint", nullable: false),
                    reviewer_person_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(20)",
                        maxLength: 20,
                        nullable: false
                    ),
                    assigned_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_assignment", x => x.id);
                    table.CheckConstraint(
                        "ck_review_assignment_status",
                        "status IN ('PENDING','ACCEPTED','REJECTED','REPLACED')"
                    );
                    table.ForeignKey(
                        name: "FK_review_assignment_booklet_booklet_id",
                        column: x => x.booklet_id,
                        principalTable: "booklet",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_review_assignment_person_reviewer_person_id",
                        column: x => x.reviewer_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "review_assignment_change",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    assignment_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(20)",
                        maxLength: 20,
                        nullable: false
                    ),
                    changed_by_person_id = table.Column<long>(type: "bigint", nullable: true),
                    changed_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_assignment_change", x => x.id);
                    table.CheckConstraint(
                        "ck_review_assignment_change_person",
                        "changed_by_person_id IS NOT NULL OR status IN ('PENDING','REPLACED')"
                    );
                    table.CheckConstraint(
                        "ck_review_assignment_change_status",
                        "status IN ('PENDING','ACCEPTED','REJECTED','REPLACED')"
                    );
                    table.ForeignKey(
                        name: "FK_review_assignment_change_person_changed_by_person_id",
                        column: x => x.changed_by_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_review_assignment_change_review_assignment_assignment_id",
                        column: x => x.assignment_id,
                        principalTable: "review_assignment",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_assignment_booklet_id",
                table: "review_assignment",
                column: "booklet_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_assignment_reviewer_person_id",
                table: "review_assignment",
                column: "reviewer_person_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_review_assignment_booklet_open",
                table: "review_assignment",
                column: "booklet_id",
                unique: true,
                filter: "status IN ('PENDING','ACCEPTED')"
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_assignment_change_assignment_id",
                table: "review_assignment_change",
                column: "assignment_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_assignment_change_changed_by_person_id",
                table: "review_assignment_change",
                column: "changed_by_person_id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "review_assignment_change");

            migrationBuilder.DropTable(name: "review_assignment");
        }
    }
}
