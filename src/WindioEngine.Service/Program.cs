using WindioEngine.Audio;
using WindioEngine.Service.Ipc;

var cancellationSource = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellationSource.Cancel();
};

AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    if (!cancellationSource.IsCancellationRequested)
    {
        cancellationSource.Cancel();
    }
};

var engine = AudioEngine.Instance;
await using var pipeHost = new NamedPipeEngineHost(engine);
engine.StateChanged += (_, args) =>
{
    Console.WriteLine($"[{DateTimeOffset.Now:HH:mm:ss}] {args.Reason}");
};

try
{
    var configPath = Path.Combine(AppContext.BaseDirectory, AudioEngine.DefaultConfigurationFileName);
    EngineConfiguration? configuration = null;

    if (File.Exists(configPath))
    {
        configuration = await AudioEngine.LoadConfigurationAsync(configPath, cancellationSource.Token);
        Console.WriteLine($"Loaded configuration: {configPath}");
    }
    else
    {
        Console.WriteLine("No configuration file found. Using default mixer configuration.");
    }

    await engine.InitializeAsync(configuration, cancellationSource.Token);
    await engine.StartAsync(cancellationSource.Token);
    await pipeHost.StartAsync(cancellationSource.Token);

    var snapshot = engine.GetStateSnapshot();
    Console.WriteLine("WindioEngine.Service is running.");
    Console.WriteLine($"Buckets: {snapshot.Buckets.Count}, Master Mixes: {snapshot.MasterMixes.Count}");
    Console.WriteLine("Named pipe IPC ready.");
    Console.WriteLine("Press Ctrl+C to stop.");

    await Task.Delay(Timeout.Infinite, cancellationSource.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Shutdown requested.");
}
catch (Exception ex)
{
    Console.Error.WriteLine("WindioEngine.Service failed to start.");
    Console.Error.WriteLine(ex);
    Environment.ExitCode = 1;
}
finally
{
    try
    {
        await engine.StopAsync();
    }
    catch
    {
    }

    await engine.DisposeAsync();
}
