using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace SWLOR.Runner.Tests;

[TestFixture]
public class ProgramConfigurationTests
{
    private const string ValidSettings = "{ \"Logging\": { \"LogLevel\": { \"Ductus.FluentDocker\": \"Warning\" } } }";
    private const string SourceSettings = "{ \"Logging\": { \"LogLevel\": { \"Ductus.FluentDocker\": \"Debug\" } } }";
    private const string BrokenSettings = "{ \"Logging\": ";

    private string _root = null!;
    private string _repository = null!;
    private string _project = null!;
    private string _buildOutput = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "swlor-runner-tests-" + Guid.NewGuid().ToString("N"));
        _repository = Directory.CreateDirectory(Path.Combine(_root, "repo")).FullName;
        _project = Directory.CreateDirectory(Path.Combine(_repository, "SWLOR.Runner")).FullName;
        _buildOutput = Directory.CreateDirectory(Path.Combine(_project, "bin", "Debug", "net10.0")).FullName;
        File.WriteAllText(Path.Combine(_project, "SWLOR.Runner.csproj"), "<Project />");
        File.WriteAllText(Path.Combine(_project, "appsettings.json"), SourceSettings);
        File.WriteAllText(Path.Combine(_buildOutput, "appsettings.json"), ValidSettings);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    [Test]
    public void ResolveContentRoot_FromRepositoryRoot_UsesBuildOutput()
    {
        Program.ResolveContentRoot(_repository, _buildOutput).Should().Be(_buildOutput);
    }

    [Test]
    public void ResolveContentRoot_FromRunnerProjectFolder_UsesSourceFolder()
    {
        Program.ResolveContentRoot(_project, _buildOutput).Should().Be(_project);
    }

    [Test]
    public void ResolveContentRoot_FromAnotherProjectWithAppSettings_UsesBuildOutput()
    {
        var other = Directory.CreateDirectory(Path.Combine(_repository, "SWLOR.Web")).FullName;
        File.WriteAllText(Path.Combine(other, "appsettings.json"), ValidSettings);

        Program.ResolveContentRoot(other, _buildOutput).Should().Be(_buildOutput);
    }

    [Test]
    public void Build_FromRepositoryRoot_LoadsBuildOutputSettings()
    {
        using var host = BuildFrom(_repository);

        Configuration(host)["Logging:LogLevel:Ductus.FluentDocker"].Should().Be("Warning");
    }

    [Test]
    public void Build_FromRunnerProjectFolder_LoadsSourceSettings()
    {
        using var host = BuildFrom(_project);

        Configuration(host)["Logging:LogLevel:Ductus.FluentDocker"].Should().Be("Debug");
    }

    [Test]
    public void Build_FromRepositoryRoot_IgnoresBrokenRepositoryRootSettings()
    {
        File.WriteAllText(Path.Combine(_repository, "appsettings.json"), BrokenSettings);

        using var host = BuildFrom(_repository);

        Configuration(host)["Logging:LogLevel:Ductus.FluentDocker"].Should().Be("Warning");
    }

    [Test]
    public void Build_WithBrokenRunnerSettings_FailsNamingTheFile()
    {
        var settings = Path.Combine(_buildOutput, "appsettings.json");
        File.WriteAllText(settings, BrokenSettings);

        var build = () => BuildFrom(_repository);

        build.Should().Throw<InvalidDataException>().WithMessage($"*{settings}*");
    }

    private IHost BuildFrom(string currentDirectory)
    {
        var contentRoot = Program.ResolveContentRoot(currentDirectory, _buildOutput);
        return Program.CreateHostBuilder(Array.Empty<string>(), contentRoot).Build();
    }

    private static IConfiguration Configuration(IHost host) =>
        (IConfiguration)host.Services.GetService(typeof(IConfiguration))!;
}
