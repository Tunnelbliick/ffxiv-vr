using System;

namespace FfxivVR;

public static class HeadHeight
{
    private const float MaxStandingRatio = 1.3f;

    public static float ScaleCameraOffset(float cameraOffset, float restHeadHeight, float scale)
    {
        if (!(cameraOffset > 0) || !(restHeadHeight > 0) || !(scale > 0) || !float.IsFinite(scale))
        {
            return cameraOffset;
        }
        var scaledHeadHeight = restHeadHeight * scale;
        if (Mismatch(cameraOffset, scaledHeadHeight) < Mismatch(cameraOffset, restHeadHeight))
        {
            return cameraOffset;
        }
        return cameraOffset < restHeadHeight * MaxStandingRatio
            ? cameraOffset * scale
            : cameraOffset + scaledHeadHeight - restHeadHeight;
    }

    private static float Mismatch(float height, float expected)
    {
        return MathF.Abs(MathF.Log(height / expected));
    }
}