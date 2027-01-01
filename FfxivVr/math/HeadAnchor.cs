using Silk.NET.Maths;
using System;

namespace FfxivVR;

public class HeadAnchor
{
    public const float SmoothSeconds = 0.25f;
    private const float SnapDistance = 1.5f;
    private const double MaxStep = 0.25;

    private Vector3D<float>? first;
    private Vector3D<float> second;
    private bool wasMounted;
    private double lastUpdate;

    public Vector3D<float> Update(Vector3D<float> offset, bool mounted, double now)
    {
        var dt = now - lastUpdate;
        lastUpdate = now;
        if (first is not { } previous || mounted != wasMounted || dt < 0 || dt > MaxStep || (offset - second).Length > SnapDistance)
        {
            wasMounted = mounted;
            first = offset;
            second = offset;
            return offset;
        }
        var share = 1 - MathF.Exp(-(float)dt / SmoothSeconds);
        var next = previous + (offset - previous) * share;
        first = next;
        second += (next - second) * share;
        return second;
    }
}