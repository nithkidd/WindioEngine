using WindioEngine.Contracts.Snapshots;

namespace WindioEngine.Contracts.Events;

public sealed record EngineStateChanged(string Reason, EngineStateSnapshot Snapshot);

public sealed record EngineConnectionChanged(bool IsConnected, EngineStateSnapshot? Snapshot = null, string? Message = null);
