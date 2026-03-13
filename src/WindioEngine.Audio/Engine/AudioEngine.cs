using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Windows.Media.Audio;
using Windows.Media.MediaProperties;
using Windows.Media.Render;
using WindioEngine.Contracts.Commands;
using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Audio;

public sealed class AudioEngine : IAsyncDisposable
{
    public const string DefaultConfigurationFileName = "windio.engine.json";
    public const string GamingBucketId = BucketIds.Gaming;
    public const string MusicBucketId = BucketIds.Music;
    public const string ChatBucketId = BucketIds.Chat;
    public const string SystemBucketId = BucketIds.System;

    private static readonly Lazy<AudioEngine> InstanceFactory = new(() => new AudioEngine());
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly object _sync = new();
    private readonly BucketRouterService _bucketRouter = new();
    private readonly SessionMonitorService _sessionMonitor = new();
    private readonly MixGraphService _mixGraph = new();

    private AudioGraph? _audioGraph;
    private EngineConfiguration _configuration = EngineConfiguration.CreateDefault();
    private Dictionary<string, MixerBucket> _buckets = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, AudioSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<MasterMixKind, MasterMix> _masters = new();
    private IntPtr _avrtHandle;
    private bool _disposed;
    private bool _isRunning;

    private AudioEngine()
    {
        _sessionMonitor.SessionDiscovered += OnSessionDiscovered;
        _sessionMonitor.SessionEnded += OnSessionEnded;
    }

    public static AudioEngine Instance => InstanceFactory.Value;

    public event EventHandler<EngineStateChangedEventArgs>? StateChanged;

