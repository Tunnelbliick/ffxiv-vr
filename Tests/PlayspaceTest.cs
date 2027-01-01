using Silk.NET.Maths;

namespace FfxivVR.Tests;

public class PlayspaceTests
{
    private static void AssertClose(Vector3D<float> expected, Vector3D<float> actual, float within = 2E-3f)
    {
        Assert.That((expected - actual).Length, Is.LessThan(within), $"Expected {expected}, got {actual}");
    }

    [Test]
    public void PullingTheWorldMovesYouTheOtherWay()
    {
        var playspace = new Playspace();
        playspace.Drag(new(0, 1, 0), null, 0, 2);
        AssertClose(Vector3D<float>.Zero, playspace.Offset);
        playspace.Drag(new(0, 1.1f, 0.2f), null, 0, 2);
        AssertClose(new(0, -0.2f, -0.4f), playspace.Offset);
    }

    [Test]
    public void TheOffsetFollowsTheViewDirectionAndSurvivesRelease()
    {
        var playspace = new Playspace();
        playspace.Drag(null, new(0, 0, 0), MathF.PI / 2, 1);
        playspace.Drag(null, new(0, 0, 0.2f), MathF.PI / 2, 1);
        AssertClose(new(-0.2f, 0, 0), playspace.Offset);
        playspace.Drag(null, null, 0, 1);
        playspace.Drag(null, new(0.25f, 0, 0), 0, 1);
        AssertClose(new(-0.2f, 0, 0), playspace.Offset);
        playspace.Reset();
        AssertClose(Vector3D<float>.Zero, playspace.Offset);
    }

    [Test]
    public void TrackingJumpsAreIgnoredAndTheDragIsLimited()
    {
        var playspace = new Playspace();
        playspace.Drag(new(0, 0, 0), null, 0, 1);
        playspace.Drag(new(3, 0, 0), null, 0, 1);
        AssertClose(Vector3D<float>.Zero, playspace.Offset);
        for (var i = 0; i < 100; i++)
        {
            playspace.Drag(null, null, 0, 1);
            playspace.Drag(new(0, 0, 0), null, 0, 1);
            playspace.Drag(new(0.2f, 0, 0), null, 0, 1);
        }
        Assert.That(playspace.Offset.Length, Is.EqualTo(Playspace.MaxDrag).Within(1E-3f));
        AssertClose(Vector3D<float>.Zero, Playspace.Limit(new(float.NaN, 0, 0), 1));
    }

    [Test]
    public void OffsetPacketsRoundTripAndOlderClientsDropThem()
    {
        var buffer = new byte[SyncProtocol.MaxPacketSize];
        var length = SyncProtocol.WriteOffset(buffer, 1, 2, 3, 4, new(1.25f, -0.5f, 2));
        var data = buffer.AsSpan(0, length);
        Assert.That(SyncProtocol.TryReadPose(data, out _), Is.False);
        Assert.That(SyncProtocol.TryReadOffset(data, out var message), Is.True);
        Assert.That((message!.Room, message.Sender, message.Sequence), Is.EqualTo((2UL, 3UL, 4U)));
        AssertClose(new(1.25f, -0.5f, 2), message.Offset);

        length = SyncProtocol.WriteOffset(buffer, 1, 2, 3, 4, new(100, 0, 0));
        SyncProtocol.TryReadOffset(buffer.AsSpan(0, length), out var far);
        Assert.That(far!.Offset.Length, Is.EqualTo(Playspace.MaxShownOffset).Within(1E-2f));

        length = SyncProtocol.WritePose(buffer, 1, 2, 3, 4, new SyncedPose { Head = Quaternion<float>.Identity });
        Assert.That(SyncProtocol.TryReadOffset(buffer.AsSpan(0, length), out _), Is.False);
    }

    [Test]
    public void RemoteOffsetsGlideInAndReturnWhenTheyStop()
    {
        var remote = new RemotePose();
        var offset = new Vector3D<float>(2, 0, 0);
        var now = 0.0;
        for (var i = 1u; i <= 90; i++)
        {
            now = i / 30.0;
            remote.Receive(i, new SyncedPose(), now);
            remote.ReceiveOffset(i, offset, now);
            var shown = remote.Advance(now)?.pose.ShownOffset.X ?? 0;
            Assert.That(shown, Is.LessThanOrEqualTo(2));
        }
        AssertClose(offset, remote.Advance(now)!.Value.pose.ShownOffset, 0.02f);
        for (var i = 91u; i <= 180; i++)
        {
            now = i / 30.0;
            remote.Receive(i, new SyncedPose(), now);
            remote.Advance(now);
        }
        AssertClose(Vector3D<float>.Zero, remote.Advance(now)!.Value.pose.ShownOffset, 0.02f);
    }
}