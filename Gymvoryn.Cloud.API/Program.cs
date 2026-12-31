
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Cloud.API
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddCloudStore(builder.Configuration.GetConnectionString("CloudDatabase"));

            builder.Services.AddGymIdentity(false, builder.Configuration.GetConnectionString("CloudDatabase"),
                builder.Configuration.GetConnectionString("PlatformIdentity"),
                builder.Configuration.GetConnectionString("ReportWorkerDatabase"), builder.Configuration);
            if (builder.Configuration.GetValue<bool>("Billing:SchedulerEnabled"))
                builder.Services.AddHostedService<BillingScheduler>();
            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi();

            var app = builder.Build();
            if (args is ["provision-first"])
            {
                await app.ProvisionFirstAccount();
                return;
            }

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
            }

            app.UseHttpsRedirection();

            app.UseGymIdentity(false);
            Gymvoryn.Sync.Hosting.MapCloudSync(app);


            app.MapGet("/health/live", () => Results.Ok()).AllowAnonymous();
            app.MapGet("/health/ready", async (HttpContext http) =>
                await Registration.IsReadyAsync<CloudDbContext>(http.RequestServices, http.RequestAborted)
                    ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable)).AllowAnonymous();
            app.MapControllers();

            await app.RunAsync();
        }
    }
}
