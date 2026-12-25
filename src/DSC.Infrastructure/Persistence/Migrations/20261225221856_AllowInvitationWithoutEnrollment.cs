using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowInvitationWithoutEnrollment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_account_invitation_training_module_enrollment_enrollment_id",
                table: "account_invitation");

            migrationBuilder.AlterColumn<long>(
                name: "enrollment_id",
                table: "account_invitation",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddForeignKey(
                name: "FK_account_invitation_training_module_enrollment_enrollment_id",
                table: "account_invitation",
                column: "enrollment_id",
                principalTable: "training_module_enrollment",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_account_invitation_training_module_enrollment_enrollment_id",
                table: "account_invitation");

            migrationBuilder.AlterColumn<long>(
                name: "enrollment_id",
                table: "account_invitation",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_account_invitation_training_module_enrollment_enrollment_id",
                table: "account_invitation",
                column: "enrollment_id",
                principalTable: "training_module_enrollment",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
