using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Domain.Workspace;
using SWLOR.Toolset.Services;
using SWLOR.Toolset.Tests.Support;
using SWLOR.Toolset.Workspace;

namespace SWLOR.Toolset.Tests
{
    /// <summary>
    /// Duplicating an area copies its ARE/GIT/GIC under a new resref and registers it in module.ifo,
    /// changing only the ARE's ResRef, Tag and Name. Runs on a throwaway module built from the repo's
    /// area_template files, so the repository module is never written to.
    /// </summary>
    [TestFixture]
    public class AreaDuplicatorTests
    {
        private const string Source = "src_area";
        private const string IfoTail = "    ]\r\n  }\r\n}\r\n";

        private static Encoding Windows1252 => CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

        private string _root = string.Empty;
        private ModuleWorkspace _workspace = null!;
        private byte[] _sourceAre = null!;
        private byte[] _sourceGit = null!;
        private byte[] _sourceGic = null!;
        private byte[] _ifoBefore = null!;

        private string FilePath(string folder, string resRef, string ext) =>
            Path.Combine(_root, folder, resRef + "." + ext + ".json");

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "swlor-dup-" + Guid.NewGuid().ToString("N"));
            foreach (var folder in new[] { "are", "git", "gic", "ifo", "utc" })
                Directory.CreateDirectory(Path.Combine(_root, folder));

            var moduleDirectory = Path.Combine(ToolsetCorpusPaths.RepositoryRoot!, "Module");
            // Normalized to CRLF so the replacements below also match on an LF checkout.
            string Template(string folder, string ext) =>
                File.ReadAllText(Path.Combine(moduleDirectory, folder, $"area_template.{ext}.json"), Windows1252)
                    .Replace("\r\n", "\n").Replace("\n", "\r\n");

            // A raw cp1252 e-acute in the ARE proves the copy never round-trips text through UTF-8.
            var are = Template("are", "are")
                .Replace("area_template", Source)
                .Replace("\"Comments\": {\r\n    \"type\": \"cexostring\",\r\n    \"value\": \"\"",
                         "\"Comments\": {\r\n    \"type\": \"cexostring\",\r\n    \"value\": \"café\"");
            are.Should().Contain("café", "the fixture must carry a non-ASCII byte");
            _sourceAre = Windows1252.GetBytes(are);
            _sourceGit = Windows1252.GetBytes(Template("git", "git"));
            _sourceGic = Windows1252.GetBytes(Template("gic", "gic"));
            File.WriteAllBytes(FilePath("are", Source, "are"), _sourceAre);
            File.WriteAllBytes(FilePath("git", Source, "git"), _sourceGit);
            File.WriteAllBytes(FilePath("gic", Source, "gic"), _sourceGic);

            _ifoBefore = Encoding.ASCII.GetBytes(
                "{\r\n  \"__data_type\": \"IFO \",\r\n  \"Mod_Area_list\": {\r\n    \"type\": \"list\",\r\n    \"value\": [\r\n" +
                "      {\r\n        \"__struct_id\": 6,\r\n        \"Area_Name\": {\r\n          \"type\": \"resref\",\r\n" +
                "          \"value\": \"src_area\"\r\n        }\r\n      }\r\n" + IfoTail);
            File.WriteAllBytes(Path.Combine(_root, "ifo", "module.ifo.json"), _ifoBefore);

            _workspace = new ModuleWorkspace(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }

        [Test]
        public void TheCopyIsByteExactApartFromResRefTagAndName()
        {
            AreaDuplicator.TryDuplicate(_workspace, Source, "copy_area", "Copy Name", out var error)
                .Should().BeTrue(error);

            var original = Windows1252.GetString(_sourceAre);
            var expected = original
                .Replace("\"ResRef\": {\r\n    \"type\": \"resref\",\r\n    \"value\": \"src_area\"",
                         "\"ResRef\": {\r\n    \"type\": \"resref\",\r\n    \"value\": \"copy_area\"")
                .Replace("\"Tag\": {\r\n    \"type\": \"cexostring\",\r\n    \"value\": \"src_area\"",
                         "\"Tag\": {\r\n    \"type\": \"cexostring\",\r\n    \"value\": \"copy_area\"")
                .Replace("\"0\": \"src_area\"", "\"0\": \"Copy Name\"");
            expected.Should().NotBe(original);

            File.ReadAllBytes(FilePath("are", "copy_area", "are")).Should().Equal(Windows1252.GetBytes(expected));
            File.ReadAllBytes(FilePath("git", "copy_area", "git")).Should().Equal(_sourceGit);
            File.ReadAllBytes(FilePath("gic", "copy_area", "gic")).Should().Equal(_sourceGic);
        }

