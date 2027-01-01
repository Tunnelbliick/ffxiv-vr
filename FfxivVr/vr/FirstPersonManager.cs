using Dalamud.Game.Config;
using FFXIVClientStructs.FFXIV.Client.Game;
using System;

namespace FfxivVR;

public unsafe class FirstPersonManager(
    GameState gameState,
    VRSpace vrSpace,
    Configuration configuration,
    GameConfigManager gameConfigManager
) : IDisposable
{

    private bool DisableBodyRotation()
    {
        var conditions = Conditions.Instance();
        return conditions->Dead ||
        conditions->Crafting ||
        conditions->Gathering ||
        conditions->RidingPillion ||
        conditions->PlayingMiniGame ||
        conditions->PlayingLordOfVerminion ||
        conditions->TradeOpen ||
        conditions->Fishing ||
        conditions->MeldingMateria ||
        conditions->OccupiedInQuestEvent ||
        conditions->OccupiedSummoningBell ||
        conditions->OccupiedInCutSceneEvent ||
        conditions->SufferingStatusAffliction ||
        conditions->SufferingStatusAffliction2 ||
        conditions->SufferingStatusAffliction63 ||
        conditions->BetweenAreas ||
        conditions->BetweenAreas51 ||
        conditions->RolePlaying ||
        conditions->InThatPosition || // Using /sit
        conditions->Jumping61; // Gold Saucer juming fountains
    }
    public bool IsFirstPerson { get; private set; } = false;

    private const float DefaultHoldDistance = 2;
    private const float ExitDistance = 1.5f;
    private const float ZoomOutRoom = 0.9f;
    private const float ZoomOutTolerance = 0.001f;
    private float heldDistance = DefaultHoldDistance;

    public static float HoldDistance(float min, float max)
    {
        if (!(min >= 0) || !(max > min))
        {
            return DefaultHoldDistance;
        }
        return Math.Clamp(DefaultHoldDistance, min, MathF.Max(min, max * ZoomOutRoom));
    }

    public static bool IsZoomedOut(float distance, float held, float hold)
    {
        return distance > MathF.Max(held, hold) + ZoomOutTolerance;
    }

    private bool? WasInCombat = null;
    public void Update()
    {
        if (Conditions.Instance()->OccupiedInCutSceneEvent)
        {
            return;
        }
        var changed = false;
        var activeCamera = gameState.GetActiveCamera();
        var holdDistance = HoldDistance(activeCamera->MinDistance, activeCamera->MaxDistance);
        if (configuration.AutoCombatViewMode != null && WasInCombat != null && WasInCombat != Conditions.Instance()->InCombat)
        {
            var CombatThirdPerson = configuration.AutoCombatViewMode == (int)Configuration.AutoCombatView.ThirdPerson;
            if (Conditions.Instance()->InCombat)
            {
                changed = IsFirstPerson == CombatThirdPerson;
                IsFirstPerson = !CombatThirdPerson;
            }
            else
            {
                changed = IsFirstPerson == !CombatThirdPerson;
                IsFirstPerson = CombatThirdPerson;
            }

            // Transition to first person can either be done by changing the camera to first person
        }
        else if (activeCamera->ZoomMode == CameraZoomMode.FirstPerson)
        {
            activeCamera->ZoomMode = CameraZoomMode.ThirdPerson;
            IsFirstPerson = !IsFirstPerson;
            changed = true;
        }
        // Or zooming out while in first person
        else if (IsFirstPerson && IsZoomedOut(activeCamera->Distance, heldDistance, holdDistance))
        {
            IsFirstPerson = false;
            changed = true;
        }
        WasInCombat = Conditions.Instance()->InCombat;
        if (IsFirstPerson)
        {
            activeCamera->Distance = holdDistance;
            heldDistance = holdDistance;
        }
        if (changed)
        {
            if (changed && !IsFirstPerson)
            {
                activeCamera->Distance = MathF.Min(ExitDistance, holdDistance);
            }
            if (configuration.RecenterOnViewChange)
            {
                vrSpace.RecenterCamera();
            }
            UpdateFirstPersonSettings();
        }
    }

    private bool ShouldUpdateHeadRotation()
    {
        return configuration.EnableHeadRelativeMovement && IsFirstPerson && !DisableBodyRotation();
    }

    private uint StandardMoveMode = 0;
    public void UpdateFirstPersonSettings()
    {
        if (IsFirstPerson)
        {
            if (configuration.DisableAutoFaceTargetInFirstPerson)
            {
                gameConfigManager.SetSetting(UiControlOption.AutoFaceTargetOnAction.ToString(), 0);
            }
            if (configuration.EnableStandardMovementInFirstPerson)
            {
                gameConfigManager.SetSetting(UiControlOption.MoveMode.ToString(), StandardMoveMode);
            }
        }
        else
        {
            gameConfigManager.Revert(UiControlOption.AutoFaceTargetOnAction.ToString());
            gameConfigManager.Revert(UiControlOption.MoveMode.ToString());
        }
    }

    public void Dispose()
    {
        if (!IsFirstPerson)
        {
            return;
        }
        var activeCamera = gameState.GetActiveCamera();
        if (activeCamera != null)
        {
            activeCamera->ZoomMode = CameraZoomMode.FirstPerson;
        }
    }

    public float? GetOffset()
    {
        if (!ShouldUpdateHeadRotation())
        {
            return null;
        }
        return offset;
    }
    private float? offset = null;
    private float? lastRotation = null;
    // Test both WASD and controller joystick, they behave differently
    // Test UI rotation
    public void UpdateRotation(float yaw)
    {
        var camera = gameState.GetActiveCamera();
        var character = gameState.getCharacterOrGpose();
        if (ShouldUpdateHeadRotation() && camera != null && character != null)
        {
            // Any difference in rotation we assume is from the player rotating their character
            // Compute the difference and apply it to the offset
            var off = offset ?? character->Rotation - yaw + MathF.PI;
            if (lastRotation is { } r)
            {
                // Use camera rotation instead so that auto face target works
                var delta = (camera->DirH - r) % (MathF.PI * 2);
                off += delta;
            }
            offset = off;
            character->SetRotation(yaw + off + MathF.PI);
            camera->DirH = yaw + off;
            lastRotation = camera->DirH;
        }
        else
        {
            offset = null;
            lastRotation = null;
        }
    }
}