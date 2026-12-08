using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace NfsMwBndlUnpacker;

public enum ThreeWayStatus
{
    DonorCleanChange,
    DonorNewResource,
    ThreeWayConflict,
    AlreadyInTarget,
    TargetOnlyChange,
    UnchangedVanilla,
    MissingInDonor
}

public sealed record ResourceMatchKey(ulong ResourceId, uint TypeId, int Occurrence);

public sealed record BndlImportEntry(
    ulong ImportedResourceId,
    string ResolvedName,
    uint PatchOffset,
    uint Flags);

public sealed class ThreeWayCompareEntry
{
    public ResourceMatchKey Key { get; }
    public string AssetType { get; }
    public string ResourceIdHex { get; }
    public string ResolvedName { get; }
    public string DecodedDiffSummary { get; }
    public ThreeWayStatus Status { get; }
    public BndlResource? BaseResource { get; }
    public BndlResource? TargetResource { get; }
    public BndlResource? DonorResource { get; }
    public bool SelectedForMerge { get; set; }

    public bool IsDonorChange => Status is ThreeWayStatus.DonorCleanChange
                                        or ThreeWayStatus.DonorNewResource
                                        or ThreeWayStatus.ThreeWayConflict;

    public string StatusText => Status switch
    {
        ThreeWayStatus.DonorCleanChange => "Donor Change (Clean Import)",
        ThreeWayStatus.DonorNewResource => "New in Donor (Add)",
        ThreeWayStatus.ThreeWayConflict => "3-Way Conflict (Both Modified)",
        ThreeWayStatus.AlreadyInTarget => "Already in Target",
        ThreeWayStatus.TargetOnlyChange => "Target-Only Mod (Preserved)",
        ThreeWayStatus.UnchangedVanilla => "Unchanged (Vanilla)",
        ThreeWayStatus.MissingInDonor => "Only in Base / Target",
        _ => "Unknown"
    };

    public ThreeWayCompareEntry(
        ResourceMatchKey key,
        string assetType,
        string resourceIdHex,
        string resolvedName,
        string decodedDiffSummary,
        ThreeWayStatus status,
        BndlResource? baseResource,
        BndlResource? targetResource,
        BndlResource? donorResource,
        bool selectedForMerge)
    {
        Key = key;
        AssetType = assetType;
        ResourceIdHex = resourceIdHex;
        ResolvedName = resolvedName;
        DecodedDiffSummary = decodedDiffSummary;
        Status = status;
        BaseResource = baseResource;
        TargetResource = targetResource;
        DonorResource = donorResource;
        SelectedForMerge = selectedForMerge;
    }
}

public sealed record LoadedBundleSession(
    string FileName,
    string BundleName,
    string SourcePath,
    string OutputDir,
    string PlatformInfo,
    long TotalUnpackedBytes,
    IReadOnlyList<UnpackedFileEntry> Files,
    BndlArchive Archive);

public sealed record UnpackedFileEntry(
    string FileName,
    string AssetType,
    string ResolvedName,
    string DecodedSummary,
    string ResourceId,
    int ChunkIndex,
    long SizeBytes,
    string FullPath);

public static class BndlNameDictionary
{
    private static readonly Dictionary<ulong, string> HardcodedNames = BuildHardcodedDictionary();

    private static readonly HashSet<string> PrimitiveOrBaseSchemas = new(StringComparer.OrdinalIgnoreCase)
    {
        "bool8_t",
        "CgsCore.StringBase",
        "CgsCore.UniqueId",
        "CgsResource.Handle",
        "char",
        "float32_t",
        "Genesys.genesystype_FFFFFFF8",
        "Genesys.Object",
        "GenesysType_13218",
        "int16_t",
        "int32_t",
        "int8_t",
        "rw.math.vpu.Vector3",
        "uint16_t",
        "uint32_t",
        "uint8_t"
    };

    public static int TotalKnownEntries => HardcodedNames.Count;

    public static bool IsSchemaType(string fullName) =>
        !string.IsNullOrWhiteSpace(fullName) && !PrimitiveOrBaseSchemas.Contains(fullName);

    public static string ShortenSchemaName(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return string.Empty;

        string s = fullName.Trim();
        if (s.StartsWith("Genesys.Gen.", StringComparison.OrdinalIgnoreCase))
            s = s["Genesys.Gen.".Length..];
        else if (s.StartsWith("Genesys.", StringComparison.OrdinalIgnoreCase))
            s = s["Genesys.".Length..];

        return s;
    }

