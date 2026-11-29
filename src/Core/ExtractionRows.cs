namespace WorldArchaeologist.Core;

public sealed record RecordRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string RecordType,
    string? EditorId,
    bool IsOriginDefinition,
    bool IsOverride,
    bool IsDeleted,
    bool IsInitiallyDisabled,
    bool IsPersistent,
    long RawFlags
);

public sealed record WorldspaceRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    bool HasDisplayName,
    string? ParentWorldspaceKey,
    string? ClimateKey,
    string? WaterKey,
    string? LodWaterKey,
    double DefaultLandHeightM,
    double DefaultWaterHeightM,
    string? InteriorLightingKey
);

public sealed record CellRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    bool IsInterior,
    bool IsPublic,
    bool HasWater,
    bool IsShowSky,
    bool CantWait,
    string? WorldspaceKey,
    int? GridX,
    int? GridY,
    string? LocationKey,
    string? OwnerKey,
    string? LightingTemplateKey,
    string? ImagespaceKey,
    string? AcousticSpaceKey,
    string? MusicTypeKey,
    double? WaterHeightM,
    int? AmbientR,
    int? AmbientG,
    int? AmbientB,
    int? DirectionalR,
    int? DirectionalG,
    int? DirectionalB,
    int? FogNearR,
    int? FogNearG,
    int? FogNearB,
    double? FogNearM,
    double? FogFarM,
    double? FogClipDistM,
    double? LightFadeBeginM,
    double? LightFadeEndM
);

public sealed record TerrainCellRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string WorldspaceKey,
    int GridX,
    int GridY,
    double MinHeightM,
    double MaxHeightM,
    double MeanHeightM,
    double StdHeightM,
    double MeanSlopeDeg,
    double P90SlopeDeg,
    double MaxSlopeDeg,
    double RoughnessTriM,
    double WaterHeightM,
    double SubmergedFraction,
    int TextureLayerCount
);

public sealed record TerrainSampleRow(
    string SourcePlugin,
    int LoadOrderIndex,
    string WorldspaceKey,
    int GridX,
    int GridY,
    double XM,
    double YM,
    double ZM,
    double SlopeDeg,
    bool IsSubmerged
);

public sealed record NavmeshRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? CellKey,
    string? WorldspaceKey,
    bool IsInterior,
    int? GridX,
    int? GridY,
    int VertexCount,
    int TriangleCount,
    double TotalAreaM2,
    double ProjectedAreaM2,
    int PreferredTriangleCount,
    double PreferredAreaM2,
    int WaterTriangleCount,
    int DoorPortalCount,
    int ExternalLinkCount,
    double MinZM,
    double MaxZM,
    double CentroidXM,
    double CentroidYM
);

public sealed record LocationRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    bool HasDisplayName,
    string? ParentLocationKey,
    string KeywordsCsv,
    string? WorldLocationMarkerRefKey,
    double? WorldLocationRadiusM,
    string? HorseMarkerRefKey
);

public sealed record RegionRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    string? WorldspaceKey,
    bool IsBorderRegion,
    int PolygonCount,
    double TotalAreaKm2,
    double TotalPerimeterKm,
    int WeatherEntryCount,
    int SoundEntryCount,
    int GrassEntryCount,
    string? PolygonsJson
);

public sealed record BaseObjectRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string RecordType,
    string? EditorId,
    bool HasDisplayName,
    string? ModelPath,
    string SemanticFamily,
    string SemanticSubfamily,
    string? ModularKitFamily,
    string? ModularPieceRole,
    string ClassificationRule,
    double ClassificationConfidence,
    double? Weight,
    int? GoldValue,
    string InteractionType,
    bool IsPlayable,
    bool IsManipulable,
    bool IsQuestItem,
    double? BoundWidthM,
    double? BoundDepthM,
    double? BoundHeightM,
    string KeywordsCsv,
    string? SubTypeTag,
    double? ExtraNumericValue
);

