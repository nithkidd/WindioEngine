using System.Reflection;
using WindioEngine.Contracts.Commands;
using Xunit;

namespace WindioEngine.Audio.Tests;

public sealed class AudioEngineTests
{
    [Fact]
    public async Task InitializeAsync_CreatesDefaultBucketsAndMasters()
    {
        var engine = CreateEngine();

        await engine.InitializeAsync();
        var snapshot = engine.GetStateSnapshot();

        Assert.True(snapshot.IsInitialized);
        Assert.Equal(4, snapshot.Buckets.Count);
        Assert.Contains(snapshot.Buckets, bucket => bucket.BucketId == AudioEngine.GamingBucketId);
        Assert.Contains(snapshot.Buckets, bucket => bucket.BucketId == AudioEngine.MusicBucketId);
        Assert.Contains(snapshot.Buckets, bucket => bucket.BucketId == AudioEngine.ChatBucketId);
        Assert.Contains(snapshot.Buckets, bucket => bucket.BucketId == AudioEngine.SystemBucketId);
        Assert.Equal(2, snapshot.MasterMixes.Count);
    }

    [Fact]
    public async Task RegisterSession_AssignsConfiguredBucket()
    {
        var engine = CreateEngine();
        await engine.InitializeAsync();

        var session = engine.RegisterSession(new RegisterSessionRequest("session-1", 42, "spotify", "Spotify", null, true));

        Assert.Equal(AudioEngine.MusicBucketId, session.BucketId);
        Assert.Contains(engine.GetStateSnapshot().Buckets.Single(bucket => bucket.BucketId == AudioEngine.MusicBucketId).SessionIds, id => id == "session-1");
    }

    [Fact]
    public async Task CreateBucket_AndAssignSession_MovesOwnershipWithoutRestart()
    {
        var engine = CreateEngine();
        await engine.InitializeAsync();
        engine.RegisterSession(new RegisterSessionRequest("session-1", 50, "steam", "Steam", null, true));

        var customBucket = engine.CreateBucket(new CreateBucketRequest("Creator"));
        var movedSession = engine.AssignSessionToBucket("session-1", customBucket.BucketId);
        var snapshot = engine.GetStateSnapshot();

        Assert.Equal(customBucket.BucketId, movedSession.BucketId);
        Assert.Contains(snapshot.Buckets.Single(bucket => bucket.BucketId == customBucket.BucketId).SessionIds, id => id == "session-1");
        Assert.DoesNotContain(snapshot.Buckets.Single(bucket => bucket.BucketId == AudioEngine.GamingBucketId).SessionIds, id => id == "session-1");
    }

    [Fact]
    public async Task RenderMixPreview_AppliesBucketRoutingIndependently()
    {
        var engine = CreateEngine();
        await engine.InitializeAsync();
        engine.RegisterSession(new RegisterSessionRequest("session-1", 75, "spotify", "Spotify", null, true));
        engine.PushSessionSamples("session-1", [1f, 1f, 1f, 1f]);
        engine.SetBucketRouting(AudioEngine.MusicBucketId, 0.5f, 0.25f, monitorEnabled: true, virtualEnabled: true);

        var preview = engine.RenderMixPreview(4);

        Assert.All(preview.MonitorSamples, sample => Assert.Equal(0.5f, sample, precision: 3));
        Assert.All(preview.VirtualSamples, sample => Assert.Equal(0.25f, sample, precision: 3));
    }

    [Fact]
    public async Task UnknownApps_DefaultToSystemBucket()
    {
        var engine = CreateEngine();
        await engine.InitializeAsync();

        var session = engine.RegisterSession(new RegisterSessionRequest("session-1", 99, "mycustomapp", "My Custom App", null, true));

        Assert.Equal(AudioEngine.SystemBucketId, session.BucketId);
    }

    [Fact]
    public async Task DeleteCustomBucket_RehomesSessionsToSystem()
    {
        var engine = CreateEngine();
        await engine.InitializeAsync();
        engine.RegisterSession(new RegisterSessionRequest("session-1", 42, "steam", "Steam", null, true));
        var customBucket = engine.CreateBucket(new CreateBucketRequest("Stream"));
        engine.AssignSessionToBucket("session-1", customBucket.BucketId);

        engine.DeleteCustomBucket(customBucket.BucketId);

        var snapshot = engine.GetStateSnapshot();
        Assert.DoesNotContain(snapshot.Buckets, bucket => bucket.BucketId == customBucket.BucketId);
        Assert.Contains(snapshot.Buckets.Single(bucket => bucket.BucketId == AudioEngine.SystemBucketId).SessionIds, id => id == "session-1");
    }

    private static AudioEngine CreateEngine()
    {
        var constructor = typeof(AudioEngine).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, binder: null, Type.EmptyTypes, modifiers: null);
        return (AudioEngine)constructor!.Invoke(null);
    }
}
