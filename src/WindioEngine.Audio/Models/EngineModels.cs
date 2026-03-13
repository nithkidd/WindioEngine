using WindioEngine.Contracts.Commands;
using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Audio;

public sealed class MixerBucket
{
    private readonly HashSet<string> _sessionIds = new(StringComparer.OrdinalIgnoreCase);

    public MixerBucket(
        string bucketId,
        string displayName,
        bool isBuiltIn,
        float volume,
        bool muted,
        float monitorSendLevel,
        float virtualSendLevel,
        bool monitorEnabled,
        bool virtualEnabled,
        BuiltInBucketKind builtInKind,
        int? displayOrder = null)
    {
        BucketId = bucketId;
        DisplayName = displayName;
        IsBuiltIn = isBuiltIn;
        Volume = volume;
        Muted = muted;
        MonitorSendLevel = monitorSendLevel;
        VirtualSendLevel = virtualSendLevel;
        MonitorEnabled = monitorEnabled;
        VirtualEnabled = virtualEnabled;
        BuiltInKind = builtInKind;
        DisplayOrder = displayOrder ?? GetDefaultDisplayOrder(bucketId, builtInKind);
    }

    public string BucketId { get; }

    public string DisplayName { get; set; }

    public bool IsBuiltIn { get; }

    public BuiltInBucketKind BuiltInKind { get; }

    public int DisplayOrder { get; init; }

    public float Volume { get; set; }

    public bool Muted { get; set; }

    public float MonitorSendLevel { get; set; }

    public float VirtualSendLevel { get; set; }

    public bool MonitorEnabled { get; set; }

    public bool VirtualEnabled { get; set; }

    public IReadOnlyCollection<string> SessionIds => _sessionIds;

    internal void AttachSession(string sessionId) => _sessionIds.Add(sessionId);

    internal void DetachSession(string sessionId) => _sessionIds.Remove(sessionId);

