using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Contracts.Commands;

public sealed record CreateBucketRequest(
    string DisplayName,
    string? BucketId = null,
    float Volume = 1f,
    bool Muted = false,
    float MonitorSendLevel = 1f,
    float VirtualSendLevel = 1f,
    bool MonitorEnabled = true,
    bool VirtualEnabled = true);

public sealed class BucketUpdateRequest(string bucketId)
{
    public string BucketId { get; } = bucketId;

    public string? DisplayName { get; init; }

    public float? Volume { get; init; }

    public bool? Muted { get; init; }

    public float? MonitorSendLevel { get; init; }

    public float? VirtualSendLevel { get; init; }

    public bool? MonitorEnabled { get; init; }

    public bool? VirtualEnabled { get; init; }
}

public sealed record RegisterSessionRequest(
    string SessionId,
    uint ProcessId,
    string ProcessName,
    string? DisplayName,
    string? ExecutablePath,
    bool IncludeProcessTree);

public sealed record AssignSessionToBucketCommand(string SessionId, string BucketId);

public sealed record DeleteCustomBucketCommand(string BucketId);

public sealed record SetBucketVolumeCommand(string BucketId, float Level);

public sealed record SetBucketMuteCommand(string BucketId, bool Muted);

public sealed record SetBucketRoutingCommand(
    string BucketId,
    float MonitorLevel,
    float VirtualLevel,
    bool MonitorEnabled,
    bool VirtualEnabled);

public sealed record SetMasterMixLevelCommand(MasterMixKind Kind, float Level);

public sealed record SetMasterMixMuteCommand(MasterMixKind Kind, bool Muted);
