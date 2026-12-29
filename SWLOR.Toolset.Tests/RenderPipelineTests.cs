using System.Security.Cryptography;
using FluentAssertions;
using Nwn.Formats.Mtr;
using NUnit.Framework;
using Nwn.Formats.NativeModels;
using Nwn.Preview.Pixels;
using Nwn.Preview.Scene;
using SWLOR.Toolset.Domain.GameData.Resources;
using SWLOR.Toolset.Domain.GameData.Tilesets;
using Nwn.Formats.Tilesets;
using Nwn.Authoring.Areas.Tiles;
using SWLOR.Toolset.Domain.Render;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using Nwn.Preview.Areas;
using Nwn.Toolset.Avalonia.Areas;
using SWLOR.Toolset.Viewport;

namespace SWLOR.Toolset.Tests
{
    /// <summary>
    /// Coverage for the WP4.2 Domain-level render pipeline: <see cref="MdlMeshBuilder"/>,
    /// <see cref="TextureLoader"/>, <see cref="TxiInfo"/>, and <see cref="MaterialResolver"/>.
    /// Mirrors the repo-hak-only fixture pattern established by <see cref="ResourceIndexTests"/>
    /// and <see cref="SetParserTests"/> so everything here runs deterministically without
    /// depending on a local NWN:EE install.
    /// </summary>
    public class RenderPipelineTests
    {
        private static string RepoRoot
        {
            get
            {
                var current = new DirectoryInfo(AppContext.BaseDirectory);
                while (current != null)
                {
                    var hakBuilderConfig = Path.Combine(current.FullName, "Build", "hakbuilder.json");
                    var haksDirectory = Path.Combine(current.FullName, "SWLOR_Haks");
                    if (File.Exists(hakBuilderConfig) && Directory.Exists(haksDirectory))
                        return current.FullName;

                    current = current.Parent;
                }

                throw new DirectoryNotFoundException(
                    "Could not locate the repository root (Build/hakbuilder.json + SWLOR_Haks) from the test context.");
            }
        }

        private static string HakBuilderConfigPath => Path.Combine(RepoRoot, "Build", "hakbuilder.json");

        private static string HaksDirectory =>
            Environment.GetEnvironmentVariable("SWLOR_TEST_HAKS_ROOT") ??
            Path.Combine(RepoRoot, "SWLOR_Haks");

        private static ResourceIndex BuildHakOnlyIndex() =>
            ResourceIndex.FromHakBuilderConfig(HakBuilderConfigPath, HaksDirectory);

        // Tileset directories chosen for variety (dungeon/castle/crypt/mine/city interiors),
        // each contributing several distinct tile models toward the >= 20 sample requirement.
        private static readonly string[] SampleTilesetFiles =
        {
            "sw_t_dungeon/tde01.set",
            "sw_t_castle1/tic01.set",
            "sw_t_crypt/tdc01.set",
            "sw_t_mine/tdm01.set",
            "sw_t_cityext/tcn01.set"
        };

        /// <summary>
        /// Collects a deterministic sample of at least 20 distinct tile model resrefs by parsing
        /// several .set tileset files (via the WP2.2 <see cref="SetFileParser"/>) and taking each
        /// tileset's distinct, non-blank <c>Model</c> values in file order.
        /// </summary>
        private static IReadOnlyList<string> GetSampleModelResRefs()
        {
            var resRefs = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var relativeSetPath in SampleTilesetFiles)
            {
                var setPath = Path.Combine(HaksDirectory, relativeSetPath.Replace('/', Path.DirectorySeparatorChar));
                var tileset = SetFileParser.ParseFile(setPath);

                var takenFromThisTileset = 0;
                foreach (var tile in tileset.Tiles)
                {
                    if (string.IsNullOrWhiteSpace(tile.Model))
                        continue;
                    if (!seen.Add(tile.Model))
                        continue;

                    resRefs.Add(tile.Model);
                    takenFromThisTileset++;
                    if (takenFromThisTileset >= 6)
                        break;
                }
            }

            return resRefs;
        }