    private static Dictionary<ulong, string> BuildHardcodedDictionary()
    {
        // Hardcoded from BNDL Explorer 0.24 (GAMEPLAY.BNDL -> GenesysType) + resolved GAMEPLAY.BNDL IDs
        return new Dictionary<ulong, string>
        {
            [0x000000005246D78CUL] = "bool8_t",
            [0x0000000040404301UL] = "CgsCore.StringBase",
            [0x00000000B92285F2UL] = "CgsCore.UniqueId",
            [0x000000000B3FE48AUL] = "CgsResource.Handle",
            [0x000000008CFE579FUL] = "char",
            [0x01000000000F30F7UL] = "EasyDrive_EventCarsList",
            [0x00000000530A6D87UL] = "float32_t",
            [0x010000000006FA75UL] = "Genesys.Gen.AIPlayerInstance",
            [0x010000000006FA6FUL] = "Genesys.Gen.AIPlayerType",
            [0x010000000005F643UL] = "Genesys.Gen.AIPlayerType.genesystype_05F643",
            [0x010000000006A582UL] = "Genesys.Gen.AIPlayerType.genesystype_06A582",
            [0x010000000006A583UL] = "Genesys.Gen.AIPlayerType.genesystype_06A583",
            [0x010000000006A587UL] = "Genesys.Gen.AIPlayerType.genesystype_06A587",
            [0x010000000006A588UL] = "Genesys.Gen.AIPlayerType.genesystype_06A588",
            [0x010000000006A589UL] = "Genesys.Gen.AIPlayerType.genesystype_06A589",
            [0x010000000006A5A2UL] = "Genesys.Gen.AIPlayerType.genesystype_06A5A2",
            [0x010000000006A5BDUL] = "Genesys.Gen.AIPlayerType.genesystype_06A5BD",
            [0x010000000006A5BEUL] = "Genesys.Gen.AIPlayerType.genesystype_06A5BE",
            [0x010000000006FA70UL] = "Genesys.Gen.AIPlayerType.genesystype_06FA70",
            [0x010000000006FA71UL] = "Genesys.Gen.AIPlayerType.genesystype_06FA71",
            [0x010000000006FA8AUL] = "Genesys.Gen.AIPlayerType.genesystype_06FA8A",
            [0x010000000006FA8EUL] = "Genesys.Gen.AIPlayerType.genesystype_06FA8E",
            [0x0100000000002793UL] = "Genesys.Gen.CarSelectData",
            [0x0100000000003282UL] = "Genesys.Gen.CarSelectData.Sequences",
            [0x01000000000E92C9UL] = "Genesys.Gen.CarSwapSpot",
            [0x01000000000E92B8UL] = "Genesys.Gen.CarSwapSpot.genesystype_0E92B8",
            [0x01000000000E92CBUL] = "Genesys.Gen.CarSwapSpot.genesystype_0E92CB",
            [0x0100000000042FFBUL] = "Genesys.Gen.CloudCompeteAward",
            [0x010000000004035FUL] = "Genesys.Gen.CloudCompeteAward.genesystype_04035F",
            [0x01000000000EF486UL] = "Genesys.Gen.CloudCompeteAward.genesystype_0EF486",
            [0x01000000000EF576UL] = "Genesys.Gen.CloudCompeteAward.genesystype_0EF576",
            [0x01000000000EF6BBUL] = "Genesys.Gen.CloudCompeteAward.genesystype_0EF6BB",
            [0x01000000000EF6BCUL] = "Genesys.Gen.CloudCompeteAward.genesystype_0EF6BC",
            [0x01000000000EF6BDUL] = "Genesys.Gen.CloudCompeteAward.genesystype_0EF6BD",
            [0x01000000000027DBUL] = "Genesys.Gen.Entitlement",
            [0x01000000000027E0UL] = "Genesys.Gen.EventList",
            [0x01000000000027E1UL] = "Genesys.Gen.EventLocation",
            [0x0100000000002819UL] = "Genesys.Gen.GamePack",
            [0x0100000000002FC8UL] = "Genesys.Gen.GamePack.genesystype_002FC8",
            [0x01000000000F30F5UL] = "Genesys.Gen.Gameplay.AllowedVehicleList",
            [0x0100000000101DAAUL] = "Genesys.Gen.Gameplay.AllowedVehicleList.VehicleAndMods",
            [0x0100000000101DACUL] = "Genesys.Gen.Gameplay.AllowedVehicleList.VehicleAndMods.genesystype_101DAC",
            [0x01000000000F2EF1UL] = "Genesys.Gen.Gameplay.BlacklistShutdownData",
            [0x01000000000F2F24UL] = "Genesys.Gen.Gameplay.BlacklistShutdownData.DamageThreshold",
            [0x01000000000F2F25UL] = "Genesys.Gen.Gameplay.BlacklistShutdownData.DamageThreshold.SpeedC_0F2F25",
            [0x01000000000F2EF3UL] = "Genesys.Gen.Gameplay.BlacklistShutdownData.genesystype_0F2EF3",
            [0x010000000006FCF9UL] = "Genesys.Gen.Gameplay.CopType",
            [0x010000000021288CUL] = "Genesys.Gen.Gameplay.DriftMarker",
            [0x01000000002045B9UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2045B9",
            [0x010000000021288DUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_21288D",
            [0x01000000002195ACUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195AC",
            [0x01000000002195ADUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195AD",
            [0x01000000002195AEUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195AE",
            [0x01000000002195B4UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195B4",
            [0x01000000002195B5UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195B5",
            [0x01000000002195B6UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195B6",
            [0x01000000002195B7UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195B7",
            [0x01000000002195B8UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195B8",
            [0x01000000002195B9UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195B9",
            [0x01000000002195BAUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195BA",
            [0x01000000002195BBUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195BB",
            [0x01000000002195BCUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195BC",
            [0x01000000002195BDUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195BD",
            [0x01000000002195CCUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195CC",
            [0x01000000002195CFUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195CF",
            [0x01000000002195D1UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195D1",
            [0x01000000002195D2UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195D2",
            [0x01000000002195D3UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195D3",
            [0x01000000002195D4UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195D4",
            [0x01000000002195D7UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195D7",
            [0x01000000002195D8UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195D8",
            [0x01000000002195DAUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195DA",
            [0x01000000002195DBUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195DB",
            [0x01000000002195DDUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195DD",
            [0x01000000002195DEUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195DE",
            [0x01000000002195E0UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195E0",
            [0x01000000002195E2UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195E2",
            [0x01000000002195E3UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195E3",
            [0x01000000002195E5UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195E5",
            [0x01000000002195E7UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195E7",
            [0x01000000002195E8UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195E8",
            [0x01000000002195EAUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195EA",
            [0x01000000002195ECUL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195EC",
            [0x01000000002195F0UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195F0",
            [0x01000000002195F2UL] = "Genesys.Gen.Gameplay.DriftMarker.genesystype_2195F2",
            [0x01000000000EF093UL] = "Genesys.Gen.Gameplay.Milestone",
            [0x01000000000EF09EUL] = "Genesys.Gen.Gameplay.Milestone.Entry",
            [0x01000000000EF0D9UL] = "Genesys.Gen.Gameplay.Milestone.genesystype_0EF0D9",
            [0x01000000000EF3E6UL] = "Genesys.Gen.Gameplay.Milestone.genesystype_0EF3E6",
            [0x01000000000EF408UL] = "Genesys.Gen.Gameplay.OfflineUpgrade",
            [0x01000000000F315EUL] = "Genesys.Gen.Gameplay.OfflineUpgrade.genesystype_0F315E",
            [0x01000000000F31D7UL] = "Genesys.Gen.Gameplay.OfflineUpgrade.genesystype_0F31D7",
            [0x01000000000F31E3UL] = "Genesys.Gen.Gameplay.OfflineUpgrade.genesystype_0F31E3",
            [0x010000000017B2DEUL] = "Genesys.Gen.Gameplay.RevengeBonus",
            [0x010000000017B2E2UL] = "Genesys.Gen.Gameplay.RevengeBonus.genesystype_17B2E2",
            [0x010000000017B2E4UL] = "Genesys.Gen.Gameplay.RevengeBonus.genesystype_17B2E4",
            [0x010000000017B2E8UL] = "Genesys.Gen.Gameplay.RevengeBonus.genesystype_17B2E8",
            [0x010000000017B2ECUL] = "Genesys.Gen.Gameplay.RevengeBonus.genesystype_17B2EC",
            [0x010000000017B2F0UL] = "Genesys.Gen.Gameplay.RevengeBonus.genesystype_17B2F0",
            [0x010000000006FB3AUL] = "Genesys.Gen.GameplayTrigger",
            [0x0100000000101D9EUL] = "Genesys.Gen.GameplayTrigger.AIPlayerInformation",
            [0x010000000006CC72UL] = "Genesys.Gen.GameplayTrigger.genesystype_06CC72",
            [0x010000000006FB3BUL] = "Genesys.Gen.GameplayTrigger.Input",
            [0x010000000006FB3CUL] = "Genesys.Gen.GameplayTrigger.Output",
            [0x010000000006FB3DUL] = "Genesys.Gen.GameplayTrigger.Output.genesystype_06FB3D",
            [0x010000000006CC76UL] = "Genesys.Gen.GameplayTrigger.Output.SequenceOutput",
            [0x010000000006CC77UL] = "Genesys.Gen.GameplayTrigger.Output.SequenceOutput.genesystype_06CC77",
            [0x010000000000281DUL] = "Genesys.Gen.GameRank",
            [0x0100000000002821UL] = "Genesys.Gen.GameUnlock",
            [0x000000000C966A95UL] = "Genesys.Gen.GameUnlock.Progression",
            [0x0000000012494E8EUL] = "Genesys.Gen.GameUnlock.UnlockAssetType",
            [0x0100000100002821UL] = "Genesys.Gen.GameUnlockList",
            [0x010000000005F515UL] = "Genesys.Gen.HeatLevel",
            [0x0100000000113265UL] = "Genesys.Gen.HeatLevel.BehaviourCoordination",
            [0x0100000000113267UL] = "Genesys.Gen.HeatLevel.BehaviourCoordination.PursuitBehaviour",
            [0x0100000000113268UL] = "Genesys.Gen.HeatLevel.BehaviourCoordination.PursuitBehaviour.CopBeha_113268",
            [0x0100000000113269UL] = "Genesys.Gen.HeatLevel.BehaviourCoordination.PursuitBehaviour.CopBeha_113269",
            [0x01000000001146B0UL] = "Genesys.Gen.HeatLevel.BehaviourCoordination.PursuitBehaviour.genesystype_1146B0",
            [0x010000000005F51CUL] = "Genesys.Gen.HeatLevel.genesystype_05F51C",
            [0x0100000000101D83UL] = "Genesys.Gen.HeatLevel.genesystype_101D83",
            [0x01000000000029A1UL] = "Genesys.Gen.NitrousParameters",
            [0x0100000000003306UL] = "Genesys.Gen.NitrousParameters.Balancing",
            [0x0100000000003305UL] = "Genesys.Gen.NitrousParameters.CatchingAir",
            [0x01000000000E949DUL] = "Genesys.Gen.NitrousParameters.CrashEscape",
            [0x01000000000F602FUL] = "Genesys.Gen.NitrousParameters.Donutting",
            [0x01000000000032FEUL] = "Genesys.Gen.NitrousParameters.Drifting",
            [0x0100000000003308UL] = "Genesys.Gen.NitrousParameters.FatalHit",
            [0x01000000000033BDUL] = "Genesys.Gen.NitrousParameters.genesystype_0033BD",
            [0x0100000000003304UL] = "Genesys.Gen.NitrousParameters.HighSpeed",
            [0x0100000000003303UL] = "Genesys.Gen.NitrousParameters.HittingAnotherCompetitor",
            [0x010000000021B4FFUL] = "Genesys.Gen.NitrousParameters.JumpUsage",
            [0x0100000000221A8EUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_221A8E",
            [0x0100000000221A8FUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_221A8F",
            [0x0100000000221B15UL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_221B15",
            [0x0100000000221B16UL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_221B16",
            [0x0100000000221B1AUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_221B1A",
            [0x0100000000226EEDUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_226EED",
            [0x0100000000226EEEUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_226EEE",
            [0x0100000000226EEFUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_226EEF",
            [0x010000000023A8EAUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_23A8EA",
            [0x010000000023A8EFUL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_23A8EF",
            [0x010000000023A8F2UL] = "Genesys.Gen.NitrousParameters.JumpUsage.genesystype_23A8F2",
            [0x01000000000032FDUL] = "Genesys.Gen.NitrousParameters.MinSpeed",
            [0x0100000000003302UL] = "Genesys.Gen.NitrousParameters.NitrousPower",
            [0x01000000000F03C0UL] = "Genesys.Gen.NitrousParameters.NitrousUsage",
            [0x01000000000F03C1UL] = "Genesys.Gen.NitrousParameters.PunchUsage",
            [0x010000000007EFE7UL] = "Genesys.Gen.NitrousParameters.Restrictions",
            [0x0100000000003307UL] = "Genesys.Gen.NitrousParameters.Slipstreaming",
            [0x010000000021B4E8UL] = "Genesys.Gen.NitrousParameters.SpeedbreakerUsage",
            [0x01000000000032FFUL] = "Genesys.Gen.NitrousParameters.TakingShortcut",
            [0x0100000000003300UL] = "Genesys.Gen.NitrousParameters.TrafficNearMiss",
            [0x0100000000003301UL] = "Genesys.Gen.NitrousParameters.TrafficOncoming",
            [0x010000000007EFE8UL] = "Genesys.Gen.NitrousParametersUsage",
            [0x01000000000029A3UL] = "Genesys.Gen.NucleusEntitlementTag",
            [0x01000000000029A4UL] = "Genesys.Gen.NucleusEntitlementTags",
            [0x01000000000029A5UL] = "Genesys.Gen.NucleusGrantMappingsList",
            [0x0100000000003309UL] = "Genesys.Gen.NucleusGrantMappingsList.Mapping",
            [0x01000001000033BEUL] = "Genesys.Gen.NucleusGrantMappingsList.Mapping",
            [0x0100000000148EB9UL] = "Genesys.Gen.Online.DrivingTestList",
            [0x010000000010E307UL] = "Genesys.Gen.Online.DrivingTestListGroup",
            [0x010000000010E310UL] = "Genesys.Gen.Online.DrivingTestListGroups",
            [0x010000000010E311UL] = "Genesys.Gen.Online.DrivingTestListGroups.genesystype_10E311",
            [0x0100000000148ECCUL] = "Genesys.Gen.Online.LicensePlate",
            [0x0100000000148ECDUL] = "Genesys.Gen.Online.LicensePlate.genesystype_148ECD",
            [0x0100000000045F3DUL] = "Genesys.Gen.OnlineChallenge",
            [0x010000000004340EUL] = "Genesys.Gen.OnlineChallenge.genesystype_04340E",
            [0x0100000000045F3EUL] = "Genesys.Gen.OnlineChallenge.genesystype_045F3E",
            [0x0100000000045F43UL] = "Genesys.Gen.OnlineChallenge.genesystype_045F43",
            [0x01000000000460A8UL] = "Genesys.Gen.OnlineChallenge.genesystype_0460A8",
            [0x010000000010E3D7UL] = "Genesys.Gen.OnlineChallenge.genesystype_10E3D7",
            [0x010000000019D8A7UL] = "Genesys.Gen.OnlineChallenge.genesystype_19D8A7",
            [0x01000000001FAEACUL] = "Genesys.Gen.OnlineChallenge.genesystype_1FAEAC",
            [0x01000000001FAEB1UL] = "Genesys.Gen.OnlineChallenge.genesystype_1FAEB1",
            [0x01000000001FF3D3UL] = "Genesys.Gen.OnlineChallenge.genesystype_1FF3D3",
            [0x01000000001FF3D7UL] = "Genesys.Gen.OnlineChallenge.genesystype_1FF3D7",
            [0x0100000000045FD0UL] = "Genesys.Gen.OnlineChallengeTarget",
            [0x010000000017D1BEUL] = "Genesys.Gen.PaintPack",
            [0x010000000017D1BFUL] = "Genesys.Gen.PaintPackGroup",
            [0x010000000017D1C0UL] = "Genesys.Gen.PaintPackGroup.genesystype_17D1C0",
            [0x010000000007F12DUL] = "Genesys.Gen.PerformanceModificationItem",
            [0x01000000000F5E02UL] = "Genesys.Gen.PerformanceModificationItem.genesystype_0F5E02",
            [0x01000000000F5E09UL] = "Genesys.Gen.PerformanceModificationItem.genesystype_0F5E09",
            [0x010000000007F12EUL] = "Genesys.Gen.PerformanceModifier",
            [0x0100000000102926UL] = "Genesys.Gen.Physics.CrashingRules",
            [0x0100000000102927UL] = "Genesys.Gen.Physics.CrashingRules.ImpactRules",
            [0x010000000010292AUL] = "Genesys.Gen.Physics.CrashingRules.ImpactRules.DamageToDeal",
            [0x010000000010292BUL] = "Genesys.Gen.Physics.CrashingRules.ImpactRules.DamageToDeal.genesystype_10292B",
            [0x0100000000102928UL] = "Genesys.Gen.Physics.CrashingRules.ImpactRules.genesystype_102928",
            [0x01000000001028BDUL] = "Genesys.Gen.Physics.DamageBarProfile",
            [0x010000000010293DUL] = "Genesys.Gen.Physics.DamageBarProfile.ImpactLocationDamageScale",
            [0x01000000001028BEUL] = "Genesys.Gen.Physics.DamageBarProfile.Segment",
            [0x01000000000029E8UL] = "Genesys.Gen.RoadBlockDefinition",
            [0x0100000000093762UL] = "Genesys.Gen.RoadBlockInstance",
            [0x01000000000029E9UL] = "Genesys.Gen.RoadBlockLayer",
            [0x010000000000332AUL] = "Genesys.Gen.RoadBlockLayer.Item",
            [0x01000000000033A2UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0033A2",
            [0x01000000000033B7UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0033B7",
            [0x01000000000033BAUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0033BA",
            [0x01000000000033BCUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0033BC",
            [0x01000000000033C8UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0033C8",
            [0x01000000000033D1UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0033D1",
            [0x01000000000040EEUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0040EE",
            [0x0100000000004139UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_004139",
            [0x010000000000413AUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_00413A",
            [0x0100000000004218UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_004218",
            [0x0100000000017167UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017167",
            [0x01000000000171DCUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0171DC",
            [0x01000000000171DFUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0171DF",
            [0x01000000000171F5UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0171F5",
            [0x01000000000171FAUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0171FA",
            [0x01000000000171FBUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_0171FB",
            [0x0100000000017200UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017200",
            [0x0100000000017201UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017201",
            [0x0100000000017202UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017202",
            [0x0100000000017203UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017203",
            [0x0100000000017204UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017204",
            [0x0100000000017205UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017205",
            [0x0100000000017206UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017206",
            [0x0100000000017207UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017207",
            [0x0100000000017208UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017208",
            [0x010000000001720CUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_01720C",
            [0x010000000001720DUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_01720D",
            [0x0100000000017211UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017211",
            [0x0100000000017214UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017214",
            [0x0100000000017215UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017215",
            [0x010000000001721AUL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_01721A",
            [0x0100000000017231UL] = "Genesys.Gen.RoadBlockLayer.Item.genesystype_017231",
            [0x010000000004618FUL] = "Genesys.Gen.Rollout",
            [0x0100000000046194UL] = "Genesys.Gen.Rollout.genesystype_046194",
            [0x010000000004645EUL] = "Genesys.Gen.Rollout.WeaponData",
            [0x0100000000046421UL] = "Genesys.Gen.Rollout.WeaponData.genesystype_046421",
            [0x0100000000093882UL] = "Genesys.Gen.Safehouse",
            [0x0100000000093887UL] = "Genesys.Gen.Safehouse.genesystype_093887",
            [0x010000000005F392UL] = "Genesys.Gen.ScoringAction",
            [0x010000000005F3BDUL] = "Genesys.Gen.ScoringAction.genesystype_05F3BD",
            [0x0100000000093793UL] = "Genesys.Gen.ScoringAction.genesystype_093793",
            [0x01000000000937C1UL] = "Genesys.Gen.ScoringAction.genesystype_0937C1",
            [0x01000000000937C2UL] = "Genesys.Gen.ScoringAction.genesystype_0937C2",
            [0x010000000017466CUL] = "Genesys.Gen.ScoringAction.genesystype_17466C",
            [0x010000000017466DUL] = "Genesys.Gen.ScoringAction.genesystype_17466D",
            [0x010000000017466EUL] = "Genesys.Gen.ScoringAction.genesystype_17466E",
            [0x0100000000174673UL] = "Genesys.Gen.ScoringAction.genesystype_174673",
            [0x0100000000174676UL] = "Genesys.Gen.ScoringAction.genesystype_174676",
            [0x0100000000174677UL] = "Genesys.Gen.ScoringAction.genesystype_174677",
            [0x0100000000174678UL] = "Genesys.Gen.ScoringAction.genesystype_174678",
            [0x010000000017AD2CUL] = "Genesys.Gen.ScoringAction.genesystype_17AD2C",
            [0x010000000017AD2DUL] = "Genesys.Gen.ScoringAction.genesystype_17AD2D",
            [0x010000000017AD2EUL] = "Genesys.Gen.ScoringAction.genesystype_17AD2E",
            [0x010000000017AD32UL] = "Genesys.Gen.ScoringAction.genesystype_17AD32",
            [0x010000000017AD34UL] = "Genesys.Gen.ScoringAction.genesystype_17AD34",
            [0x010000000017AD7EUL] = "Genesys.Gen.ScoringAction.genesystype_17AD7E",
            [0x010000000017AD7FUL] = "Genesys.Gen.ScoringAction.genesystype_17AD7F",
            [0x010000000017AD85UL] = "Genesys.Gen.ScoringAction.genesystype_17AD85",
            [0x010000000017AD86UL] = "Genesys.Gen.ScoringAction.genesystype_17AD86",
            [0x010000000017AD89UL] = "Genesys.Gen.ScoringAction.genesystype_17AD89",
            [0x010000000017AD8BUL] = "Genesys.Gen.ScoringAction.genesystype_17AD8B",
            [0x010000000017B2B9UL] = "Genesys.Gen.ScoringAction.genesystype_17B2B9",
            [0x010000000015034FUL] = "Genesys.Gen.ScoringAction.OnlineScoringFeedback",
            [0x0100000000002A49UL] = "Genesys.Gen.StoreItem",
            [0x0100000000002A4BUL] = "Genesys.Gen.StorePack",
            [0x0100000000002A4CUL] = "Genesys.Gen.StorePackList",
            [0x0100000000002A5EUL] = "Genesys.Gen.ThankyouMapping",
            [0x0100000000002A5FUL] = "Genesys.Gen.ThankYouScreenItem",
            [0x0100000000002A75UL] = "Genesys.Gen.UICamera",
            [0x01000000FFFFFFF8UL] = "Genesys.genesystype_FFFFFFF8",
            [0x000000002EDB25E7UL] = "Genesys.Object",
            [0x010000000016BC53UL] = "GenesysType_1490003",
            [0x010000000016BCE1UL] = "GenesysType_1490145",
            [0x010000000016BCE8UL] = "GenesysType_1490152",
            [0x010000000005F393UL] = "GenesysType_390035",
            [0x00000000BFD40C35UL] = "int16_t",
            [0x0000000012D46C62UL] = "int32_t",
            [0x000000001C554140UL] = "int8_t",
            [0x00000000B6440AB1UL] = "rw.math.vpu.Vector3",
            [0x00000000A32A93D6UL] = "uint16_t",
            [0x000000000E2AF381UL] = "uint32_t",
            [0x000000008EABC011UL] = "uint8_t"
        };
    }

    public static string Lookup(ulong resourceId)
    {
        if (HardcodedNames.TryGetValue(resourceId, out string? exact))
            return exact;

        if ((resourceId & 0xFF00000000000000UL) == 0x0100000000000000UL)
        {
            ulong stripped = resourceId & 0x00FFFFFFFFFFFFFFUL;
            if (HardcodedNames.TryGetValue(stripped, out string? strippedMatch))
                return strippedMatch;
        }

        return string.Empty;
    }
}

public static class GenesysPayloadDecoder
{
    public static string SummarizeResource(BndlResource res, bool isLe)
    {
        var parts = new List<string>();

        var namedImports = res.Imports
            .Where(imp => imp.ImportedResourceId != res.ResourceId && !string.IsNullOrEmpty(imp.ResolvedName))
            .Select(imp => BndlNameDictionary.ShortenSchemaName(imp.ResolvedName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        if (namedImports.Count > 0)
            parts.Add($"Imports: {string.Join(", ", namedImports)}");

        if (res.Chunks.Count == 0)
            return string.Join(" | ", parts);

        byte[] data = res.Chunks[0].Data;
        if (data.Length == 0)
            return string.Join(" | ", parts);

        var numericValues = new List<string>();
        for (int pos = 0; pos + 4 <= data.Length && numericValues.Count < 6; pos += 4)
        {
            uint raw = isLe
                ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos, 4))
                : BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos, 4));

            if (raw == 0)
                continue;

            float f = BitConverter.Int32BitsToSingle(unchecked((int)raw));
            if (IsPlausibleGameplayFloat(f))
                numericValues.Add($"{f:0.##}f");
            else if (raw <= 50000)
                numericValues.Add($"{raw}");
        }

        if (numericValues.Count > 0)
            parts.Add($"Vals: [{string.Join(", ", numericValues)}]");

        return parts.Count > 0 ? string.Join(" | ", parts) : $"{data.Length} bytes";
    }

    public static string SummarizeThreeWayDiff(
        BndlResource? baseRes,
        BndlResource? targetRes,
        BndlResource? donorRes,
        bool isLe)
    {
        if (donorRes == null)
            return "—";

        byte[] donorBytes = donorRes.Chunks.FirstOrDefault()?.Data ?? Array.Empty<byte>();
        if (baseRes == null)
            return $"New resource ({donorBytes.Length} B) — {SummarizeResource(donorRes, isLe)}";

        byte[] baseBytes = baseRes.Chunks.FirstOrDefault()?.Data ?? Array.Empty<byte>();
        if (baseBytes.AsSpan().SequenceEqual(donorBytes))
        {
            if (targetRes != null)
            {
                byte[] targetBytes = targetRes.Chunks.FirstOrDefault()?.Data ?? Array.Empty<byte>();
                if (!baseBytes.AsSpan().SequenceEqual(targetBytes))
                    return "Modified in Target only";
            }
            return "Identical to Base";
        }

        var diffs = new List<string>();
        int minLen = Math.Min(baseBytes.Length, donorBytes.Length);
        int alignedEnd = minLen & ~3;

        for (int pos = 0; pos < alignedEnd && diffs.Count < 5; pos += 4)
        {
            uint bRaw = isLe
                ? BinaryPrimitives.ReadUInt32LittleEndian(baseBytes.AsSpan(pos, 4))
                : BinaryPrimitives.ReadUInt32BigEndian(baseBytes.AsSpan(pos, 4));
            uint dRaw = isLe
                ? BinaryPrimitives.ReadUInt32LittleEndian(donorBytes.AsSpan(pos, 4))
                : BinaryPrimitives.ReadUInt32BigEndian(donorBytes.AsSpan(pos, 4));

            if (bRaw == dRaw)
                continue;

            diffs.Add($"+0x{pos:X2}: {FormatWordSmart(bRaw)}→{FormatWordSmart(dRaw)}");
        }

        if (baseBytes.Length != donorBytes.Length)
            diffs.Add($"Size: {baseBytes.Length}B→{donorBytes.Length}B");

        return diffs.Count > 0 ? string.Join(" | ", diffs) : "Byte-level diff";
    }

    public static string BuildDetailedThreeWayReport(ThreeWayCompareEntry entry, bool isLe)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Resolved Name / Schema: {(string.IsNullOrEmpty(entry.ResolvedName) ? "(Unnamed)" : entry.ResolvedName)}");
        sb.AppendLine($"Asset Type:             {entry.AssetType}");
        sb.AppendLine($"Resource ID:            {entry.ResourceIdHex}");
        sb.AppendLine($"3-Way Status:           {entry.StatusText}");

        var primaryRes = entry.DonorResource ?? entry.TargetResource ?? entry.BaseResource;
        if (primaryRes != null && primaryRes.Imports.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("=== Archive-Level Imports ===");
            foreach (var imp in primaryRes.Imports)
            {
                string impName = string.IsNullOrEmpty(imp.ResolvedName) ? "(Unresolved ID)" : imp.ResolvedName;
                sb.AppendLine($"  Patch +0x{imp.PatchOffset:X4} -> {imp.ImportedResourceId:X16}  [{impName}]");
            }
        }

        byte[] bytesBase = entry.BaseResource?.Chunks.FirstOrDefault()?.Data ?? Array.Empty<byte>();
        byte[] bytesTarget = entry.TargetResource?.Chunks.FirstOrDefault()?.Data ?? Array.Empty<byte>();
        byte[] bytesDonor = entry.DonorResource?.Chunks.FirstOrDefault()?.Data ?? Array.Empty<byte>();

        sb.AppendLine();
        sb.AppendLine($"=== 4-Byte Word Decoder (Base: {bytesBase.Length} B | Target: {bytesTarget.Length} B | Donor: {bytesDonor.Length} B) ===");
        sb.AppendLine("Offset | Base (Hex / Float / Int)          | Target (Hex / Float / Int)        | Donor (Hex / Float / Int)         | Diff Flag");
        sb.AppendLine(new string('-', 132));

        int maxWords = Math.Min(Math.Max(bytesBase.Length, Math.Max(bytesTarget.Length, bytesDonor.Length)), 2048);
        for (int pos = 0; pos < maxWords; pos += 4)
        {
            string colBase = FormatDecodedWordCell(bytesBase, pos, isLe);
            string colTarget = FormatDecodedWordCell(bytesTarget, pos, isLe);
            string colDonor = FormatDecodedWordCell(bytesDonor, pos, isLe);

            bool baseEqDonor = AreWordsEqual(bytesBase, bytesDonor, pos);
            bool baseEqTarget = AreWordsEqual(bytesBase, bytesTarget, pos);

            string flag = (!baseEqDonor && !baseEqTarget && !AreWordsEqual(bytesTarget, bytesDonor, pos))
                ? "CONFLICT"
                : (!baseEqDonor ? "DONOR_CHG" : (!baseEqTarget ? "TARGET_CHG" : ""));

            sb.AppendLine($"+0x{pos:X3} | {colBase,-33} | {colTarget,-33} | {colDonor,-33} | {flag}");
        }

        return sb.ToString();
    }

    private static bool AreWordsEqual(byte[] a, byte[] b, int pos)
    {
        if (pos >= a.Length && pos >= b.Length) return true;
        if (pos + 4 > a.Length || pos + 4 > b.Length) return false;
        return a.AsSpan(pos, 4).SequenceEqual(b.AsSpan(pos, 4));
    }

    private static string FormatDecodedWordCell(byte[] data, int pos, bool isLe)
    {
        if (pos >= data.Length)
            return "(EOF)";
        if (pos + 4 > data.Length)
            return BitConverter.ToString(data, pos, data.Length - pos).Replace("-", " ");

        uint raw = isLe
            ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos, 4))
            : BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos, 4));

        if (raw == 0)
            return "00000000  (0)";

        float f = BitConverter.Int32BitsToSingle(unchecked((int)raw));
        string smart = IsPlausibleGameplayFloat(f)
            ? $"{f:0.###}f / {raw}"
            : $"{unchecked((int)raw)}";

        return $"{raw:X8}  ({smart})";
    }

    private static string FormatWordSmart(uint raw)
    {
        if (raw == 0)
            return "0";

        float f = BitConverter.Int32BitsToSingle(unchecked((int)raw));
        if (IsPlausibleGameplayFloat(f))
            return $"{f:0.###}f";

        if (raw <= 100000)
            return $"{raw}";

        return $"0x{raw:X8}";
    }

    private static bool IsPlausibleGameplayFloat(float f)
    {
        if (!float.IsFinite(f) || f == 0f)
            return false;

        float abs = Math.Abs(f);
        return abs >= 0.0005f && abs <= 100000f;
    }
}

public static class BndlRepacker
{
    public static byte[] BuildMergedArchive(
        BndlArchive targetArchive,
        IReadOnlyDictionary<ResourceMatchKey, BndlResource> replacements,
        IReadOnlyList<BndlResource> additions)
    {
        bool isLe = targetArchive.Header.IsLittleEndian;
        ushort version = targetArchive.Header.Version;
        int entryStride = version >= 5 ? 0x48 : 0x40;

        var finalResources = new List<BndlResource>(targetArchive.Resources.Count + additions.Count);
        var counts = new Dictionary<(ulong ResourceId, uint TypeId), int>();

        foreach (var res in targetArchive.Resources)
        {
            var idPair = (res.ResourceId, res.TypeId);
            counts.TryGetValue(idPair, out int occ);
            counts[idPair] = occ + 1;

            var key = new ResourceMatchKey(res.ResourceId, res.TypeId, occ);
            finalResources.Add(replacements.TryGetValue(key, out var replacement) ? replacement : res);
        }

        finalResources.AddRange(additions);

        int poolCount = version >= 5 ? 4 : 3;
        var pools = new MemoryStream[poolCount];
        for (int p = 0; p < poolCount; p++)
            pools[p] = new MemoryStream();

        byte[] entryTableBytes = new byte[finalResources.Count * entryStride];

        for (int i = 0; i < finalResources.Count; i++)
        {
            BndlResource res = finalResources[i];
            int entryOffset = i * entryStride;

            if (res.RawEntryBytes.Length == entryStride)
                Buffer.BlockCopy(res.RawEntryBytes, 0, entryTableBytes, entryOffset, entryStride);

            uint[] uncompRaw = new uint[poolCount];
            uint[] compSizes = new uint[poolCount];
            uint[] relOffsets = new uint[poolCount];

            for (int c = 0; c < poolCount; c++)
            {
                uint origUncompRaw = version >= 5
                    ? ReadU32(entryTableBytes, entryOffset + 0x18 + c * 4, isLe)
                    : ReadU32(entryTableBytes, entryOffset + 0x10 + c * 4, isLe);
                uint alignExp = origUncompRaw >> 28;
                uncompRaw[c] = alignExp << 28;
            }

            foreach (BndlChunk chunk in res.Chunks)
            {
                int c = chunk.Index;
                if (c < 0 || c >= poolCount)
                    continue;

                MemoryStream poolStream = pools[c];
                int alignment = Math.Max(1, chunk.Alignment);
                long remainder = poolStream.Position % alignment;
                if (remainder != 0)
                {
                    int pad = (int)(alignment - remainder);
                    poolStream.Write(new byte[pad], 0, pad);
                }

                relOffsets[c] = (uint)poolStream.Position;
                byte[] payloadToWrite = chunk.RawArchiveBytes;
                poolStream.Write(payloadToWrite, 0, payloadToWrite.Length);

                uint alignExp = (uint)BitOperationsLog2((uint)alignment);
                uncompRaw[c] = (alignExp << 28) | ((uint)chunk.Data.Length & 0x0FFFFFFF);
                compSizes[c] = (uint)payloadToWrite.Length;
            }

            if (version >= 5)
            {
                for (int c = 0; c < 4; c++)
                {
                    WriteU32(entryTableBytes, entryOffset + 0x18 + c * 4, uncompRaw[c], isLe);
                    WriteU32(entryTableBytes, entryOffset + 0x28 + c * 4, compSizes[c], isLe);
                }
                WriteU32(entryTableBytes, entryOffset + 0x40, relOffsets[0], isLe);
                WriteU32(entryTableBytes, entryOffset + 0x44, relOffsets[1], isLe);
            }
            else
            {
                for (int c = 0; c < 3; c++)
                {
                    WriteU32(entryTableBytes, entryOffset + 0x10 + c * 4, uncompRaw[c], isLe);
                    WriteU32(entryTableBytes, entryOffset + 0x1C + c * 4, compSizes[c], isLe);
                    WriteU32(entryTableBytes, entryOffset + 0x28 + c * 4, relOffsets[c], isLe);
                }
            }
        }

        using var output = new MemoryStream();

        int headerSize = (int)targetArchive.Header.EntriesOffset;
        byte[] headerBytes = new byte[headerSize];
        int copyHeaderLen = Math.Min(headerSize, targetArchive.RawHeaderBytes.Length);
        Buffer.BlockCopy(targetArchive.RawHeaderBytes, 0, headerBytes, 0, copyHeaderLen);

        output.Write(headerBytes, 0, headerBytes.Length);
        uint entriesOffset = (uint)output.Position;

        output.Write(entryTableBytes, 0, entryTableBytes.Length);
        if (targetArchive.RawImportTableBytes.Length > 0)
            output.Write(targetArchive.RawImportTableBytes, 0, targetArchive.RawImportTableBytes.Length);
        AlignStream(output, 16);

        uint pool0Offset = (uint)output.Position;
        pools[0].Position = 0;
        pools[0].CopyTo(output);
        if (pools[1].Length > 0) AlignStream(output, 16);

        uint pool1Offset = (uint)output.Position;
        pools[1].Position = 0;
        pools[1].CopyTo(output);
        if (pools[2].Length > 0) AlignStream(output, 16);

        uint pool2Offset = (uint)output.Position;
        pools[2].Position = 0;
        pools[2].CopyTo(output);
        if (version >= 5 && pools[3].Length > 0) AlignStream(output, 16);

        uint pool3Offset = (uint)output.Position;
        if (version >= 5)
        {
            pools[3].Position = 0;
            pools[3].CopyTo(output);
        }

        uint totalSize = (uint)output.Position;
        byte[] finalFile = output.ToArray();

        if (version >= 5 && finalFile.Length >= 0x70)
        {
            WriteU32(finalFile, 0x08, totalSize, isLe);
            WriteU32(finalFile, 0x0C, (uint)finalResources.Count, isLe);
            WriteU32(finalFile, 0x10, entriesOffset, isLe);
            WriteU32(finalFile, 0x14, pool0Offset, isLe);
            WriteU32(finalFile, 0x18, pool1Offset, isLe);
            WriteU32(finalFile, 0x1C, pool2Offset, isLe);
            WriteU32(finalFile, 0x20, pool3Offset, isLe);
        }
        else
        {
            WriteU32(finalFile, 0x0C, (uint)finalResources.Count, isLe);
            WriteU32(finalFile, 0x10, entriesOffset, isLe);
            WriteU32(finalFile, 0x14, pool0Offset, isLe);
            WriteU32(finalFile, 0x18, pool1Offset, isLe);
            WriteU32(finalFile, 0x1C, pool2Offset, isLe);
        }

        BndlArchive verified = BndlArchive.Parse("merged_verify.bndl", finalFile);
        var verifiedMap = BuildKeyedMap(verified.Resources);
        foreach (var kvp in replacements)
        {
            if (!verifiedMap.TryGetValue(kvp.Key, out var actual) || !AreResourcesIdentical(actual, kvp.Value))
            {
                throw new InvalidOperationException(
                    $"Verification failed for replaced resource {kvp.Key.ResourceId:X16}: output bytes did not match Slot 3.");
            }
        }

        foreach (var added in additions)
        {
            bool found = verified.Resources.Any(r =>
                r.ResourceId == added.ResourceId &&
                r.TypeId == added.TypeId &&
                AreResourcesIdentical(r, added));

            if (!found)
            {
                throw new InvalidOperationException(
                    $"Verification failed for added resource {added.ResourceId:X16}: output bytes were missing or mismatched.");
            }
        }

        return finalFile;
    }

    public static Dictionary<ResourceMatchKey, BndlResource> BuildKeyedMap(IReadOnlyList<BndlResource> resources)
    {
        var counts = new Dictionary<(ulong ResourceId, uint TypeId), int>();
        var map = new Dictionary<ResourceMatchKey, BndlResource>(resources.Count);

        foreach (var res in resources)
        {
            var idPair = (res.ResourceId, res.TypeId);
            counts.TryGetValue(idPair, out int occ);
            counts[idPair] = occ + 1;
            map[new ResourceMatchKey(res.ResourceId, res.TypeId, occ)] = res;
        }

        return map;
    }

    public static bool AreResourcesIdentical(BndlResource a, BndlResource b)
    {
        if (a.Chunks.Count != b.Chunks.Count)
            return false;

        for (int i = 0; i < a.Chunks.Count; i++)
        {
            if (a.Chunks[i].Index != b.Chunks[i].Index)
                return false;

            if (!a.Chunks[i].Data.AsSpan().SequenceEqual(b.Chunks[i].Data))
                return false;
        }

        return true;
    }

    private static void AlignStream(MemoryStream ms, int alignment)
    {
        long rem = ms.Position % alignment;
        if (rem != 0)
        {
            int pad = (int)(alignment - rem);
            ms.Write(new byte[pad], 0, pad);
        }
    }

    private static int BitOperationsLog2(uint value)
    {
        int log = 0;
        while ((value >>= 1) != 0) log++;
        return log;
    }

    private static uint ReadU32(byte[] buf, int offset, bool isLe) =>
        isLe ? BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(offset, 4))
             : BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(offset, 4));

    private static void WriteU32(byte[] buf, int offset, uint value, bool isLe)
    {
        if (isLe) BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(offset, 4), value);
        else BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(offset, 4), value);
    }
}

public sealed class BndlArchive
{
    public string FileName { get; }
    public BndlHeader Header { get; }
    public byte[] RawHeaderBytes { get; }
    public byte[] RawImportTableBytes { get; }
    public IReadOnlyList<BndlResource> Resources { get; }

    private BndlArchive(
        string fileName,
        BndlHeader header,
        byte[] rawHeaderBytes,
        byte[] rawImportTableBytes,
        List<BndlResource> resources)
    {
        FileName = fileName;
        Header = header;
        RawHeaderBytes = rawHeaderBytes;
        RawImportTableBytes = rawImportTableBytes;
        Resources = resources;
    }

    public static BndlArchive Parse(string fileName, ReadOnlySpan<byte> data)
    {
        if (data.Length < 0x30 || data[0] != (byte)'b' || data[1] != (byte)'n' || data[2] != (byte)'d' || data[3] != (byte)'2')
            throw new InvalidDataException($"'{fileName}' is not a valid Criterion 'bnd2' archive.");

        ushort versionLe = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0x04, 2));
        bool isLe = versionLe <= 0x00FF;

        ushort version = ReadU16(data, 0x04, isLe);
        ushort platform = ReadU16(data, 0x06, isLe);

        uint totalSizeOrDebug;
        uint entryCount;
        uint entriesOffset;
        uint[] poolOffsets;
        uint flags;
        string bundleName = string.Empty;

        if (version >= 5 && data.Length >= 0x70)
        {
            totalSizeOrDebug = ReadU32(data, 0x08, isLe);
            entryCount = ReadU32(data, 0x0C, isLe);
            entriesOffset = ReadU32(data, 0x10, isLe);
            uint pool0Offset = ReadU32(data, 0x14, isLe);
            uint pool1Offset = ReadU32(data, 0x18, isLe);
            uint pool2Offset = ReadU32(data, 0x1C, isLe);
            uint pool3Offset = ReadU32(data, 0x20, isLe);
            flags = ReadU32(data, 0x24, isLe);
            poolOffsets = new[] { pool0Offset, pool1Offset, pool2Offset, pool3Offset };

            ReadOnlySpan<byte> nameBytes = data.Slice(0x34, 0x3C);
            int nullIdx = nameBytes.IndexOf((byte)0);
            if (nullIdx > 0)
                bundleName = Encoding.ASCII.GetString(nameBytes.Slice(0, nullIdx));
        }
        else
        {
            totalSizeOrDebug = ReadU32(data, 0x08, isLe);
            entryCount = ReadU32(data, 0x0C, isLe);
            entriesOffset = ReadU32(data, 0x10, isLe);
            uint pool0Offset = ReadU32(data, 0x14, isLe);
            uint pool1Offset = ReadU32(data, 0x18, isLe);
            uint pool2Offset = ReadU32(data, 0x1C, isLe);
            flags = ReadU32(data, 0x20, isLe);
            poolOffsets = new[] { pool0Offset, pool1Offset, pool2Offset };
        }

        byte[] rawHeaderBytes = entriesOffset <= data.Length
            ? data.Slice(0, (int)entriesOffset).ToArray()
            : Array.Empty<byte>();

        var header = new BndlHeader(
            isLe, version, platform, totalSizeOrDebug, entryCount,
            entriesOffset, poolOffsets, flags, bundleName);

        int entryStride = version >= 5 ? 0x48 : 0x40;
        long importTableStart = (long)entriesOffset + (entryCount * entryStride);
        long firstPoolOffset = poolOffsets.Where(p => p > 0).DefaultIfEmpty((uint)importTableStart).Min();
        int importTableLength = (firstPoolOffset > importTableStart && firstPoolOffset <= data.Length)
            ? (int)(firstPoolOffset - importTableStart)
            : 0;

        ReadOnlySpan<byte> importTableSpan = importTableLength > 0
            ? data.Slice((int)importTableStart, importTableLength)
            : ReadOnlySpan<byte>.Empty;

        byte[] rawImportTableBytes = importTableLength > 0
            ? importTableSpan.ToArray()
            : Array.Empty<byte>();

        var rawResources = new List<BndlResource>((int)entryCount);

        for (int i = 0; i < entryCount; i++)
        {
            int baseOffset = (int)entriesOffset + (i * entryStride);
            if (baseOffset + entryStride > data.Length)
                throw new EndOfStreamException($"Unexpected end of file while reading resource entry {i}.");

            byte[] rawEntryBytes = data.Slice(baseOffset, entryStride).ToArray();

            ulong resourceId = ReadU64(data, baseOffset + 0x00, isLe);
            ulong importHash = ReadU64(data, baseOffset + 0x08, isLe);

            uint[] uncompRaw;
            uint[] compSizes;
            uint[] relOffsets;
            uint importOffset;
            uint typeId;
            ushort importCount;
            byte entryFlags;
            byte streamIndex;

            if (version >= 5)
            {
                uncompRaw = new[]
                {
                    ReadU32(data, baseOffset + 0x18, isLe),
                    ReadU32(data, baseOffset + 0x1C, isLe),
                    ReadU32(data, baseOffset + 0x20, isLe),
                    ReadU32(data, baseOffset + 0x24, isLe)
                };

                compSizes = new[]
                {
                    ReadU32(data, baseOffset + 0x28, isLe),
                    ReadU32(data, baseOffset + 0x2C, isLe),
                    ReadU32(data, baseOffset + 0x30, isLe),
                    ReadU32(data, baseOffset + 0x34, isLe)
                };

                typeId = ReadU32(data, baseOffset + 0x38, isLe);
                importOffset = ReadU16(data, baseOffset + 0x3C, isLe);
                importCount = ReadU16(data, baseOffset + 0x3E, isLe);

                relOffsets = new[]
                {
                    ReadU32(data, baseOffset + 0x40, isLe),
                    ReadU32(data, baseOffset + 0x44, isLe),
                    0u,
                    0u
                };

                entryFlags = data[baseOffset + 0x10];
                streamIndex = data[baseOffset + 0x11];
            }
            else
            {
                uncompRaw = new[]
                {
                    ReadU32(data, baseOffset + 0x10, isLe),
                    ReadU32(data, baseOffset + 0x14, isLe),
                    ReadU32(data, baseOffset + 0x18, isLe)
                };

                compSizes = new[]
                {
                    ReadU32(data, baseOffset + 0x1C, isLe),
                    ReadU32(data, baseOffset + 0x20, isLe),
                    ReadU32(data, baseOffset + 0x24, isLe)
                };

                relOffsets = new[]
                {
                    ReadU32(data, baseOffset + 0x28, isLe),
                    ReadU32(data, baseOffset + 0x2C, isLe),
                    ReadU32(data, baseOffset + 0x30, isLe)
                };

                importOffset = ReadU32(data, baseOffset + 0x34, isLe);
                typeId = ReadU32(data, baseOffset + 0x38, isLe);
                importCount = ReadU16(data, baseOffset + 0x3C, isLe);
                entryFlags = data[baseOffset + 0x3E];
                streamIndex = data[baseOffset + 0x3F];
            }

            var chunks = new List<BndlChunk>(uncompRaw.Length);
            for (int c = 0; c < uncompRaw.Length; c++)
            {
                uint uncompSize = uncompRaw[c] & 0x0FFFFFFF;
                int alignment = 1 << (int)(uncompRaw[c] >> 28);
                uint compSize = compSizes[c];

                if (compSize == 0)
                    continue;

                long absOffset = (long)header.PoolOffsets[c] + relOffsets[c];
                if (absOffset < 0 || absOffset + compSize > data.Length)
                {
                    throw new InvalidDataException(
                        $"Resource {resourceId:X16} pool {c} points outside file bounds (0x{absOffset:X} + 0x{compSize:X}).");
                }

                ReadOnlySpan<byte> rawSlice = data.Slice((int)absOffset, (int)compSize);
                byte[] rawBytes = rawSlice.ToArray();
                byte[] payload = TryDecompressZlib(rawSlice, (int)uncompSize);

                chunks.Add(new BndlChunk(c, absOffset, compSize, alignment, payload, rawBytes));
            }

            rawResources.Add(new BndlResource(
                i, resourceId, importHash, typeId, ResolveTypeName(typeId, version),
                string.Empty, string.Empty, importOffset, importCount, entryFlags, streamIndex,
                rawEntryBytes, Array.Empty<BndlImportEntry>(), chunks));
        }

        var resolvedResources = new List<BndlResource>(rawResources.Count);
        foreach (var r in rawResources)
        {
            var imports = ParseArchiveImportsForResource(r, importTableSpan, isLe);
            string finalName = BndlNameDictionary.Lookup(r.ResourceId);

            if (string.IsNullOrEmpty(finalName))
            {
                var schemaImport =
                    imports.FirstOrDefault(imp => imp.PatchOffset == 0 && BndlNameDictionary.IsSchemaType(imp.ResolvedName))
                    ?? imports.FirstOrDefault(imp => BndlNameDictionary.IsSchemaType(imp.ResolvedName))
                    ?? imports.FirstOrDefault(imp => !string.IsNullOrEmpty(imp.ResolvedName));

                if (schemaImport != null)
                {
                    string shortSchema = BndlNameDictionary.ShortenSchemaName(schemaImport.ResolvedName);
                    finalName = r.TypeId == 0x0000 ? $"{shortSchema} (Instance)" : shortSchema;
                }
            }

            var updated = r with
            {
                InternalName = SanitizeFileName(finalName),
                Imports = imports
            };

            string decodedSummary = GenesysPayloadDecoder.SummarizeResource(updated, isLe);
            resolvedResources.Add(updated with { DecodedSummary = decodedSummary });
        }

        return new BndlArchive(fileName, header, rawHeaderBytes, rawImportTableBytes, resolvedResources);
    }

    private static List<BndlImportEntry> ParseArchiveImportsForResource(
        BndlResource res,
        ReadOnlySpan<byte> importTableSpan,
        bool isLe)
    {
        var list = new List<BndlImportEntry>();
        if (res.ImportCount == 0 || importTableSpan.IsEmpty)
            return list;

        int byteStart = -1;
        int neededBytes = res.ImportCount * 16;

        if ((res.ImportOffset % 16 == 0) && (res.ImportOffset + neededBytes <= importTableSpan.Length))
            byteStart = (int)res.ImportOffset;
        else if ((res.ImportOffset * 16) + neededBytes <= importTableSpan.Length)
            byteStart = (int)(res.ImportOffset * 16);
        else if (res.ImportOffset + neededBytes <= importTableSpan.Length)
            byteStart = (int)res.ImportOffset;

        if (byteStart < 0)
            return list;

        for (int idx = 0; idx < res.ImportCount; idx++)
        {
            int pos = byteStart + idx * 16;
            ulong importedId = ReadU64(importTableSpan, pos + 0x00, isLe);
            uint patchOffset = ReadU32(importTableSpan, pos + 0x08, isLe);
            uint flags = ReadU32(importTableSpan, pos + 0x0C, isLe);
            string resolved = BndlNameDictionary.Lookup(importedId);

            list.Add(new BndlImportEntry(importedId, resolved, patchOffset, flags));
        }

        return list;
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;

        char[] invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char ch in name)
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        return sb.ToString().Trim('.', ' ');
    }

    private static bool LooksLikeZlib(ReadOnlySpan<byte> blob)
    {
        if (blob.Length < 2) return false;
        byte cmf = blob[0];
        byte flg = blob[1];
        return (cmf & 0x0F) == 8 && ((cmf << 8) + flg) % 31 == 0;
    }

    private static byte[] TryDecompressZlib(ReadOnlySpan<byte> slice, int expectedSize)
    {
        if (!LooksLikeZlib(slice))
            return slice.ToArray();

        try
        {
            using var input = new MemoryStream(slice.ToArray());
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = expectedSize > 0 ? new MemoryStream(expectedSize) : new MemoryStream();
            zlib.CopyTo(output);
            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            return slice.ToArray();
        }
    }

    private static uint ReadU32(ReadOnlySpan<byte> buf, int offset, bool isLe) =>
        isLe ? BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(offset, 4))
             : BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(offset, 4));

    private static ulong ReadU64(ReadOnlySpan<byte> buf, int offset, bool isLe) =>
        isLe ? BinaryPrimitives.ReadUInt64LittleEndian(buf.Slice(offset, 8))
             : BinaryPrimitives.ReadUInt64BigEndian(buf.Slice(offset, 8));

    private static ushort ReadU16(ReadOnlySpan<byte> buf, int offset, bool isLe) =>
        isLe ? BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(offset, 2))
             : BinaryPrimitives.ReadUInt16BigEndian(buf.Slice(offset, 2));

    private static string ResolveTypeName(uint typeId, ushort version)
    {
        if (version >= 5)
        {
            return typeId switch
            {
                0x0000 => "GenesysObject",
                0x0001 => "GenesysType",
                0x0002 => "Texture",
                0x0003 => "Material",
                0x0004 => "VertexDescriptor",
                0x0005 => "VertexProgramState",
                0x0006 => "Renderable",
                0x0007 => "MaterialTechnique",
                0x0008 => "TextureState",
                0x0009 => "DepthStencilState",
                0x000A => "RasterizerState",
                0x000B => "BlendState",
                0x000E => "ShaderProgramBuffer",
                0x0012 => "StringTable",
                0x0013 => "TextFile",
                0x0014 => "Font",
                0x0015 => "LuaCode",
                0x0016 => "LuaData",
                0x0017 => "LuaScript",
                0x0019 => "Collision",
                0x001B => "InstanceList",
                0x001C => "ZoneList",
                0x001E => "NavMesh",
                0x0021 => "ColourCube",
                0x0025 => "RenderMesh",
                0x0026 => "Model",
                0x0029 => "Shader",
                0x002C => "PolygonSoupList",
                0x0032 => "AIBehaviour",
                0x0035 => "TrafficData",
                0x003A => "WorldData",
                0x0043 => "VehicleList",
                0x0044 => "VehicleData",
                0x0045 => "EventData",
                0x0048 => "ProgressionData",
                0x1000 => "SoundBank",
                0x1001 => "WaveContainer",
                0x2710 => "DebugData",
                _ => $"Type_{typeId:X4}"
            };
        }

        return typeId switch
        {
            0x0000 => "Texture",
            0x0001 => "Material",
            0x0004 => "Renderable",
            0x0024 => "Model",
            _ => $"Type_{typeId:X4}"
        };
    }
}

public sealed record BndlHeader(
    bool IsLittleEndian,
    ushort Version,
    ushort Platform,
    uint TotalSizeOrDebug,
    uint EntryCount,
    uint EntriesOffset,
    uint[] PoolOffsets,
    uint Flags,
    string BundleName)
{
    public bool IsCompressed => (Flags & 0x01) != 0;
    public string PlatformName => Platform switch
    {
        1 => "PC",
        2 => "Xbox360",
        3 => "PS3",
        _ => $"Unknown ({Platform})"
    };
}

public sealed record BndlResource(
    int Index,
    ulong ResourceId,
    ulong ImportHash,
    uint TypeId,
    string TypeName,
    string InternalName,
    string DecodedSummary,
    uint ImportOffset,
    ushort ImportCount,
    byte EntryFlags,
    byte StreamIndex,
    byte[] RawEntryBytes,
    IReadOnlyList<BndlImportEntry> Imports,
    IReadOnlyList<BndlChunk> Chunks);

public sealed record BndlChunk(
    int Index,
    long AbsoluteOffset,
    uint CompressedSize,
    int Alignment,
    byte[] Data,
    byte[] RawArchiveBytes);