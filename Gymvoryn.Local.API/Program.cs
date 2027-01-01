
using Gymvoryn.Infrastructure.Persistence;
using Gymvoryn.Infrastructure.Identity;

namespace Gymvoryn.Local.API
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.UseWindowsService(options => options.ServiceName = "Gymvoryn Local API");

            Gymvoryn.Sync.BackgroundSync.AddLocalSync(builder.Services,builder.Configuration);
            builder.Services.AddLocalStore(builder.Configuration.GetConnectionString("LocalDatabase"));

            builder.Services.AddGymIdentity(true, builder.Configuration.GetConnectionString("LocalDatabase"),
                configuration: builder.Configuration);
            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi();

            var app = builder.Build();


            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
            }

            app.UseHttpsRedirection();

            // The installed local portal is built into wwwroot. Development and
            // API-only deployments without a built portal continue to serve API routes only.
            if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "wwwroot", "index.html")))
            {
                app.UseDefaultFiles();
                app.UseStaticFiles();
            }

            app.UseGymIdentity(true);
            app.MapLocalActivation();
            Gymvoryn.Sync.LeaseStatusRoute.MapLicenseStatus(app);


            app.MapGet("/health/live", () => Results.Ok()).AllowAnonymous();
            app.MapGet("/health/ready", async (HttpContext http) =>
                await Registration.IsReadyAsync<LocalDbContext>(http.RequestServices, http.RequestAborted)
                    ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable)).AllowAnonymous();
            app.MapControllers();

            await app.RunAsync();
        }
    }
}