        [Test]
        public void MdlMeshBuilder_ForSampleOfCorpusTileModels_BuildsValidGeometryForEveryModel()
        {
            var modelResRefs = GetSampleModelResRefs();
            modelResRefs.Count.Should().BeGreaterThanOrEqualTo(20, "the sample must cover at least 20 distinct MDL models");

            // Tile geometry referenced by a .set file's "Model=" key is frequently inherited
            // unchanged from the base-game tileset (e.g. tde01_a13_01.mdl lives in nwn_base's
            // BIF, not in sw_t_dungeon's loose-file hak) - SWLOR's hak only overrides/adds a
            // subset of tiles. A hak-only index therefore can't resolve most sampled models, so
            // this test needs the base game layer too; per WP2.3's established pattern, skip
            // gracefully if no local NWN:EE install is found instead of failing the build.
            var installPath = NwnInstallLocator.Locate();
            if (installPath == null)
            {
                Assert.Ignore("No local NWN:EE installation was found (Steam/GOG); skipping base-game-backed tile model sample test.");
                return;
            }

            var dataDirectory = Path.Combine(installPath, "data");
            var keyPath = Path.Combine(dataDirectory, "nwn_base.key");
            if (!File.Exists(keyPath))
            {
                Assert.Ignore($"NWN install found at '{installPath}' but no nwn_base.key under its data directory; skipping.");
                return;
            }

            var baseLayer = KeyBifCatalog.Load(dataDirectory);
            var index = ResourceIndex.FromHakBuilderConfig(HakBuilderConfigPath, HaksDirectory, baseLayer);
            var reader = new MdlReader();

            var modelsWithNoVisibleMesh = new List<string>();
            var totalMeshesBuilt = 0;

            foreach (var resRef in modelResRefs)
            {
                var identity = new ResourceIdentity(resRef, ResourceIdentity.TypeFromExtension("mdl"));
                index.TryLookup(identity, out var handle).Should().BeTrue($"'{resRef}.mdl' should resolve through the hak layers or the base game");

                var bytes = handle.GetBytes();
                bytes.Should().NotBeEmpty();

                MdlModel model = null!;
                RenderModel renderModel = null!;

                Action parseAndBuild = () =>
                {
                    model = reader.Parse(bytes);
                    renderModel = MdlMeshBuilder.Build(model);
                };
                parseAndBuild.Should().NotThrow($"parsing and mesh-building '{resRef}.mdl' must not throw");

                if (renderModel.Meshes.Count == 0)
                {
                    modelsWithNoVisibleMesh.Add(resRef);
                    continue;
                }

                foreach (var mesh in renderModel.Meshes)
                {
                    totalMeshesBuilt++;

                    mesh.VertexCount.Should().BeGreaterThan(0, $"'{resRef}' mesh '{mesh.NodeName}' should have vertices");
                    mesh.Indices.Length.Should().BeGreaterThan(0, $"'{resRef}' mesh '{mesh.NodeName}' should have face indices");
                    (mesh.Indices.Length % 3).Should().Be(0, "indices are emitted as whole triangles");

                    foreach (var vertexIndex in mesh.Indices)
                    {
                        vertexIndex.Should().BeInRange(0, mesh.VertexCount - 1,
                            $"'{resRef}' mesh '{mesh.NodeName}' has a face index out of vertex bounds");
                    }

                    if (mesh.Normals.Length > 0)
                        mesh.Normals.Length.Should().Be(mesh.VertexCount * 3, "normals, when present, are parallel to positions");

                    if (mesh.TexCoords.Length > 0)
                        mesh.TexCoords.Length.Should().Be(mesh.VertexCount * 2, "UVs, when present, are parallel to positions");
                }
            }

            TestContext.Out.WriteLine(
                $"Sampled {modelResRefs.Count} models, built {totalMeshesBuilt} visible meshes total. " +
                $"{modelsWithNoVisibleMesh.Count} model(s) had no visible trimesh: {string.Join(", ", modelsWithNoVisibleMesh)}");

            totalMeshesBuilt.Should().BeGreaterThan(0, "at least one model in the sample must produce visible geometry");
        }

        /// <summary>Decodes an existing uncompressed corpus texture and verifies its reported dimensions.</summary>
        [Test]
        public void TextureLoader_LoadTga_ForKnownCorpusTexture_DecodesToReportedDimensions()
        {
            var index = BuildHakOnlyIndex();

            // A plain (non-BioWare-DDS) TGA texture used by the dungeon tileset.
            var image = TextureLoader.LoadTga(index, "zde01_sewer01");

            image.Should().NotBeNull();
            image!.Width.Should().BeGreaterThan(0);
            image.Height.Should().BeGreaterThan(0);
            image.Pixels.Length.Should().Be(image.Width * image.Height * 4);
            image.SourceFormat.Should().Be(TextureSourceFormat.Tga);
        }

        [Test]
        public void TextureLoader_LoadDds_ForKnownBiowareFormatCorpusTexture_DecodesToReportedDimensions()
        {
            var index = BuildHakOnlyIndex();

            // ad_btllady.dds ships in sw_cr_creature and is in BioWare's proprietary DDS format
            // (no "DDS " magic; header is width=512, height=512, channels=4 -> DXT5).
            var image = TextureLoader.LoadDds(index, "ad_btllady");

            image.Should().NotBeNull();
            image!.Width.Should().Be(512);
            image.Height.Should().Be(512);
            image.Pixels.Length.Should().Be(image.Width * image.Height * 4);
            image.SourceFormat.Should().Be(TextureSourceFormat.Dds);
        }