public sealed record InstanceRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string InstanceKind,
    string BaseFormKey,
    string CellKey,
    string? WorldspaceKey,
    bool IsInterior,
    int? GridX,
    int? GridY,
    double XM,
    double YM,
    double ZM,
    double RotXRad,
    double RotYRad,
    double RotZRad,
    double Scale,
    bool IsPersistent,
    bool IsInitiallyDisabled,
    bool IsDeleted,
    string? OwnerKey,
    string? LocationRefTypeKey,
    string? EncounterZoneKey,
    string? LockLevel,
    string? TeleportDestDoorKey,
    string? TeleportDestCellKey,
    bool IsMapMarker,
    string? MapMarkerType,
    bool MapMarkerCanTravel,
    bool MapMarkerVisible
);

public sealed record LightRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    string? ModelPath,
    string LightType,
    double RadiusM,
    int ColorR,
    int ColorG,
    int ColorB,
    double FadeValue,
    double FovDeg,
    double NearClipM,
    bool CastsShadows,
    bool IsFlicker,
    bool IsPulse,
    bool IsPortalStrict,
    bool CanCarry,
    int DurationSec,
    double Weight,
    int GoldValue,
    string FlagsCsv
);

public sealed record WeatherRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string RecordKind, // WTHR | CLMT
    string? EditorId,
    string Classification, // Pleasant | Cloudy | Rainy | Snow | None | Climate
    double WindSpeed,
    double WindDirectionDeg,
    double FogDayNearM,
    double FogDayFarM,
    double FogNightNearM,
    double FogNightFarM,
    int SunriseBeginMin,
    int SunsetEndMin,
    string? ExtraSummaryJson
);

public sealed record NpcDefinitionRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string RecordKind, // NPC_ | LVLN
    string? EditorId,
    bool HasDisplayName,
    bool IsUnique,
    bool IsEssential,
    bool IsProtected,
    bool IsRespawn,
    bool IsSummonable,
    bool IsGhost,
    bool IsFemale,
    bool IsChild,
    string? RaceKey,
    string? RaceEditorId,
    string NpcCategory, // Humanoid | Creature | Animal | Undead | Automaton | Dragon | LeveledList
    string? ClassKey,
    string? ClassEditorId,
    string SocioEconomicSector,
    string InferredProfession,
    string? CrimeFactionKey,
    string? DefaultOutfitKey,
    string? VoiceTypeKey,
    string? CombatStyleKey,
    bool IsPcLevelMult,
    double LevelOrMult,
    int CalcMinLevel,
    int CalcMaxLevel,
    int PackageCount,
    int FactionCount,
    int InventoryItemCount,
    int SpellCount,
    bool UsesTemplateActors
);

public sealed record NpcFactionRow(
    string NpcFormKey,
    string SourcePlugin,
    int LoadOrderIndex,
    string FactionFormKey,
    int Rank
);

public sealed record NpcPackageRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    string? OwnerQuestKey,
    string PackageCategory,
    string InterruptOverride,
    bool IsScheduled,
    int ScheduleMonth,
    int ScheduleDayOfWeek,
    int ScheduleHour,
    int ScheduleMinute,
    int ScheduleDurationMinutes,
    int ConditionCount,
    bool MustComplete,
    bool OncePerDay,
    string? ProcedureTypesCsv,
    string? TargetSummary
);

public sealed record NpcPackageLinkRow(
    string NpcFormKey,
    string SourcePlugin,
    int LoadOrderIndex,
    int PriorityOrder,
    string PackageFormKey
);

public sealed record NpcRelationshipRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    string ParentNpcKey,
    string ChildNpcKey,
    string RankLevel,
    string? AssociationTypeKey,
    bool IsSecret
);

public sealed record FactionRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    bool HasDisplayName,
    bool IsVendor,
    string? VendorChestRefKey,
    int? VendorStartHour,
    int? VendorEndHour,
    double? VendorRadiusM,
    bool VendorBuysStolen,
    bool TracksCrime,
    bool HiddenFromPc
);

