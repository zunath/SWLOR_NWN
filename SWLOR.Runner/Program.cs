using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SWLOR.Runner
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            var host = CreateHostBuilder(args).Build();
            var server = host.Services.GetRequiredService<Server>();
            await server.RunAsync();
        }

        private static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .UseContentRoot(ResolveContentRoot())
                .ConfigureAppConfiguration(builder =>
                {
                    builder.AddJsonFile("appsettings.json", false, true);
                })
                .ConfigureServices(services =>
                {
                    services.AddTransient<Server>();
                })
                .ConfigureLogging(builder =>
                {
                    builder.ClearProviders();
                    builder.AddSimpleConsole(options => options.IncludeScopes = true);
                });

        // `dotnet run` from SWLOR.Runner reads the source appsettings.json, so edits reload without
        // a rebuild. The setup scripts launch from the repository root, which has no appsettings.json,
        // so fall back to the copy in the build output.
        private static string ResolveContentRoot()
        {
            var currentDirectory = Directory.GetCurrentDirectory();
            return File.Exists(Path.Combine(currentDirectory, "appsettings.json"))
                ? currentDirectory
                : AppContext.BaseDirectory;
        }
    }
}