    public MixerBucketSnapshot ToSnapshot()
    {
        return new MixerBucketSnapshot(
            BucketId,
            DisplayName,
            IsBuiltIn,
            BuiltInKind,
            DisplayOrder,
            Volume,
            Muted,
            MonitorSendLevel,
            VirtualSendLevel,
            MonitorEnabled,
            VirtualEnabled,
            _sessionIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    public static string CreateBucketId(string displayName)
    {
        var normalized = new string(displayName
            .Trim()
            .ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray())
            .Trim('-');

        return string.IsNullOrWhiteSpace(normalized)
            ? $"bucket-{Guid.NewGuid():N}"
            : normalized;
    }

    private static int GetDefaultDisplayOrder(string bucketId, BuiltInBucketKind builtInKind)
    {
        if (builtInKind != BuiltInBucketKind.None)
        {
            return builtInKind switch
            {
                BuiltInBucketKind.Gaming => 0,
                BuiltInBucketKind.Music => 1,
                BuiltInBucketKind.Chat => 2,
                BuiltInBucketKind.System => 3,
                _ => 100,
            };
        }

        return Math.Abs(bucketId.GetHashCode(StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class AudioSession
{
    public AudioSession(
        string sessionId,
        uint processId,
        string processName,
        string displayName,
        string? executablePath,
        string bucketId,
        bool includeProcessTree,
        ApplicationLoopbackCaptureRequest captureRequest)
    {
        SessionId = sessionId;
        ProcessId = processId;
        ProcessName = processName;
        DisplayName = displayName;
        ExecutablePath = executablePath;
        BucketId = bucketId;
        IncludeProcessTree = includeProcessTree;
        CaptureRequest = captureRequest;
        RegisteredAtUtc = DateTimeOffset.UtcNow;
    }

    public string SessionId { get; }

    public uint ProcessId { get; }

    public string ProcessName { get; }

    public string DisplayName { get; }

    public string? ExecutablePath { get; }

    public string BucketId { get; internal set; }

    public bool IncludeProcessTree { get; }

    public ApplicationLoopbackCaptureRequest CaptureRequest { get; }

    public DateTimeOffset RegisteredAtUtc { get; }

    public AudioSessionSnapshot ToSnapshot()
    {
        return new AudioSessionSnapshot(
            SessionId,
            ProcessId,
            ProcessName,
            DisplayName,
            ExecutablePath,
            BucketId,
            IncludeProcessTree,
            RegisteredAtUtc);
    }
}

public sealed class MasterMix(MasterMixKind kind, string displayName, float volume, bool muted)
{
    public MasterMixKind Kind { get; } = kind;

    public string DisplayName { get; } = displayName;

    public float Volume { get; set; } = volume;

    public bool Muted { get; set; } = muted;

    public MasterMixSnapshot ToSnapshot() => new(Kind, DisplayName, Volume, Muted);

    public MasterMix Clone() => new(Kind, DisplayName, Volume, Muted);
}

public sealed class SessionAssignmentRule
{
    public int Priority { get; init; }

    public string BucketId { get; init; } = AudioEngine.SystemBucketId;

    public uint? ProcessId { get; init; }

    public string? ProcessName { get; init; }

    public string? ExecutablePathContains { get; init; }

    public bool IsMatch(uint processId, string processName, string? executablePath)
    {
        if (ProcessId.HasValue && ProcessId.Value != processId)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(ProcessName) &&
            !string.Equals(ProcessName, processName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(ExecutablePathContains))
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return false;
            }

            if (executablePath.IndexOf(ExecutablePathContains, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }
        }

        return true;
    }

    public SessionAssignmentRule Clone()
    {
        return new SessionAssignmentRule
        {
            Priority = Priority,
            BucketId = BucketId,
            ProcessId = ProcessId,
            ProcessName = ProcessName,
            ExecutablePathContains = ExecutablePathContains,
        };
    }
}

public sealed class EngineConfiguration
{
    public List<BucketDefinition> Buckets { get; init; } = [];

    public List<MasterMix> MasterMixes { get; init; } = [];

    public List<SessionAssignmentRule> AssignmentRules { get; init; } = [];

    public List<HotkeyBinding> Hotkeys { get; init; } = [];

    public SessionMonitorOptions SessionMonitor { get; init; } = new();

    public EngineConfiguration Clone()
    {
        return new EngineConfiguration
        {
            Buckets = Buckets.Select(bucket => bucket with { }).ToList(),
            MasterMixes = MasterMixes.Select(mix => mix.Clone()).ToList(),
            AssignmentRules = AssignmentRules.Select(rule => rule.Clone()).ToList(),
            Hotkeys = Hotkeys.Select(hotkey => hotkey.Clone()).ToList(),
            SessionMonitor = SessionMonitor.Clone(),
        };
    }

    public static EngineConfiguration CreateDefault()
    {
        return new EngineConfiguration
        {
            Buckets =
            [
                new BucketDefinition(AudioEngine.GamingBucketId, "Gaming", true, BuiltInBucketKind.Gaming, 0),
                new BucketDefinition(AudioEngine.MusicBucketId, "Music", true, BuiltInBucketKind.Music, 1),
                new BucketDefinition(AudioEngine.ChatBucketId, "Chat", true, BuiltInBucketKind.Chat, 2),
                new BucketDefinition(AudioEngine.SystemBucketId, "System", true, BuiltInBucketKind.System, 3),
            ],
            MasterMixes =
            [
                new MasterMix(MasterMixKind.Monitor, "Monitor Mix", 1f, muted: false),
                new MasterMix(MasterMixKind.Virtual, "Virtual Mix", 1f, muted: false),
            ],
            AssignmentRules = DefaultAssignmentRules.Create(),
            Hotkeys = [],
            SessionMonitor = new SessionMonitorOptions(),
        };
    }
}

public sealed record BucketDefinition(
    string BucketId,
    string DisplayName,
    bool IsBuiltIn,
    BuiltInBucketKind BuiltInKind,
    int DisplayOrder)
{
    public float Volume { get; init; } = 1f;

    public bool Muted { get; init; }

    public float MonitorSendLevel { get; init; } = 1f;

    public float VirtualSendLevel { get; init; } = 1f;

    public bool MonitorEnabled { get; init; } = true;

    public bool VirtualEnabled { get; init; } = true;

    public static BucketDefinition FromBucket(MixerBucket bucket)
    {
        return new BucketDefinition(bucket.BucketId, bucket.DisplayName, bucket.IsBuiltIn, bucket.BuiltInKind, bucket.DisplayOrder)
        {
            Volume = bucket.Volume,
            Muted = bucket.Muted,
            MonitorSendLevel = bucket.MonitorSendLevel,
            VirtualSendLevel = bucket.VirtualSendLevel,
            MonitorEnabled = bucket.MonitorEnabled,
            VirtualEnabled = bucket.VirtualEnabled,
        };
    }
}

public sealed class HotkeyBinding
{
    public int Id { get; init; }

    public string BucketId { get; init; } = AudioEngine.SystemBucketId;

    public uint Modifiers { get; init; } = 0x0002u;

    public uint VirtualKey { get; init; }

    public float Delta { get; init; } = 0.05f;

    public HotkeyBinding Clone() => (HotkeyBinding)MemberwiseClone();
}

public sealed class SessionMonitorOptions
{
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    public bool IncludeBackgroundProcesses { get; init; }

    public SessionMonitorOptions Clone() => (SessionMonitorOptions)MemberwiseClone();
}
