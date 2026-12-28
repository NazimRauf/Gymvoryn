using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gymvoryn.Infrastructure.Migrations.Local
{
    /// <inheritdoc />
    public partial class IdentityLocal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomRoles",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Grants = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomRoles", x => new { x.ScopeId, x.Id });
                    table.ForeignKey(
                        name: "FK_CustomRoles_Tenants_ScopeId",
                        column: x => x.ScopeId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SecurityEvents",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Actor = table.Column<Guid>(type: "uuid", nullable: true),
                    Subject = table.Column<Guid>(type: "uuid", nullable: true),
                    Correlation = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    AtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityEvents", x => new { x.ScopeId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "Accounts",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    Login = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CustomId = table.Column<Guid>(type: "uuid", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: true),
                    InviteHash = table.Column<string>(type: "text", nullable: true),
                    InviteUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ProtectedSeed = table.Column<string>(type: "text", nullable: true),
                    LastStep = table.Column<long>(type: "bigint", nullable: false),
                    RecoveryHashes = table.Column<string[]>(type: "text[]", nullable: false),
                    Failures = table.Column<int>(type: "integer", nullable: false),
                    LockedUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Stamp = table.Column<Guid>(type: "uuid", nullable: false),
                    InstallationId = table.Column<Guid>(type: "uuid", nullable: true),
                    OfflineUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Accounts", x => new { x.ScopeId, x.Id });
                    table.CheckConstraint("account_kind", "\"TenantId\" IS NOT NULL AND \"InstallationId\" IS NOT NULL AND \"OfflineUntil\" IS NOT NULL\nAND \"Role\" IN ('Receptionist','Trainer') AND \"ProtectedSeed\" IS NULL AND \"InviteHash\" IS NULL");
                    table.CheckConstraint("custom_link", "(\"Role\" = 'Custom') = (\"CustomId\" IS NOT NULL)");
                    table.CheckConstraint("membership", "(\"TenantId\" IS NULL AND \"ScopeId\" = '00000000-0000-0000-0000-000000000000'\n AND \"Role\" IN ('SuperAdmin','PlatformAdministrator','SupportOperator'))\nOR (\"TenantId\" IS NOT NULL AND \"TenantId\" = \"ScopeId\"\n AND \"Role\" IN ('GymOwner','Manager','Receptionist','Trainer','Accountant','Custom'))");
                    table.ForeignKey(
                        name: "FK_Accounts_CustomRoles_ScopeId_CustomId",
                        columns: x => new { x.ScopeId, x.CustomId },
                        principalTable: "CustomRoles",
                        principalColumns: new[] { "ScopeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Accounts_Installations_ScopeId_InstallationId",
                        columns: x => new { x.ScopeId, x.InstallationId },
                        principalTable: "Installations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Accounts_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AccessSessions",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Stamp = table.Column<Guid>(type: "uuid", nullable: false),
                    Expires = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revoked = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccessSessions", x => new { x.ScopeId, x.Digest });
                    table.ForeignKey(
                        name: "FK_AccessSessions_Accounts_ScopeId_UserId",
                        columns: x => new { x.ScopeId, x.UserId },
                        principalTable: "Accounts",
                        principalColumns: new[] { "ScopeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BranchGrants",
                columns: table => new
                {
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BranchGrants", x => new { x.ScopeId, x.UserId, x.BranchId });
                    table.ForeignKey(
                        name: "FK_BranchGrants_Accounts_ScopeId_UserId",
                        columns: x => new { x.ScopeId, x.UserId },
                        principalTable: "Accounts",
                        principalColumns: new[] { "ScopeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BranchGrants_Branches_ScopeId_BranchId",
                        columns: x => new { x.ScopeId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccessSessions_ScopeId_UserId",
                table: "AccessSessions",
                columns: new[] { "ScopeId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_ScopeId_CustomId",
                table: "Accounts",
                columns: new[] { "ScopeId", "CustomId" });

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_ScopeId_InstallationId",
                table: "Accounts",
                columns: new[] { "ScopeId", "InstallationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_ScopeId_Login",
                table: "Accounts",
                columns: new[] { "ScopeId", "Login" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_TenantId",
                table: "Accounts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_BranchGrants_ScopeId_BranchId",
                table: "BranchGrants",
                columns: new[] { "ScopeId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomRoles_ScopeId_Name",
                table: "CustomRoles",
                columns: new[] { "ScopeId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SecurityEvents_ScopeId_AtUtc",
                table: "SecurityEvents",
                columns: new[] { "ScopeId", "AtUtc" });
            IdentitySecurity.Apply(migrationBuilder, local: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccessSessions");

            migrationBuilder.DropTable(
                name: "BranchGrants");

            migrationBuilder.DropTable(
                name: "SecurityEvents");

            migrationBuilder.DropTable(
                name: "Accounts");

            migrationBuilder.DropTable(
                name: "CustomRoles");
        }
    }
}
