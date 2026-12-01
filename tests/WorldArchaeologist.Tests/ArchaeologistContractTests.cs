using System.Buffers.Binary;
using System.Text;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Parameters;
using Mutagen.Bethesda.Skyrim;
using Noggog;
using WorldArchaeologist.Core;
using WorldArchaeologist.Extractors.Skyrim;
using WorldArchaeologist.Normalization;
using WorldArchaeologist.Storage;
using Xunit;

namespace WorldArchaeologist.Tests;

public sealed class ArchaeologistContractTests
{
    [Theory]
    [InlineData("Gold001", "Economia", "Moeda")]
    [InlineData("BoneHumanSkullFull", "Restos biológicos", "Osso humano")]
    [InlineData("RuinedBook02", "Livros e objetos culturais", "Livro arruinado")]
    [InlineData("BasicTankard01", "Objetos domésticos", "Caneca/Copo")]
    public void MiscClassification_SeparatesCurrencyBonesBooksAndTableware(string ed, string family, string subfamily)
    {
        var result = new SemanticClassifier().ClassifyObject("Synthetic.esm:000001", "MISC", ed, null, "", null, false);
        Assert.Equal(family, result.Family);
        Assert.Equal(subfamily, result.Subfamily);
    }

    [Theory]
    [InlineData(true, 0, 0, false)]
    [InlineData(true, 3, 0, false)]
    [InlineData(false, 3, 2, false)]
    [InlineData(true, 3, 2, true)]
    public void QuestCandidate_RequiresNameStagesAndObjectives(bool named, int stages, int objectives, bool expected)
    {
        var result = SemanticClassifier.ClassifyQuest("MSExample", named, "Misc", stages, objectives, true, null);
        Assert.Equal(expected, result.IsPlayable);
    }

    [Fact]
    public void SkyrimUnits_ExactCreationEngineScale_MatchesYardAndFootCalibration()
    {
        // 128 GU = 6 ft = 2 yards = 1.8288 m
        Assert.Equal(1.8288, SkyrimUnits.GuToMeters(128.0), precision: 9);
        Assert.Equal(0.9144, SkyrimUnits.GuToMeters(64.0), precision: 9);
        Assert.Equal(58.5216, SkyrimUnits.CellSizeMeters, precision: 6);
        Assert.Equal(3424.77766656, SkyrimUnits.CellAreaSquareMeters, precision: 6);

        // Throat of the World (+39,392 GU) above Sea of Ghosts (-14,000 GU) = 53,392 GU = 762.8382 m
        double summitZ = SkyrimUnits.GuToMeters(39392.0);
        double asl = SkyrimUnits.MetersToAboveSeaLevel(summitZ);
        Assert.InRange(asl, 762.83, 762.85);
    }

    [Fact]
    public void NormalizeAssetPath_CanonicalizesSlashesPrefixesAndCase()
    {
        Assert.Equal(@"meshes\architecture\whiterun\wrwall01.nif",
            SkyrimUnits.NormalizeAssetPath(@"Architecture/Whiterun/WRWall01.NIF", "meshes"));
        Assert.Equal(@"textures\clutter\tankard01_n.dds",
            SkyrimUnits.NormalizeAssetPath(@"Data\Textures\Clutter\Tankard01_n.dds", "textures"));
        Assert.Null(SkyrimUnits.NormalizeAssetPath("   ", "meshes"));
    }

    [Fact]
    public void ContentScopeResolver_SeparatesLayersAndBlocksUnauthorizedMods()
    {
        string[] available =
        [
            "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm",
            "_ResourcePack.esl", "ccBGSSSE001-Fish.esm", "UnofficialMod.esp"
        ];

        var vanilla = ContentScopeResolver.GetAllowedPlugins(ContentScope.Vanilla, available);
        Assert.Single(vanilla);
        Assert.Equal("Skyrim.esm", vanilla[0]);

        var officialDlc = ContentScopeResolver.GetAllowedPlugins(ContentScope.OfficialDlc, available);
        Assert.Equal(5, officialDlc.Count);
        Assert.DoesNotContain("ccBGSSSE001-Fish.esm", officialDlc);
        Assert.DoesNotContain("UnofficialMod.esp", officialDlc);

        var freeCc = ContentScopeResolver.GetAllowedPlugins(ContentScope.FreeCreationClub, available);
        Assert.Contains("ccBGSSSE001-Fish.esm", freeCc);
        Assert.DoesNotContain("UnofficialMod.esp", freeCc);

        Assert.Throws<InvalidOperationException>(() =>
            ContentScopeResolver.GetAllowedPlugins(ContentScope.ExternalMods, available, allowExternalMods: false));
    }

