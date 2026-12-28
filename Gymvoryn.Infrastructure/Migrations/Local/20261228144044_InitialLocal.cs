using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gymvoryn.Infrastructure.Migrations.Local
{
    /// <inheritdoc />
    public partial class InitialLocal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Tenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Details_ContactEmail = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Details_Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Details_Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Details_TimeZoneId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
                    table.CheckConstraint("valid_code", "\"Code\" ~ '^[A-Z0-9]([A-Z0-9-]*[A-Z0-9])?$'");
                    table.CheckConstraint("valid_entity", "\"Version\" > 0 AND \"Status\" BETWEEN 1 AND 3 AND \"Id\" <> '00000000-0000-0000-0000-000000000000'");
                });

            migrationBuilder.CreateTable(
                name: "Audit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CorrelationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Audit", x => x.Id);
                    table.CheckConstraint("audit_values", "\"Action\" BETWEEN 1 AND 5 AND \"Outcome\" BETWEEN 1 AND 3 AND \"Kind\" BETWEEN 1 AND 3\nAND \"ActorId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"CorrelationId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"EntityId\" <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_Audit_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Branches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Branches", x => x.Id);
                    table.UniqueConstraint("AK_Branches_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("valid_code", "\"Code\" ~ '^[A-Z0-9]([A-Z0-9-]*[A-Z0-9])?$'");
                    table.CheckConstraint("valid_entity", "\"Version\" > 0 AND \"Status\" BETWEEN 1 AND 3 AND \"Id\" <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_Branches_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Installations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Installations", x => x.Id);
                    table.UniqueConstraint("AK_Installations_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("valid_entity", "\"Version\" > 0 AND \"Status\" BETWEEN 1 AND 3 AND \"Id\" <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_Installations_Branches_TenantId_BranchId",
                        columns: x => new { x.TenantId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Checkpoints",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstallationId = table.Column<Guid>(type: "uuid", nullable: false),
                    CloudRevision = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Checkpoints", x => new { x.TenantId, x.InstallationId });
                    table.CheckConstraint("valid_revision", "\"CloudRevision\" >= 0");
                    table.ForeignKey(
                        name: "FK_Checkpoints_Installations_TenantId_InstallationId",
                        columns: x => new { x.TenantId, x.InstallationId },
                        principalTable: "Installations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Inbox",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    OriginInstallationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityVersion = table.Column<long>(type: "bigint", nullable: false),
                    CloudRevision = table.Column<long>(type: "bigint", nullable: true),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    RetryAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inbox", x => new { x.TenantId, x.OperationId });
                    table.CheckConstraint("valid_message", "\"SchemaVersion\" > 0 AND \"Attempts\" >= 0 AND \"EntityVersion\" > 0 AND \"CloudRevision\" >= 0\nAND \"Kind\" BETWEEN 1 AND 3 AND \"State\" BETWEEN 1 AND 4\nAND (\"State\" = 4) = (\"AcknowledgedAtUtc\" IS NOT NULL)\nAND \"OperationId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"EntityId\" <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_Inbox_Installations_TenantId_OriginInstallationId",
                        columns: x => new { x.TenantId, x.OriginInstallationId },
                        principalTable: "Installations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Outbox",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    OriginInstallationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityVersion = table.Column<long>(type: "bigint", nullable: false),
                    CloudRevision = table.Column<long>(type: "bigint", nullable: true),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    RetryAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Outbox", x => new { x.TenantId, x.OperationId });
                    table.CheckConstraint("valid_message", "\"SchemaVersion\" > 0 AND \"Attempts\" >= 0 AND \"EntityVersion\" > 0 AND \"CloudRevision\" >= 0\nAND \"Kind\" BETWEEN 1 AND 3 AND \"State\" BETWEEN 1 AND 4\nAND (\"State\" = 4) = (\"AcknowledgedAtUtc\" IS NOT NULL)\nAND \"OperationId\" <> '00000000-0000-0000-0000-000000000000'\nAND \"EntityId\" <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_Outbox_Installations_TenantId_OriginInstallationId",
                        columns: x => new { x.TenantId, x.OriginInstallationId },
                        principalTable: "Installations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Audit_TenantId_CreatedAtUtc",
                table: "Audit",
                columns: new[] { "TenantId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Branches_TenantId_Code",
                table: "Branches",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Inbox_TenantId_OriginInstallationId",
                table: "Inbox",
                columns: new[] { "TenantId", "OriginInstallationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Inbox_TenantId_State_RetryAtUtc",
                table: "Inbox",
                columns: new[] { "TenantId", "State", "RetryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Installations_TenantId_BranchId",
                table: "Installations",
                columns: new[] { "TenantId", "BranchId" });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_TenantId_OriginInstallationId",
                table: "Outbox",
                columns: new[] { "TenantId", "OriginInstallationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_TenantId_State_RetryAtUtc",
                table: "Outbox",
                columns: new[] { "TenantId", "State", "RetryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_Code",
                table: "Tenants",
                column: "Code",
                unique: true);

            InitialSecurity.Apply(migrationBuilder, local: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Audit");

            migrationBuilder.DropTable(
                name: "Checkpoints");

            migrationBuilder.DropTable(
                name: "Inbox");

            migrationBuilder.DropTable(
                name: "Outbox");

            migrationBuilder.DropTable(
                name: "Installations");

            migrationBuilder.DropTable(
                name: "Branches");

            migrationBuilder.DropTable(
                name: "Tenants");
            migrationBuilder.Sql("DROP FUNCTION public.gym_check_reference(); DROP FUNCTION public.gym_version(); DROP TABLE public.local_binding;");
        }
    }
}
