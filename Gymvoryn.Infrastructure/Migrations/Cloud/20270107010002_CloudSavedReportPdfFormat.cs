using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Cloud;

[DbContext(typeof(CloudDbContext))]
[Migration("20270107010002_CloudSavedReportPdfFormat")]
public sealed class CloudSavedReportPdfFormat : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public.report_preferences DROP CONSTRAINT report_preferences_output_format_check;
        ALTER TABLE public.report_preferences ADD CONSTRAINT report_preferences_output_format_check
            CHECK(output_format IN ('csv','xlsx','pdf'));
        ALTER TABLE public.report_runs DROP CONSTRAINT report_runs_output_format_check;
        ALTER TABLE public.report_runs ADD CONSTRAINT report_runs_output_format_check
            CHECK(output_format IN ('csv','xlsx','pdf'));
        """);

    protected override void Down(MigrationBuilder migration) => migration.Sql("""
        UPDATE public.report_preferences SET output_format='csv' WHERE output_format='pdf';
        UPDATE public.report_runs SET output_format='csv' WHERE output_format='pdf';
        ALTER TABLE public.report_preferences DROP CONSTRAINT report_preferences_output_format_check;
        ALTER TABLE public.report_preferences ADD CONSTRAINT report_preferences_output_format_check
            CHECK(output_format IN ('csv','xlsx'));
        ALTER TABLE public.report_runs DROP CONSTRAINT report_runs_output_format_check;
        ALTER TABLE public.report_runs ADD CONSTRAINT report_runs_output_format_check
            CHECK(output_format IN ('csv','xlsx'));
        """);
}