        [Test]
        public void TextureLoader_LoadDds_ForNativeTintAti2MatchesIndependentCanonicalPixels()
        {
            var index = BuildHakOnlyIndex();
            var identity = new ResourceIdentity(
                "tm_e99bcc752e32b",
                ResourceIdentity.TypeFromExtension("dds"));
            index.TryLookup(identity, out var handle).Should().BeTrue(
                "the explicit SWLOR_HAKS_ROOT fixture contains the pfa0 chest tint mask");
            var source = handle.GetBytes();
            Convert.ToHexStringLower(SHA256.HashData(source)).Should().Be(
                "40f5b64a6c8b5e03fdf625cc4da881a1e30a34df84f2934ad1d545c7aea10e6e",
                "the independent BC5 decode oracle is tied to this exact native resource");

            var image = TextureLoader.LoadDds(
                index,
                "tm_e99bcc752e32b",
                Nwn.Preview.Dds.DdsStoredRowOrder.BottomUp);

            image.Should().NotBeNull();
            image!.Width.Should().Be(512);
            image.Height.Should().Be(512);
            image.Pixels.Length.Should().Be(512 * 512 * 4);
            Convert.ToHexStringLower(SHA256.HashData(image.Pixels)).Should().Be(
                "c3def9de95a0b41bc28765529d2299d03b387b4e0f98e73e33ee538a7a995541",
                "ATI2 RG must be decoded and standard NWN rows normalized bottom-up to top-down");
            image.Pixels.Where((_, index) => index % 4 == 2).Should().OnlyContain(channel => channel == 0);
            image.Pixels.Where((_, index) => index % 4 == 3).Should().OnlyContain(channel => channel == 255);
        }

        [Test]
        public void TintMapTextureRenderer_ComposesNativeChestMaterialThroughSharedAti2Decoder()
        {
            var index = BuildHakOnlyIndex();
            var material = MaterialResolver.TryParseMaterial(index, "pfh0_chest001");

            material.Should().NotBeNull();
            material!.RawShaderBindings.Should().ContainKey("customshaderFS").WhoseValue
                .Should().Be("fs_plt_tinter");
            MaterialResolver.GetTexture(material, 7).Should().Be("tm_e99bcc752e32b");

            var image = TintMapTextureRenderer.Render(
                index,
                "pfh0_chest001",
                material,
                new Dictionary<int, int>(),
                new Dictionary<string, int>());

            image.Should().NotBeNull("the native ATI2 mask and palette resolve through the SWLOR resource index");
            image!.Width.Should().Be(512);
            image.Height.Should().Be(512);
            image.Pixels.Length.Should().Be(512 * 512 * 4);
            image.Pixels.Where((_, offset) => offset % 4 == 3).Should().OnlyContain(alpha => alpha == 255);
        }

        [Test]
        public void TextureLoader_LoadPlt_ForKnownCorpusTexture_DecodesToReportedDimensions()
        {
            var index = BuildHakOnlyIndex();

            // 3D material PLTs are converted to tint maps, while dynamic inventory icons remain
            // PLTs so their colors continue to follow the item's palette rows. Palette TGAs
            // (pal_skin01 etc.) ship only in the base game BIF, not in SWLOR_Haks, so this
            // hak-only index falls back to grayscale; decoding and dimensions are asserted here.
            var image = TextureLoader.LoadPlt(index, "ihelm_015");

            image.Should().NotBeNull();
            image!.Width.Should().BeGreaterThan(0);
            image.Height.Should().BeGreaterThan(0);
            image.Pixels.Length.Should().Be(image.Width * image.Height * 4);
            image.SourceFormat.Should().Be(TextureSourceFormat.Plt);
        }

        [Test]
        public void TextureLoader_Load_WhenResourceMissing_ReturnsNull()
        {
            var index = BuildHakOnlyIndex();

            TextureLoader.Load(index, "definitely_not_a_real_texture_12345").Should().BeNull();
        }

        [Test]
        public void TxiInfo_Parse_EnvMapAndAlphaMean_MatchesRealCorpusFile()
        {
            var path = Path.Combine(HaksDirectory, "sw_cr_creature", "hp_brain_jar.txi");
            File.Exists(path).Should().BeTrue();

            var info = TxiInfo.Parse(File.ReadAllText(path));

            info.EnvMapTexture.Should().Be("TTR01__ref01");
            info.AlphaMean.Should().NotBeNull();
            info.AlphaMean!.Value.Should().BeApproximately(0.364f, 0.0001f);
            info.HasTransparencyHint.Should().BeTrue();
        }

        [Test]
        public void TxiInfo_Parse_PunchthroughBlending_MatchesRealCorpusFile()
        {
            var path = Path.Combine(HaksDirectory, "sw_plc", "ct01_treefol08.txi");
            File.Exists(path).Should().BeTrue();

            var info = TxiInfo.Parse(File.ReadAllText(path));

            info.Blending.Should().Be(TxiBlendMode.PunchThrough);
            info.HasTransparencyHint.Should().BeTrue();
        }

