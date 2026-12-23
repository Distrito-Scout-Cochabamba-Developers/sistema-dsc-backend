using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManualReviewerAndBookletClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "reason",
                table: "review_assignment_change",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "closed_at",
                table: "booklet",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "closed_by_person_id",
                table: "booklet",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "closure_reason",
                table: "booklet",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_booklet_closed_by_person_id",
                table: "booklet",
                column: "closed_by_person_id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_booklet_person_closed_by_person_id",
                table: "booklet",
                column: "closed_by_person_id",
                principalTable: "person",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_booklet_person_closed_by_person_id",
                table: "booklet"
            );

            migrationBuilder.DropIndex(name: "IX_booklet_closed_by_person_id", table: "booklet");

            migrationBuilder.DropColumn(name: "reason", table: "review_assignment_change");

            migrationBuilder.DropColumn(name: "closed_at", table: "booklet");

            migrationBuilder.DropColumn(name: "closed_by_person_id", table: "booklet");

            migrationBuilder.DropColumn(name: "closure_reason", table: "booklet");
        }
    }
}
