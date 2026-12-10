using Avalonia.Headless.NUnit;
using FluentAssertions;
using NUnit.Framework;
using Nwn.Authoring.Areas.Placement;
using Nwn.Authoring.Documents.Native;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Toolset.Avalonia.Areas;
using Nwn.Toolset.Avalonia.Fields;
using SWLOR.Toolset.Domain.GameData.Lookups;
using SWLOR.Toolset.Domain.GameData.Resources;
using SWLOR.Toolset.Domain.Render;
using SWLOR.Toolset.Domain.Workspace;
using SWLOR.Toolset.Editors;
using SWLOR.Toolset.Services;
using SWLOR.Toolset.Workspace;

namespace SWLOR.Toolset.Tests
{
    /// <summary>
    /// The inspector's Lighting card, the right-click Make static action, and the colour editors
    /// the area's light colours get.
    /// </summary>
    [TestFixture]
    public sealed class AreaLightingPanelTests
    {
        private const string AreaResRef = "prefab_space";
        private const string PlaceableResRef = "rugpitpcbl";
        private string _moduleRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _moduleRoot = Path.Combine(Path.GetTempPath(), $"swlor-lighting-panel-{Guid.NewGuid():N}");
            foreach (var folder in CorpusLocator.GffFolders)
                Directory.CreateDirectory(Path.Combine(_moduleRoot, folder));

            foreach (var folder in new[] { "are", "git", "gic" })
            {
                File.Copy(
                    Path.Combine(CorpusLocator.ModuleDirectory, folder, $"{AreaResRef}.{folder}.json"),
                    Path.Combine(_moduleRoot, folder, $"{AreaResRef}.{folder}.json"));
            }

            File.Copy(
                Path.Combine(CorpusLocator.ModuleDirectory, "utp", $"{PlaceableResRef}.utp.json"),
                Path.Combine(_moduleRoot, "utp", $"{PlaceableResRef}.utp.json"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_moduleRoot))
                Directory.Delete(_moduleRoot, recursive: true);
        }

        [AvaloniaTest]
        public async Task TheLightingCardEditsTheAreasLightColoursWithColourEditors()
        {
            var editor = await CreateEditorAsync();

            var lighting = LightingFields(editor);
            editor.PropertiesPage.CardFor("Lighting")!.Group.Fields.Should().BeSameAs(lighting,
                "the inspector card draws the page's own field editors: one undo history");
            lighting.OfType<ColorFieldViewModel>().Select(field => field.Descriptor.FieldName)
                .Should().BeEquivalentTo("SunAmbientColor", "SunDiffuseColor", "MoonAmbientColor", "MoonDiffuseColor",
                    "SunFogColor", "MoonFogColor");

            var diffuse = lighting.OfType<ColorFieldViewModel>()
                .Single(field => field.Descriptor.FieldName == "SunDiffuseColor");
            diffuse.Hex = "#FFA040";

            (await SavedRootAsync(editor, "are")).Get("SunDiffuseColor").GetInteger().Should().Be(0x0040A0FF,
                "the engine stores colours as 0x00BBGGRR");
            editor.CanUndoAre.Should().BeTrue();
            editor.UndoAreCommand.Execute(null);
            diffuse.Hex.Should().NotBe("#FFA040", "undo refreshes the card's field");
        }

        [AvaloniaTest]
        public async Task NightPreviewIsOfferedOnlyForCycleAreasAndNeverWritesTheArea()
        {
            var editor = await CreateEditorAsync();
            var cycle = LightingFields(editor).OfType<CheckFieldViewModel>()
                .Single(field => field.Descriptor.FieldName == "DayNightCycle");
            var night = LightingFields(editor).OfType<CheckFieldViewModel>()
                .Single(field => field.Descriptor.FieldName == "IsNight");

            // prefab_space is a night-only area; make it a cycle area that opens on its day colours.
            night.IsChecked = false;
            cycle.IsChecked = false;
            editor.CanPreviewNight.Should().BeFalse("a day-only area never shows its moon colours");
            cycle.IsChecked = true;
            editor.CanPreviewNight.Should().BeTrue();
            (await SavedRootAsync(editor, "are")).Get("IsNight").GetInteger().Should().Be(0);
            await WaitUntilAsync(() => editor.AreaScene?.Lighting.IsNight == false && !editor.IsBuildingScene);

            editor.PreviewNightLighting = true;
            await WaitUntilAsync(() => editor.AreaScene?.Lighting.IsNight == true && !editor.IsBuildingScene);

            editor.IsDirty.Should().BeFalse("the preview is not an edit");
            (await SavedRootAsync(editor, "are")).Get("IsNight").GetInteger().Should().Be(0);
            editor.PreviewNightLighting = false;
            await WaitUntilAsync(() => editor.AreaScene?.Lighting.IsNight == false && !editor.IsBuildingScene);
        }