        /// <summary>Reads cube-map metadata from the current forest sky texture sidecar.</summary>
        [Test]
        public void TxiInfo_Parse_Cube_MatchesRealCorpusFile()
        {
            var path = Path.Combine(HaksDirectory, "sw_t_cepforest", "ztall_sky.txi");
            File.Exists(path).Should().BeTrue();

            var info = TxiInfo.Parse(File.ReadAllText(path));

            info.Cube.Should().BeTrue();
        }

        [Test]
        public void TxiInfo_Parse_UnknownKeysAreIgnoredWithoutThrowing()
        {
            const string content = "somefuturekey somevalue\nblending additive\nchannelscale 0\n0\n0\n0\n0\n";

            Action parse = () =>
            {
                var info = TxiInfo.Parse(content);
                info.Blending.Should().Be(TxiBlendMode.Additive);
            };

            parse.Should().NotThrow();
        }

        [Test]
        public void MaterialResolver_Parse_InlineSample_ExtractsRenderHintAndTexture0()
        {
            const string sample =
                "// Renderhint\n" +
                "renderhint NormalAndSpecMapped\n" +
                "\n" +
                "// Textures\n" +
                "texture0 hutt_hbody\n";

            var material = MaterialResolver.Parse(sample);

            material.RenderHint.Should().Be("NormalAndSpecMapped");
            MaterialResolver.GetTexture(material, 0).Should().Be("hutt_hbody");
        }

        [Test]
        public void MaterialResolver_Parse_MultiTextureAndCustomShaderSample_ExtractsAllSlots()
        {
            const string sample =
                "renderhint Legacy\n" +
                "texture0 base_diffuse\n" +
                "texture1 base_normal\n" +
                "customshaderVSH my_vertex_shader\n" +
                "customshaderPSH my_pixel_shader\n" +
                "parameter float useTexture1Alpha 1.0\n" +
                "someunknownparam 1.0\n";

            var material = MaterialResolver.Parse(sample);

            material.RenderHint.Should().Be("Legacy");
            MaterialResolver.GetTexture(material, 0).Should().Be("base_diffuse");
            MaterialResolver.GetTexture(material, 1).Should().Be("base_normal");
            material.RawShaderBindings.Should().ContainKey("customshaderVSH").WhoseValue.Should().Be("my_vertex_shader");
            material.RawShaderBindings.Should().ContainKey("customshaderPSH").WhoseValue.Should().Be("my_pixel_shader");
            material.Parameters["useTexture1Alpha"].TypeName.Should().Be("float");
            material.Parameters["useTexture1Alpha"].RawValues.Should().Equal("1.0");
            MaterialResolver.GetAlphaSource(material).Should().Be(new MtrAlphaSource("base_normal", UsesRedChannel: false));
            MaterialResolver.GetAlphaSource(material)!.Value.Cutoff.Should().Be(0.2f);
            MaterialResolver.GetAlphaSource(material)!.Value.ByteCutoff.Should().Be(51);
            material.UnrecognizedDirectives.Should().ContainSingle(item => item.Text.Contains("someunknownparam"));
        }

        [Test]
        public void MaterialResolver_Texture9AlphaUsesRedChannel()
        {
            const string sample =
                "texture9 cutout_mask\n" +
                "parameter float useTexture9Alpha 1.0\n";

            var material = MaterialResolver.Parse(sample);

            MaterialResolver.GetAlphaSource(material).Should().Be(new MtrAlphaSource("cutout_mask", UsesRedChannel: true));
            MaterialResolver.GetAlphaSource(material)!.Value.Cutoff.Should().Be(0.3f);
            MaterialResolver.GetAlphaSource(material)!.Value.ByteCutoff.Should().Be(77);
        }

        [Test]
        public void MaterialResolver_Parse_RealCorpusMtrFile_MatchesFileContents()
        {
            // Located by name rather than by hak folder: the haks reorganise periodically
            // (this file has already moved from sw_cr_creature to sw_cr_vehicle), and what the
            // test cares about is that a real shipped .mtr parses, not where it currently lives.
            var path = Directory
                .EnumerateFiles(HaksDirectory, "c_huttbomb1.mtr", SearchOption.AllDirectories)
                .FirstOrDefault();
            path.Should().NotBeNull("c_huttbomb1.mtr must ship in one of the haks");

            var material = MaterialResolver.Parse(File.ReadAllText(path!));

            material.RenderHint.Should().Be("NormalAndSpecMapped");
            MaterialResolver.GetTexture(material, 0).Should().Be("hutt_hbody");
        }