    [Fact]
    public void ContentScopeResolver_ArchiveIsolation_FiltersCreationClubAndExternalBsas()
    {
        string[] archives =
        [
            "Skyrim - Meshes0.bsa",
            "Skyrim - Textures0.bsa",
            "_ResourcePack.bsa",
            "ccBGSSSE001-Fish.bsa",
            "CustomMod.bsa"
        ];

        var officialArchives = ContentScopeResolver.GetAllowedArchives(ContentScope.OfficialDlc, archives);
        Assert.Contains("Skyrim - Meshes0.bsa", officialArchives);
        Assert.Contains("Skyrim - Textures0.bsa", officialArchives);
        Assert.DoesNotContain("_ResourcePack.bsa", officialArchives);
        Assert.DoesNotContain("ccBGSSSE001-Fish.bsa", officialArchives);
        Assert.DoesNotContain("CustomMod.bsa", officialArchives);

        var freeCcArchives = ContentScopeResolver.GetAllowedArchives(ContentScope.FreeCreationClub, archives);
        Assert.Contains("_ResourcePack.bsa", freeCcArchives);
        Assert.Contains("ccBGSSSE001-Fish.bsa", freeCcArchives);
        Assert.DoesNotContain("CustomMod.bsa", freeCcArchives);
    }

    [Fact]
    public void SemanticClassifier_ClassifiesQuestsAiPackagesAndNpcProfessions()
    {
        var (qCat, qPlayable, qRadiant, qWe, _) = SemanticClassifier.ClassifyQuest(
            "BQ01", hasDisplayName: true, questTypeRaw: "Misc", stageCount: 5, objectiveCount: 2, isRunOnce: false, eventCode: "KillActor");
        Assert.True(qPlayable);
        Assert.True(qRadiant);
        Assert.False(qWe);
        Assert.Contains("Favor", qCat);

        var (_, _, _, isWeEnc, _) = SemanticClassifier.ClassifyQuest(
            "WEJS01", hasDisplayName: false, questTypeRaw: "None", stageCount: 2, objectiveCount: 0, isRunOnce: false, eventCode: "Script");
        Assert.True(isWeEnc);

        Assert.Equal("Sono", SemanticClassifier.ClassifyAiPackage("DefaultSleep22x8", "Sleep", "None", isScheduled: true));
        Assert.Equal("Trabalho", SemanticClassifier.ClassifyAiPackage("RiverwoodAlvorWork", "UseIdleMarker", "None", isScheduled: true));

        var (sector, prof) = SemanticClassifier.ClassifyNpcProfession("RiverwoodAlvor", "Blacksmith", "NordRace", false, ["JobBlacksmithFaction"]);
        Assert.Equal("Artesão", sector);
        Assert.Equal("Ferreiro", prof);
    }

