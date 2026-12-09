using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.ContentInjection;

namespace SWLOR.Game.Server.Tests.Tools;

/// <summary>
/// A small repository in a temporary folder that <c>tools/Refactor/SWLOR.ContentInjection</c> runs over: a server project with the
/// content factory's marker, six converted services and a unit test project, with nothing converted until a test lists its files.
/// </summary>
public abstract class ContentInjectionTestRepository
{
    private static readonly string Services = Lf("""
        { "services": [
          { "name": "Bank", "domain": "Economy" },
          { "name": "Conversation", "domain": "Foundation" },
          { "name": "Currency", "domain": "Economy" },
          { "name": "Faction", "domain": "Quests" },
          { "name": "Item", "domain": "Items" },
          { "name": "Stat", "domain": "Character" }
        ] }
        """);

    private const string ServerProject = "<Project />\n";
    private const string TestProject = "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />\n  </ItemGroup>\n</Project>\n";

    /// <summary>The repository's folder.</summary>
    protected string Root { get; private set; } = null!;

    [SetUp]
    public void CreateRepository()
    {
        Root = Path.Combine(Path.GetTempPath(), "swlor-content-injection-" + Guid.NewGuid().ToString("N")[..8]);
        Write("SWLOR.Game.Server.sln", string.Empty);
        Write("SWLOR.Game.Server/SWLOR.Game.Server.csproj", ServerProject);
        Write(ContentInjectionRunner.MarkerPath, "namespace SWLOR.Game.Server.Core { public interface IContentFactory { } }\n");
        Write(NameTable.ConvertedServicesPath, Services);
        Write("SWLOR.Game.Server.Tests/SWLOR.Game.Server.Tests.csproj", TestProject);
        Converted();
    }

    [TearDown]
    public void DeleteRepository()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }

    protected void RunTwiceChangesNothing()
    {
        var after = Snapshot();
        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);
        Snapshot().Should().BeEquivalentTo(after, "a second run changes nothing");
        Run(RunMode.Check).Should().Be(ContentInjectionRunner.Ok, "the check is clean after an apply");
    }

    private protected int Run(RunMode mode, TextWriter? log = null) =>
        ContentInjectionRunner.Run(new RunOptions(mode, Root, Path.Combine(Root, "tools", "Refactor", "ContentInjection.json")), log ?? TextWriter.Null);

    protected void Converted(params string[] paths) =>
        Write("tools/Refactor/ContentInjection.json", "{ \"converted\": [" + string.Join(", ", paths.OrderBy(path => path, StringComparer.Ordinal).Select(path => $"\"{path}\"")) + "] }");

    protected void Write(string relative, string text) => Write(relative, Encoding.Latin1.GetBytes(text));

    /// <summary>A raw string literal with LF line endings, whatever line endings the checkout gave this file.</summary>
    protected static string Lf(string text) => text.Replace("\r\n", "\n");

    protected void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    protected string Text(string relative) => SourceFile.Read(Path.Combine(Root, relative)).Text;

    protected byte[] Bytes(string relative) => File.ReadAllBytes(Path.Combine(Root, relative));

    protected Dictionary<string, string> Snapshot() =>
        Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(Root, path), path => Convert.ToBase64String(File.ReadAllBytes(path)));
}