        [Test]
        public void MaterialResolver_ResolveDiffuseTextureName_WhenMtrExistsInIndex_ReturnsTexture0()
        {
            var index = BuildHakOnlyIndex();

            // c_huttbomb1.mtr ships in the haks (confirmed above) and declares texture0
            // "hutt_hbody" - resolving the mesh/material name "c_huttbomb1" should follow the
            // material to its diffuse texture rather than passing the bare name through.
            var resolved = MaterialResolver.ResolveDiffuseTextureName(index, "c_huttbomb1");

            resolved.Should().Be("hutt_hbody");
        }

        [Test]
        public void MaterialResolver_ResolveDiffuseTextureName_WhenNoMtrExists_PassesNameThrough()
        {
            var index = BuildHakOnlyIndex();

            var resolved = MaterialResolver.ResolveDiffuseTextureName(index, "zde01_wall9k1");

            resolved.Should().Be("zde01_wall9k1");
        }

        [Test]
        public void MaterialResolver_ResolveMaterialMaps_MtrDeclaresNormalAndSpecular_ReturnsAllThree()
        {
            var index = BuildHakOnlyIndex();

            // fishing_rod.mtr ships in the haks declaring texture0 fishing_rod,
            // texture1 fishing_rod_n, texture2 fishing_rod_s, texture3 fishing_rod_r
            // (plus literal "null" placeholders in texture4/5, which must be ignored).
            var maps = MaterialResolver.ResolveMaterialMaps(index, "fishing_rod");

            maps.Diffuse.Should().Be("fishing_rod");
            maps.Normal.Should().Be("fishing_rod_n");
            maps.Specular.Should().Be("fishing_rod_s");
            maps.Roughness.Should().Be("fishing_rod_r");
        }

        [Test]
        public void MaterialResolver_ResolveMaterialMaps_MtrNullSlot_MeansNoMapAndNoSuffixGuessing()
        {
            var index = BuildHakOnlyIndex();

            // c_n_thranta.mtr declares "texture1 null" alongside real texture2/texture3 slots -
            // the literal null placeholder must come back as no normal map, not a texture
            // named "null".
            var maps = MaterialResolver.ResolveMaterialMaps(index, "c_n_thranta");

            maps.Diffuse.Should().Be("c_n_thrant");
            maps.Normal.Should().BeNull();
            maps.Specular.Should().Be("Aegis_specular");
            maps.Roughness.Should().Be("Aegis_specular");
        }

        [Test]
        public void MaterialResolver_ResolveMaterialMaps_NoMtr_FindsSuffixCompanions()
        {
            var index = BuildHakOnlyIndex();

            // heavy_repeater has no .mtr; heavy_repeater_s.dds ships beside heavy_repeater.dds
            // (and no _n/_r companions exist), exercising NWN:EE's automatic suffix convention.
            var maps = MaterialResolver.ResolveMaterialMaps(index, "heavy_repeater");

            maps.Diffuse.Should().Be("heavy_repeater");
            maps.Normal.Should().BeNull();
            maps.Specular.Should().Be("heavy_repeater_s");
            maps.Roughness.Should().BeNull();
        }

        [Test]
        public void MaterialResolver_ResolveMaterialMaps_NoMtrAndNoCompanions_ReturnsDiffuseOnly()
        {
            var index = BuildHakOnlyIndex();

            var maps = MaterialResolver.ResolveMaterialMaps(index, "zde01_wall9k1");

            maps.Diffuse.Should().Be("zde01_wall9k1");
            maps.Normal.Should().BeNull();
            maps.Specular.Should().BeNull();
            maps.Roughness.Should().BeNull();
        }

        [Test]
        public void CloakAtlasPreview_PreservesPltLayersAcrossEveryAtlas()
        {
            var index = BuildHakOnlyIndex();
            var material = MaterialResolver.TryParseMaterial(index, "cloaktint")!;
            TintMapTextureRenderer.IsTintMapMaterial(material).Should().BeTrue();
            foreach (var texture in new[] { 31, 32, 62, 64, 96, 107, 150 })
            {
                var source = SWLOR.NWN.Formats.Plt.PltReader.Read(Path.Combine(HaksDirectory, "sw_pt_cloak", $"cloak_{texture:000}.plt"));
                var image = TintMapTextureRenderer.LoadTintMap(index, material, $"pfh0_cloak_{texture:000}")!;
                image.Should().NotBeNull();
                var scale = 512 / source.Width;
                for (var pixel = 0; pixel < source.Pixels.Count; pixel += 37)
                {
                    var x = pixel % source.Width * scale;
                    var y = 511 - pixel / source.Width * scale;
                    (image.Pixels[(y * 512 + x) * 4 + 1] * 10 / 255).Should().Be(source.Pixels[pixel].Layer);
                }
            }
            var cache = new PreviewTextureCache(index);
            var colors = new Dictionary<string, int>
            {
                [TintMapVariable.GetItemGlobalColorStateName(TintMapLayerType.Cloth1)] = new TintMapColor(230, 40, 10).ToStoredValue()
            };
            var crescent = cache.Get("cloaktint", tintMapOverrides: colors, textureName: "pmh0_cloak_062");
            var hammer = cache.Get("cloaktint", tintMapOverrides: colors, textureName: "pmh0_cloak_074");
            crescent.Should().NotBeNull();
            hammer.Should().NotBeNull();
            crescent!.Pixels.Should().NotEqual(hammer!.Pixels, "shared cloak material must retain distinct texture tiles");
            Enumerable.Range(0, crescent.Pixels.Length / 4).Should().Contain(pixel =>
                crescent.Pixels[pixel * 4] > 40 && crescent.Pixels[pixel * 4] > crescent.Pixels[pixel * 4 + 1] * 3);
        }

