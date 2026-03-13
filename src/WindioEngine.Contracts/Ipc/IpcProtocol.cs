using System.Text.Json;

namespace WindioEngine.Contracts.Ipc;

public static class IpcMessageTypes
{
    public const string GetState = "GetState";
    public const string CreateBucket = "CreateBucket";
    public const string UpdateBucket = "UpdateBucket";
    public const string DeleteCustomBucket = "DeleteCustomBucket";
    public const string AssignSessionToBucket = "AssignSessionToBucket";
    public const string SetBucketVolume = "SetBucketVolume";
    public const string SetBucketMute = "SetBucketMute";
    public const string SetBucketRouting = "SetBucketRouting";
    public const string SetMasterMixLevel = "SetMasterMixLevel";
    public const string SetMasterMixMute = "SetMasterMixMute";
    public const string StateChanged = "StateChanged";
    public const string EngineConnected = "EngineConnected";
    public const string EngineDisconnected = "EngineDisconnected";
    public const string Response = "Response";
    public const string Error = "Error";
}

public sealed record IpcEnvelope(string Type, string? RequestId, JsonElement Payload);

public sealed record IpcResponseEnvelope(string Type, string? RequestId, bool Success, JsonElement Payload);