        [Test]
        public void AreaDropdownsNameLightingSchemesSkyBoxesAndLoadScreens()
        {
            var lookups = RealLookups();
            var area = JsonGffDocument.Load(Path.Combine(_moduleRoot, "are", $"{AreaResRef}.are.json"));
            var choices = new SwlorAreaPropertyChoiceSource(lookups, area);

            var schemes = choices.ChoicesFor(Nwn.Authoring.Areas.Properties.AreaPropertyFieldId.LightingScheme)!;
            schemes.Should().Contain(option => option.Id == 0 && option.Display.Contains("Clear"),
                "row 0 of environment.2da is the clear exterior scheme");
            schemes.Select(option => option.Id).Should().OnlyHaveUniqueItems();

            var skies = choices.ChoicesFor(Nwn.Authoring.Areas.Properties.AreaPropertyFieldId.SkyBox)!;
            skies.Should().Contain(option => option.Id == 0 && option.Display == "None", "no sky is a real choice");
            skies.Should().Contain(option => option.Id == 1 && option.Display == "Grass Clear");

            choices.ChoicesFor(Nwn.Authoring.Areas.Properties.AreaPropertyFieldId.LoadScreenID).Should().NotBeEmpty();
            choices.ChoicesFor(Nwn.Authoring.Areas.Properties.AreaPropertyFieldId.WindPower).Should().BeNull();
        }

        [Test]
        public void AStoredIdTheTableDoesNotListStaysSelectableUnderItsNumber()
        {
            var lookups = RealLookups();
            var area = JsonGffDocument.Load(Path.Combine(_moduleRoot, "are", $"{AreaResRef}.are.json"));
            area.Root.Get("LightingScheme").SetInteger(200);
            var choices = new SwlorAreaPropertyChoiceSource(lookups, area);

            choices.ChoicesFor(Nwn.Authoring.Areas.Properties.AreaPropertyFieldId.LightingScheme)!
                .Should().ContainSingle(option => option.Id == 200)
                .Which.Display.Should().Be("200 (not in environment.2da)");
        }

        [AvaloniaTest]
        public async Task MakeStaticMarksSelectedDecorAndLeavesUsablePlaceablesDynamic()
        {
            var (decor, scripted, usable) = AddPlaceables();
            var editor = await CreateEditorAsync();
            var markers = editor.AreaScene!.Instances.Where(marker => marker.Kind == InstanceMarkerKind.Placeable).ToList();
            editor.SelectSceneSelection(new AreaSelectionPick(new[] { markers[decor], markers[scripted], markers[usable] },
                Array.Empty<(int, int)>(), ExtendSelection: false));

            editor.CanMakeSelectedPlaceablesStatic.Should().BeTrue();
            editor.MakeSelectedPlaceablesStaticCommand.Execute(null);

            var placeables = (await SavedRootAsync(editor, "git")).Get("Placeable List").Elements!;
            placeables[decor].GetIntOrNull("Static").Should().Be(1);
            placeables[scripted].GetIntOrNull("Static").Should().Be(0, "a placeable with scripts has to stay usable");
            placeables[usable].GetIntOrNull("Static").Should().Be(0, "a Useable placeable keeps working without scripts");
            editor.SceneStatus.Should().Contain("1 placeable made static").And.Contain("2 usable placeables left dynamic");
            editor.CanMakeSelectedPlaceablesStatic.Should().BeFalse("nothing selected is left to change");

            editor.UndoInstancesCommand.Execute(null);
            (await SavedRootAsync(editor, "git")).Get("Placeable List").Elements![decor].GetIntOrNull("Static").Should().Be(0);
        }

