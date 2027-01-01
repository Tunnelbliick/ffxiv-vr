using Silk.NET.Maths;
using System;

namespace FfxivVR;

public class RemotePose
{
    public const double StaleSeconds = 0.5;
    public const double ExpireSeconds = 10;
    private const double RestartSeconds = 2;
    private const float FadeInSeconds = 0.2f;
    private const float FadeOutSeconds = 0.3f;
    private const float SmoothingSeconds = 0.05f;
    private const float OffsetSmoothingSeconds = 0.1f;
    private const double OffsetStaleSeconds = 1;

    public PoseKeeper Keeper { get; } = new();

    private SyncedPose? target;
    private SyncedPose? current;
    private double lastReceived = double.NegativeInfinity;
    private double? lastAdvanced;
    private uint lastSequence;
    private float weight;
    private Vector3D<float> targetOffset;
    private Vector3D<float> currentOffset;
    private double lastOffsetReceived = double.NegativeInfinity;
    private uint lastOffsetSequence;

    public bool Receive(uint sequence, SyncedPose pose, double now)
    {
        var isNewer = target == null || (int)(sequence - lastSequence) > 0 || now - lastReceived > RestartSeconds;
        if (!isNewer)
        {
            return false;
        }
        target = pose;
        lastSequence = sequence;
        lastReceived = now;
        return true;
    }

    public void ReceiveOffset(uint sequence, Vector3D<float> offset, double now)
    {
        if ((int)(sequence - lastOffsetSequence) <= 0 && now - lastOffsetReceived <= RestartSeconds)
        {
            return;
        }
        targetOffset = offset;
        lastOffsetSequence = sequence;
        lastOffsetReceived = now;
    }

    public bool IsExpired(double now)
    {
        return now - lastReceived > ExpireSeconds;
    }

    public (SyncedPose pose, float weight)? Advance(double now)
    {
        var dt = (float)Math.Clamp(now - (lastAdvanced ?? now), 0, 0.25);
        lastAdvanced = now;
        if (target == null)
        {
            return null;
        }
        var fresh = now - lastReceived < StaleSeconds;
        weight = fresh
            ? MathF.Min(1, weight + (dt / FadeInSeconds))
            : MathF.Max(0, weight - (dt / FadeOutSeconds));
        if (weight <= 0)
        {
            current = null;
            currentOffset = Vector3D<float>.Zero;
            return null;
        }
        current = Smooth(current, target, current == null ? 1 : 1 - MathF.Exp(-dt / SmoothingSeconds));
        var wantedOffset = now - lastOffsetReceived < OffsetStaleSeconds ? targetOffset : Vector3D<float>.Zero;
        currentOffset += (wantedOffset - currentOffset) * (1 - MathF.Exp(-dt / OffsetSmoothingSeconds));
        current.ShownOffset = currentOffset;
        return (current, weight);
    }

    private static SyncedPose Smooth(SyncedPose? from, SyncedPose to, float amount)
    {
        var result = new SyncedPose
        {
            Regions = to.Regions,
            Head = Slerp(from?.Head, to.Head, amount),
            Crouch = float.Lerp(from?.Crouch ?? to.Crouch, to.Crouch, amount),
        };
        for (int i = 0; i < result.Bones.Length; i++)
        {
            result.Bones[i] = Slerp(from?.Bones[i], to.Bones[i], amount);
        }
        return result;
    }

    private static Quaternion<float>? Slerp(Quaternion<float>? from, Quaternion<float>? to, float amount)
    {
        if (to is not { } target)
        {
            return null;
        }
        if (from is not { } start)
        {
            return target;
        }
        return Quaternion<float>.Normalize(Quaternion<float>.Slerp(start, target, amount));
    }
}