public sealed record QuestRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    bool HasDisplayName,
    string QuestTypeRaw,
    string QuestCategory,
    bool IsPlayableQuest,
    bool IsRadiantOrRepeatable,
    bool IsWorldEncounter,
    bool IsStartGameEnabled,
    bool IsRunOnce,
    bool AllowRepeatedStages,
    int Priority,
    int StageCount,
    int ObjectiveCount,
    int AliasCount,
    int LocationAliasCount,
    int ReferenceAliasCount,
    int ConditionCount,
    int SceneCount,
    int DialogueTopicCount,
    int DialogueInfoCount,
    bool HasScript,
    string? EventCode,
    string DoranParberryMotive
);

public sealed record QuestStageRow(
    string QuestFormKey,
    string SourcePlugin,
    int LoadOrderIndex,
    int StageIndex,
    int LogEntryCount,
    bool HasCompleteQuestFlag,
    bool HasFailQuestFlag,
    int ConditionCount
);

public sealed record QuestObjectiveRow(
    string QuestFormKey,
    string SourcePlugin,
    int LoadOrderIndex,
    int ObjectiveIndex,
    int TargetCount,
    string TargetAliasIdsCsv
);

public sealed record QuestDependencyRow(
    string SourceQuestKey,
    string SourcePlugin,
    string DependencyKind, // PrerequisiteQuest | StoryManagerNode | LocationBinding | ActorAlias
    string TargetKey,
    string? Detail
);

public sealed record RecipeRow(
    string FormKey,
    string OriginPlugin,
    string SourcePlugin,
    int LoadOrderIndex,
    string? EditorId,
    string? BenchKeywordKey,
    string? CreatedObjectKey,
    int CreatedCount,
    int IngredientCount,
    string IngredientsJson,
    int ConditionCount
);

public sealed record ArchiveRow(
    string ArchiveName,
    string ContentLayer,
    long ArchiveSizeBytes,
    int FileCount,
    long TotalUncompressedBytes
);

public sealed record ArchiveFileRow(
    string ArchiveName,
    string ContentLayer,
    string RelativePath,
    string TopFolder,
    string SubFolder,
    string Extension,
    string AssetDomain,
    long UncompressedBytes,
    string? Sha256Hash,
    bool IsLooseOverride
);

public sealed record MeshRow(
    string MeshPath,
    string SourceArchive,
    string ContentLayer,
    string TopCategory,
    string SubCategory,
    long FileBytes,
    string NifVersion,
    int UserVersion,
    int UserVersion2,
    string MeshRole, // main | lod | facegen | marker | first_person | auxiliary
    int NumBlocks,
    int NumShapes,
    int TotalVertices,
    int TotalTriangles,
    bool HasSkinning,
    bool HasCollision,
    string CollisionTypesCsv,
    bool HasLodShape,
    bool HasMultiBound,
    bool HasAlpha,
    bool HasVertexColors,
    string ShaderTypesCsv,
    double BboxWidthM,
    double BboxDepthM,
    double BboxHeightM,
    double BoundingRadiusM,
    int TextureRefCount,
    string Sha256Hash
);

public sealed record TextureRow(
    string TexturePath,
    string SourceArchive,
    string ContentLayer,
    string TopCategory,
    string SubCategory,
    long FileBytes,
    int Width,
    int Height,
    int MipCount,
    string CompressionFormat,
    string DxgiFormat,
    int BitsPerPixel,
    bool IsCubemap,
    string FunctionalChannel,
    string ResolutionTier,
    string Sha256Hash
);

public sealed record AssetDependencyRow(
    string SourceKind, // record_to_mesh | mesh_to_texture | txst_to_texture
    string SourcePluginOrArchive,
    string SourceId,
    string TargetPath,
    string SlotName
);
