using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270108010001_CloudBranchTimeZones")]
public sealed class CloudBranchTimeZones : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public."Branches" ADD COLUMN time_zone_id varchar(128);
        ALTER TABLE public."Branches" ADD CONSTRAINT branches_time_zone_id_length
            CHECK(time_zone_id IS NULL OR length(btrim(time_zone_id)) BETWEEN 1 AND 128);
        GRANT UPDATE (time_zone_id) ON public."Branches" TO gym_console,gym_cloud;
        GRANT SELECT ("Id","TenantId","Status","Name",time_zone_id) ON public."Branches" TO gym_report_worker;
        """);

    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Keep configured branch timezone preferences; restore a reviewed backup to roll back.");
}
