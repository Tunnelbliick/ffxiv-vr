using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace FfxivVR;

public class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly VRLifecycle vrLifecycle;
    private readonly VRStartStop vrStartStop;
    private readonly GameConfigManager gameConfigManager;
    private readonly PoseSync poseSync;

    public List<Tuple<string, Action>> Tabs;

    public ConfigWindow(
        Configuration configuration,
        VRLifecycle vrLifecycle,
        VRStartStop vrStartStop,
        GameConfigManager gameConfigManager,
        PoseSync poseSync
        ) : base("FFXIV VR Settings")
    {
        Flags = ImGuiWindowFlags.NoCollapse;

        Size = new Vector2(600, 450);

        this.config = configuration;
        this.vrLifecycle = vrLifecycle;
        this.vrStartStop = vrStartStop;
        this.gameConfigManager = gameConfigManager;
        this.poseSync = poseSync;
        Tabs = [
            Tuple.Create("General", GeneralTab),
            Tuple.Create("View", ViewTab),
            Tuple.Create("UI", UITab),
            Tuple.Create("Controls", RenderControlsTab),
            Tuple.Create("First Person", FirstPersonTab),
            Tuple.Create("Third Person", ThirdPersonTab),
            Tuple.Create("Sync", SyncTab),
            Tuple.Create("Game Config", RenderGameConfig),
            Tuple.Create("Advanced", AdvancedTab),
        ];
    }

    private void SyncTab()
    {
        ImGui.TextWrapped("Lets other players with this plugin see your VR head, hand and finger movements, and lets you see theirs. Nothing is sent unless one of the boxes below is ticked.");
        Checkbox("Share my VR pose", ref config.SyncSharePose, "While VR is running, in first or third person, sends your head, arm and finger rotations to the sync server, tagged with a hashed character id and a hashed zone id.");
        Checkbox("Share body lean", ref config.SyncBodyLean, "Bends your shared spine and shoulders to follow where your head is and how far you reach, so others see you lean, bow, crouch and reach instead of only turning your head. Also shows you to them where you stepped or dragged yourself to.");
        Checkbox("Show other players' VR poses", ref config.SyncShowOthers, "Works without VR. Applies poses shared by nearby players to their characters.");
        ImGui.Text("Server");
        var server = config.SyncServer;
        if (ImGui.InputText("##sync-server", ref server, 256))
        {
            config.SyncServer = server;
            config.Save();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Reset##sync-server"))
        {
            config.SyncServer = Configuration.DefaultSyncServer;
            config.Save();
        }
        var status = poseSync.Status switch
        {
            PoseSyncStatus.Disconnected => "Off",
            PoseSyncStatus.Connecting => "Connecting...",
            PoseSyncStatus.Connected => "Connected",
            PoseSyncStatus.Unreachable => "Server unreachable",
            PoseSyncStatus.InvalidAddress => "Invalid server address",
            _ => "",
        };
        ImGui.Text($"Status: {status}");
        ImGui.Text($"VR poses shown nearby: {poseSync.ActivePlayers}");
        if (poseSync.Status == PoseSyncStatus.Connected)
        {
            ImGui.Text(poseSync.PluginUsersInZone is int users
                ? $"Other plugin users in this zone: {users}"
                : "Other plugin users in this zone: unknown (the sync server needs an update)");
        }
    }

    public override void Draw()
    {
        using (ImRaii.TabBar("tabs"))
        {
            Tabs.ForEach((tab) =>
            {
                var (title, render) = tab;
                using (var shouldRender = ImRaii.TabItem(title))
                {
                    if (shouldRender)
                    {
                        render();
                    }
                }
            });
        }
    }

    private void ThirdPersonTab()
    {
        Checkbox("Fixed camera height", ref config.MatchFloorPosition);
        Slider("Height offset", ref config.FloorHeightOffset, defaultValue: 0, min: -3, max: 3);
        Slider("Side offset", ref config.ThirdPersonCameraSideOffset, defaultValue: 0, min: -3, max: 3);
        Slider("Forward offset", ref config.ThirdPersonCameraForwardOffset, defaultValue: 0, min: -3, max: 3);
        Checkbox("Keep the camera level", ref config.KeepCameraHorizontal);
        Checkbox("Keep the cutscene camera level", ref config.KeepCutsceneCameraHorizontal, "Disable to ensure camera looks at the original cutscene direction.");
        Checkbox("Prevent camera from changing flying height", ref config.DisableCameraDirectionFlyingThirdPerson);
        Checkbox("Motion tracking in third person", ref config.ThirdPersonMotionTracking, "Your character's arms follow your hands in third person too. Your hands are placed relative to your body, not the camera, so they stay correct when you look at your character from the front.");
    }

    private void FirstPersonTab()
    {
        Checkbox("Disable Auto Face Target", ref config.DisableAutoFaceTargetInFirstPerson);
        Checkbox("Use Standard Movement", ref config.EnableStandardMovementInFirstPerson);
        Slider("Height offset", ref config.FirstPersonHeightOffset, defaultValue: 0, min: -1, max: 1);
        Checkbox("Head Relative Movement", ref config.EnableHeadRelativeMovement, "Movement is relative to your head facing direction.");
        Checkbox("Body follows your headset", ref config.BodyFollowsHeadset, "Your view stays on your real head and your character's body moves to meet it: it leans, twists and crouches with you, stays under you when you step away from your center, and animations no longer shake the view. In third person your character leans and looks around the way other plugin users see it. Replaces the two camera options below. Full body tracking still locks the camera to the head.");
        ImGui.BeginDisabled(config.BodyFollowsHeadset);
        Checkbox("Camera follows Head", ref config.FollowCharacter, "Centers the camera on your characters head.");
        Checkbox("Camera is locked to Head", ref config.LockToHead, "Locks the camera to your characters head.");
        ImGui.EndDisabled();
        Checkbox("Hide Body", ref config.HideBodyInFirstPerson, "Hides your character's body. Only you see this.");
        Checkbox("Prevent camera from changing flying height", ref config.DisableCameraDirectionFlying);
        Checkbox("Disable motion tracking in combat", ref config.DisableMotionTrackingInCombat, "Disables all motion tracking when in combat.");
        Checkbox("Enable hand tracking", ref config.HandTracking, "Uses your headsets hand tracking to control your characters hands and fingers, not all headsets are supported.");
        Checkbox("Enable controller tracking", ref config.ControllerTracking, "Uses the VR controllers to control your characters hands.");
        Checkbox("Enable body tracking", ref config.BodyTracking, "Use upper body tracking data to control your character's upper body, not all headsets are supported.");
    }

    private void UITab()
    {
        Slider("UI Distance", ref config.UIDistance);
        Slider("UI Size", ref config.UISize);
        Slider("UI Curvature", ref config.UICurvature, defaultValue: 0, min: 0, max: 2f);
        Checkbox("Keep UI In Front", ref config.KeepUIInFront);
        Checkbox("Scale the game window to fit on screen", ref config.FitWindowOnScreen);
        ComboDropdown("Switch HUD layout when starting VR", ["Disabled", "Hud Layout 1", "Hud Layout 2", "Hud Layout 3", "Hud Layout 4"], ref config.VRHudLayout);
        ComboDropdown("Switch HUD layout when stopping VR", ["Disabled", "Hud Layout 1", "Hud Layout 2", "Hud Layout 3", "Hud Layout 4"], ref config.DefaultHudLayout);
        Slider("Cutscene Dialogue Box Height", ref config.TalkHeightOffset, defaultValue: 0.25f, min: 0, max: 0.8f, help: "How far to raise the dialogue box during cutscenes.");
        SliderInt("UI Snap Angle", ref config.UITransitionAngle, min: 0, max: 180, "How far away you need to turn before the UI snaps in front of you. Set to 180 to disable.");
    }

    private void ViewTab()
    {
        Checkbox("Recenter Camera on View Change", ref config.RecenterOnViewChange, "Recenters the camera when switching between first and third person.");
        Checkbox("Disable cutscene black bars", ref config.DisableCutsceneLetterbox);
        ComboDropdown("Switch View Mode when Entering Combat", ["Disabled", "First Person", "Third Person"], ref config.AutoCombatViewMode);
        Slider("World Scale", ref config.WorldScale);
        Checkbox("World scale follows your size", ref config.WorldFollowsCharacterSize, "When a plugin such as SizeWish or Customize+ shrinks or grows your character, the spacing of your eyes and your head movement shrink or grow with it, so a tiny character sees a giant world and a giant sees a miniature one. Applied on top of World Scale.");
        Slider("Gamma", ref config.Gamma, defaultValue: 2.2f);
        Slider("Camera shake", ref config.CameraShake, defaultValue: 1, min: 0, max: 10, help: "How strongly the game's screen shake reaches your view: 0 turns it off, 1 is the game's own strength, up to 10x. The debug window (/vr debug) has a button to test it.");
        Checkbox("Seated play", ref config.SeatedPlay, "For playing sitting down. Your character keeps standing at full height: sitting low or slouching isn't read as crouching, and the direction you faced when you last recentered stays your body's forward, so turning your head in third person turns only your character's head.");
    }

    private void GeneralTab()
    {
        if (ImGui.Button(vrLifecycle.IsEnabled() ? "Stop VR" : "Start VR"))
        {
            vrStartStop.ToggleVR();
        }
        Checkbox("Start VR at game launch if headset is available", ref config.StartVRAtBoot);
        Checkbox("Keep game window always on top", ref config.WindowAlwaysOnTop);
        Checkbox("Keep mouse inside the game window", ref config.KeepMouseInWindow, "While VR is running and the game is the active window, the mouse can't leave it. Switch to another window with Alt+Tab to free the mouse.");
        Checkbox("Remove game window borders", ref config.WindowBorderless, "Removes the game window's borders and prevents resizing while VR is running (Requires VR restart).");
        Checkbox("Use new renderer (beta)", ref config.UseSinglePassRender, "Faster, with better sync between the two eyes, but still in beta so there are some graphical glitches (Requires VR restart).");
    }

    private void RenderGameConfig()
    {
        ImGui.Text("Change game settings when VR is started");
        gameConfigManager.GetOptions().ForEach(RenderConfigOption);
    }

    private void RenderConfigOption(GameOption option)
    {
        ImGui.Text(option.Label ?? option.GetID());
        if (option.IsBoolean())
        {
            int selected = ((int?)config.GetVRGameSetting(option.GetID()) ?? -1) + 1;
            if (ImGui.Combo($"##{option}-select", ref selected, ["Don't Change", "Off", "On"], 3))
            {
                if (selected == 0)
                {
                    config.SetVRGameSetting(option.GetID(), null);
                }
                else
                {
                    config.SetVRGameSetting(option.GetID(), (uint?)(selected - 1));
                }
            }
        }
        else if (option.Options is List<string> options)
        {
            int selected = ((int?)config.GetVRGameSetting(option.GetID()) ?? -1) + 1;
            var allOptions = new List<string>() { "Don't Change" };
            allOptions.AddRange(options);
            if (ImGui.Combo($"##{option}-select", ref selected, allOptions.ToArray(), options.Count() + 1))
            {
                if (selected == 0)
                {
                    config.SetVRGameSetting(option.GetID(), null);
                }
                else
                {
                    config.SetVRGameSetting(option.GetID(), (uint?)(selected - 1));
                }
            }
        }
        else
        {
            uint? configValue = config.GetVRGameSetting(option.GetID());
            bool disabled = configValue == null;
            int value = (int)(configValue ?? option.Properties.Default);
            if (ImGui.Checkbox($"Don't Change##{option}-box", ref disabled))
            {
                if (disabled)
                {
                    config.SetVRGameSetting(option.GetID(), null);
                }
                else
                {
                    config.SetVRGameSetting(option.GetID(), option.Properties.Default);
                }
            }
            using (ImRaii.Disabled(disabled))
            {
                if (ImGui.SliderInt($"##{option}-select", ref value, (int)option.Properties.Minimum, (int)option.Properties.Maximum))
                {
                    config.SetVRGameSetting(option.GetID(), (uint?)value);
                }
            }
        }
    }

    private void RenderControlsTab()
    {
        using (ImRaii.TabBar("controls-tab"))
        {
            using (var tab = ImRaii.TabItem("Layer 1"))
            {
                if (tab)
                {
                    RenderLayerEditor(0);
                }
            }
            using (var tab = ImRaii.TabItem("Layer 2"))
            {
                if (tab)
                {
                    RenderLayerEditor(1);
                }
            }
            using (var tab = ImRaii.TabItem("Layer 3"))
            {
                if (tab)
                {
                    RenderLayerEditor(2);
                }
            }
            using (var tab = ImRaii.TabItem("Layer 4"))
            {
                if (tab)
                {
                    RenderLayerEditor(3);
                }
            }
            using (var tab = ImRaii.TabItem("Other"))
            {
                if (tab)
                {
                    Checkbox("Controller pointer", ref config.ControllerPointer, "Point a controller at the game UI or a plugin window to move the cursor there. While pointing at it, the trigger left-clicks and the grip right-clicks. Point away from the UI to use the trigger and grip as normal.");
                    Checkbox("Enable Head Mouse Control", ref config.HeadMouseControl, "Use your head to control the mouse cursor.");
                    Slider("Left Stick Deadzone", ref config.LeftStickDeadzone, defaultValue: 0, min: 0, max: 1);
                    Slider("Right Stick Deadzone", ref config.RightStickDeadzone, defaultValue: 0, min: 0, max: 1);
                    Checkbox("Disable VR controllers while hand tracking", ref config.DisableControllersWhenTracking, "Disables controllers while hand tracking is active, prevents hand tracking gestures from triggering buttons.");
                }
            }
        }
    }

    private void RenderLayerEditor(int layer)
    {
        ImGui.TextWrapped("DragPlayspaceLeft and DragPlayspaceRight pull the world with that hand while held, in first person with \"Body follows your headset\" on. Only where your character is shown moves, not its real position. ResetView puts you back.");
        VRActionDropdown($"A Button", ref config.Controls[layer].AButton, layer);
        VRActionDropdown($"B Button", ref config.Controls[layer].BButton, layer);
        VRActionDropdown($"X Button", ref config.Controls[layer].XButton, layer);
        VRActionDropdown($"Y Button", ref config.Controls[layer].YButton, layer);
        VRActionDropdown($"Left Grip", ref config.Controls[layer].LeftGrip, layer);
        VRActionDropdown($"Left Trigger", ref config.Controls[layer].LeftTrigger, layer);
        VRActionDropdown($"Left Stick", ref config.Controls[layer].LeftStick, layer);
        VRActionDropdown($"Right Grip", ref config.Controls[layer].RightGrip, layer);
        VRActionDropdown($"Right Trigger", ref config.Controls[layer].RightTrigger, layer);
        VRActionDropdown($"Right Stick", ref config.Controls[layer].RightStick, layer);
        VRActionDropdown($"Start", ref config.Controls[layer].Start, layer);
        VRActionDropdown($"Select", ref config.Controls[layer].Select, layer);
        ImGui.Separator();
        ImGui.TextDisabled("Steam Frame");
        VRActionDropdown($"Left Bumper", ref config.Controls[layer].LeftBumper, layer);
        VRActionDropdown($"Right Bumper", ref config.Controls[layer].RightBumper, layer);
        VRActionDropdown($"D-Pad Up", ref config.Controls[layer].DPadUp, layer);
        VRActionDropdown($"D-Pad Down", ref config.Controls[layer].DPadDown, layer);
        VRActionDropdown($"D-Pad Left", ref config.Controls[layer].DPadLeft, layer);
        VRActionDropdown($"D-Pad Right", ref config.Controls[layer].DPadRight, layer);
    }

    private void VRActionDropdown(string label, ref VRAction button, int layer)
    {
        ImGui.Text(label);
        ImGui.SameLine();
        var values = Enum.GetValues<VRAction>().Select(a => a.ToString()).ToArray();
        int selected = (int)button;
        if (ImGui.Combo($"##{label}-{layer}", ref selected, values, values.Length))
        {
            button = (VRAction)selected;
            config.Save();
        }
    }

    private void ComboDropdown(string label, string[] options, ref int? value)
    {
        var index = 0;
        if (value is int v)
        {
            index = v + 1;
        }
        ImGui.Text(label);
        if (ImGui.Combo(EmptyLabel(label), ref index, options, options.Length))
        {
            if (index == 0)
            {
                value = null;
            }
            else
            {
                value = index - 1;
            }
            config.Save();
        }
    }

    private void Checkbox(string label, ref bool value, string? help = null)
    {
        var tempValue = value;
        if (ImGui.Checkbox(label, ref tempValue))
        {
            value = tempValue;
            config.Save();
        }
        Tooltip(help);
    }

    private void Tooltip(string? help = null)
    {
        if (help is string helpMessage)
        {
            if (ImGui.IsItemHovered())
            {
                using (ImRaii.Tooltip())
                {
                    ImGui.Text(helpMessage);
                }
            }
        }
    }
    private void Slider(string label, ref float value, float defaultValue = 1.0f, float min = 0.1f, float max = 10, string? help = null)
    {
        var tempValue = value;
        ImGui.Text(label);
        if (ImGui.SliderFloat(EmptyLabel(label), ref tempValue, min, max))
        {
            value = tempValue;
            config.Save();
        }
        Tooltip(help);
        ImGui.SameLine();
        if (ImGui.SmallButton($"Reset##{label}"))
        {
            value = defaultValue;
            config.Save();
        }
    }
    private void SliderInt(string label, ref int value, int min = 0, int max = 10, string? help = null)
    {
        var tempValue = value;
        ImGui.Text(label);
        if (ImGui.SliderInt(EmptyLabel(label), ref tempValue, min, max))
        {
            value = tempValue;
            config.Save();
        }
        Tooltip(help);
    }

    private void AdvancedTab()
    {
        Checkbox("Disable shader mod check", ref config.DisableShaderModCheck, "Disable the check for ReShade/GShade dlls (Requires Game Restart).");
        Checkbox("Disable VR controllers", ref config.DisableVRControllers, "Completely disables VR controller input. Can workaround controller-related errors.");
        Checkbox("Use alternative frame prediction", ref config.AltFramePrediction, "Enable on linux to workaround errors with ConvertWin32PerformanceCounterToTime.");
        Checkbox("Enable debug", ref config.EnableDebug, "Enables additional logging for the new renderer.");
    }

    private string EmptyLabel(string label)
    {
        return $"##{label}";
    }
}