        [Test]
        public void TheSourceAreaIsLeftUntouched()
        {
            AreaDuplicator.TryDuplicate(_workspace, Source, "copy_area", "Copy", out _).Should().BeTrue();

            File.ReadAllBytes(FilePath("are", Source, "are")).Should().Equal(_sourceAre);
            File.ReadAllBytes(FilePath("git", Source, "git")).Should().Equal(_sourceGit);
            File.ReadAllBytes(FilePath("gic", Source, "gic")).Should().Equal(_sourceGic);
        }

        [Test]
        public void TheNewAreaIsRegisteredInModuleIfoAndTheExistingEntryKeepsItsBytes()
        {
            AreaDuplicator.TryDuplicate(_workspace, Source, "copy_area", "Copy", out _).Should().BeTrue();

            var ifo = File.ReadAllText(Path.Combine(_root, "ifo", "module.ifo.json"));
            ifo.Should().Contain("\"copy_area\"").And.Contain("\"src_area\"");
            var before = Encoding.ASCII.GetString(_ifoBefore);
            var existingEntryEnd = before.IndexOf("\"src_area\"\r\n        }", StringComparison.Ordinal) +
                                   "\"src_area\"\r\n        }".Length;
            ifo.StartsWith(before[..existingEntryEnd], StringComparison.Ordinal)
                .Should().BeTrue("the existing entry keeps its exact bytes");
        }

        [TestCase("src_area")]
        [TestCase("SRC_AREA")]
        [TestCase("has space")]
        [TestCase("")]
        [TestCase("abcdefghijklmnopq")]
        public void ARefusedResRefWritesNothing(string resRef)
        {
            AreaDuplicator.TryDuplicate(_workspace, Source, resRef, "Copy", out var error).Should().BeFalse();

            error.Should().NotBeEmpty();
            Directory.GetFiles(Path.Combine(_root, "are")).Should().HaveCount(1);
            Directory.GetFiles(Path.Combine(_root, "git")).Should().HaveCount(1);
            File.ReadAllBytes(Path.Combine(_root, "ifo", "module.ifo.json")).Should().Equal(_ifoBefore);
        }

        [Test]
        public void AResRefOnlyRegisteredInModuleIfoCountsAsTaken()
        {
            AreaDuplicator.AreaResRefIsTaken(_workspace, "src_area").Should().BeTrue();
            File.Delete(FilePath("are", Source, "are"));
            File.Delete(FilePath("git", Source, "git"));
            File.Delete(FilePath("gic", Source, "gic"));
            AreaDuplicator.AreaResRefIsTaken(_workspace, "src_area").Should().BeTrue("module.ifo still lists it");
            AreaDuplicator.AreaResRefIsTaken(_workspace, "other_area").Should().BeFalse();
        }

        [Test]
        public void AMissingSourceCompanionWritesNothing()
        {
            File.Delete(FilePath("gic", Source, "gic"));

            AreaDuplicator.TryDuplicate(_workspace, Source, "copy_area", "Copy", out var error).Should().BeFalse();

            error.Should().Contain("gic");
            File.Exists(FilePath("are", "copy_area", "are")).Should().BeFalse();
        }

        [Test]
        public async Task TheServiceAsksAgainUntilTheResRefIsFreeThenCopiesAndReportsIt()
        {
            var log = new OutputLogService();
            var context = new WorkspaceContext(root => new ModuleWorkspace(root), log);
            context.Open(_root);
            var prompts = new QueuedTextPrompts();
            prompts.Answers.Enqueue("src_area");   // taken: asked again
            prompts.Answers.Enqueue("BAD NAME");   // invalid: asked again
            prompts.Answers.Enqueue("copy_area");
            prompts.Answers.Enqueue("My Copy");
            string? opened = null;

            var result = await new AreaDuplicationService(context, prompts, log, resRef => opened = resRef)
                .RunAsync(Source, "Source");

            result.Should().Be("copy_area");
            opened.Should().Be("copy_area");
            File.Exists(FilePath("are", "copy_area", "are")).Should().BeTrue();
            prompts.Answers.Should().BeEmpty();
        }

        [Test]
        public async Task CancellingEitherPromptCopiesNothing()
        {
            var log = new OutputLogService();
            var context = new WorkspaceContext(root => new ModuleWorkspace(root), log);
            context.Open(_root);
            var prompts = new QueuedTextPrompts();
            prompts.Answers.Enqueue("copy_area");
            prompts.Answers.Enqueue(null);

            var result = await new AreaDuplicationService(context, prompts, log, _ => Assert.Fail("opened"))
                .RunAsync(Source, "Source");

            result.Should().BeNull();
            File.Exists(FilePath("are", "copy_area", "are")).Should().BeFalse();
        }
    }
}
