using Silk.NET.Maths;
using System;

namespace FfxivVR;

public static class ArmPose
{
    public static readonly float MaxElbowSwivel = float.DegreesToRadians(35);

    public static Vector3D<float> ElbowPole(Vector3D<float> reach, float outward)
    {
        var up = Math.Clamp(reach.Y, 0f, 1f);
        var down = Math.Clamp(-reach.Y, 0f, 1f);
        var across = Math.Clamp(-reach.X * outward, 0f, 1f);
        return new Vector3D<float>(
            outward * (0.4f + 0.6f * up + 0.5f * across),
            -1,
            -0.4f - 0.6f * down + 0.7f * up);
    }

    public static float ElbowSwivel(Quaternion<float> handTwist, Vector3D<float> forearmAxis)
    {
        var along = Vector3D.Dot(new Vector3D<float>(handTwist.X, handTwist.Y, handTwist.Z), forearmAxis);
        var lengthSquared = along * along + handTwist.W * handTwist.W;
        if (lengthSquared < 1E-6f)
        {
            return 0;
        }
        return MaxElbowSwivel * 2 * along * handTwist.W / lengthSquared;
    }
}