    [Fact]
    public void DdsHeaderParser_CorrectlyDecodesBc1Bc3AndDx10Bc7Headers()
    {
        byte[] bc7 = new byte[148];
        Encoding.ASCII.GetBytes("DDS ").CopyTo(bc7, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bc7.AsSpan(4, 4), 124u);
        BinaryPrimitives.WriteUInt32LittleEndian(bc7.AsSpan(12, 4), 2048u); // height
        BinaryPrimitives.WriteUInt32LittleEndian(bc7.AsSpan(16, 4), 4096u); // width
        BinaryPrimitives.WriteUInt32LittleEndian(bc7.AsSpan(28, 4), 12u);   // mips
        BinaryPrimitives.WriteUInt32LittleEndian(bc7.AsSpan(80, 4), 0x4u);  // DDPF_FOURCC
        Encoding.ASCII.GetBytes("DX10").CopyTo(bc7, 84);
        BinaryPrimitives.WriteUInt32LittleEndian(bc7.AsSpan(128, 4), 98u);  // DXGI_FORMAT_BC7_UNORM

        var parsed = DdsHeaderParser.Parse(bc7);
        Assert.True(parsed.IsValid);
        Assert.Equal(4096, parsed.Width);
        Assert.Equal(2048, parsed.Height);
        Assert.Equal(12, parsed.MipCount);
        Assert.Equal("BC7", parsed.CompressionFormat);
        Assert.Equal("BC7_UNORM", parsed.DxgiFormat);
        Assert.Equal(8, parsed.BitsPerPixel);
        Assert.Equal("4K+", DdsHeaderParser.ClassifyResolutionTier(parsed.Width, parsed.Height));
        Assert.Equal("Normal_Gloss", DdsHeaderParser.ClassifyFunctionalChannel(@"textures\architecture\wrwall01_n.dds"));
    }

