using Dalamud.Game.Gui.NamePlate;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using Silk.NET.Maths;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using CSRay = FFXIVClientStructs.FFXIV.Client.Graphics.Ray;

namespace FfxivVR;

public unsafe class VRSession(
    Logger logger,
    Configuration configuration,
    GameState gameState,
    GameModifier gameModifier,
    VRSystem vrSystem,
    VRSwapchains swapchains,
    Resources resources,
    VRShaders vrShaders,
    VRSpace vrSpace,
    VRCamera vrCamera,
    ResolutionManager resolutionManager,
    IRenderStrategy renderStrategy,
    VRActionService vrInput,
    EventHandler eventHandler,
    FramePrediction framePrediction,
    InputManager inputManager,
    VRUI vrUI,
    GameClock gameClock,
    VRInputService vrInputService,
        DalamudRenderer dalamudRenderer,
    FirstPersonManager firstPersonManager,
    Debugging debugging,
    ITargetManager targetManager,
    NameplateModifier nameplateModifier,
    PoseSync poseSync,
    CameraShake cameraShake,
    WaitFrameService waitFrameService,
    BodyHider bodyHider
)
{
    private readonly BodyYaw bodyYaw = new();
    private readonly BodyOrigin bodyOrigin = new();
    private readonly Playspace playspace = new();
    private float trackingYaw;
    private int lastRecenter;

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public void Initialize()
    {
        dalamudRenderer.Initialize();
        vrSystem.Initialize();
        vrShaders.Initialize();
        var size = swapchains.Initialize();
        resolutionManager.ChangeResolution(size);
        resources.Initialize(size);
        vrSpace.Initialize();
        vrInput.Initialize();
        renderStrategy.Initialize(size);
    }

    public SessionEvent? PollEvents()
    {
        return eventHandler.PollEvents();
    }

    public bool OnPresentFrame()
    {
        return renderStrategy.OnPresentFrame();
    }

    public void FinishFrames()
    {
        renderStrategy.OnSessionEnd();
        waitFrameService.SessionStopped();
    }

    public bool ShouldRerunGameLoop()
    {
        return renderStrategy.ShouldSecondRender();
    }

    public void ExecuteCommands(FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.ImmediateContext* context, int commandListId, Action executeOriginal)
    {
        renderStrategy.ExecuteCommands(context, commandListId, executeOriginal);
    }

    private bool wasCarried;
    private VRSessionData? shakenFrame;

    public void UpdateCamera(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera* camera)
    {
        if (renderStrategy.VRSessionData is VRSessionData phase)
        {
            var centerView = vrCamera.ComputeCenterView(phase.Views[Eye.Left.ToIndex()], phase.Views[Eye.Right.ToIndex()]);
            firstPersonManager.UpdateRotation(centerView.Pose.Orientation.ToQuaternion().GetYaw());
        }
        if (camera->RenderCamera != null)
        {
            var gameView = camera->RenderCamera->ViewMatrix.ToMatrix4X4();
            var lookAt = camera->LookAtVector.ToVector3D();
            var carried = gameModifier.IsCarried();
            if (carried != wasCarried)
            {
                wasCarried = carried;
                cameraShake.Restart();
            }
            var frame = renderStrategy.VRSessionData;
            var characterBase = gameState.GetCharacterBase();
            cameraShake.Update(
                lookAt,
                carried && characterBase != null ? characterBase->Position.ToVector3D() : gameState.GetFixedHeadPosition(),
                camera->Position.ToVector3D(),
                vrCamera.IsLastWrittenView(gameView) ? null : gameView,
                Now,
                frame?.ViewScale.CharacterSize ?? 1,
                carried,
                sameFrame: frame != null && ReferenceEquals(frame, shakenFrame));
            shakenFrame = frame;
        }
        renderStrategy.UpdateCamera(camera);
    }

    public void RecenterCamera()
    {
        vrSpace.RecenterCamera();
        playspace.Reset();
    }

    public void ResetView()
    {
        RecenterCamera();
        gameModifier.ResetCameraDirection();
    }

    public void UpdateVisibility()
    {
        bodyHider.Update(ShouldHideBody());
        if (Conditions.Instance()->OccupiedInCutSceneEvent)
        {
            return;
        }
        gameModifier.SampleAnimatedPose();
        UpdateTrackedBody();
        gameModifier.HideHeadMesh();
    }

    private bool ShouldHideBody()
    {
        return configuration.HideBodyInFirstPerson && firstPersonManager.IsFirstPerson && !gameState.IsInCutscene() && !gameState.IsBetweenAreas();
    }

    private void UpdateTrackedBody()
    {
        if (renderStrategy.VRSessionData is not VRSessionData phase)
        {
            return;
        }
        var gameCamera = phase.GetGameCamera(vrCamera.CreateGameCamera);
        if (gameCamera == null)
        {
            return;
        }
        if (lastRecenter != vrSpace.RecenterCount)
        {
            lastRecenter = vrSpace.RecenterCount;
            bodyYaw.Reset();
            bodyOrigin.Reset();
            playspace.Release();
        }
        var left = phase.Views[Eye.Left.ToIndex()];
        var right = phase.Views[Eye.Right.ToIndex()];
        var hmdOrientation = vrCamera.ComputeCenterView(left, right).Pose.Orientation;
        var eyeCenter = (left.Pose.Position.ToVector3D() + right.Pose.Position.ToVector3D()) / 2;
        var tracking = new BodyTrackingFrame(
            Input: gameModifier.HoldTracking(phase.VRInputData, Now),
            RuntimeAdjustments: vrSystem.RuntimeAdjustments,
            Yaw: TrackingYaw(gameCamera, hmdOrientation.ToQuaternion()),
            EyeCenter: eyeCenter,
            HmdOrientation: hmdOrientation.ToQuaternion(),
            BodyOrigin: bodyOrigin.Update(BodyIK.HeadDisplacement(eyeCenter, hmdOrientation.ToQuaternion()), configuration.SeatedPlay, Now));
        trackingYaw = tracking.Yaw;
        if (TrackingAllowed() && poseSync.WantsLocalPose() && gameModifier.CaptureSyncPose(tracking, configuration.SyncBodyLean, configuration.SeatedPlay) is { } pose)
        {
            pose.ShownOffset = configuration.SyncBodyLean ? gameModifier.ShownOffset(tracking, phase.CameraMode, phase.ViewScale) : Vector3D<float>.Zero;
            poseSync.PublishLocalPose(pose);
        }
        if (EnableMotionTracking())
        {
            gameModifier.UpdateMotionControls(tracking, phase.CameraMode, gameCamera, phase.ViewScale);
        }
    }

    private float TrackingYaw(GameCamera gameCamera, Quaternion<float> hmdOrientation)
    {
        var body = bodyYaw.Update(hmdOrientation, configuration.SeatedPlay, Now);
        if (!firstPersonManager.IsFirstPerson && gameModifier.ThirdPersonTrackingYaw(body) is float thirdPerson)
        {
            return thirdPerson;
        }
        return gameCamera.GetYRotation();
    }

    private bool EnableMotionTracking()
    {
        if (debugging.AlwaysMotionControls)
        {
            return true;
        }
        return (firstPersonManager.IsFirstPerson || configuration.ThirdPersonMotionTracking) && TrackingAllowed();
    }

    private bool TrackingAllowed()
    {
        return debugging.AlwaysMotionControls || !configuration.DisableMotionTrackingInCombat || !Conditions.Instance()->InCombat;
    }

    public void OnStartUI()
    {
        renderStrategy.OnStartUI();
    }

    public void OnStartUIRender(Eye? eye)
    {
        renderStrategy.OnStartUIRender(eye);
    }


    public float OnStartGameLoop()
    {
        var ticks = gameClock.MarkFrame();
        gameModifier.MeasureLatePlacement();
        firstPersonManager.Update();
        resolutionManager.ConfineCursor();
        return ticks;
    }

    public void PrepareFrame(float ticks)
    {
        if (renderStrategy.VRSessionData is not null)
        {
            logger.Trace("Previous frame has not been presented yet");
            return;
        }
        logger.Trace("Starting cycle");
        var waitFrameTask = waitFrameService.WaitFrameTask();
        long predictedTime;
        if (!configuration.AltFramePrediction)
        {
            predictedTime = framePrediction.GetPredictedFrameTime();
        }
        else
        {
            predictedTime = framePrediction.GetAltPredictedFrameTime() ?? waitFrameTask.Result.PredictedDisplayTime;
        }

        var views = vrSpace.LocateView(predictedTime);
        var localSpaceHeight = configuration.MatchFloorPosition ? vrSpace.GetLocalSpaceHeight(predictedTime) : null;
        var inputData = vrInputService.PollInput(predictedTime);
        var viewScale = ViewScale.Create(gameModifier.GetCharacterSize(), configuration.WorldFollowsCharacterSize);
        VRCameraMode cameraType = vrCamera.GetVRCameraType(localSpaceHeight, configuration.BodyTracking && inputData.HasBodyData(), viewScale);
        vrUI.Update(views[0], ticks);

        renderStrategy.PrepareCameraPhase(views, inputData, cameraType, viewScale, waitFrameTask);

        if (cameraType.ShouldLockCameraVerticalRotation)
        {
            gameModifier.ResetVerticalCameraRotation(0);
        }
    }


    public Point? ComputeMousePosition(Point point)
    {
        return resolutionManager.ComputeMousePosition(point);
    }

    public void OnNamePlateUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        gameModifier.OnNamePlateUpdate(context, handlers);
        if (renderStrategy.VRSessionData is VRSessionData data)
        {
            data.NameplateAnchors = nameplateModifier.Anchors;
        }
    }

    public void UpdateGamepad(PadDevice* padDevice)
    {
        if (renderStrategy.VRSessionData is VRSessionData phase)
        {
            var padDeviceExtended = PadDeviceExtended.FromPadDevice(padDevice);
            inputManager.UpdateGamepad(&padDevice->GamepadInputData, phase.VRInputData, padDeviceExtended->IsActive);
            DragPlayspace(phase);
            if (inputManager.WasPressed(VRAction.ResetView))
            {
                ResetView();
            }
        }
    }

    private void DragPlayspace(VRSessionData phase)
    {
        if (gameState.IsBetweenAreas())
        {
            playspace.Reset();
        }
        else if (firstPersonManager.IsFirstPerson && phase.CameraMode is HeadsetFirstPersonCamera && gameModifier.CanDrag())
        {
            Vector3D<float>? Hand(VRAction action, Silk.NET.OpenXR.Posef? palm) => inputManager.IsHeld(action) && palm is { } pose ? pose.Position.ToVector3D() : null;
            playspace.Drag(
                Hand(VRAction.DragPlayspaceLeft, phase.VRInputData.PalmPose.LeftPalm),
                Hand(VRAction.DragPlayspaceRight, phase.VRInputData.PalmPose.RightPalm),
                trackingYaw,
                GameModifier.ViewToModelScale(phase.ViewScale, configuration.WorldScale));
        }
        else
        {
            playspace.Release();
        }
        gameModifier.DragOffset = playspace.Offset;
    }

    public CSRay? GetTargetRay(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera* sceneCamera, int mouseX, int mouseY)
    {
        logger.Trace("GetTargetRay");
        if (renderStrategy.VRSessionData is not VRSessionData phase)
        {
            return null;
        }
        var camera = gameState.GetCurrentCamera();
        if (camera == null || camera != sceneCamera)
        {
            return null;
        }
        if (phase.PeekGameCamera(vrCamera.CreateGameCamera) is not GameCamera gameCamera)
        {
            return null;
        }
        var eyeCenter = (phase.Views[Eye.Left.ToIndex()].Pose.Position.ToVector3D() + phase.Views[Eye.Right.ToIndex()].Pose.Position.ToVector3D()) / 2 / configuration.WorldScale;
        var cursorPosition = vrUI.ViewportToWorld(vrUI.ScreenToViewport(mouseX, mouseY));
        var origin = phase.CameraMode.UseHeadMovement ? Vector3D<float>.Zero : eyeCenter;
        var gameViewMatrix = Matrix4X4.CreateScale(phase.ViewScale.WorldSize) * phase.CameraMode.GetRotationMatrix(gameCamera) * Matrix4X4.CreateTranslation(phase.CameraMode.GetCameraPosition(gameCamera));
        var ray = Ray.Through(eyeCenter - origin, cursorPosition - origin).Transform(gameViewMatrix);
        return new CSRay(ray.Origin.ToVector3(), ray.Direction.ToVector3());
    }

    public Vector3D<float>? GetPlayerHeadLookAtTarget(GameObject* gameObject, int attachBoneIndex)
    {
        if (!gameModifier.IsHiddenHeadAttachBone(gameObject, attachBoneIndex))
        {
            return null;
        }
        if (renderStrategy.VRSessionData is not VRSessionData phase)
        {
            return null;
        }
        if (phase.PeekGameCamera(vrCamera.CreateGameCamera) is not GameCamera gameCamera)
        {
            return null;
        }
        return vrCamera.ComputeHeadWorldPosition(phase.Views[Eye.Left.ToIndex()], phase.Views[Eye.Right.ToIndex()], phase.CameraMode, gameCamera, phase.ViewScale);
    }

    public bool ShouldDrawGameObject(bool shouldDraw, GameObject* gameObject, Vector3D<float> cameraPosition, Vector3D<float> lookAtPosition)
    {
        if (gameState.IsInCutscene() || gameState.IsBetweenAreas())
        {
            return shouldDraw;
        }
        if (shouldDraw)
        {
            return true;
        }
        if ((IntPtr)gameObject == targetManager.Target?.Address || gameState.IsPlayer(gameObject->EntityId))
        {
            return true;
        }
        var asChar = gameObject->GetAsCharacter();
        if (asChar != null)
        {
            var parent = asChar->GetParentCharacter();
            if (parent != null)
            {
                if (gameState.getCharacterOrGpose() == parent)
                {
                    return true;
                }
            }
        }
        var size = gameObject->DrawObject == null ? 1 : MathF.Max(1, gameObject->DrawObject->Scale.Y);
        var radius = Math.Max(gameObject->GetRadius() + 1, 2) * size;
        var cameraDistance = (gameObject->Position.ToVector3D() - cameraPosition).Length;
        var targetDistance = (gameObject->Position.ToVector3D() - lookAtPosition).Length;
        return cameraDistance < radius || targetDistance < radius;
    }

    public bool ShouldDisableCameraVerticalFly()
    {
        if (firstPersonManager.IsFirstPerson)
        {
            return configuration.DisableCameraDirectionFlying;
        }
        else
        {
            return configuration.DisableCameraDirectionFlyingThirdPerson;
        }
    }
}