    public bool IsInitialized => _audioGraph is not null;

    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                return _isRunning;
            }
        }
    }

    public AudioGraph? Graph => _audioGraph;

    public async ValueTask InitializeAsync(EngineConfiguration? configuration = null, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        lock (_sync)
        {
            if (_audioGraph is not null)
            {
                return;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        var settings = new AudioGraphSettings(AudioRenderCategory.Media)
        {
            DesiredRenderDeviceAudioProcessing = Windows.Media.AudioProcessing.Raw,
            QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency,
            EncodingProperties = AudioEncodingProperties.CreatePcm(48000, 2, 16),
        };

        var result = await AudioGraph.CreateAsync(settings);
        if (result.Status != AudioGraphCreationStatus.Success || result.Graph is null)
        {
            throw new InvalidOperationException($"AudioGraph initialization failed with status '{result.Status}'.");
        }

        EngineStateSnapshot? snapshot = null;

        lock (_sync)
        {
            ThrowIfDisposed();

            if (_audioGraph is not null)
            {
                result.Graph.Dispose();
                return;
            }

            _configuration = configuration?.Clone() ?? EngineConfiguration.CreateDefault();
            _buckets = CreateBucketMap(_configuration);
            _sessions = new Dictionary<string, AudioSession>(StringComparer.OrdinalIgnoreCase);
            _masters = CreateMasterMixes(_configuration);
            _bucketRouter.Initialize(_buckets, _sessions);
            _mixGraph.Reset();
            _audioGraph = result.Graph;
            _avrtHandle = NativeMethods.AvSetMmThreadCharacteristics(NativeMethods.ProAudioTaskName, out _);
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "EngineInitialized");
    }

    public async ValueTask StartAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        EngineStateSnapshot? snapshot = null;

        lock (_sync)
        {
            EnsureInitialized();
            if (_isRunning)
            {
                return;
            }

            _audioGraph!.Start();
            _isRunning = true;
            snapshot = CreateSnapshotUnsafe();
        }

        await _sessionMonitor.StartAsync(_configuration, cancellationToken);
        PublishStateChanged(snapshot, "EngineStarted");
    }

    public async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();

        EngineStateSnapshot? snapshot = null;

        lock (_sync)
        {
            if (!_isRunning)
            {
                return;
            }

            _audioGraph?.Stop();
            _isRunning = false;
            snapshot = CreateSnapshotUnsafe();
        }

        await _sessionMonitor.StopAsync();
        PublishStateChanged(snapshot, "EngineStopped");
    }

    public EngineStateSnapshot GetStateSnapshot()
    {
        ThrowIfDisposed();

        lock (_sync)
        {
            return CreateSnapshotUnsafe();
        }
    }

    public MixerBucketSnapshot CreateBucket(CreateBucketRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;
        MixerBucket bucket;

        lock (_sync)
        {
            EnsureInitialized();

            bucket = new MixerBucket(
                request.BucketId ?? MixerBucket.CreateBucketId(request.DisplayName),
                request.DisplayName,
                isBuiltIn: false,
                request.Volume,
                request.Muted,
                request.MonitorSendLevel,
                request.VirtualSendLevel,
                request.MonitorEnabled,
                request.VirtualEnabled,
                BuiltInBucketKind.None);

            if (_buckets.ContainsKey(bucket.BucketId))
            {
                throw new InvalidOperationException($"A bucket with id '{bucket.BucketId}' already exists.");
            }

            _buckets[bucket.BucketId] = bucket;
            _bucketRouter.Initialize(_buckets, _sessions);
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "BucketCreated");
        return bucket.ToSnapshot();
    }

    public MixerBucketSnapshot UpdateBucket(BucketUpdateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;
        MixerBucket bucket;

        lock (_sync)
        {
            EnsureInitialized();
            bucket = GetBucketUnsafe(request.BucketId);

            if (request.DisplayName is not null)
            {
                bucket.DisplayName = request.DisplayName;
            }

            if (request.Volume.HasValue)
            {
                bucket.Volume = ClampLevel(request.Volume.Value, nameof(request.Volume));
            }

            if (request.Muted.HasValue)
            {
                bucket.Muted = request.Muted.Value;
            }

            if (request.MonitorSendLevel.HasValue)
            {
                bucket.MonitorSendLevel = ClampLevel(request.MonitorSendLevel.Value, nameof(request.MonitorSendLevel));
            }

            if (request.VirtualSendLevel.HasValue)
            {
                bucket.VirtualSendLevel = ClampLevel(request.VirtualSendLevel.Value, nameof(request.VirtualSendLevel));
            }

            if (request.MonitorEnabled.HasValue)
            {
                bucket.MonitorEnabled = request.MonitorEnabled.Value;
            }

            if (request.VirtualEnabled.HasValue)
            {
                bucket.VirtualEnabled = request.VirtualEnabled.Value;
            }

            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "BucketUpdated");
        return bucket.ToSnapshot();
    }

    public void DeleteCustomBucket(string bucketId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketId);
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;

        lock (_sync)
        {
            EnsureInitialized();
            var bucket = GetBucketUnsafe(bucketId);
            if (bucket.IsBuiltIn)
            {
                throw new InvalidOperationException("Built-in buckets cannot be deleted.");
            }

            var fallbackBucket = GetBucketUnsafe(SystemBucketId);
            var sessionIds = bucket.SessionIds.ToArray();
            foreach (var sessionId in sessionIds)
            {
                _bucketRouter.AssignSessionToBucket(sessionId, fallbackBucket.BucketId);
                _sessions[sessionId].BucketId = fallbackBucket.BucketId;
            }

            _buckets.Remove(bucketId);
            _bucketRouter.Initialize(_buckets, _sessions);
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "BucketDeleted");
    }

    public AudioSessionSnapshot AssignSessionToBucket(string sessionId, string bucketId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(bucketId);
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;
        AudioSession session;

        lock (_sync)
        {
            EnsureInitialized();
            session = GetSessionUnsafe(sessionId);
            GetBucketUnsafe(bucketId);

            _bucketRouter.AssignSessionToBucket(sessionId, bucketId);
            session.BucketId = bucketId;
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "SessionReassigned");
        return session.ToSnapshot();
    }

    public MixerBucketSnapshot SetBucketVolume(string bucketId, float level)
    {
        return UpdateBucket(new BucketUpdateRequest(bucketId) { Volume = level });
    }

    public MixerBucketSnapshot SetBucketMute(string bucketId, bool muted)
    {
        return UpdateBucket(new BucketUpdateRequest(bucketId) { Muted = muted });
    }

    public MixerBucketSnapshot SetBucketRouting(string bucketId, float monitorLevel, float virtualLevel, bool monitorEnabled, bool virtualEnabled)
    {
        return UpdateBucket(new BucketUpdateRequest(bucketId)
        {
            MonitorSendLevel = monitorLevel,
            VirtualSendLevel = virtualLevel,
            MonitorEnabled = monitorEnabled,
            VirtualEnabled = virtualEnabled,
        });
    }

    public AudioSessionSnapshot RegisterSession(RegisterSessionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;
        AudioSession session;

        lock (_sync)
        {
            EnsureInitialized();

            if (_sessions.ContainsKey(request.SessionId))
            {
                throw new InvalidOperationException($"A session with id '{request.SessionId}' is already registered.");
            }

            var bucketId = ResolveBucketIdUnsafe(request.ProcessId, request.ProcessName, request.ExecutablePath);
            var captureRequest = CreateApplicationLoopbackCaptureRequest(request.ProcessId, request.IncludeProcessTree);

            session = new AudioSession(
                request.SessionId,
                request.ProcessId,
                request.ProcessName,
                request.DisplayName ?? request.ProcessName,
                request.ExecutablePath,
                bucketId,
                request.IncludeProcessTree,
                captureRequest);

            _sessions[session.SessionId] = session;
            _bucketRouter.Initialize(_buckets, _sessions);
            _bucketRouter.AssignSessionToBucket(session.SessionId, bucketId);
            _mixGraph.RegisterSession(session);
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "SessionRegistered");
        return session.ToSnapshot();
    }

    public void UnregisterSession(string sessionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;

        lock (_sync)
        {
            EnsureInitialized();
            GetSessionUnsafe(sessionId);
            _bucketRouter.RemoveSession(sessionId);
            _sessions.Remove(sessionId);
            _mixGraph.UnregisterSession(sessionId);
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "SessionUnregistered");
    }

    public void SetMasterMixLevel(MasterMixKind kind, float level)
    {
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;

        lock (_sync)
        {
            EnsureInitialized();
            _masters[kind].Volume = ClampLevel(level, nameof(level));
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "MasterMixUpdated");
    }

    public void SetMasterMixMute(MasterMixKind kind, bool muted)
    {
        ThrowIfDisposed();

        EngineStateSnapshot snapshot;

        lock (_sync)
        {
            EnsureInitialized();
            _masters[kind].Muted = muted;
            snapshot = CreateSnapshotUnsafe();
        }

        PublishStateChanged(snapshot, "MasterMixUpdated");
    }

    public void PushSessionSamples(string sessionId, ReadOnlySpan<float> samples)
    {
        ThrowIfDisposed();
        EnsureInitialized();
        _mixGraph.PushSessionSamples(sessionId, samples);
    }

    public MixPreviewSnapshot RenderMixPreview(int sampleCount)
    {
        ThrowIfDisposed();

        Dictionary<string, MixerBucket> buckets;
        Dictionary<string, AudioSession> sessions;
        Dictionary<MasterMixKind, MasterMix> masters;

        lock (_sync)
        {
            EnsureInitialized();
            buckets = new Dictionary<string, MixerBucket>(_buckets, StringComparer.OrdinalIgnoreCase);
            sessions = new Dictionary<string, AudioSession>(_sessions, StringComparer.OrdinalIgnoreCase);
            masters = new Dictionary<MasterMixKind, MasterMix>(_masters);
        }

        var monitor = new float[sampleCount];
        var virtualMix = new float[sampleCount];
        _mixGraph.Render(sampleCount, monitor, virtualMix, buckets, sessions, masters, this);
        return new MixPreviewSnapshot(monitor, virtualMix);
    }

    public ApplicationLoopbackCaptureRequest CreateApplicationLoopbackCaptureRequest(uint processId, bool includeProcessTree = true)
    {
        ThrowIfDisposed();
        return ApplicationLoopbackCaptureRequest.Create(processId, includeProcessTree);
    }

    public PooledSampleBuffer RentMixBuffer(int sampleCount)
    {
        ThrowIfDisposed();
        return new PooledSampleBuffer(ArrayPool<float>.Shared.Rent(sampleCount), sampleCount);
    }

    public void ApplyGain(Span<float> samples, float gain, bool muted)
    {
        if (muted)
        {
            samples.Clear();
            return;
        }

        var gainVector = new Vector<float>(gain);
        var offset = 0;
        var width = Vector<float>.Count;

        while (offset <= samples.Length - width)
        {
            var current = new Vector<float>(samples[offset..]);
            (current * gainVector).CopyTo(samples[offset..]);
            offset += width;
        }

        for (; offset < samples.Length; offset++)
        {
            samples[offset] *= gain;
        }
    }

    public void Sum(Span<float> destination, ReadOnlySpan<float> source)
    {
        if (destination.Length != source.Length)
        {
            throw new ArgumentException("Source and destination spans must have the same length.");
        }

        var offset = 0;
        var width = Vector<float>.Count;

        while (offset <= destination.Length - width)
        {
            var left = new Vector<float>(destination[offset..]);
            var right = new Vector<float>(source[offset..]);
            (left + right).CopyTo(destination[offset..]);
            offset += width;
        }

        for (; offset < destination.Length; offset++)
        {
            destination[offset] += source[offset];
        }
    }

    public async ValueTask SaveConfigurationAsync(string path, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        EngineConfiguration configuration;
        lock (_sync)
        {
            configuration = BuildRuntimeConfigurationUnsafe();
        }

        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, configuration, JsonOptions, cancellationToken);
    }

    public static async ValueTask<EngineConfiguration> LoadConfigurationAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await using var stream = File.OpenRead(path);
        var configuration = await JsonSerializer.DeserializeAsync<EngineConfiguration>(stream, JsonOptions, cancellationToken);
        return configuration ?? EngineConfiguration.CreateDefault();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        await StopAsync();

        AudioGraph? graphToDispose;
        IntPtr avrtHandle;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            graphToDispose = _audioGraph;
            _audioGraph = null;
            avrtHandle = _avrtHandle;
            _avrtHandle = IntPtr.Zero;
        }

        graphToDispose?.Dispose();

        if (avrtHandle != IntPtr.Zero)
        {
            NativeMethods.AvRevertMmThreadCharacteristics(avrtHandle);
        }
    }

    private void OnSessionDiscovered(object? sender, ProcessSessionCandidate candidate)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            RegisterSession(new RegisterSessionRequest(
                candidate.SessionId,
                candidate.ProcessId,
                candidate.ProcessName,
                candidate.DisplayName,
                candidate.ExecutablePath,
                IncludeProcessTree: true));
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnSessionEnded(object? sender, string sessionId)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            UnregisterSession(sessionId);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static Dictionary<string, MixerBucket> CreateBucketMap(EngineConfiguration configuration)
    {
        var buckets = new Dictionary<string, MixerBucket>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in configuration.Buckets)
        {
            var bucket = new MixerBucket(
                definition.BucketId,
                definition.DisplayName,
                definition.IsBuiltIn,
                definition.Volume,
                definition.Muted,
                definition.MonitorSendLevel,
                definition.VirtualSendLevel,
                definition.MonitorEnabled,
                definition.VirtualEnabled,
                definition.BuiltInKind,
                definition.DisplayOrder);

            buckets[bucket.BucketId] = bucket;
        }

        return buckets;
    }

    private static Dictionary<MasterMixKind, MasterMix> CreateMasterMixes(EngineConfiguration configuration)
    {
        return configuration.MasterMixes.ToDictionary(
            mix => mix.Kind,
            mix => mix.Clone());
    }

    private EngineConfiguration BuildRuntimeConfigurationUnsafe()
    {
        return new EngineConfiguration
        {
            Buckets = _buckets.Values
                .Select(bucket => BucketDefinition.FromBucket(bucket))
                .OrderBy(bucket => bucket.DisplayOrder)
                .ToList(),
            MasterMixes = _masters.Values
                .Select(mix => mix.Clone())
                .OrderBy(mix => mix.Kind)
                .ToList(),
            AssignmentRules = _configuration.AssignmentRules.Select(rule => rule.Clone()).ToList(),
            Hotkeys = _configuration.Hotkeys.Select(hotkey => hotkey.Clone()).ToList(),
            SessionMonitor = _configuration.SessionMonitor.Clone(),
        };
    }

    private string ResolveBucketIdUnsafe(uint processId, string processName, string? executablePath)
    {
        foreach (var rule in _configuration.AssignmentRules.OrderBy(rule => rule.Priority))
        {
            if (rule.IsMatch(processId, processName, executablePath) && _buckets.ContainsKey(rule.BucketId))
            {
                return rule.BucketId;
            }
        }

        return SystemBucketId;
    }

    private MixerBucket GetBucketUnsafe(string bucketId)
    {
        if (!_buckets.TryGetValue(bucketId, out var bucket))
        {
            throw new InvalidOperationException($"Bucket '{bucketId}' was not found.");
        }

        return bucket;
    }

    private AudioSession GetSessionUnsafe(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            throw new InvalidOperationException($"Session '{sessionId}' was not found.");
        }

        return session;
    }

    private EngineStateSnapshot CreateSnapshotUnsafe()
    {
        var buckets = _buckets.Values
            .OrderBy(bucket => bucket.DisplayOrder)
            .ThenBy(bucket => bucket.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(bucket => bucket.ToSnapshot())
            .ToList();

        var sessions = _sessions.Values
            .OrderBy(session => session.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(session => session.ToSnapshot())
            .ToList();

        var masters = _masters.Values
            .OrderBy(mix => mix.Kind)
            .Select(mix => mix.ToSnapshot())
            .ToList();

        return new EngineStateSnapshot(IsInitialized, _isRunning, buckets, sessions, masters);
    }

    private static float ClampLevel(float level, string paramName)
    {
        if (float.IsNaN(level) || float.IsInfinity(level))
        {
            throw new ArgumentOutOfRangeException(paramName, "Level must be a finite number.");
        }

        return Math.Clamp(level, 0f, 4f);
    }

    private void EnsureInitialized()
    {
        if (_audioGraph is null)
        {
            throw new InvalidOperationException("The audio engine has not been initialized.");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private void PublishStateChanged(EngineStateSnapshot? snapshot, string reason)
    {
        if (snapshot is null)
        {
            return;
        }

        StateChanged?.Invoke(this, new EngineStateChangedEventArgs(reason, snapshot));
    }
}

public sealed class EngineStateChangedEventArgs(string reason, EngineStateSnapshot snapshot) : EventArgs
{
    public string Reason { get; } = reason;

    public EngineStateSnapshot Snapshot { get; } = snapshot;
}

public readonly ref struct PooledSampleBuffer
{
    private readonly float[] _buffer;

    public PooledSampleBuffer(float[] buffer, int requestedLength)
    {
        _buffer = buffer;
        Samples = buffer.AsSpan(0, requestedLength);
        Samples.Clear();
    }

    public Span<float> Samples { get; }

    public void Dispose()
    {
        ArrayPool<float>.Shared.Return(_buffer, clearArray: false);
    }
}

public sealed record ApplicationLoopbackCaptureRequest(
    uint ProcessId,
    bool IncludeProcessTree,
    byte[] ActivationBlob)
{
    public static ApplicationLoopbackCaptureRequest Create(uint processId, bool includeProcessTree)
    {
        var activationParams = new NativeMethods.AudioClientActivationParams
        {
            ActivationType = NativeMethods.AudioClientActivationType.ProcessLoopback,
            ProcessLoopbackParams = new NativeMethods.AudioClientProcessLoopbackParams
            {
                ProcessId = processId,
                ProcessLoopbackMode = includeProcessTree
                    ? NativeMethods.ProcessLoopbackMode.IncludeTargetProcessTree
                    : NativeMethods.ProcessLoopbackMode.ExcludeTargetProcessTree,
            },
        };

        return new ApplicationLoopbackCaptureRequest(
            processId,
            includeProcessTree,
            NativeMethods.SerializeActivationParams(activationParams));
    }
}





