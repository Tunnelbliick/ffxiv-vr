using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using Silk.NET.Maths;

namespace FfxivVR;

public static unsafe class CarriedState
{
    private const float MinShare = 0.5f;

    public static bool IsAttached(Character* character)
    {
        if (character == null || character->Mount.MountObject != null)
        {
            return false;
        }
        return character->Timeline.BaseOverride != 0
            || character->Mode is CharacterModes.EmoteLoop or CharacterModes.InPositionLoop && IsDrawnAway(character);
    }

    public static bool IsDrawnAway(Character* character)
    {
        if (character == null || character->Mount.MountObject != null || character->GameObject.DrawObject == null)
        {
            return false;
        }
        var drawn = character->GameObject.DrawObject;
        if (drawn->GetObjectType() != ObjectType.CharacterBase)
        {
            return false;
        }
        var size = CharacterBaseExtended.FromCharacterBase((CharacterBase*)drawn)->Height * drawn->Scale.Y;
        return IsAway(character->GameObject.Position.ToVector3D(), drawn->Position.ToVector3D(), size);
    }

    public static bool IsAway(Vector3D<float> position, Vector3D<float> drawn, float size)
    {
        return (drawn - position).Length > MinShare * size;
    }
}