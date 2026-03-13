using System.Buffers;
using System.Diagnostics;
using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Audio;

internal sealed class BucketRouterService
{
    private IDictionary<string, MixerBucket> _buckets = new Dictionary<string, MixerBucket>(StringComparer.OrdinalIgnoreCase);
    private IDictionary<string, AudioSession> _sessions = new Dictionary<string, AudioSession>(StringComparer.OrdinalIgnoreCase);

    public void Initialize(IDictionary<string, MixerBucket> buckets, IDictionary<string, AudioSession> sessions)
    {
        _buckets = buckets;
        _sessions = sessions;
    }

    public void AssignSessionToBucket(string sessionId, string bucketId)
    {
        var session = _sessions[sessionId];
        if (_buckets.TryGetValue(session.BucketId, out var existingBucket))
        {
            existingBucket.DetachSession(sessionId);
        }

        var targetBucket = _buckets[bucketId];
        targetBucket.AttachSession(sessionId);
        session.BucketId = bucketId;
    }

    public void RemoveSession(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            return;
        }

        if (_buckets.TryGetValue(session.BucketId, out var bucket))
        {
            bucket.DetachSession(sessionId);
        }
    }
}

internal sealed class SessionMonitorService
{
    private readonly object _sync = new();
    private readonly HashSet<string> _knownSessions = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private Task? _monitorTask;

    public event EventHandler<ProcessSessionCandidate>? SessionDiscovered;

    public event EventHandler<string>? SessionEnded;

    public Task StartAsync(EngineConfiguration configuration, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_monitorTask is not null)
            {
                return Task.CompletedTask;
            }

            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _monitorTask = Task.Run(() => MonitorAsync(configuration.SessionMonitor, _cts.Token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        Task? monitorTask;

        lock (_sync)
        {
            monitorTask = _monitorTask;
            if (_cts is not null)
            {
                _cts.Cancel();
            }
        }

        if (monitorTask is not null)
        {
            try
            {
                await monitorTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        lock (_sync)
        {
            _cts?.Dispose();
            _cts = null;
            _monitorTask = null;
            _knownSessions.Clear();
        }
    }

    private async Task MonitorAsync(SessionMonitorOptions options, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(options.PollInterval);

        ScanOnce(options.IncludeBackgroundProcesses, cancellationToken);

        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            ScanOnce(options.IncludeBackgroundProcesses, cancellationToken);
        }
    }

    private void ScanOnce(bool includeBackgroundProcesses, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var seenNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id <= 0)
                {
                    continue;
                }

                if (!includeBackgroundProcesses && string.IsNullOrWhiteSpace(process.MainWindowTitle))
                {
                    continue;
                }

                var sessionId = $"pid:{process.Id}";
                seenNow.Add(sessionId);

                if (_knownSessions.Contains(sessionId))
                {
                    continue;
                }

                string? executablePath = null;
                try
                {
                    executablePath = process.MainModule?.FileName;
                }
                catch
                {
                }

                var candidate = new ProcessSessionCandidate(
                    sessionId,
                    (uint)process.Id,
                    process.ProcessName,
                    string.IsNullOrWhiteSpace(process.MainWindowTitle) ? process.ProcessName : process.MainWindowTitle,
                    executablePath);

                _knownSessions.Add(sessionId);
                SessionDiscovered?.Invoke(this, candidate);
            }
        }

        var ended = _knownSessions.Where(id => !seenNow.Contains(id)).ToArray();
        foreach (var sessionId in ended)
        {
            _knownSessions.Remove(sessionId);
            SessionEnded?.Invoke(this, sessionId);
        }
    }
}

internal sealed class MixGraphService
{
    private readonly object _sync = new();
    private readonly Dictionary<string, SessionMixState> _states = new(StringComparer.OrdinalIgnoreCase);

    public void Reset()
    {
        lock (_sync)
        {
            foreach (var state in _states.Values)
            {
                state.Dispose();
            }

            _states.Clear();
        }
    }

    public void RegisterSession(AudioSession session)
    {
        lock (_sync)
        {
            if (!_states.ContainsKey(session.SessionId))
            {
                _states[session.SessionId] = new SessionMixState();
            }
        }
    }

    public void UnregisterSession(string sessionId)
    {
        lock (_sync)
        {
            if (_states.Remove(sessionId, out var state))
            {
                state.Dispose();
            }
        }
    }

    public void PushSessionSamples(string sessionId, ReadOnlySpan<float> samples)
    {
        lock (_sync)
        {
            if (!_states.TryGetValue(sessionId, out var state))
            {
                throw new InvalidOperationException($"Session '{sessionId}' is not registered with the mix graph.");
            }

            state.CopyFrom(samples);
        }
    }

