using Silk.NET.Maths;
using System;

namespace FfxivVR;

public readonly record struct ArmRotations(Quaternion<float> Upper, Quaternion<float> Lower);

public class InverseKinematics
{
    private const float Epsilon = 1E-3f;
    private const float SoftReachStart = 0.97f;

    public static float SoftReach(float distance, float length)
    {
        var start = length * SoftReachStart;
        if (distance <= start)
        {
            return distance;
        }
        var range = length - start;
        return start + range * (1 - MathF.Exp(-(distance - start) / range));
    }

    public ArmRotations Solve2Bone(
        Vector3D<float> a,
        Vector3D<float> b,
        Vector3D<float> c,
        Vector3D<float> target,
        Vector3D<float> pole)
    {
        var upperLength = (b - a).Length;
        var lowerLength = (c - b).Length;
        var toTarget = target - a;
        if (upperLength < Epsilon || lowerLength < Epsilon || toTarget.Length < Epsilon || (c - a).Length < Epsilon)
        {
            return new ArmRotations(Quaternion<float>.Identity, Quaternion<float>.Identity);
        }
        var direction = Vector3D.Normalize(toTarget);
        var length = upperLength + lowerLength;
        var reach = Math.Clamp(SoftReach(toTarget.Length, length), MathF.Abs(upperLength - lowerLength) + Epsilon, length - Epsilon);
        var along = (upperLength * upperLength + reach * reach - lowerLength * lowerLength) / (2 * reach);
        var height = MathF.Sqrt(MathF.Max(0, upperLength * upperLength - along * along));
        var bend = PerpendicularPart(pole, direction);
        var upper = direction * along + bend * height;
        var lower = direction * reach - upper;

        var restDirection = Vector3D.Normalize(c - a);
        var restBend = b - a - restDirection * Vector3D.Dot(b - a, restDirection);
        var restHinge = Vector3D.Cross(restBend.Length < Epsilon ? PerpendicularPart(pole, restDirection) : Vector3D.Normalize(restBend), restDirection);
        var hinge = Vector3D.Cross(bend, direction);
        return new ArmRotations(
            Align(b - a, restHinge, upper, hinge),
            Align(c - b, restHinge, lower, hinge));
    }

    public static Vector3D<float> PerpendicularPart(Vector3D<float> vector, Vector3D<float> axis)
    {
        var part = vector - axis * Vector3D.Dot(vector, axis);
        if (part.Length < Epsilon)
        {
            var other = MathF.Abs(axis.Z) < 0.9f ? -Vector3D<float>.UnitZ : -Vector3D<float>.UnitY;
            part = other - axis * Vector3D.Dot(other, axis);
        }
        return Vector3D.Normalize(part);
    }

    private static Quaternion<float> Align(Vector3D<float> from, Vector3D<float> fromHinge, Vector3D<float> to, Vector3D<float> toHinge)
    {
        var swing = MathFactory.RotateOnto(from, to);
        var axis = Vector3D.Normalize(to);
        var swungHinge = Vector3D.Transform(fromHinge, swing);
        var angle = MathF.Atan2(Vector3D.Dot(Vector3D.Cross(swungHinge, toHinge), axis), Vector3D.Dot(swungHinge, toHinge));
        return Quaternion<float>.Normalize(Quaternion<float>.CreateFromAxisAngle(axis, angle) * swing);
    }
}