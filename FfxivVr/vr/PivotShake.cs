using Silk.NET.Maths;
using System;
using System.Collections.Generic;

namespace FfxivVR;

public class PivotShake
{
    private const float FastSeconds = 0.06f;
    private const float SteadySeconds = 0.3f;
    private const float ShareSeconds = 0.05f;
    private const float EnvelopeSeconds = 0.1f;
    private const float HoldSeconds = 0.15f;
    private const float FadeSeconds = 0.2f;
    private const double ReversalSeconds = 0.06;
    private const double MinStep = 0.0005;
    private const double MaxStep = 0.25;
    private const float ResetDistance = 10f;
    private const float ReversalSpeed = 1f;
    private const float JumpSpeed = 10f;
    private const float MinSpeed = 0.1f;
    private const float QuietAmplitude = 0.01f;
    private const float LoudAmplitude = 1f;
    private const float MinQuietAmplitude = 0.001f;

    private readonly Queue<(double Time, Vector3D<float> Velocity)> velocities = new();
    private double? lastUpdate;
    private Vector3D<float> lastTracked;
    private Vector3D<float> steady;
    private Vector3D<float> steadyVelocity;
    private Vector3D<float> anchor;
    private Vector3D<float> targetAverage;
    private Vector3D<float> positionAverage;
    private Vector3D<float> fastAverage;
    private float together;
    private float energy;
    private float envelope;
    private double lastReversal = double.NegativeInfinity;
    private double lastJump = double.NegativeInfinity;
    private float removal;

    public float Share { get; private set; }
    public Vector3D<float> Shake { get; private set; }

    public void Update(Vector3D<float> lookAt, Vector3D<float> cameraPosition, Vector3D<float> anchor, float size, double now, bool carried = false)
    {
        var target = lookAt - anchor;
        var position = cameraPosition - anchor;
        var tracked = carried ? lookAt : target;
        var dt = lastUpdate is double last ? now - last : double.PositiveInfinity;
        if (!IsFinite(target) || !IsFinite(position))
        {
            Restart();
            return;
        }
        this.anchor = anchor;
        if (dt > MaxStep || dt < 0 || (target - steady).Length > ResetDistance)
        {
            Restart();
            lastUpdate = now;
            lastTracked = tracked;
            steady = targetAverage = target;
            positionAverage = position;
            return;
        }
        if (dt < MinStep)
        {
            return;
        }
        lastUpdate = now;
        var step = (float)dt;
        var velocity = (tracked - lastTracked) / step;
        lastTracked = tracked;

        targetAverage += (target - targetAverage) * Amount(step, FastSeconds);
        positionAverage += (position - positionAverage) * Amount(step, FastSeconds);
        var moved = target - targetAverage;
        fastAverage += (moved - fastAverage) * Amount(step, FastSeconds);
        var fast = moved - fastAverage;

        var shareAmount = Amount(step, ShareSeconds);
        together += (Vector3D.Dot(moved, position - positionAverage) - together) * shareAmount;
        energy += (moved.LengthSquared - energy) * shareAmount;
        Share = energy > 1E-10f ? Math.Clamp(together / energy, 0, 1) : 0;

        TrackSteady(target, step);

        var smallness = carried ? 1 : Math.Clamp(size, 0, 1);
        MarkReversal(velocity, MathF.Max(MinSpeed, ReversalSpeed * smallness), now);
        if (!carried && velocity.Length > MathF.Max(MinSpeed, JumpSpeed * smallness))
        {
            lastJump = now;
        }
        removal = Share * MathF.Max(Gate(now - lastReversal), Gate(now - lastJump));

        envelope = MathF.Max(envelope * MathF.Exp(-step / EnvelopeSeconds), fast.Length);
        Shake = envelope > 0
            ? fast / envelope * (Loudness(envelope, size) * Share * Gate(now - lastReversal))
            : Vector3D<float>.Zero;
    }

    public Vector3D<float> RawShake(Vector3D<float> lookAt)
    {
        return lastUpdate == null || removal <= 0 ? Vector3D<float>.Zero : (lookAt - anchor - steady) * removal;
    }

    public void Restart()
    {
        lastUpdate = null;
        velocities.Clear();
        steadyVelocity = fastAverage = Vector3D<float>.Zero;
        together = energy = envelope = removal = 0;
        lastReversal = lastJump = double.NegativeInfinity;
        Share = 0;
        Shake = Vector3D<float>.Zero;
    }

    public static float Loudness(float amplitude, float size)
    {
        var quiet = MathF.Max(MinQuietAmplitude, QuietAmplitude * size);
        var loud = LoudAmplitude * MathF.Max(1, size);
        return Math.Clamp(MathF.Log2(1 + amplitude / quiet) / MathF.Log2(1 + loud / quiet), 0, 1);
    }

    private void TrackSteady(Vector3D<float> target, float step)
    {
        var decay = MathF.Exp(-step / SteadySeconds);
        var expected = steady + steadyVelocity * step;
        var error = target - expected;
        steady = expected + error * (1 - decay * decay);
        steadyVelocity += error * ((1 - decay) * (1 - decay) / step);
    }

    private void MarkReversal(Vector3D<float> velocity, float minSpeed, double now)
    {
        while (velocities.TryPeek(out var oldest) && now - oldest.Time > ReversalSeconds)
        {
            velocities.Dequeue();
        }
        foreach (var (_, earlier) in velocities)
        {
            if (Vector3D.Dot(velocity, earlier) < -minSpeed * minSpeed)
            {
                lastReversal = now;
                break;
            }
        }
        velocities.Enqueue((now, velocity));
    }

    private static float Gate(double elapsed)
    {
        return Math.Clamp(1 - (float)((elapsed - HoldSeconds) / FadeSeconds), 0, 1);
    }

    private static float Amount(float step, float seconds)
    {
        return 1 - MathF.Exp(-step / seconds);
    }

    private static bool IsFinite(Vector3D<float> vector)
    {
        return float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);
    }
}