using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookletAndAdvisory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "booklet",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    leader_person_id = table.Column<long>(type: "bigint", nullable: false),
                    training_level_id = table.Column<short>(type: "smallint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                    started_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    rejected_branch_id = table.Column<short>(type: "smallint", nullable: true),
                    branch_rejected_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booklet", x => x.id);
                    table.CheckConstraint(
                        "ck_booklet_rejected_branch",
                        "(rejected_branch_id IS NULL AND branch_rejected_at IS NULL) OR (rejected_branch_id IS NOT NULL AND branch_rejected_at IS NOT NULL)"
                    );
                    table.CheckConstraint(
                        "ck_booklet_status",
                        "status IN ('AWAITING_ADVISOR','IN_PROGRESS','THIRD_SUBMISSION_APPROVED','LEVEL_CONFIRMED','NOT_APPROVED')"
                    );
                    table.ForeignKey(
                        name: "FK_booklet_branch_rejected_branch_id",
                        column: x => x.rejected_branch_id,
                        principalTable: "branch",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_booklet_person_leader_person_id",
                        column: x => x.leader_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_booklet_training_level_training_level_id",
                        column: x => x.training_level_id,
                        principalTable: "training_level",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "advisory",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    booklet_id = table.Column<long>(type: "bigint", nullable: false),
                    advisor_person_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                    requested_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_advisory", x => x.id);
                    table.CheckConstraint(
                        "ck_advisory_status",
                        "status IN ('REQUESTED','ACCEPTED','REJECTED','TERMINATED')"
                    );
                    table.ForeignKey(
                        name: "FK_advisory_booklet_booklet_id",
                        column: x => x.booklet_id,
                        principalTable: "booklet",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_advisory_person_advisor_person_id",
                        column: x => x.advisor_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "advisory_change",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    advisory_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                    changed_by_person_id = table.Column<long>(type: "bigint", nullable: false),
                    changed_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    reason = table.Column<string>(
                        type: "character varying(500)",
                        maxLength: 500,
                        nullable: true
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_advisory_change", x => x.id);
                    table.CheckConstraint(
                        "ck_advisory_change_reason",
                        "reason IS NULL OR length(btrim(reason)) > 0"
                    );
                    table.CheckConstraint(
                        "ck_advisory_change_status",
                        "status IN ('REQUESTED','ACCEPTED','REJECTED','TERMINATED')"
                    );
                    table.ForeignKey(
                        name: "FK_advisory_change_advisory_advisory_id",
                        column: x => x.advisory_id,
                        principalTable: "advisory",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_advisory_change_person_changed_by_person_id",
                        column: x => x.changed_by_person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_advisory_advisor_person_id",
                table: "advisory",
                column: "advisor_person_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_advisory_booklet_id",
                table: "advisory",
                column: "booklet_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_advisory_booklet_open",
                table: "advisory",
                column: "booklet_id",
                unique: true,
                filter: "status IN ('REQUESTED','ACCEPTED')"
            );

            migrationBuilder.CreateIndex(
                name: "IX_advisory_change_advisory_id_changed_at_id",
                table: "advisory_change",
                columns: new[] { "advisory_id", "changed_at", "id" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_advisory_change_changed_by_person_id",
                table: "advisory_change",
                column: "changed_by_person_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_booklet_leader_person_id",
                table: "booklet",
                column: "leader_person_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_booklet_rejected_branch_id",
                table: "booklet",
                column: "rejected_branch_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_booklet_training_level_id",
                table: "booklet",
                column: "training_level_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_booklet_leader_level_active",
                table: "booklet",
                columns: new[] { "leader_person_id", "training_level_id" },
                unique: true,
                filter: "status NOT IN ('LEVEL_CONFIRMED','NOT_APPROVED')"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "advisory_change");

            migrationBuilder.DropTable(name: "advisory");

            migrationBuilder.DropTable(name: "booklet");
        }
    }
}
