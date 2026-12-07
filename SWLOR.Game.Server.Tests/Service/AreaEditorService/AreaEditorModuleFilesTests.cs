using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService
{
    [TestFixture]
    public class AreaEditorModuleFilesTests
    {
        private string _root;
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "swlor-area-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _folder = Path.Combine(_root, "my_area");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [Test]
        public void WriteTo_NewFolder_HoldsTheThreeFiles()
        {
            new AreaEditorModuleFiles("are 1", "git 1", "gic 1").WriteTo(_folder, "my_area");

            Assert.That(ReadExport(), Is.EqualTo(new[] { "are 1", "git 1", "gic 1" }));
            Assert.That(Directory.GetDirectories(_root).Select(Path.GetFileName), Is.EqualTo(new[] { "my_area" }));
        }

        [Test]
        public void WriteTo_ExportAgain_ReplacesEveryFile()
        {
            new AreaEditorModuleFiles("are 1", "git 1", "gic 1").WriteTo(_folder, "my_area");

            new AreaEditorModuleFiles("are 2", "git 2", "gic 2").WriteTo(_folder, "my_area");

            Assert.That(ReadExport(), Is.EqualTo(new[] { "are 2", "git 2", "gic 2" }));
            Assert.That(Directory.GetDirectories(_root).Select(Path.GetFileName), Is.EqualTo(new[] { "my_area" }),
                "nothing is left beside the export");
        }

        [Test]
        public void WriteTo_AWriteFails_LeavesTheEarlierExportWhole()
        {
            new AreaEditorModuleFiles("are 1", "git 1", "gic 1").WriteTo(_folder, "my_area");
            var written = 0;

            Assert.Throws<IOException>(() => new AreaEditorModuleFiles("are 2", "git 2", "gic 2").WriteTo(_folder, "my_area",
                (path, text) =>
                {
                    if (++written == 2) throw new IOException("the disk is full");
                    File.WriteAllText(path, text);
                }));

            Assert.That(ReadExport(), Is.EqualTo(new[] { "are 1", "git 1", "gic 1" }));
            Assert.That(Directory.GetDirectories(_root).Select(Path.GetFileName), Is.EqualTo(new[] { "my_area" }),
                "the half-written export is removed");
        }

        [Test]
        public void WriteTo_AnEarlierSwapStoppedHalfWay_PutsTheOldExportBackFirst()
        {
            new AreaEditorModuleFiles("are 1", "git 1", "gic 1").WriteTo(_folder, "my_area");
            Directory.Move(_folder, _folder + ".old");

            Assert.Throws<IOException>(() => new AreaEditorModuleFiles("are 2", "git 2", "gic 2").WriteTo(_folder, "my_area",
                (path, text) => throw new IOException("the disk is full")));

            Assert.That(ReadExport(), Is.EqualTo(new[] { "are 1", "git 1", "gic 1" }));
        }

        private string[] ReadExport()
        {
            return new[] { "are", "git", "gic" }
                .Select(kind => File.ReadAllText(Path.Combine(_folder, $"my_area.{kind}.json")))
                .ToArray();
        }
    }
}
