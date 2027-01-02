using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using System;

namespace FfxivVR;

public unsafe class BodyHider(GameState gameState) : IDisposable
{
    private readonly HiddenDrawObjects hiddenObjects = new();
    private Character* hiddenCharacter;

    public void Update(bool hide)
    {
        var character = hide ? gameState.getCharacterOrGpose() : null;
        if (hiddenCharacter != null && hiddenCharacter != character)
        {
            if (gameState.IsLocalOrGposeCharacter(hiddenCharacter))
            {
                Show(hiddenCharacter);
            }
            hiddenObjects.Forget();
        }
        hiddenCharacter = character;
        if (character != null)
        {
            Hide(character);
        }
    }

    public void Dispose()
    {
        Update(false);
    }

    private void Hide(Character* character)
    {
        hiddenObjects.Hide(character->GameObject.DrawObject);
        foreach (ref var weapon in character->DrawData.WeaponData)
        {
            hiddenObjects.Hide(weapon.DrawObject);
        }
    }

    private void Show(Character* character)
    {
        var hiddenByGame = character->GameObject.RenderFlags != VisibilityFlags.None;
        hiddenObjects.Show(character->GameObject.DrawObject, hiddenByGame);
        foreach (ref var weapon in character->DrawData.WeaponData)
        {
            hiddenObjects.Show(weapon.DrawObject, hiddenByGame || weapon.IsHidden);
        }
    }
}