        [Test]
        public void PreviewTextureCache_TintMapMaterial_AppliesRgbOverride()
        {
            var index = BuildHakOnlyIndex();
            var cache = new PreviewTextureCache(index);
            var overrides = new Dictionary<string, int>
            {
                [TintMapVariable.GetName("pmo0_footl10", TintMapLayerType.Leather1)] =
                    new TintMapColor(220, 20, 10).ToStoredValue()
            };

            var image = cache.Get(
                "pmo0_footl10",
                new Dictionary<int, int>(),
                overrides);

            image.Should().NotBeNull();
            Enumerable.Range(0, image!.Pixels.Length / 4)
                .Select(pixel => pixel * 4)
                .Should()
                .Contain(offset =>
                    image.Pixels[offset] > 40 &&
                    image.Pixels[offset] > image.Pixels[offset + 1] * 4 &&
                    image.Pixels[offset] > image.Pixels[offset + 2] * 4);
        }

        [Test]
        public void HelmetTwoTwoThree_ViewportReleasesOldHoodColors()
        {
            var viewport = new SwlorAreaViewportMaterialProvider(BuildHakOnlyIndex());
            RgbaImage DyedHood(int preset, int saved) => viewport.Resolve(new AreaViewportMaterialRequest(
                "helm_223",
                "helm_223",
                new RenderMesh
                {
                    NodeName = "helm", TextureName = "helm_223", MaterialName = "helm_223",
                    Positions = [], Normals = [], TexCoords = [], Indices = [],
                    Transform = System.Numerics.Matrix4x4.Identity
                },
                null,
                new InstanceMarker
                {
                    Kind = InstanceMarkerKind.Item, TemplateResRef = "revan_mask", Tag = "revan_mask",
                    Position = default, Orientation = System.Numerics.Vector2.UnitX,
                    LayerColorIndices = new Dictionary<int, int> { [4] = preset },
                    TintMapOverrides = saved == 0
                        ? new Dictionary<string, int>()
                        : new Dictionary<string, int>
                        {
                            [TintMapVariable.GetItemGlobalColorStateName(TintMapLayerType.Cloth1)] = saved
                        }
                },
                null,
                default)).Diffuse!;

            // Even colors are preset dyes and odd ones custom, each over its own preset.
            RgbaImage Hood(int color) =>
                DyedHood(color, color % 2 == 0 ? 0 : new TintMapColor(200, 40, (byte)color).ToStoredValue());

            // One texture per color drawn, however the item stores it.
            var custom = new TintMapColor(10, 200, 90).ToStoredValue();
            DyedHood(5, custom).Should().BeSameAs(DyedHood(9, custom), "a custom color hides the preset");
            DyedHood(5, 21).Should().BeSameAs(DyedHood(20, 0), "a saved preset draws that preset");
            const int Invalid = 100_000;
            DyedHood(5, Invalid).Should().BeSameAs(DyedHood(5, 0), "an invalid saved color is ignored");
            DyedHood(5, Invalid).Should().NotBeSameAs(DyedHood(9, Invalid), "the preset still shows then");
            viewport.Invalidate();

            // The packaged viewport resolves a request once and keeps its texture until the revision changes.
            var uploaded = new Dictionary<int, RgbaImage>();
            var observed = viewport.Revision;
            void DrawFrame(params int[] visible)
            {
                if (viewport.Revision != observed)
                {
                    uploaded.Clear();
                    observed = viewport.Revision;
                }

                foreach (var color in visible)
                {
                    if (!uploaded.ContainsKey(color))
                        uploaded[color] = Hood(color);
                }
            }

            const int Limit = 16;
            DrawFrame(0);
            var shared = viewport.CachedTextureCount - 1;
            var started = viewport.Revision;
            for (var color = 1; color < Limit; color++)
                DrawFrame(color);
            viewport.Revision.Should().Be(started, "a few colors are all kept");
            uploaded.Should().HaveCount(Limit);
            viewport.CachedTextureCount.Should().Be(shared + Limit, "a color adds its hood and nothing else");
            for (var color = 0; color < Limit; color++)
                Hood(color).Should().BeSameAs(uploaded[color], "a kept color is not composed again");

            var before = uploaded[1].CopyRgbaBytes();
            DrawFrame(Limit);
            viewport.Revision.Should().Be(started + 1, "the viewport must drop its copies too");
            DrawFrame(Limit);
            uploaded.Should().HaveCount(1);
            viewport.CachedTextureCount.Should().Be(shared + 1);
            Hood(1).CopyRgbaBytes().Should().Equal(before);

            for (var color = Limit + 1; color < 100; color++)
            {
                DrawFrame(color);
                DrawFrame(color);
                uploaded.Count.Should().BeLessThanOrEqualTo(Limit + 2, "color editing must not grow the viewport");
                viewport.CachedTextureCount.Should().BeLessThanOrEqualTo(shared + Limit + 2);
            }

            // Going back and forth over the same colors, as a color slider does, stays limited as well.
            for (var step = 0; step < 600; step++)
            {
                DrawFrame(step % 200 < 100 ? step % 200 : 199 - step % 200);
                // 64 remembered colors, 16 new ones, and the one that caused the release: the viewport
                // drops its copies when the next frame starts.
                uploaded.Count.Should().BeLessThanOrEqualTo(64 + Limit + 1);
                viewport.CachedTextureCount.Should().BeLessThanOrEqualTo(shared + 64 + Limit);
            }

            // More hood colors on screen at once than the limit must settle instead of reloading every frame.
            var crowd = Enumerable.Range(100, 3 * Limit).ToArray();
            for (var frame = 0; frame < 6; frame++)
                DrawFrame(crowd);
            var settled = viewport.Revision;
            var images = crowd.Select(color => uploaded[color]).ToArray();
            for (var frame = 0; frame < 4; frame++)
                DrawFrame(crowd);
            viewport.Revision.Should().Be(settled, "a crowded area must not reload every frame");
            crowd.Select(color => uploaded[color]).Should().Equal(images, ReferenceEquals);
        }