        private (int Decor, int Scripted, int Usable) AddPlaceables()
        {
            var gitPath = Path.Combine(_moduleRoot, "git", $"{AreaResRef}.git.json");
            var git = JsonGffDocument.Load(gitPath);
            var placeables = git.Root.GetOrNull("Placeable List");
            if (placeables == null)
            {
                placeables = JsonGffField.CreateList();
                git.Root.Add("Placeable List", placeables);
            }

            var blueprint = JsonGffDocument.Load(Path.Combine(_moduleRoot, "utp", $"{PlaceableResRef}.utp.json"));
            var decor = placeables.Elements!.Count;
            placeables.InsertElement(decor, InstanceFieldMap.CreateInstance(
                ResourceType.Utp, blueprint, PlaceableResRef, 4f, 6f, 0f, 0f, 1f));
            var scripted = InstanceFieldMap.CreateInstance(
                ResourceType.Utp, blueprint, PlaceableResRef, 8f, 6f, 0f, 0f, 1f);
            scripted.SetString("OnUsed", GffFieldType.ResRef, "custom_use");
            placeables.InsertElement(decor + 1, scripted);
            var usable = InstanceFieldMap.CreateInstance(
                ResourceType.Utp, blueprint, PlaceableResRef, 12f, 6f, 0f, 0f, 1f);
            usable.SetInt("Useable", GffFieldType.Byte, 1);
            placeables.InsertElement(decor + 2, usable);
            File.WriteAllBytes(gitPath, git.ToBytes());

            var gicPath = Path.Combine(_moduleRoot, "gic", $"{AreaResRef}.gic.json");
            var gicJson = JsonGffDocument.Load(gicPath);
            var gic = new GicDocument(gicJson);
            gic.InsertBlankComment("Placeable List", ResourceType.Utp, decor, expectedCount: decor + 1);
            gic.InsertBlankComment("Placeable List", ResourceType.Utp, decor + 1, expectedCount: decor + 2);
            gic.InsertBlankComment("Placeable List", ResourceType.Utp, decor + 2, expectedCount: decor + 3);
            File.WriteAllBytes(gicPath, gicJson.ToBytes());
            return (decor, decor + 1, decor + 2);
        }

        private async Task<JsonGffStruct> SavedRootAsync(AreaEditorViewModel editor, string folder)
        {
            (await editor.TrySaveAsync()).Should().BeTrue();
            return JsonGffDocument.Load(Path.Combine(_moduleRoot, folder, $"{AreaResRef}.{folder}.json")).Root;
        }

        private LookupOptionProvider RealLookups()
        {
            var haks = Path.Combine(Support.ToolsetCorpusPaths.RepositoryRoot ?? FindRepoRoot(), "SWLOR_Haks");
            var twoDa = new Domain.GameData.TwoDa.TwoDaService(Path.Combine(haks, "sw_2da"));
            var tlk = Domain.GameData.Tlk.TlkService.Load(Path.Combine(haks, "sw_tlk", "sw_tlk.tlk.json"));
            return new LookupOptionProvider(
                new WorkspaceContext(_ => throw new NotSupportedException(), new OutputLogService()),
                twoDaLookups: new TwoDaLookupService(twoDa, tlk));
        }

        private static string FindRepoRoot()
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "Build", "hakbuilder.json")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new DirectoryNotFoundException("repo root not found");
        }

        private static IReadOnlyList<FieldViewModel> LightingFields(AreaEditorViewModel editor) =>
            editor.AreaPropertyGroups.Single(group => group.Title == "Lighting").Fields;

        private async Task<AreaEditorViewModel> CreateEditorAsync()
        {
            var log = new OutputLogService();
            var resources = new ResourceIndex(null, Array.Empty<ResourceIndex.HakLayer>());
            await resources.InitializationTask;
            var editor = new AreaEditorViewModel(
                AreaResRef,
                new ModuleWorkspace(_moduleRoot),
                new LookupOptionProvider(new WorkspaceContext(_ => throw new NotSupportedException(), log)),
                gameCodeIndex: null,
                log,
                tilesetCatalog: new TilesetCatalog(resources),
                tileModelCache: new TileModelCache(resources),
                resourceIndex: resources,
                prompts: new StubPrompts());
            editor.EnsureSceneBuilt();
            await WaitUntilAsync(() => editor.AreaScene != null && !editor.IsBuildingScene);
            return editor;
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline)
                    Assert.Fail("Timed out waiting for the area scene.");

                await Task.Delay(25);
            }
        }

        private sealed class StubPrompts : IEditorPromptService
        {
            public Task<UnsavedChangesChoice> ConfirmCloseAsync(string name) =>
                Task.FromResult(UnsavedChangesChoice.Cancel);

            public Task<ExternalChangeChoice> ConfirmExternalChangeAsync(string path) =>
                Task.FromResult(ExternalChangeChoice.Cancel);

            public Task<string?> PromptForTextAsync(
                string headline, string message, string initialValue, string confirmLabel) =>
                Task.FromResult<string?>(null);

            public Task<bool> ConfirmDestructiveAsync(string headline, string message, string confirmLabel) =>
                Task.FromResult(false);
        }
    }
}
