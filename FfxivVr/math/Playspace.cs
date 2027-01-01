using Silk.NET.Maths;

namespace FfxivVR;

public class Playspace
{
    public const float MaxDrag = 5;
    public const float MaxShownOffset = 8;
    private const float MaxHandStep = 0.3f;

    private Vector3D<float>? lastLeft;
    private Vector3D<float>? lastRight;

    public Vector3D<float> Offset { get; private set; }

    public void Drag(Vector3D<float>? left, Vector3D<float>? right, float yaw, float scale)
    {
        var leftStep = Step(left, ref lastLeft);
        var rightStep = Step(right, ref lastRight);
        var step = left != null && right != null ? (leftStep + rightStep) / 2 : leftStep + rightStep;
        Offset = Limit(Offset - Vector3D.Transform(step * scale, MathFactory.YRotation(yaw)), MaxDrag);
    }

    public void Release()
    {
        lastLeft = null;
        lastRight = null;
    }

    public void Reset()
    {
        Release();
        Offset = Vector3D<float>.Zero;
    }

    private static Vector3D<float> Step(Vector3D<float>? hand, ref Vector3D<float>? last)
    {
        var step = hand is { } current && last is { } previous ? current - previous : Vector3D<float>.Zero;
        last = hand;
        return step.Length > MaxHandStep ? Vector3D<float>.Zero : step;
    }

    public static Vector3D<float> Limit(Vector3D<float> offset, float max)
    {
        var length = offset.Length;
        if (!float.IsFinite(length))
        {
            return Vector3D<float>.Zero;
        }
        return length > max ? offset * (max / length) : offset;
    }
}