        [Test]
        public void HelmetTwoTwoThree_PreviewsDyeOnlyTheHoodOverItsArtwork()
        {
            var index = BuildHakOnlyIndex();
            var cache = new PreviewTextureCache(index);
            var material = MaterialResolver.TryParseMaterial(index, "helm_223")!;
            var mask = TintMapTextureRenderer.LoadTintMap(index, material)!;
            var artwork = TextureLoader.Load(index, MaterialResolver.GetTexture(material, 0)!)!;
            (artwork.Width, artwork.Height).Should().Be((mask.Width, mask.Height));
            // The same mask and palette under the ordinary shader: what the hood must look like.
            var dyed = MaterialResolver.Parse(
                $"texture7 {MaterialResolver.GetTexture(material, 7)}\n" +
                $"texture10 {MaterialResolver.GetTexture(material, 10)}\n" +
                "customshaderFS fs_plt_tinter_nm\n");
            var red = new TintMapColor(230, 40, 10).ToStoredValue();
            var green = new TintMapColor(10, 230, 40).ToStoredValue();
            var custom = new Dictionary<string, int>
            {
                [TintMapVariable.GetItemGlobalColorStateName(TintMapLayerType.Cloth1)] = red,
                [TintMapVariable.GetItemGlobalColorStateName(TintMapLayerType.Metal2)] = green,
                [TintMapVariable.GetItemGlobalColorStateName(TintMapLayerType.Leather1)] = green
            };
            var viewport = new SwlorAreaViewportMaterialProvider(index);
            var hoods = new List<string>();
            RgbaImage? reflection = null;

            foreach (var (colors, overrides) in new[]
                     {
                         (new Dictionary<int, int> { [3] = 55, [4] = 23, [6] = 45 }, new Dictionary<string, int>()),
                         (new Dictionary<int, int> { [3] = 20, [4] = 100, [6] = 20 }, new Dictionary<string, int>()),
                         (new Dictionary<int, int> { [3] = 55, [4] = 23, [6] = 45 }, custom)
                     })
            {
                var thumbnail = cache.Get("helm_223", colors, overrides)!;
                var hood = TintMapTextureRenderer.Render(index, "helm_223", dyed, colors, overrides)!;
                var hoodTexels = 0;
                var wrongTexels = 0;
                for (var pixel = 0; pixel < mask.Width * mask.Height; pixel++)
                {
                    var isHood = mask.Pixels[pixel * 4 + 1] * 10 / 255 == (int)TintMapLayerType.Cloth1;
                    hoodTexels += isHood ? 1 : 0;
                    var expected = (isHood ? hood : artwork).Pixels.AsSpan(pixel * 4, 3);
                    wrongTexels += thumbnail.Pixels.AsSpan(pixel * 4, 3).SequenceEqual(expected) ? 0 : 1;
                }

                hoodTexels.Should().BeInRange(1, mask.Width * mask.Height - 1);
                wrongTexels.Should().Be(0, "the hood takes Cloth 1 and the mask keeps its KOTOR artwork");
                hoods.Add(Convert.ToHexString(SHA256.HashData(thumbnail.Pixels)));

                var placed = viewport.Resolve(new AreaViewportMaterialRequest(
                    "helm_223",
                    "helm_223",
                    new RenderMesh
                    {
                        NodeName = "helm", TextureName = "helm_223", MaterialName = "helm_223",
                        Positions = [], Normals = [], TexCoords = [], Indices = [],
                        Transform = System.Numerics.Matrix4x4.Identity
                    },
                    null,
                    new InstanceMarker
                    {
                        Kind = InstanceMarkerKind.Item, TemplateResRef = "revan_mask", Tag = "revan_mask",
                        Position = default, Orientation = System.Numerics.Vector2.UnitX,
                        LayerColorIndices = colors, TintMapOverrides = overrides
                    },
                    null,
                    default));
                placed.Tint.Should().BeNull("the shared viewport shader would dye the mask too");
                // The viewport shows the thumbnail's colors, plus how much of the mask is not reflection.
                var expectedPlaced = thumbnail.Pixels.ToArray();
                for (var offset = 0; offset < expectedPlaced.Length; offset += 4)
                {
                    if (mask.Pixels[offset + 1] * 10 / 255 != (int)TintMapLayerType.Cloth1)
                        expectedPlaced[offset + 3] = artwork.Pixels[offset + 3];
                }
                placed.Diffuse!.CopyRgbaBytes().Should().Equal(expectedPlaced);
                expectedPlaced.Should().NotEqual(thumbnail.Pixels, "part of the mask reflects");
                placed.AlphaCutoff.Should().Be(0f, "reflection coverage must not cut the mask away");
                placed.Environment.Should().NotBeNull("the mask reflects its own environment");
                reflection = placed.Environment!;
            }

            hoods.Should().OnlyHaveUniqueItems("each hood dye must show");

            // Known points of rv_k1metal: a white lamp above every side face, a gold one below its middle, black at the rim.
            var sphere = reflection!.CopyRgbaBytes();
            (int R, int G, int B) Reflected(double right, double up, double back)
            {
                var length = Math.Sqrt(right * right + up * up + back * back);
                (right, up, back) = (right / length, up / length, back / length);
                var scale = 2 * Math.Sqrt(right * right + up * up + (back + 1) * (back + 1));
                var x = (int)((right / scale + 0.5) * reflection.Width);
                var y = (int)((0.5 - up / scale) * reflection.Height);
                var at = (y * reflection.Width + x) * 4;
                return (sphere[at], sphere[at + 1], sphere[at + 2]);
            }

            foreach (var (name, right, back) in new[] { ("south", 0.0, 1.0), ("east", 1.0, 0.0), ("west", -1.0, 0.0) })
            {
                Enumerable.Range(-9, 19).Max(side => Reflected(right + back * side / 10d, 0.7, back + right * side / 10d).B)
                    .Should().BeGreaterThan(200, $"the {name} face has its white lamp above");
                Enumerable.Range(-9, 19).Max(side => Reflected(right + back * side / 10d, -0.7, back + right * side / 10d).B)
                    .Should().BeLessThan(120, $"the {name} face has no white lamp below");
            }
            var gold = Reflected(0, -0.25, 1);
            gold.R.Should().BeGreaterThan(gold.B + 60, "the gold lamp is below the middle");
            // A grey lamp hangs left of the camera and the white one right, so a mirrored bake swaps these.
            var grey = Reflected(-0.83, 0.532, 0.169);
            var white = Reflected(0.83, 0.532, 0.169);
            white.B.Should().BeGreaterThan(200, "the white lamp is on the right");
            grey.B.Should().BeInRange(30, 120, "the grey lamp is on the left");
            // Straight up the faces differ by compass direction: only a north-facing bake has this lamp here.
            Reflected(-0.08149, 0.80425, -0.58868).B.Should().BeGreaterThan(200, "the bake faces north");

            var helmet = new RenderModel
            {
                Name = "helm_223",
                Meshes =
                [
                    new RenderMesh
                    {
                        NodeName = "helm", TextureName = "helm_223", MaterialName = "helm_223",
                        Positions = [], Normals = [], TexCoords = [], Indices = [],
                        Transform = System.Numerics.Matrix4x4.Identity
                    }
                ]
            };
            TintMapCatalog.Load(index)!.FindMaterials(helmet).Single().Layers
                .Should().Equal([TintMapLayerType.Cloth1], "the editor must not offer dyes the mask ignores");
        }
    }
}