    public void Render(
        int sampleCount,
        Span<float> monitorDestination,
        Span<float> virtualDestination,
        IReadOnlyDictionary<string, MixerBucket> buckets,
        IReadOnlyDictionary<string, AudioSession> sessions,
        IReadOnlyDictionary<MasterMixKind, MasterMix> masters,
        AudioEngine engine)
    {
        if (monitorDestination.Length < sampleCount || virtualDestination.Length < sampleCount)
        {
            throw new ArgumentException("Destination spans are smaller than the requested sample count.");
        }

        monitorDestination[..sampleCount].Clear();
        virtualDestination[..sampleCount].Clear();

        Dictionary<string, SessionMixState> states;

        lock (_sync)
        {
            states = new Dictionary<string, SessionMixState>(_states, StringComparer.OrdinalIgnoreCase);
        }

        var bucketBuffers = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var bucket in buckets.Values)
            {
                var buffer = ArrayPool<float>.Shared.Rent(sampleCount);
                buffer.AsSpan(0, sampleCount).Clear();
                bucketBuffers[bucket.BucketId] = buffer;
            }

            foreach (var session in sessions.Values)
            {
                if (!states.TryGetValue(session.SessionId, out var state))
                {
                    continue;
                }

                if (!bucketBuffers.TryGetValue(session.BucketId, out var bucketBuffer))
                {
                    continue;
                }

                var sessionSpan = state.GetSpan(sampleCount);
                if (sessionSpan.Length == 0)
                {
                    continue;
                }

                engine.Sum(bucketBuffer.AsSpan(0, sampleCount), sessionSpan);
            }

            foreach (var bucket in buckets.Values.OrderBy(item => item.DisplayOrder))
            {
                var bucketSpan = bucketBuffers[bucket.BucketId].AsSpan(0, sampleCount);
                engine.ApplyGain(bucketSpan, bucket.Volume, bucket.Muted);

                if (bucket.MonitorEnabled)
                {
                    using var monitorSend = engine.RentMixBuffer(sampleCount);
                    bucketSpan.CopyTo(monitorSend.Samples);
                    engine.ApplyGain(monitorSend.Samples, bucket.MonitorSendLevel, muted: false);
                    engine.Sum(monitorDestination[..sampleCount], monitorSend.Samples);
                }

                if (bucket.VirtualEnabled)
                {
                    using var virtualSend = engine.RentMixBuffer(sampleCount);
                    bucketSpan.CopyTo(virtualSend.Samples);
                    engine.ApplyGain(virtualSend.Samples, bucket.VirtualSendLevel, muted: false);
                    engine.Sum(virtualDestination[..sampleCount], virtualSend.Samples);
                }
            }

            engine.ApplyGain(monitorDestination[..sampleCount], masters[MasterMixKind.Monitor].Volume, masters[MasterMixKind.Monitor].Muted);
            engine.ApplyGain(virtualDestination[..sampleCount], masters[MasterMixKind.Virtual].Volume, masters[MasterMixKind.Virtual].Muted);
        }
        finally
        {
            foreach (var buffer in bucketBuffers.Values)
            {
                ArrayPool<float>.Shared.Return(buffer, clearArray: false);
            }
        }
    }

    private sealed class SessionMixState : IDisposable
    {
        private float[] _buffer = Array.Empty<float>();

        public void CopyFrom(ReadOnlySpan<float> samples)
        {
            if (_buffer.Length < samples.Length)
            {
                if (_buffer.Length > 0)
                {
                    ArrayPool<float>.Shared.Return(_buffer, clearArray: false);
                }

                _buffer = ArrayPool<float>.Shared.Rent(samples.Length);
            }

            samples.CopyTo(_buffer);
        }

        public ReadOnlySpan<float> GetSpan(int sampleCount)
        {
            if (_buffer.Length < sampleCount)
            {
                return ReadOnlySpan<float>.Empty;
            }

            return _buffer.AsSpan(0, sampleCount);
        }

        public void Dispose()
        {
            if (_buffer.Length > 0)
            {
                ArrayPool<float>.Shared.Return(_buffer, clearArray: false);
                _buffer = Array.Empty<float>();
            }
        }
    }
}

internal sealed record ProcessSessionCandidate(
    string SessionId,
    uint ProcessId,
    string ProcessName,
    string DisplayName,
    string? ExecutablePath);

internal static class DefaultAssignmentRules
{
    public static List<SessionAssignmentRule> Create()
    {
        return
        [
            new SessionAssignmentRule { Priority = 0, BucketId = AudioEngine.ChatBucketId, ProcessName = "discord" },
            new SessionAssignmentRule { Priority = 1, BucketId = AudioEngine.ChatBucketId, ProcessName = "teams" },
            new SessionAssignmentRule { Priority = 10, BucketId = AudioEngine.MusicBucketId, ProcessName = "spotify" },
            new SessionAssignmentRule { Priority = 11, BucketId = AudioEngine.MusicBucketId, ProcessName = "vlc" },
            new SessionAssignmentRule { Priority = 20, BucketId = AudioEngine.GamingBucketId, ProcessName = "steam" },
            new SessionAssignmentRule { Priority = 21, BucketId = AudioEngine.GamingBucketId, ProcessName = "epicgameslauncher" },
            new SessionAssignmentRule { Priority = 30, BucketId = AudioEngine.SystemBucketId, ProcessName = "explorer" },
            new SessionAssignmentRule { Priority = 31, BucketId = AudioEngine.SystemBucketId, ProcessName = "shellexperiencehost" },
        ];
    }
}

