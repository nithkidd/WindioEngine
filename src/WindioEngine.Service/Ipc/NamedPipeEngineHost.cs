using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using WindioEngine.Audio;
using WindioEngine.Contracts.Commands;
using WindioEngine.Contracts.Events;
using WindioEngine.Contracts.Ipc;
using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Service.Ipc;

internal sealed class NamedPipeEngineHost(AudioEngine engine) : IAsyncDisposable
{
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
    private readonly object _sync = new();
    private CancellationTokenSource? _cts;
    private Task? _serverTask;
    private bool _disposed;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_serverTask is not null)
            {
                return Task.CompletedTask;
            }

            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _serverTask = Task.Run(() => RunAsync(_cts.Token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        Task? serverTask;
        CancellationTokenSource? cts;

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            serverTask = _serverTask;
            cts = _cts;
            _serverTask = null;
            _cts = null;
        }

        if (cts is not null)
        {
            await cts.CancelAsync();
            cts.Dispose();
        }

        if (serverTask is not null)
        {
            try
            {
                await serverTask;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await using var server = new NamedPipeServerStream(
                EnginePipeConstants.PipeName,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous);

            try
            {
                await server.WaitForConnectionAsync(cancellationToken);
                await HandleClientAsync(server, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (IOException)
            {
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var writer = new StreamWriter(server, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true)
        {
            AutoFlush = true,
        };

        using var writeLock = new SemaphoreSlim(1, 1);

        Task SendAsync(IpcEnvelope envelope)
        {
            return SendEnvelopeAsync(writer, writeLock, envelope, cancellationToken);
        }

        async void OnStateChanged(object? sender, EngineStateChangedEventArgs args)
        {
            try
            {
                await SendAsync(new IpcEnvelope(
                    IpcMessageTypes.StateChanged,
                    RequestId: null,
                    SerializeToElement(new EngineStateChanged(args.Reason, args.Snapshot))));
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        engine.StateChanged += OnStateChanged;

        try
        {
            await SendAsync(new IpcEnvelope(
                IpcMessageTypes.EngineConnected,
                RequestId: null,
                SerializeToElement(new EngineConnectionChanged(true, engine.GetStateSnapshot(), "Connected"))));

            while (server.IsConnected && !cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken);
                if (line is null)
                {
                    break;
                }

                IpcEnvelope? request;
                try
                {
                    request = JsonSerializer.Deserialize<IpcEnvelope>(line, _jsonOptions);
                }
                catch (JsonException ex)
                {
                    await SendResponseAsync(writer, writeLock, CreateErrorEnvelope(requestId: null, ex.Message), cancellationToken);
                    continue;
                }

                if (request is null)
                {
                    await SendResponseAsync(writer, writeLock, CreateErrorEnvelope(requestId: null, "Request was empty."), cancellationToken);
                    continue;
                }

                var response = HandleRequest(request);
                await SendResponseAsync(writer, writeLock, response, cancellationToken);
            }
        }
        finally
        {
            engine.StateChanged -= OnStateChanged;

            if (server.IsConnected)
            {
                try
                {
                    await SendAsync(new IpcEnvelope(
                        IpcMessageTypes.EngineDisconnected,
                        RequestId: null,
                        SerializeToElement(new EngineConnectionChanged(false, Message: "Disconnected"))));
                }
                catch
                {
                }
            }
        }
    }

    private IpcResponseEnvelope HandleRequest(IpcEnvelope request)
    {
        try
        {
            return request.Type switch
            {
                IpcMessageTypes.GetState => CreateSuccessEnvelope(request.RequestId, engine.GetStateSnapshot()),
                IpcMessageTypes.CreateBucket => CreateSuccessEnvelope(request.RequestId, engine.CreateBucket(DeserializePayload<CreateBucketRequest>(request.Payload))),
                IpcMessageTypes.UpdateBucket => CreateSuccessEnvelope(request.RequestId, engine.UpdateBucket(DeserializePayload<BucketUpdateRequest>(request.Payload))),
                IpcMessageTypes.DeleteCustomBucket => HandleDeleteCustomBucket(request),
                IpcMessageTypes.AssignSessionToBucket => HandleAssignSession(request),
                IpcMessageTypes.SetBucketVolume => HandleSetBucketVolume(request),
                IpcMessageTypes.SetBucketMute => HandleSetBucketMute(request),
                IpcMessageTypes.SetBucketRouting => HandleSetBucketRouting(request),
                IpcMessageTypes.SetMasterMixLevel => HandleSetMasterMixLevel(request),
                IpcMessageTypes.SetMasterMixMute => HandleSetMasterMixMute(request),
                _ => CreateErrorEnvelope(request.RequestId, $"Unsupported request type '{request.Type}'."),
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or JsonException)
        {
            return CreateErrorEnvelope(request.RequestId, ex.Message);
        }
    }

    private IpcResponseEnvelope HandleDeleteCustomBucket(IpcEnvelope request)
    {
        var command = DeserializePayload<DeleteCustomBucketCommand>(request.Payload);
        engine.DeleteCustomBucket(command.BucketId);
        return CreateSuccessEnvelope(request.RequestId, engine.GetStateSnapshot());
    }

    private IpcResponseEnvelope HandleAssignSession(IpcEnvelope request)
    {
        var command = DeserializePayload<AssignSessionToBucketCommand>(request.Payload);
        return CreateSuccessEnvelope(request.RequestId, engine.AssignSessionToBucket(command.SessionId, command.BucketId));
    }

    private IpcResponseEnvelope HandleSetBucketVolume(IpcEnvelope request)
    {
        var command = DeserializePayload<SetBucketVolumeCommand>(request.Payload);
        return CreateSuccessEnvelope(request.RequestId, engine.SetBucketVolume(command.BucketId, command.Level));
    }

    private IpcResponseEnvelope HandleSetBucketMute(IpcEnvelope request)
    {
        var command = DeserializePayload<SetBucketMuteCommand>(request.Payload);
        return CreateSuccessEnvelope(request.RequestId, engine.SetBucketMute(command.BucketId, command.Muted));
    }

    private IpcResponseEnvelope HandleSetBucketRouting(IpcEnvelope request)
    {
        var command = DeserializePayload<SetBucketRoutingCommand>(request.Payload);
        return CreateSuccessEnvelope(
            request.RequestId,
            engine.SetBucketRouting(
                command.BucketId,
                command.MonitorLevel,
                command.VirtualLevel,
                command.MonitorEnabled,
                command.VirtualEnabled));
    }

    private IpcResponseEnvelope HandleSetMasterMixLevel(IpcEnvelope request)
    {
        var command = DeserializePayload<SetMasterMixLevelCommand>(request.Payload);
        engine.SetMasterMixLevel(command.Kind, command.Level);
        return CreateSuccessEnvelope(request.RequestId, engine.GetStateSnapshot());
    }

    private IpcResponseEnvelope HandleSetMasterMixMute(IpcEnvelope request)
    {
        var command = DeserializePayload<SetMasterMixMuteCommand>(request.Payload);
        engine.SetMasterMixMute(command.Kind, command.Muted);
        return CreateSuccessEnvelope(request.RequestId, engine.GetStateSnapshot());
    }

    private T DeserializePayload<T>(JsonElement payload)
    {
        var value = payload.Deserialize<T>(_jsonOptions);
        return value ?? throw new JsonException($"Payload could not be deserialized to {typeof(T).Name}.");
    }

    private IpcResponseEnvelope CreateSuccessEnvelope<T>(string? requestId, T payload)
    {
        return new IpcResponseEnvelope(IpcMessageTypes.Response, requestId, true, SerializeToElement(payload));
    }

    private IpcResponseEnvelope CreateErrorEnvelope(string? requestId, string message)
    {
        return new IpcResponseEnvelope(IpcMessageTypes.Error, requestId, false, SerializeToElement(new { message }));
    }

    private JsonElement SerializeToElement<T>(T value)
    {
        return JsonSerializer.SerializeToElement(value, _jsonOptions);
    }

    private static async Task SendEnvelopeAsync(StreamWriter writer, SemaphoreSlim writeLock, IpcEnvelope envelope, CancellationToken cancellationToken)
    {
        await writeLock.WaitAsync(cancellationToken);
        try
        {
            var line = JsonSerializer.Serialize(envelope);
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
        }
        finally
        {
            writeLock.Release();
        }
    }

    private static async Task SendResponseAsync(StreamWriter writer, SemaphoreSlim writeLock, IpcResponseEnvelope envelope, CancellationToken cancellationToken)
    {
        await writeLock.WaitAsync(cancellationToken);
        try
        {
            var line = JsonSerializer.Serialize(envelope);
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
        }
        finally
        {
            writeLock.Release();
        }
    }
}

