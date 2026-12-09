using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.Audience.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class InitialAudience : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "audience_consent_log",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SubscriberId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Kind = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    Event = table.Column<int>(type: "int", nullable: false),
                    WordingVersion = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    Source = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    At = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audience_consent_log", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "audience_subscribers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Email = table.Column<string>(type: "varchar(254)", maxLength: 254, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Language = table.Column<string>(type: "varchar(8)", maxLength: 8, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    UnsubscribedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ErasedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ConfirmNonce = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    ConfirmExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LastMailAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audience_subscribers", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "audience_consents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Kind = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    WordingVersion = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    Source = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    GrantedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    WithdrawnAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    SubscriberId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audience_consents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_audience_consents_audience_subscribers_SubscriberId",
                        column: x => x.SubscriberId,
                        principalTable: "audience_subscribers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_audience_consent_log_SubscriberId",
                table: "audience_consent_log",
                column: "SubscriberId");

            migrationBuilder.CreateIndex(
                name: "IX_audience_consent_log_TenantId",
                table: "audience_consent_log",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_audience_consent_log_TenantId_At",
                table: "audience_consent_log",
                columns: new[] { "TenantId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_audience_consents_SubscriberId",
                table: "audience_consents",
                column: "SubscriberId");

            migrationBuilder.CreateIndex(
                name: "IX_audience_subscribers_Status_CreatedAt",
                table: "audience_subscribers",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_audience_subscribers_TenantId",
                table: "audience_subscribers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_audience_subscribers_TenantId_Email",
                table: "audience_subscribers",
                columns: new[] { "TenantId", "Email" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audience_consent_log");

            migrationBuilder.DropTable(
                name: "audience_consents");

            migrationBuilder.DropTable(
                name: "audience_subscribers");
        }
    }
}