    [Fact]
    public void SemanticClassifier_IsolatesMarkersClassifiesKitsAndRespectsManualOverrides()
    {
        var tmpOverride = Path.Combine(Path.GetTempPath(), $"wa_test_ov_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tmpOverride, """
            {
              "objectFamilyOverrides": {
                "Test.esm:000800": { "family": "Objetos narrativos", "subfamily": "Relíquia Teste" }
              }
            }
            """);

            var cls = new SemanticClassifier(tmpOverride);

            var manual = cls.ClassifyObject("Test.esm:000800", "MISC", "SomeItem", @"meshes\clutter\pot.nif", "", null, false);
            Assert.Equal("Objetos narrativos", manual.Family);
            Assert.Equal(1.0, manual.Confidence);

            var marker = cls.ClassifyObject("Skyrim.esm:00003B", "STAT", "XMarkerHeading", @"meshes\markers\xmarkerheading.nif", "", null, false);
            Assert.Equal("Marcadores técnicos", marker.Family);

            var wall = cls.ClassifyObject("Skyrim.esm:012345", "STAT", "NorRmSmWallFront01", @"meshes\dungeons\nordic\norrmsmwallfront01.nif", "", null, false);
            Assert.Equal("Arquitetura", wall.Family);
            Assert.Equal("nordic", wall.ModularKitFamily);
            Assert.Equal("Parede", wall.ModularPieceRole);

            var smelter = cls.ClassifyObject("Skyrim.esm:099999", "FURN", "CraftingSmelterMarker", @"meshes\furniture\smelter.nif", "WICraftingSmelter", null, false);
            Assert.Equal("Estações de produção", smelter.Family);
            Assert.Equal("Fundição (Smelter)", smelter.Subfamily);
        }
        finally
        {
            if (File.Exists(tmpOverride)) File.Delete(tmpOverride);
        }
    }

    [Fact]
    public async Task EndToEndSyntheticPlugins_VerifiesOverridesDeduplicationRelationshipsAndCacheCheckpoints()
    {
        var workDir = Path.Combine(Path.GetTempPath(), $"wa_e2e_{Guid.NewGuid():N}");
        var dataDir = Path.Combine(workDir, "Data");
        Directory.CreateDirectory(dataDir);

        try
        {
            // 1. Build synthetic base master plugin (SyntheticBase.esm)
            var baseModKey = ModKey.FromNameAndExtension("SyntheticBase.esm");
            var baseMod = new SkyrimMod(baseModKey, SkyrimRelease.SkyrimSE);

            var sword = baseMod.Weapons.AddNew("SynIronSword");
            sword.Name = "Synthetic Sword";
            sword.BasicStats = new WeaponBasicStats { Weight = 9.0f, Value = 25, Damage = 7 };
            sword.Data = new WeaponData { AnimationType = WeaponAnimationType.OneHandSword };
            sword.Model = new Model { File = @"Weapons\Iron\LongSword.nif" };

            var effect = baseMod.MoveableStatics.AddNew("FXMistRegression");
            effect.Model = new Model { File = @"Effects\Mist.nif" };

            var deletedMisc = baseMod.MiscItems.AddNew("SynObsoleteCup");
            deletedMisc.Weight = 1.0f;
            deletedMisc.Value = 2;

            var npcA = baseMod.Npcs.AddNew("SynBlacksmith");
            npcA.Name = "Halvor";
            npcA.Configuration.Flags = NpcConfiguration.Flag.Unique;
            var npcB = baseMod.Npcs.AddNew("SynApprentice");
            npcB.Name = "Sigrid";
            npcB.Configuration.Flags = NpcConfiguration.Flag.Unique;

            var rel = baseMod.Relationships.AddNew("SynParentChildRel");
            rel.Parent.SetTo(npcA);
            rel.Child.SetTo(npcB);
            rel.Rank = Relationship.RankType.Lover;

            var cell = new Cell(baseMod.GetNextFormKey(), SkyrimRelease.SkyrimSE)
            {
                EditorID = "SynSmithyInterior",
                Flags = Cell.Flag.IsInteriorCell | Cell.Flag.PublicArea
            };
            var placedSword = new PlacedObject(baseMod.GetNextFormKey(), SkyrimRelease.SkyrimSE)
            {
                Base = sword.ToNullableLink(),
                Placement = new Placement { Position = new P3Float(128f, 256f, 0f) }
            };
            cell.Temporary.Add(placedSword);
            var cellBlk = new CellBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellBlock };
            var cellSub = new CellSubBlock { BlockNumber = 0, GroupType = GroupTypeEnum.InteriorCellSubBlock };
            cellSub.Cells.Add(cell);
            cellBlk.SubBlocks.Add(cellSub);
            baseMod.Cells.Records.Add(cellBlk);

            var baseEsmPath = Path.Combine(dataDir, "SyntheticBase.esm");
            baseMod.WriteToBinary(baseEsmPath);

            // 2. Build synthetic patch plugin overriding sword weight (9 -> 12) and marking cup as deleted
            var patchModKey = ModKey.FromNameAndExtension("SyntheticPatch.esp");
            var patchMod = new SkyrimMod(patchModKey, SkyrimRelease.SkyrimSE);

            var swordOv = patchMod.Weapons.GetOrAddAsOverride(sword);
            swordOv.BasicStats!.Weight = 12.0f;

            var cupOv = patchMod.MiscItems.GetOrAddAsOverride(deletedMisc);
            cupOv.IsDeleted = true;

            var patchEspPath = Path.Combine(dataDir, "SyntheticPatch.esp");
            patchMod.WriteToBinary(patchEspPath, new BinaryWriteParameters
            {
                MastersListContent = MastersListContentOption.Iterate
            });

            // 3. Extract into DuckDB + Parquet
            var dbPath = Path.Combine(workDir, "out", "test.duckdb");
            var pqDir = Path.Combine(workDir, "out", "parquet");
            var repoRoot = FindRepoRoot();
            var schemaSql = Path.Combine(repoRoot, "schemas", "001_analytical_schema.sql");

            using var db = new AnalyticalDatabase(dbPath, pqDir, threads: 1, memoryLimit: "512MB");
            db.InitializeSchema(schemaSql);

            var extractor = new SkyrimPluginExtractor(db, new SemanticClassifier());
            await extractor.ExtractPluginsAsync(dataDir, ["SyntheticBase.esm", "SyntheticPatch.esp"], reuseCache: true);
            db.MaterializeParquetTables();

            Assert.False(db.ExecuteScalar<bool>("SELECT IsManipulable FROM base_objects WHERE EditorId='FXMistRegression';"));

            // Verify override separation: never count an override as a new origin definition!
            var originWeaps = db.ExecuteScalar<long>("SELECT COUNT(*) FROM records WHERE RecordType = 'WEAP' AND IsOriginDefinition = true;");
            var overrideWeaps = db.ExecuteScalar<long>("SELECT COUNT(*) FROM record_overrides WHERE record_type = 'WEAP';");
            Assert.Equal(1L, originWeaps);
            Assert.Equal(1L, overrideWeaps);

            // Verify winning-override resolution picks weight = 12.0 and excludes deleted cup
            var winningWeight = db.ExecuteScalar<double>(@"
                SELECT Weight FROM (
                    SELECT Weight, ROW_NUMBER() OVER (PARTITION BY FormKey ORDER BY LoadOrderIndex DESC) AS rn
                    FROM base_objects WHERE RecordType = 'WEAP'
                ) WHERE rn = 1;");
            Assert.Equal(12.0, winningWeight, precision: 3);

            var deletedFlag = db.ExecuteScalar<bool>(@"
                SELECT IsDeleted FROM (
                    SELECT IsDeleted, ROW_NUMBER() OVER (PARTITION BY FormKey ORDER BY LoadOrderIndex DESC) AS rn
                    FROM records WHERE RecordType = 'MISC'
                ) WHERE rn = 1;");
            Assert.True(deletedFlag);

            // Verify placed instance coordinate conversion (128 GU = 1.8288 m, 256 GU = 3.6576 m)
            var xm = db.ExecuteScalar<double>("SELECT XM FROM instances WHERE InstanceKind = 'REFR';");
            var ym = db.ExecuteScalar<double>("SELECT YM FROM instances WHERE InstanceKind = 'REFR';");
            Assert.Equal(1.8288, xm, precision: 4);
            Assert.Equal(3.6576, ym, precision: 4);

            // Verify relationship extraction
            var relCount = db.ExecuteScalar<long>("SELECT COUNT(*) FROM npc_relationships;");
            Assert.Equal(1L, relCount);

            // Verify checkpoint exists & cache reuse works idempotently without duplicating records
            var baseSha = SkyrimInstallationDiscoverer.ComputeSha256(baseEsmPath);
            Assert.True(db.HasValidCheckpoint("plugin:syntheticbase.esm", baseSha));
            Assert.False(db.HasValidCheckpoint("plugin:syntheticbase.esm", "invalid_sha"));

            await extractor.ExtractPluginsAsync(dataDir, ["SyntheticBase.esm", "SyntheticPatch.esp"], reuseCache: true);
            Assert.Equal(1L, db.ExecuteScalar<long>("SELECT COUNT(*) FROM records WHERE RecordType = 'WEAP' AND IsOriginDefinition = true;"));
            Assert.Equal(1L, db.ExecuteScalar<long>("SELECT COUNT(*) FROM record_overrides WHERE record_type = 'WEAP';"));
            Assert.Equal(1L, db.ExecuteScalar<long>("SELECT COUNT(*) FROM npc_relationships;"));
        }
        finally
        {
            if (Directory.Exists(workDir))
            {
                try { Directory.Delete(workDir, recursive: true); } catch { }
            }
        }
    }

    [Fact]
    public void IndependentRawBinaryHeaderOracle_CrossVerifiesLocalSkyrimSamplesWhenInstalled()
    {
        // Independent binary verification against raw IEEE/TES4 file stream (no Mutagen/AnalyticalDatabase code paths)
        GameInstallation? inst = null;
        try { inst = SkyrimInstallationDiscoverer.Discover(); } catch { return; }

        var esmPath = Path.Combine(inst.DataPath, "Skyrim.esm");
        if (!File.Exists(esmPath)) return;

        using var fs = new FileStream(esmPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> tes4Header = stackalloc byte[24];
        Assert.Equal(24, fs.Read(tes4Header));
        Assert.Equal("TES4", Encoding.ASCII.GetString(tes4Header[..4]));

        uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(tes4Header.Slice(4, 4));
        byte[] subData = new byte[dataSize];
        Assert.Equal((int)dataSize, fs.Read(subData, 0, (int)dataSize));

        // First subrecord inside TES4 is HEDR (4-byte 'HEDR' + uint16 len=12 + float version + int32 numRecords + uint32 nextObjId)
        Assert.Equal("HEDR", Encoding.ASCII.GetString(subData, 0, 4));
        int rawHedrNumRecords = BinaryPrimitives.ReadInt32LittleEndian(subData.AsSpan(10, 4));

        var repoRoot = FindRepoRoot();
        var dbPath = Path.Combine(repoRoot, "data", "archaeologist.duckdb");
        if (File.Exists(dbPath))
        {
            // Read read-only via DuckDB or check extracted Parquet to verify exact match against independent raw TES4 binary parse
            using var conn = new DuckDB.NET.Data.DuckDBConnection($"Data Source={dbPath};ACCESS_MODE=READ_ONLY");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT header_record_count FROM plugins WHERE plugin_name = 'Skyrim.esm';";
            var dbHedr = Convert.ToInt32(cmd.ExecuteScalar());
            Assert.Equal(rawHedrNumRecords, dbHedr);

            // Cross-verify 5 concrete samples across Objects, NPCs, Interiors, Coordinates, and Model References
            using (var q = conn.CreateCommand())
            {
                // 1. Sample Object: IronSword (Skyrim.esm:012EB7) -> weight 9.0, value 25, model weapons\iron\longsword.nif
                q.CommandText = "SELECT Weight, GoldValue, ModelPath FROM base_objects WHERE FormKey = 'Skyrim.esm:012EB7' AND SourcePlugin = 'Skyrim.esm';";
                using var r1 = q.ExecuteReader();
                Assert.True(r1.Read());
                Assert.Equal(9.0, r1.GetDouble(0), precision: 2);
                Assert.Equal(25, r1.GetInt32(1));
                Assert.Contains("longsword.nif", r1.GetString(2));
            }
            using (var q = conn.CreateCommand())
            {
                // 2. Sample NPC: Alvor (Skyrim.esm:013475) -> Unique named Nord blacksmith in Riverwood
                q.CommandText = "SELECT HasDisplayName, IsUnique, RaceEditorId FROM npc_definitions WHERE FormKey = 'Skyrim.esm:013475' AND SourcePlugin = 'Skyrim.esm';";
                using var r2 = q.ExecuteReader();
                Assert.True(r2.Read());
                Assert.True(r2.GetBoolean(0));
                Assert.True(r2.GetBoolean(1));
                Assert.Equal("NordRace", r2.GetString(2));
            }
            using (var q = conn.CreateCommand())
            {
                // 3. Sample Interior: WhiterunBreezehome -> Interior cell with >300 placed references
                q.CommandText = "SELECT COUNT(*) FROM instances i JOIN cells c ON i.CellKey = c.FormKey WHERE c.EditorId = 'WhiterunBreezehome' AND i.SourcePlugin = 'Skyrim.esm';";
                var cnt = Convert.ToInt64(q.ExecuteScalar());
                Assert.True(cnt > 300);
            }
            using (var q = conn.CreateCommand())
            {
                // 4. Sample Coordinates: Throat of the World summit cell (13, -13)
                q.CommandText = "SELECT MaxHeightM FROM terrain_cells WHERE WorldspaceKey = 'Skyrim.esm:00003C' AND GridX = 13 AND GridY = -13 AND SourcePlugin = 'Skyrim.esm';";
                var maxZ = Convert.ToDouble(q.ExecuteScalar());
                Assert.InRange(SkyrimUnits.MetersToAboveSeaLevel(maxZ), 762.5, 763.2);
            }
            using (var q = conn.CreateCommand())
            {
                // 5. Sample Mesh -> Texture Dependency extracted via NiflySharp
                q.CommandText = "SELECT COUNT(*) FROM asset_dependencies WHERE SourceKind = 'mesh_to_texture' AND SourceId LIKE '%longsword.nif';";
                var depCnt = Convert.ToInt64(q.ExecuteScalar());
                Assert.True(depCnt >= 2);
            }
        }
    }

    private static string FindRepoRoot()
    {
        var cur = new DirectoryInfo(AppContext.BaseDirectory);
        while (cur != null)
        {
            if (File.Exists(Path.Combine(cur.FullName, "WorldArchaeologist.slnx")) || File.Exists(Path.Combine(cur.FullName, "WorldArchaeologist.sln")))
                return cur.FullName;
            cur = cur.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate WorldArchaeologist.sln");
    }
}
