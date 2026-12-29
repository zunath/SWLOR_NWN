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
            var contentRoot = ResolveContentRoot(Directory.GetCurrentDirectory(), AppContext.BaseDirectory);
            var host = CreateHostBuilder(args, contentRoot).Build();
            var server = host.Services.GetRequiredService<Server>();
            await server.RunAsync();
        }

        internal static IHostBuilder CreateHostBuilder(string[] args, string contentRoot) =>
            Host.CreateDefaultBuilder(args)
                .UseContentRoot(contentRoot)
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

        // Launched from the project folder, read the source appsettings.json so edits reload without a rebuild.
        internal static string ResolveContentRoot(string currentDirectory, string buildOutputDirectory)
        {
            return File.Exists(Path.Combine(currentDirectory, "SWLOR.Runner.csproj"))
                ? currentDirectory
                : buildOutputDirectory;
        }
    }
}