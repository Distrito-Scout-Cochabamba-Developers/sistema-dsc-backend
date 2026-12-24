using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CancelIneligibleAcceptances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_review_commission_membership_change_status",
                table: "review_commission_membership_change");

            migrationBuilder.DropCheckConstraint(
                name: "ck_review_commission_membership_status",
                table: "review_commission_membership");

            migrationBuilder.DropCheckConstraint(
                name: "ck_advisory_change_status",
                table: "advisory_change");

            migrationBuilder.DropCheckConstraint(
                name: "ck_advisory_status",
                table: "advisory");

            migrationBuilder.AddCheckConstraint(
                name: "ck_review_commission_membership_change_status",
                table: "review_commission_membership_change",
                sql: "status IN ('PENDING','ACCEPTED','REJECTED','EXPIRED','CANCELLED','REMOVED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_review_commission_membership_status",
                table: "review_commission_membership",
                sql: "status IN ('PENDING','ACCEPTED','REJECTED','EXPIRED','CANCELLED','REMOVED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_advisory_change_status",
                table: "advisory_change",
                sql: "status IN ('REQUESTED','ACCEPTED','REJECTED','TERMINATED','CANCELLED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_advisory_status",
                table: "advisory",
                sql: "status IN ('REQUESTED','ACCEPTED','REJECTED','TERMINATED','CANCELLED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_review_commission_membership_change_status",
                table: "review_commission_membership_change");

            migrationBuilder.DropCheckConstraint(
                name: "ck_review_commission_membership_status",
                table: "review_commission_membership");

            migrationBuilder.DropCheckConstraint(
                name: "ck_advisory_change_status",
                table: "advisory_change");

            migrationBuilder.DropCheckConstraint(
                name: "ck_advisory_status",
                table: "advisory");

            migrationBuilder.AddCheckConstraint(
                name: "ck_review_commission_membership_change_status",
                table: "review_commission_membership_change",
                sql: "status IN ('PENDING','ACCEPTED','REJECTED','EXPIRED','REMOVED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_review_commission_membership_status",
                table: "review_commission_membership",
                sql: "status IN ('PENDING','ACCEPTED','REJECTED','EXPIRED','REMOVED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_advisory_change_status",
                table: "advisory_change",
                sql: "status IN ('REQUESTED','ACCEPTED','REJECTED','TERMINATED')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_advisory_status",
                table: "advisory",
                sql: "status IN ('REQUESTED','ACCEPTED','REJECTED','TERMINATED')");
        }
    }
}
