using Silk.NET.Maths;
using System;

namespace FfxivVR;

public class BodyOrigin
{
    public const float FollowSeconds = 1.5f;
    public const float StepDistance = 0.1f;
    public const float LeanDrop = 0.04f;
    private const double MaxStep = 0.25;

    private Vector3D<float> origin;
    private double? lastUpdate;

    public Vector3D<float> Update(Vector3D<float> headDisplacement, bool seated, double now)
    {
        var dt = lastUpdate is double last ? Math.Clamp(now - last, 0, MaxStep) : 0;
        lastUpdate = now;
        var away = new Vector3D<float>(headDisplacement.X, 0, headDisplacement.Z) - origin;
        var distance = away.Length;
        if (distance > BodyIK.MaxHorizontalLean)
        {
            origin += away * (1 - BodyIK.MaxHorizontalLean / distance);
        }
        else if (!seated && distance > StepDistance && headDisplacement.Y > -LeanDrop)
        {
            origin += away * (1 - StepDistance / distance) * (1 - MathF.Exp(-(float)dt / FollowSeconds));
        }
        return origin;
    }

    public void Reset()
    {
        origin = Vector3D<float>.Zero;
        lastUpdate = null;
    }
}