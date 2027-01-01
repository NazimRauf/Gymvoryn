using Gymvoryn.Infrastructure.Identity;
using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

/// <summary>
/// Adds installation-wide read coverage for the separate local backup account. This does not
/// change gym_local grants or policies and does not bypass forced row-level security.
/// </summary>
[DbContext(typeof(LocalDbContext))]
[Migration("20270110010001_LocalBackupReadAccess")]
public sealed class LocalBackupReadAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(LocalBackupRlsAccessProvisioner.MigrationSql);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Do not remove installation backup read coverage from an existing installation.");
}
