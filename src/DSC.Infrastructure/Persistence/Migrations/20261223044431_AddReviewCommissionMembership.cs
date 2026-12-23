using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewCommissionMembership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "review_commission_membership",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    person_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(20)",
                        maxLength: 20,
                        nullable: false
                    ),
                    invited_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                    expires_at = table.Column<DateTime>(
                        type: "timestamp with time zone",
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_commission_membership", x => x.id);
                    table.CheckConstraint(
                        "ck_review_commission_membership_expiry",
                        "expires_at > invited_at"
                    );
                    table.CheckConstraint(
                        "ck_review_commission_membership_status",
                        "status IN ('PENDING','ACCEPTED','REJECTED','EXPIRED','REMOVED')"
                    );
                    table.ForeignKey(
                        name: "FK_review_commission_membership_scout_leader_person_id",
                        column: x => x.person_id,
                        principalTable: "scout_leader",
                        principalColumn: "person_id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "review_commission_membership_change",
                columns: table => new
                {
                    id = table
                        .Column<long>(type: "bigint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    membership_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(
                        type: "character varying(20)",
                        maxLength: 20,
                        nullable: false
                    ),
                    changed_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    changed_at = table.Column<DateTime>(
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
                    table.PrimaryKey("PK_review_commission_membership_change", x => x.id);
                    table.CheckConstraint(
                        "ck_review_commission_membership_change_status",
                        "status IN ('PENDING','ACCEPTED','REJECTED','EXPIRED','REMOVED')"
                    );
                    table.CheckConstraint(
                        "ck_review_commission_membership_change_user",
                        "(changed_by_user_id IS NULL) = (status = 'EXPIRED')"
                    );
                    table.ForeignKey(
                        name: "FK_review_commission_membership_change_review_commission_membe~",
                        column: x => x.membership_id,
                        principalTable: "review_commission_membership",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_review_commission_membership_change_user_changed_by_user_id",
                        column: x => x.changed_by_user_id,
                        principalTable: "user",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_commission_membership_person_id",
                table: "review_commission_membership",
                column: "person_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_review_commission_membership_open",
                table: "review_commission_membership",
                column: "person_id",
                unique: true,
                filter: "status IN ('PENDING','ACCEPTED')"
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_commission_membership_change_changed_by_user_id",
                table: "review_commission_membership_change",
                column: "changed_by_user_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_review_commission_membership_change_membership_id",
                table: "review_commission_membership_change",
                column: "membership_id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "review_commission_membership_change");

            migrationBuilder.DropTable(name: "review_commission_membership");
        }
    }
}
