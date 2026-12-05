using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DSC.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGrantedTrainingLevel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_scout_leader_training_level_leader_training_status_status_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropTable(name: "leader_training_status");

            migrationBuilder.DropIndex(
                name: "IX_scout_leader_training_level_person_id_training_level_id_sta~",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropIndex(
                name: "IX_scout_leader_training_level_status_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropColumn(name: "created_at", table: "scout_leader_training_level");

            migrationBuilder.DropColumn(name: "status_id", table: "scout_leader_training_level");

            migrationBuilder.DropColumn(name: "updated_at", table: "scout_leader_training_level");

            migrationBuilder.RenameColumn(
                name: "status_date",
                table: "scout_leader_training_level",
                newName: "granted_on"
            );

            migrationBuilder.AddColumn<long>(
                name: "certificate_file_id",
                table: "scout_leader_training_level",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "granted_at",
                table: "scout_leader_training_level",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified)
            );

            migrationBuilder.AddColumn<long>(
                name: "granted_by_user_id",
                table: "scout_leader_training_level",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );

            migrationBuilder.AddColumn<string>(
                name: "origin",
                table: "scout_leader_training_level",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: ""
            );

            migrationBuilder.AddColumn<string>(
                name: "withdrawal_reason",
                table: "scout_leader_training_level",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "withdrawn_at",
                table: "scout_leader_training_level",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<long>(
                name: "withdrawn_by_user_id",
                table: "scout_leader_training_level",
                type: "bigint",
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_scout_leader_training_level_certificate_file_id",
                table: "scout_leader_training_level",
                column: "certificate_file_id",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_scout_leader_training_level_granted_by_user_id",
                table: "scout_leader_training_level",
                column: "granted_by_user_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_scout_leader_training_level_withdrawn_by_user_id",
                table: "scout_leader_training_level",
                column: "withdrawn_by_user_id"
            );

            migrationBuilder.CreateIndex(
                name: "ux_scout_leader_training_level_current",
                table: "scout_leader_training_level",
                columns: new[] { "person_id", "training_level_id" },
                unique: true,
                filter: "withdrawn_at IS NULL"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_scout_leader_training_level_origin",
                table: "scout_leader_training_level",
                sql: "origin IN ('MANUAL_REGISTRATION','LEVEL_CONFIRMATION')"
            );

            migrationBuilder.AddCheckConstraint(
                name: "ck_scout_leader_training_level_withdrawal",
                table: "scout_leader_training_level",
                sql: "(withdrawn_at IS NULL AND withdrawn_by_user_id IS NULL AND withdrawal_reason IS NULL) OR (withdrawn_at IS NOT NULL AND withdrawn_by_user_id IS NOT NULL AND withdrawal_reason IS NOT NULL AND length(btrim(withdrawal_reason)) > 0)"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_scout_leader_training_level_file_certificate_file_id",
                table: "scout_leader_training_level",
                column: "certificate_file_id",
                principalTable: "file",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_scout_leader_training_level_user_granted_by_user_id",
                table: "scout_leader_training_level",
                column: "granted_by_user_id",
                principalTable: "user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );

            migrationBuilder.AddForeignKey(
                name: "FK_scout_leader_training_level_user_withdrawn_by_user_id",
                table: "scout_leader_training_level",
                column: "withdrawn_by_user_id",
                principalTable: "user",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_scout_leader_training_level_file_certificate_file_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_scout_leader_training_level_user_granted_by_user_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_scout_leader_training_level_user_withdrawn_by_user_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropIndex(
                name: "IX_scout_leader_training_level_certificate_file_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropIndex(
                name: "IX_scout_leader_training_level_granted_by_user_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropIndex(
                name: "IX_scout_leader_training_level_withdrawn_by_user_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropIndex(
                name: "ux_scout_leader_training_level_current",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_scout_leader_training_level_origin",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropCheckConstraint(
                name: "ck_scout_leader_training_level_withdrawal",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropColumn(
                name: "certificate_file_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropColumn(name: "granted_at", table: "scout_leader_training_level");

            migrationBuilder.DropColumn(
                name: "granted_by_user_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropColumn(name: "origin", table: "scout_leader_training_level");

            migrationBuilder.DropColumn(
                name: "withdrawal_reason",
                table: "scout_leader_training_level"
            );

            migrationBuilder.DropColumn(name: "withdrawn_at", table: "scout_leader_training_level");

            migrationBuilder.DropColumn(
                name: "withdrawn_by_user_id",
                table: "scout_leader_training_level"
            );

            migrationBuilder.RenameColumn(
                name: "granted_on",
                table: "scout_leader_training_level",
                newName: "status_date"
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                table: "scout_leader_training_level",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()"
            );

            migrationBuilder.AddColumn<short>(
                name: "status_id",
                table: "scout_leader_training_level",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "scout_leader_training_level",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()"
            );

            migrationBuilder.CreateTable(
                name: "leader_training_status",
                columns: table => new
                {
                    id = table
                        .Column<short>(type: "smallint", nullable: false)
                        .Annotation(
                            "Npgsql:ValueGenerationStrategy",
                            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        ),
                    code = table.Column<string>(
                        type: "character varying(30)",
                        maxLength: 30,
                        nullable: false
                    ),
                    description = table.Column<string>(
                        type: "character varying(255)",
                        maxLength: 255,
                        nullable: true
                    ),
                    name = table.Column<string>(
                        type: "character varying(60)",
                        maxLength: 60,
                        nullable: false
                    ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leader_training_status", x => x.id);
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_scout_leader_training_level_person_id_training_level_id_sta~",
                table: "scout_leader_training_level",
                columns: new[] { "person_id", "training_level_id", "status_id" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_scout_leader_training_level_status_id",
                table: "scout_leader_training_level",
                column: "status_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_leader_training_status_code",
                table: "leader_training_status",
                column: "code",
                unique: true
            );

            migrationBuilder.AddForeignKey(
                name: "FK_scout_leader_training_level_leader_training_status_status_id",
                table: "scout_leader_training_level",
                column: "status_id",
                principalTable: "leader_training_status",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict
            );
        }
    }
}
