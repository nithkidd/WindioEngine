using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using WindioEngine.Contracts.Commands;
using WindioEngine.Contracts.Events;
using WindioEngine.Contracts.Ipc;
using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Tray.Services;

public sealed class EngineIpcClient : IAsyncDisposable
{
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<IpcResponseEnvelope>> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _sync = new();
    private CancellationTokenSource? _cts;
    private Task? _runTask;
    private NamedPipeClientStream? _pipe;
    private StreamWriter? _writer;

    public event EventHandler<EngineConnectionChanged>? ConnectionChanged;

    public event EventHandler<EngineStateChanged>? StateChanged;

    public Task StartAsync()
    {
        lock (_sync)
        {
            if (_runTask is not null)
            {
                return Task.CompletedTask;
            }

            _cts = new CancellationTokenSource();
            _runTask = Task.Run(() => RunAsync(_cts.Token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        Task? runTask;
        CancellationTokenSource? cts;

        lock (_sync)
        {
            runTask = _runTask;
            cts = _cts;
            _runTask = null;
            _cts = null;
        }

        if (cts is not null)
        {
            await cts.CancelAsync();
            cts.Dispose();
        }

        if (runTask is not null)
        {
            try
            {
                await runTask;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _pipe?.Dispose();
        _sendLock.Dispose();
    }

    public Task<EngineStateSnapshot> GetStateAsync(CancellationToken cancellationToken = default)
        => SendAsync<object, EngineStateSnapshot>(IpcMessageTypes.GetState, new { }, cancellationToken);

    public Task<MixerBucketSnapshot> CreateBucketAsync(CreateBucketRequest request, CancellationToken cancellationToken = default)
        => SendAsync<CreateBucketRequest, MixerBucketSnapshot>(IpcMessageTypes.CreateBucket, request, cancellationToken);

    public Task<MixerBucketSnapshot> UpdateBucketAsync(BucketUpdateRequest request, CancellationToken cancellationToken = default)
        => SendAsync<BucketUpdateRequest, MixerBucketSnapshot>(IpcMessageTypes.UpdateBucket, request, cancellationToken);

    public Task<EngineStateSnapshot> DeleteCustomBucketAsync(string bucketId, CancellationToken cancellationToken = default)
        => SendAsync<DeleteCustomBucketCommand, EngineStateSnapshot>(IpcMessageTypes.DeleteCustomBucket, new DeleteCustomBucketCommand(bucketId), cancellationToken);

    public Task<AudioSessionSnapshot> AssignSessionToBucketAsync(string sessionId, string bucketId, CancellationToken cancellationToken = default)
        => SendAsync<AssignSessionToBucketCommand, AudioSessionSnapshot>(IpcMessageTypes.AssignSessionToBucket, new AssignSessionToBucketCommand(sessionId, bucketId), cancellationToken);

    public Task<MixerBucketSnapshot> SetBucketVolumeAsync(string bucketId, float level, CancellationToken cancellationToken = default)
        => SendAsync<SetBucketVolumeCommand, MixerBucketSnapshot>(IpcMessageTypes.SetBucketVolume, new SetBucketVolumeCommand(bucketId, level), cancellationToken);

    public Task<MixerBucketSnapshot> SetBucketMuteAsync(string bucketId, bool muted, CancellationToken cancellationToken = default)
        => SendAsync<SetBucketMuteCommand, MixerBucketSnapshot>(IpcMessageTypes.SetBucketMute, new SetBucketMuteCommand(bucketId, muted), cancellationToken);

    public Task<MixerBucketSnapshot> SetBucketRoutingAsync(string bucketId, float monitorLevel, float virtualLevel, bool monitorEnabled, bool virtualEnabled, CancellationToken cancellationToken = default)
        => SendAsync<SetBucketRoutingCommand, MixerBucketSnapshot>(IpcMessageTypes.SetBucketRouting, new SetBucketRoutingCommand(bucketId, monitorLevel, virtualLevel, monitorEnabled, virtualEnabled), cancellationToken);

    public Task<EngineStateSnapshot> SetMasterMixLevelAsync(MasterMixKind kind, float level, CancellationToken cancellationToken = default)
        => SendAsync<SetMasterMixLevelCommand, EngineStateSnapshot>(IpcMessageTypes.SetMasterMixLevel, new SetMasterMixLevelCommand(kind, level), cancellationToken);

    public Task<EngineStateSnapshot> SetMasterMixMuteAsync(MasterMixKind kind, bool muted, CancellationToken cancellationToken = default)
        => SendAsync<SetMasterMixMuteCommand, EngineStateSnapshot>(IpcMessageTypes.SetMasterMixMute, new SetMasterMixMuteCommand(kind, muted), cancellationToken);

    public async Task<TResponse> SendAsync<TRequest, TResponse>(string type, TRequest payload, CancellationToken cancellationToken = default)
    {
        var requestId = Guid.NewGuid().ToString("N");
        var source = new TaskCompletionSource<IpcResponseEnvelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[requestId] = source;

        try
        {
            await SendEnvelopeAsync(new IpcEnvelope(type, requestId, JsonSerializer.SerializeToElement(payload, _jsonOptions)), cancellationToken);
            using var registration = cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));
            var response = await source.Task;
            if (!response.Success)
            {
                var message = response.Payload.TryGetProperty("message", out var property) ? property.GetString() : "Unknown IPC error.";
                throw new InvalidOperationException(message);
            }

            var value = response.Payload.Deserialize<TResponse>(_jsonOptions);
            return value ?? throw new InvalidOperationException($"IPC response could not be deserialized to {typeof(TResponse).Name}.");
        }
        finally
        {
            _pending.TryRemove(requestId, out _);
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeClientStream? pipe = null;
            try
            {
                pipe = new NamedPipeClientStream(".", EnginePipeConstants.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(2000, cancellationToken);
                _pipe = pipe;
                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                _writer = new StreamWriter(pipe, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
                {
                    AutoFlush = true,
                };

                await ReadLoopAsync(reader, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                ConnectionChanged?.Invoke(this, new EngineConnectionChanged(false, Message: "Reconnecting..."));
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
            finally
            {
                _writer = null;
                _pipe = null;
                pipe?.Dispose();
                FailPendingRequests();
            }
        }
    }

    private async Task ReadLoopAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                ConnectionChanged?.Invoke(this, new EngineConnectionChanged(false, Message: "Disconnected"));
                break;
            }

            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.TryGetProperty("success", out _))
            {
                var response = root.Deserialize<IpcResponseEnvelope>(_jsonOptions);
                if (response is not null && response.RequestId is not null && _pending.TryGetValue(response.RequestId, out var pending))
                {
                    pending.TrySetResult(response);
                }

                continue;
            }

            var envelope = root.Deserialize<IpcEnvelope>(_jsonOptions);
            if (envelope is null)
            {
                continue;
            }

            switch (envelope.Type)
            {
                case IpcMessageTypes.EngineConnected:
                    var connection = envelope.Payload.Deserialize<EngineConnectionChanged>(_jsonOptions);
                    if (connection is not null)
                    {
                        ConnectionChanged?.Invoke(this, connection);
                    }
                    break;
                case IpcMessageTypes.EngineDisconnected:
                    ConnectionChanged?.Invoke(this, new EngineConnectionChanged(false, Message: "Disconnected"));
                    break;
                case IpcMessageTypes.StateChanged:
                    var stateChanged = envelope.Payload.Deserialize<EngineStateChanged>(_jsonOptions);
                    if (stateChanged is not null)
                    {
                        StateChanged?.Invoke(this, stateChanged);
                    }
                    break;
            }
        }
    }

    private async Task SendEnvelopeAsync(IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        var writer = _writer ?? throw new InvalidOperationException("The tray app is not connected to the Windio service.");
        await _sendLock.WaitAsync(cancellationToken);
        try
        {
            var line = JsonSerializer.Serialize(envelope, _jsonOptions);
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private void FailPendingRequests()
    {
        foreach (var pair in _pending)
        {
            pair.Value.TrySetException(new InvalidOperationException("The tray app lost its IPC connection."));
        }
    }
}

