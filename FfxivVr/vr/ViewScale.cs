using System;

namespace FfxivVR;

public readonly record struct ViewScale(float CharacterSize, float WorldSize)
{
    public const float MinSize = 0.001f;
    public const float MaxSize = 50f;
    public const float DefaultNearPlane = 0.1f;
    private const int MaxNearPlaneHalvings = 8;

    public static readonly ViewScale Default = new(1, 1);

    public static ViewScale Create(float characterSize, bool worldFollowsSize)
    {
        var size = float.IsFinite(characterSize) && characterSize > 0 ? Math.Clamp(characterSize, MinSize, MaxSize) : 1;
        return new ViewScale(size, worldFollowsSize ? size : 1);
    }

    public float NearPlane
    {
        get
        {
            var halvings = Math.Clamp((int)MathF.Round(-MathF.Log2(CharacterSize)), 0, MaxNearPlaneHalvings);
            return DefaultNearPlane / (1 << halvings);
        }
    }

    public float UINearPlane => NearPlane / WorldSize;

    public float ShakeScale => MathF.Min(1, WorldSize);
}