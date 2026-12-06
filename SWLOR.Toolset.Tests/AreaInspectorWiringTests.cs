using System.Numerics;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using FluentAssertions;
using NUnit.Framework;
using Nwn.Authoring.Areas.Editing;
using Nwn.Authoring.Areas.Placement;
using Nwn.Authoring.Areas.Properties;
using Nwn.Authoring.Documents.Native;
using Nwn.Authoring.Documents.NimGff;
using Nwn.Preview.Areas;
using Nwn.Toolset.Avalonia.Areas;
using Nwn.Toolset.Avalonia.Areas.Inspector;
using Nwn.Toolset.Avalonia.Areas.Tiles;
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
    /// The area editor's inspector wiring: the area audio choices, the inspector following the
    /// selection, resizing, trigger drawing, Ctrl+wheel scaling, duplicating and hiding kinds.
    /// </summary>
    [TestFixture]
    public sealed class AreaInspectorWiringTests
    {
        private const string AreaResRef = "prefab_space";
        private const string PlaceableResRef = "rugpitpcbl";
        private const string TriggerResRef = "pitfalltrap";
        private string _moduleRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _moduleRoot = Path.Combine(Path.GetTempPath(), $"swlor-area-inspector-{Guid.NewGuid():N}");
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
            File.Copy(
                Path.Combine(CorpusLocator.ModuleDirectory, "utt", $"{TriggerResRef}.utt.json"),
                Path.Combine(_moduleRoot, "utt", $"{TriggerResRef}.utt.json"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_moduleRoot))
                Directory.Delete(_moduleRoot, recursive: true);
        }

        [Test]
        public void AudioDropdownsNameMusicAmbientSoundAndEnvironmentPresets()
        {
            var lookups = RealLookups();
            var area = Load("are");
            var git = Load("git");

            new SwlorAreaPropertyChoiceSource(lookups, area).ChoicesFor(AreaPropertyFieldId.MusicDay)
                .Should().BeNull("without the .git there is nowhere to read the music from");

            var choices = new SwlorAreaPropertyChoiceSource(lookups, area, git);
            var music = choices.ChoicesFor(AreaPropertyFieldId.MusicDay)!;
            music.First().Should().Be(new LookupOption(0, "(none)", ShowId: false), "row 0 turns the music off");
            music.Should().Contain(option => option.Id == 1);
            music.Select(option => option.Id).Should().OnlyHaveUniqueItems();
            choices.ChoicesFor(AreaPropertyFieldId.MusicBattle).Should().BeEquivalentTo(music);

            var ambient = choices.ChoicesFor(AreaPropertyFieldId.AmbientSndNight)!;
            ambient.First().Id.Should().Be(0);
            ambient.Should().HaveCountGreaterThan(10);

            choices.ChoicesFor(AreaPropertyFieldId.EnvAudio)!
                .Should().Contain(option => option.Id == 0, "soundeax.2da row 0 is the generic preset, a real choice");
        }

        [Test]
        public void AStoredMusicIdTheTableDoesNotListStaysSelectableUnderItsNumber()
        {
            var git = Load("git");
            git.Root.Get("AreaProperties").Struct!.Get("MusicDay").SetInteger(9999);

            new SwlorAreaPropertyChoiceSource(RealLookups(), Load("are"), git)
                .ChoicesFor(AreaPropertyFieldId.MusicDay)!
                .Should().ContainSingle(option => option.Id == 9999)
                .Which.Display.Should().Be("9999 (not in ambientmusic.2da)");
        }

        [AvaloniaTest]
        public async Task AVolumeSetJustBeforeASaveIsSavedInTheGit()
        {
            var editor = await CreateEditorAsync();
            var audio = editor.AreaPropertyGroups.Single(group => group.Id == nameof(AreaPropertyGroupId.Audio)).Fields;
            var volume = audio.OfType<SliderFieldViewModel>().Single(field => field.Descriptor.FieldName == "AmbientSndDayVol");

            volume.Value = 51;
            (await SavedRootAsync(editor, "git")).Get("AreaProperties").Struct!.GetIntOrNull("AmbientSndDayVol")
                .Should().Be(51, "the slider's pending write is committed by the save");

            editor.UndoInstancesCommand.Execute(null);
            volume.Value.Should().NotBe(51, "the volume lives in the .git, so the instance undo takes it back");
        }

        [AvaloniaTest]
        public async Task PickingAnObjectOrATileShowsItsInspectorTab()
        {
            AddPlaceable(14f, 6f);
            var editor = await CreateEditorAsync(new FakeLightColors());
            editor.HasTileInspector.Should().BeTrue();
            editor.InspectorTab.Should().Be(AreaInspectorTab.Area, "an area opens on its settings");

            editor.SelectSceneInstance(Placeables(editor)[0]);
            editor.InspectorTab.Should().Be(AreaInspectorTab.Selection);
            editor.SelectedSection.Should().BeSameAs(editor.SectionFor(ResourceType.Utp));

            // A map click raises the object pick (none) before the tile pick, as the viewport does.
            editor.SelectSceneInstance(null);
            editor.SelectTile((0, 0));
            editor.InspectorTab.Should().Be(AreaInspectorTab.Tile);
            editor.SelectedSection.Should().BeNull("an object and a tile are never selected together");
            editor.TileInspector!.HasSelection.Should().BeTrue();
        }

        [AvaloniaTest]
        public async Task ShrinkingTheAreaMovesItsObjectsAndSavesThem()
        {
            AddPlaceable(14f, 6f);
            var editor = await CreateEditorAsync();
            editor.AreaSize.Should().Be((16, 16));
            editor.PreviewResize(15, 16, AreaResizeAnchor.East)!.RemovedTileCount.Should().Be(16);

            editor.ResizeArea(15, 16, AreaResizeAnchor.East).Should().Be(AreaTileEditOutcome.Changed);

            editor.AreaSize.Should().Be((15, 16));
            editor.IsDirty.Should().BeTrue();
            editor.SectionFor(ResourceType.Utp)!.Rows[0].X.Should().BeApproximately(4f, 0.001f,
                "cutting the west column moves everything 10 m west");
            var placeable = (await SavedRootAsync(editor, "git")).Get("Placeable List").Elements![0];
            InstanceFieldMap.GetPosition(ResourceType.Utp, placeable).X.Should().BeApproximately(4f, 0.001f,
                "the .git the resize moved is saved even though its own history never saw the edit");
            editor.IsDirty.Should().BeFalse();

            editor.UndoAreCommand.Execute(null);
            editor.AreaSize.Should().Be((16, 16));
            editor.SectionFor(ResourceType.Utp)!.Rows[0].X.Should().BeApproximately(14f, 0.001f);
            editor.IsDirty.Should().BeTrue("undoing the resize moved the saved objects back");
        }

        [AvaloniaTest]
        public async Task ATriggerFromThePaletteIsDrawnAndPlacedAsOneUndoStep()
        {
            var editor = await CreateEditorAsync();
            string? requested = null;
            editor.TriggerDrawRequested += resRef => requested = resRef;

            editor.ArmPlacement(ResourceType.Utt, TriggerResRef, Shell.Panels.PaletteSource.Custom).Should().BeTrue();
            requested.Should().Be(TriggerResRef);
            editor.IsTriggerDrawPending.Should().BeTrue();
            editor.IsPlacementPending.Should().BeFalse("a trigger is drawn, not dropped");

            editor.CommitTriggerPolygon(new[]
            {
                new Vector3(10, 10, 0), new Vector3(20, 10, 0), new Vector3(20, 16, 0), new Vector3(10, 16, 0),
            }).Should().BeTrue();
            editor.IsBuildingScene.Should().BeFalse("one marker joins the scene; the area is not rebuilt");
            editor.SelectedSceneInstance.Should().NotBeNull("the new trigger is selected, like any placement");
            editor.SelectedSceneInstance!.Kind.Should().Be(InstanceMarkerKind.Trigger);
            await Task.Delay(600);
            editor.SelectedSceneInstance?.Kind.Should().Be(InstanceMarkerKind.Trigger,
                "the edit's own debounced refresh must not rebuild and drop the selection");

            var triggers = (await SavedRootAsync(editor, "git")).Get("TriggerList").Elements!;
            triggers.Should().ContainSingle();
            InstanceFieldMap.GetPosition(ResourceType.Utt, triggers[0]).X.Should().BeApproximately(15f, 0.001f);
            InstanceFieldMap.GetTriggerGeometry(triggers[0]).Should().HaveCount(4);
            editor.IsTriggerDrawPending.Should().BeFalse();

            editor.UndoInstancesCommand.Execute(null);
            editor.SectionFor(ResourceType.Utt)!.Rows.Should().BeEmpty("placing and shaping the trigger is one step");
        }

        [AvaloniaTest]
        public async Task TheShellCancelsAnArmedTriggerDrawForEscapeOutsideTheMap()
        {
            var editor = await CreateEditorAsync();
            var ended = 0;
            editor.TriggerDrawEnded += () => ended++;
            editor.ArmPlacement(ResourceType.Utt, TriggerResRef, Shell.Panels.PaletteSource.Custom).Should().BeTrue();

            ((Shell.Panels.IAreaPlacementTarget)editor).CancelPendingPlacement().Should().BeTrue();

            editor.IsTriggerDrawPending.Should().BeFalse();
            ended.Should().Be(1, "the map is told to drop its outline");
            ((Shell.Panels.IAreaPlacementTarget)editor).CancelPendingPlacement().Should().BeFalse("nothing is armed now");
        }

        [AvaloniaTest]
        public async Task EscapeInTheInspectorEndsAnArmedTriggerDraw()
        {
            var editor = await CreateEditorAsync();
            var view = new AreaEditorView { DataContext = editor };
            var window = new Avalonia.Controls.Window { Width = 1200, Height = 850, Content = view };
            try
            {
                window.Show();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                editor.ArmPlacement(ResourceType.Utt, TriggerResRef, Shell.Panels.PaletteSource.Custom).Should().BeTrue();
                editor.IsTriggerDrawPending.Should().BeTrue();

                var inspector = Avalonia.Controls.ControlExtensions.FindControl<AreaInspectorPanel>(view, "Inspector")!;
                var escape = new Avalonia.Input.KeyEventArgs
                {
                    RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent,
                    Key = Avalonia.Input.Key.Escape,
                };
                inspector.RaiseEvent(escape);

                escape.Handled.Should().BeTrue();
                editor.IsTriggerDrawPending.Should().BeFalse("Escape outside the map still ends the draw");
                editor.CommitTriggerPolygon(new[]
                {
                    new Vector3(10, 10, 0), new Vector3(20, 10, 0), new Vector3(20, 16, 0),
                }).Should().BeFalse("a cancelled draw places nothing");
            }
            finally
            {
                window.Close();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }
        }

        [AvaloniaTest]
        public async Task CtrlWheelScalingWritesTheVisualTransform()
        {
            AddPlaceable(14f, 6f);
            var editor = await CreateEditorAsync();

            editor.ScaleSelection(new[] { new InstanceScaleChange(Placeables(editor)[0], 1.5f) }).Should().BeTrue();

            var placeable = (await SavedRootAsync(editor, "git")).Get("Placeable List").Elements![0];
            InstanceVisualTransform.Read(placeable).ScaleX.Should().BeApproximately(1.5, 0.0001);
            editor.UndoInstancesCommand.Execute(null);
            (await SavedRootAsync(editor, "git")).Get("Placeable List").Elements![0]
                .GetOrNull("VisualTransform").Should().BeNull("undo leaves the untouched instance as it was");
        }

        [AvaloniaTest]
        public async Task DuplicatePlacesACopyAMetreAwayAndLeavesTheClipboardAlone()
        {
            AddPlaceable(14f, 6f);
            var editor = await CreateEditorAsync();
            editor.SelectSceneInstance(Placeables(editor)[0]);
            editor.CanPasteSelection.Should().BeFalse();
            editor.CanDuplicateSelection.Should().BeTrue();

            editor.DuplicateSelectedSceneInstances().Should().BeTrue();

            var rows = editor.SectionFor(ResourceType.Utp)!.Rows;
            rows.Should().HaveCount(2);
            rows[1].X.Should().BeApproximately(15f, 0.001f);
            rows[1].Y.Should().BeApproximately(7f, 0.001f);
            editor.CanPasteSelection.Should().BeFalse("duplicating is not copying");
        }

        [AvaloniaTest]
        public async Task HidingAKindDropsItsSelection()
        {
            AddPlaceable(14f, 6f);
            var editor = await CreateEditorAsync();
            editor.SelectSceneInstance(Placeables(editor)[0]);

            editor.SetInstanceKindHidden(ResourceType.Utp, true);

            editor.HiddenInstanceKinds.Should().Contain(InstanceMarkerKind.Placeable);
            editor.IsInstanceKindHidden(ResourceType.Utp).Should().BeTrue();
            editor.SelectedSceneInstance.Should().BeNull("nothing invisible stays selected");
            editor.IsDirty.Should().BeFalse("hiding is a view choice, not an edit");
        }

        [AvaloniaTest]
        public async Task MakingABlueprintFromAnObjectPointsTheObjectAtIt()
        {
            AddPlaceable(14f, 6f);
            ResourceType? madeType = null;
            var editor = await CreateEditorAsync(createBlueprint: (type, _) =>
            {
                madeType = type;
                return "rug_custom";
            });
            editor.SelectSceneInstance(Placeables(editor)[0]);

            editor.CreateBlueprintFromSelectedInstance().Should().BeTrue();

            madeType.Should().Be(ResourceType.Utp);
            editor.SectionFor(ResourceType.Utp)!.Rows[0].TemplateResRef.Should().Be("rug_custom");
            editor.CanUndoInstances.Should().BeTrue("re-pointing the object is an undoable edit");
        }

        [AvaloniaTest]
        public async Task MakingABlueprintFromAnObjectWithNoTemplateFieldAddsTheLink()
        {
            AddPlaceable(14f, 6f, withTemplateField: false);
            var editor = await CreateEditorAsync(createBlueprint: (_, _) => "rug_custom");
            editor.SelectSceneInstance(Placeables(editor)[0]);

            editor.CreateBlueprintFromSelectedInstance().Should().BeTrue();

            var saved = await SavedRootAsync(editor, "git");
            saved.Get("Placeable List").Elements![0].GetStringOrNull("TemplateResRef")
                .Should().Be("rug_custom", "the missing field is added, not skipped");
        }

        private static IReadOnlyList<InstanceMarker> Placeables(AreaEditorViewModel editor) =>
            editor.AreaScene!.Instances.Where(marker => marker.Kind == InstanceMarkerKind.Placeable).ToList();

        private JsonGffDocument Load(string folder) =>
            JsonGffDocument.Load(Path.Combine(_moduleRoot, folder, $"{AreaResRef}.{folder}.json"));

        private void AddPlaceable(float x, float y, bool withTemplateField = true)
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
            var index = placeables.Elements!.Count;
            placeables.InsertElement(index, InstanceFieldMap.CreateInstance(
                ResourceType.Utp, blueprint, PlaceableResRef, x, y, 0f, 0f, 1f));
            if (!withTemplateField)
                placeables.Elements[index].Remove("TemplateResRef");
            File.WriteAllBytes(gitPath, git.ToBytes());

            var gicPath = Path.Combine(_moduleRoot, "gic", $"{AreaResRef}.gic.json");
            var gicJson = JsonGffDocument.Load(gicPath);
            new GicDocument(gicJson).InsertBlankComment("Placeable List", ResourceType.Utp, index, expectedCount: index + 1);
            File.WriteAllBytes(gicPath, gicJson.ToBytes());
        }

        private async Task<JsonGffStruct> SavedRootAsync(AreaEditorViewModel editor, string folder)
        {
            (await editor.TrySaveAsync()).Should().BeTrue();
            return Load(folder).Root;
        }

        private async Task<AreaEditorViewModel> CreateEditorAsync(
            ITileLightColorSource? lightColors = null,
            Func<ResourceType, JsonGffStruct, string?>? createBlueprint = null)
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
                prompts: new StubPrompts(),
                tileLightColors: lightColors,
                createBlueprintFromInstance: createBlueprint);
            editor.EnsureSceneBuilt();
            await WaitUntilAsync(() => editor.AreaScene != null && !editor.IsBuildingScene);
            return editor;
        }

        private LookupOptionProvider RealLookups()
        {
            var haks = Path.Combine(CorpusLocator.RepositoryRoot, "SWLOR_Haks");
            var twoDa = new Domain.GameData.TwoDa.TwoDaService(Path.Combine(haks, "sw_2da"));
            var tlk = Domain.GameData.Tlk.TlkService.Load(Path.Combine(haks, "sw_tlk", "sw_tlk.tlk.json"));
            return new LookupOptionProvider(
                new WorkspaceContext(_ => throw new NotSupportedException(), new OutputLogService()),
                sounds: new SoundService(twoDa, tlk),
                twoDaLookups: new TwoDaLookupService(twoDa, tlk));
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

        private sealed class FakeLightColors : ITileLightColorSource
        {
            public IReadOnlyList<TileLightColor> GetColors() => new[]
            {
                new TileLightColor(0, "Black", Colors.Black),
                new TileLightColor(1, "White", Colors.White),
            };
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
