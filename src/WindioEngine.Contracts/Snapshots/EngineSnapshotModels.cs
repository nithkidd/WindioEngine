namespace WindioEngine.Contracts.Snapshots;

public static class BucketIds
{
    public const string Gaming = "gaming";
    public const string Music = "music";
    public const string Chat = "chat";
    public const string System = "system";
}

public enum BuiltInBucketKind
{
    None = 0,
    Gaming = 1,
    Music = 2,
    Chat = 3,
    System = 4,
}

public enum MasterMixKind
{
    Monitor = 0,
    Virtual = 1,
}

public sealed record MixerBucketSnapshot(
    string BucketId,
    string DisplayName,
    bool IsBuiltIn,
    BuiltInBucketKind BuiltInKind,
    int DisplayOrder,
    float Volume,
    bool Muted,
    float MonitorSendLevel,
    float VirtualSendLevel,
    bool MonitorEnabled,
    bool VirtualEnabled,
    IReadOnlyList<string> SessionIds);

public sealed record AudioSessionSnapshot(
    string SessionId,
    uint ProcessId,
    string ProcessName,
    string DisplayName,
    string? ExecutablePath,
    string BucketId,
    bool IncludeProcessTree,
    DateTimeOffset RegisteredAtUtc);

public sealed record MasterMixSnapshot(
    MasterMixKind Kind,
    string DisplayName,
    float Volume,
    bool Muted);

public sealed record EngineStateSnapshot(
    bool IsInitialized,
    bool IsRunning,
    IReadOnlyList<MixerBucketSnapshot> Buckets,
    IReadOnlyList<AudioSessionSnapshot> Sessions,
    IReadOnlyList<MasterMixSnapshot> MasterMixes);

public sealed record MixPreviewSnapshot(
    IReadOnlyList<float> MonitorSamples,
    IReadOnlyList<float> VirtualSamples);
