using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Gymvoryn.Devices.Worker;

public class Program
{
    public static async Task Main(string[] args)
    {
        var rotate=args.Length>0 && args[0]=="--replace-hikvision-secret";
        var builder = Host.CreateApplicationBuilder(rotate ? [] : args);
        if (!rotate && Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService())
            Gymvoryn.Infrastructure.Identity.LocalServiceIdentityProvisioner.ValidateCurrentSharedServiceIdentity();
        if (!rotate)
            builder.Services.AddWindowsService(options => options.ServiceName = "Gymvoryn Device Worker");

        builder.Services.AddHostedService<Worker>();
        Gymvoryn.Sync.DeviceHost.Register(builder.Services, builder.Configuration, builder.Environment);

        using var host = builder.Build();
        if(rotate)
        {
            if(!OperatingSystem.IsWindows() || !builder.Environment.IsDevelopment() ||
                args.Length!=2 || !Guid.TryParseExact(args[1],"D",out var device) ||
                Console.IsInputRedirected || Console.IsOutputRedirected)
            {
                Environment.ExitCode=2;
                return;
            }
            var buffer=new char[256];
            byte[]? bytes=null;
            try
            {
                Console.Write($"Replace local Hikvision credential for {device:D}. Enter secret (hidden), Esc cancels: ");
                var n=0;
                while(true)
                {
                    var key=Console.ReadKey(true);
                    if(key.Key==ConsoleKey.Escape)return;
                    if(key.Key==ConsoleKey.Enter)break;
                    if(key.Key==ConsoleKey.Backspace){if(n>0)buffer[--n]='\0';continue;}
                    if(char.IsControl(key.KeyChar))continue;
                    if(n==buffer.Length)throw new InvalidDataException();
                    buffer[n++]=key.KeyChar;
                }
                if(n==0)throw new InvalidDataException();
                bytes=new System.Text.UTF8Encoding(false,true).GetBytes(buffer,0,n);
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await Gymvoryn.Sync.DeviceHost.ReplaceHikvisionSecret(host.Services,device,bytes,timeout.Token);
                Console.WriteLine("Local credential replaced.");
            }
            catch(Exception)
            {
                Console.Error.WriteLine("Credential replacement not confirmed.");
                Environment.ExitCode=1;
            }
            finally
            {
                Array.Clear(buffer);
                if(bytes!=null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
            }
            return;
        }

        await host.RunAsync();
    }
}
