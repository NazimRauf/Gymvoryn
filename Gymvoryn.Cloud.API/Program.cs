
using Gymvoryn.Infrastructure.Persistence;

namespace Gymvoryn.Cloud.API
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddCloudStore(builder.Configuration.GetConnectionString("CloudDatabase"));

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

            app.UseAuthorization();


            app.MapGet("/health/live", () => Results.Ok());
            app.MapGet("/health/ready", async (HttpContext http) =>
                await Registration.IsReadyAsync<CloudDbContext>(http.RequestServices, http.RequestAborted)
                    ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
            app.MapControllers();

            app.Run();
        }
    }
}
