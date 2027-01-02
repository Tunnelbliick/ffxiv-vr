using Dalamud.Game.Gui.NamePlate;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using Silk.NET.Maths;
using Silk.NET.OpenXR;
using System.Collections.Generic;
using System.Diagnostics;

namespace FfxivVR;

public unsafe class GameModifier(
    GameState gameState,
    NameplateModifier nameplateModifier,
    SkeletonModifier skeletonModifier,
    BodySkeletonModifier bodySkeletonModifier,
    HandTrackingSkeletonModifier handTrackingSkeletonModifier,
    ControllerTrackingSkeletonModifier controllerTrackingSkeletonModifier,
    Configuration configuration,
    FirstPersonManager firstPersonManager,
    SyncSkeletonModifier syncSkeletonModifier,
    BodySolver bodySolver
)
{
    private readonly TrackedHold<HandJointLocationEXT[]> leftHand = new();
    private readonly TrackedHold<HandJointLocationEXT[]> rightHand = new();
    private readonly TrackedHold<TrackedPalm> leftPalm = new();
    private readonly TrackedHold<TrackedPalm> rightPalm = new();
    private readonly PoseKeeper poseKeeper = new();
    private readonly HeadAnchor headAnchor = new();
    private readonly LatePlacement latePlacement = new();

    private const double SampleLifetime = 0.25;
    private CharacterBase* sampledCharacter;
    private Vector3D<float> sampledHead;
    private double sampledAt = double.NegativeInfinity;

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private record TrackedPalm(Posef Pose);

    public void SampleAnimatedPose()
    {
        sampledCharacter = null;
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null || characterBase->Skeleton == null)
        {
            return;
        }
        var pose = SkeletonModifier.GetPose(characterBase->Skeleton);
        if (pose == null || skeletonModifier.GetSkeletonStructure(characterBase->Skeleton) is not { } structure)
        {
            return;
        }
        latePlacement.Sample((nint)characterBase, characterBase->Position.ToVector3D());
        poseKeeper.RestoreUnanimated(pose, structure);
        if (skeletonModifier.GetHeadPosition(characterBase->Skeleton) is { } head)
        {
            sampledCharacter = characterBase;
            sampledHead = head;
            sampledAt = Now;
        }
    }

    public void MeasureLatePlacement()
    {
        var characterBase = gameState.GetCharacterBase();
        latePlacement.Measure((nint)characterBase, characterBase == null ? Vector3D<float>.Zero : characterBase->Position.ToVector3D());
    }

    private Vector3D<float> DrawnPosition(CharacterBase* characterBase)
    {
        var position = characterBase->Position.ToVector3D();
        return IsCarried() ? position + latePlacement.Shift : position;
    }

    internal bool IsCarried()
    {
        return CarriedState.IsDrawnAway(gameState.getCharacterOrGpose());
    }

    private bool IsAttached()
    {
        return CarriedState.IsAttached(gameState.getCharacterOrGpose());
    }

    public TrackingInput HoldTracking(VRInputData input, double now)
    {
        var (handLeft, handLeftWeight) = leftHand.Update(input.HandPose.LeftHand, now);
        var (handRight, handRightWeight) = rightHand.Update(input.HandPose.RightHand, now);
        var (palmLeft, palmLeftWeight) = leftPalm.Update(input.PalmPose.LeftPalm is Posef l ? new TrackedPalm(l) : null, now);
        var (palmRight, palmRightWeight) = rightPalm.Update(input.PalmPose.RightPalm is Posef r ? new TrackedPalm(r) : null, now);
        var hands = new HandPose(handLeft, handRight, input.HandPose.IsFromController);
        var palms = new PalmPose(palmLeft?.Pose, palmRight?.Pose);
        if (configuration.BodyTracking && input.BodyJoints != null)
        {
            return new TrackingInput(TrackingSource.Body, input.HandPose, palms, input.BodyJoints, 1, 1);
        }
        if (configuration.HandTracking && hands.HasData())
        {
            return new TrackingInput(TrackingSource.Hands, hands, palms, null, handLeftWeight, handRightWeight);
        }
        if (configuration.ControllerTracking && palms.HasData())
        {
            return new TrackingInput(TrackingSource.Controllers, hands, palms, null, palmLeftWeight, palmRightWeight);
        }
        return new TrackingInput(TrackingSource.None, hands, palms, null, 0, 0);
    }

    public void HideHeadMesh()
    {
        if (gameState.IsInCutscene())
        {
            return;
        }
        if (!firstPersonManager.IsFirstPerson)
        {
            return;
        }
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return;
        }
        var skeleton = characterBase->Skeleton;
        skeletonModifier.HideHead(skeleton, Conditions.Instance()->Mounted);
    }

    private const int HeadAttachBoneIndex = 1;

    internal bool IsHiddenHeadAttachBone(GameObject* gameObject, int attachBoneIndex)
    {
        if (attachBoneIndex != HeadAttachBoneIndex || !firstPersonManager.IsFirstPerson || gameState.IsInCutscene())
        {
            return false;
        }
        var characterBase = gameState.GetCharacterBase();
        return characterBase != null && (CharacterBase*)gameObject->DrawObject == characterBase;
    }


    // Test with Alte Roite mount
    // Stand on a slope with a mount
    public Matrix4X4<float>? GetCharacterPositionTransform()
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return null;
        }
        var character = gameState.getCharacterOrGpose();
        if (character == null)
        {
            return null;
        }
        Matrix4X4<float> headTransforms;
        if (IsRiding(character))
        {
            var mountPosition = character->Mount.MountObject->DrawObject->Position.ToVector3D();
            var mountTransform = skeletonModifier.GetMountTransform(character->Mount.MountObject) ?? Matrix4X4.CreateFromQuaternion(characterBase->DrawObject.Rotation.ToQuaternion());
            var worldTransform = MathFactory.CreateScaleRotationTranslationMatrix(characterBase->Scale.ToVector3D(), Quaternion<float>.Identity, mountPosition);
            headTransforms = mountTransform * worldTransform;
        }
        else
        {
            headTransforms = MathFactory.CreateScaleRotationTranslationMatrix(characterBase->Scale.ToVector3D(), characterBase->DrawObject.Rotation.ToQuaternion(), DrawnPosition(characterBase));
        }
        var actorModel = gameState.GetCharacterBaseExtended();
        var actorScale = Matrix4X4.CreateScale(actorModel->Height);
        return actorScale * headTransforms;
    }

    private static bool IsRiding(Character* character)
    {
        var isDismounting = (character->Mount.Flags & 1) != 0;
        return character->Mount.MountObject != null && character->Mount.MountObject->DrawObject != null && !isDismounting;
    }

    internal Vector3D<float> DragOffset { get; set; }

    internal bool CanDrag()
    {
        return !Conditions.Instance()->Mounted && !Conditions.Instance()->RidingPillion && !IsAttached();
    }

    private Vector3D<float> ActiveDrag()
    {
        return CanDrag() && !gameState.IsGPosing() && !gameState.IsInCutscene() ? DragOffset : Vector3D<float>.Zero;
    }

    internal static float ViewToModelScale(ViewScale viewScale, float worldScale)
    {
        return viewScale.WorldSize / (worldScale * viewScale.CharacterSize);
    }

    internal Vector3D<float> ShownOffset(BodyTrackingFrame tracking, VRCameraMode cameraMode, ViewScale viewScale)
    {
        if (!configuration.BodyFollowsHeadset || tracking.Input.Source == TrackingSource.Body)
        {
            return Vector3D<float>.Zero;
        }
        var offset = ActiveDrag();
        if (firstPersonManager.IsFirstPerson && cameraMode is HeadsetFirstPersonCamera && IsOnFoot())
        {
            offset += Vector3D.Transform(tracking.BodyOrigin * ViewToModelScale(viewScale, configuration.WorldScale), MathFactory.YRotation(tracking.Yaw));
        }
        return Playspace.Limit(offset, Playspace.MaxShownOffset);
    }

    internal Vector3D<float>? GetHeadAnchor()
    {
        var characterBase = gameState.GetCharacterBase();
        var character = gameState.getCharacterOrGpose();
        if (characterBase == null || character == null || GetCharacterPositionTransform() is not { } transform || GetHeadOffset() is not { } head)
        {
            return null;
        }
        var size = gameState.GetCharacterBaseExtended()->Height * characterBase->Scale.Y;
        if (!(size > 0))
        {
            return null;
        }
        var riding = IsRiding(character);
        var frame = AnchorFrame.World;
        var reference = DrawnPosition(characterBase);
        var turn = Quaternion<float>.Identity;
        if (riding)
        {
            frame = AnchorFrame.Mount;
            var mount = character->Mount.MountObject->DrawObject;
            reference = mount->Position.ToVector3D();
            turn = MathFactory.YRotation(BodyYaw.FacingYaw(Vector3D.Transform(Vector3D<float>.UnitZ, mount->Rotation.ToQuaternion())));
        }
        else if (IsAttached())
        {
            frame = AnchorFrame.Body;
            turn = characterBase->DrawObject.Rotation.ToQuaternion();
        }
        var offset = Vector3D.Transform(Vector3D.Transform(head, transform) - reference, turn.Inverse()) / size;
        return reference + Vector3D.Transform(headAnchor.Update(offset, frame, Now), turn) * size + ActiveDrag() * size;
    }

    internal float GetCharacterSize()
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null || gameState.IsOccupiedInCutSceneEvent() || characterBase->GetModelType() != CharacterBase.ModelType.Human)
        {
            return 1;
        }
        return gameState.GetCharacterBaseExtended()->Height * characterBase->Scale.Y;
    }

    internal Vector3D<float> GetFixedHeadPosition()
    {
        var position = gameState.GetFixedHeadPosition();
        var character = gameState.getCharacterOrGpose();
        var characterBase = gameState.GetCharacterBase();
        if (character == null || characterBase == null || characterBase->GetModelType() != CharacterBase.ModelType.Human)
        {
            return position;
        }
        if (character->Mount.MountObject == null)
        {
            position.Y += character->GameObject.DrawOffset.Y;
        }
        if (skeletonModifier.GetSkeletonStructure(characterBase->Skeleton) is not { } structure || structure.GetBone(HumanBones.Face) is not Bone face)
        {
            return position;
        }
        var restHeadHeight = structure.GetReferenceModelPosition(face).Y * gameState.GetCharacterBaseExtended()->Height;
        var cameraOffset = character->GameObject.CameraOffset.Y;
        position.Y += HeadHeight.ScaleCameraOffset(cameraOffset, restHeadHeight, characterBase->Scale.Y) - cameraOffset;
        return position;
    }

    internal Vector3D<float>? GetHeadOffset()
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return null;
        }
        if (characterBase == sampledCharacter && Now - sampledAt < SampleLifetime)
        {
            return sampledHead;
        }
        return skeletonModifier.GetHeadPosition(characterBase->Skeleton);
    }

    internal void UpdateMotionControls(BodyTrackingFrame tracking, VRCameraMode cameraMode, GameCamera gameCamera, ViewScale viewScale)
    {
        if (!TryGetTrackedSkeleton(tracking.Yaw, out var skeleton, out var pose, out var structure, out var skeletonRotation, out var head))
        {
            return;
        }
        var input = tracking.Input;
        var firstPerson = firstPersonManager.IsFirstPerson;
        var space = firstPerson && ViewSpace(tracking, cameraMode, gameCamera, viewScale, skeletonRotation) is { } view ? view : BodySpace(tracking, skeletonRotation, head);
        var solveBody = configuration.BodyFollowsHeadset && input.Source != TrackingSource.Body && !gameState.IsGPosing() && !gameState.IsInCutscene()
            && (!firstPerson || cameraMode is HeadsetFirstPersonCamera);
        poseKeeper.Keep(pose, structure!, [.. bodySolver.GetTouchedBones(structure!), .. bodySolver.GetCrouchBones(structure!)]);
        if (solveBody)
        {
            var skeletonWorldRotation = skeleton->Transform.Rotation.ToQuaternion();
            var headRotation = SyncSkeletonModifier.ComputeHeadRotation(skeletonWorldRotation, tracking.Yaw, tracking.HmdOrientation);
            var shift = Vector3D.Transform(ShownOffset(tracking, cameraMode, viewScale), skeletonWorldRotation.Inverse());
            bodySolver.ShiftBody(pose, structure!, shift);
            if (firstPerson)
            {
                var target = space.ToModel(tracking.EyeCenter) - Vector3D.Transform(BodyIK.EyeOffset, skeletonRotation * tracking.HmdOrientation);
                if (IsOnFoot())
                {
                    bodySolver.Crouch(pose, structure!, headRotation, target);
                }
                if (bodySolver.RestFacePosition(pose, structure!, headRotation) is { } face)
                {
                    SolveBody(pose, structure!, BodyIK.ClampLean(target - face, seated: false), headRotation, input, space);
                }
            }
            else
            {
                space = space with { Origin = space.Origin + shift };
                SolveSharedBody(tracking, pose, structure!, skeletonRotation, headRotation, space, configuration.SeatedPlay);
                syncSkeletonModifier.ApplyHead(pose, structure!, headRotation, true, 1);
            }
        }
        ApplyTracking(input, tracking.RuntimeAdjustments, pose, structure!, space);
        poseKeeper.MarkWritten();
    }

    private HandSpace? ViewSpace(BodyTrackingFrame tracking, VRCameraMode cameraMode, GameCamera gameCamera, ViewScale viewScale, Quaternion<float> skeletonRotation)
    {
        if (GetCharacterPositionTransform() is not { } transform || !Matrix4X4.Invert(transform, out var toModel))
        {
            return null;
        }
        return new HandSpace(
            Origin: Vector3D.Transform(cameraMode.GetCameraPosition(gameCamera), toModel),
            Reference: cameraMode.UseHeadMovement ? Vector3D<float>.Zero : tracking.EyeCenter,
            Scale: ViewToModelScale(viewScale, configuration.WorldScale),
            Rotation: skeletonRotation);
    }

    private static HandSpace BodySpace(BodyTrackingFrame tracking, Quaternion<float> skeletonRotation, Vector3D<float> head)
    {
        return new HandSpace(head, tracking.BodyOrigin - BodyIK.EyeOffset, 1, skeletonRotation);
    }

    private bool IsOnFoot()
    {
        var conditions = Conditions.Instance();
        return !conditions->Mounted && !conditions->RidingPillion && !conditions->InThatPosition && !conditions->Swimming && !conditions->Diving && !IsAttached();
    }

    private float SolveSharedBody(BodyTrackingFrame tracking, hkaPose* pose, SkeletonStructure structure, Quaternion<float> skeletonRotation, Quaternion<float> headRotation, HandSpace space, bool seated)
    {
        var displacement = Vector3D.Transform(BodyIK.HeadDisplacement(tracking.EyeCenter, tracking.HmdOrientation) - tracking.BodyOrigin, skeletonRotation);
        var crouch = 0f;
        if (!seated && IsOnFoot() && bodySolver.RestFacePosition(pose, structure, headRotation) is { } standing)
        {
            var target = standing + displacement;
            crouch = bodySolver.Crouch(pose, structure, headRotation, target);
            displacement = target - (bodySolver.RestFacePosition(pose, structure, headRotation) ?? standing);
        }
        SolveBody(pose, structure, BodyIK.ClampLean(displacement, seated), headRotation, tracking.Input, space);
        return crouch;
    }

    private void SolveBody(hkaPose* pose, SkeletonStructure structure, Vector3D<float> displacement, Quaternion<float> headRotation, TrackingInput input, HandSpace space)
    {
        var (leftWrist, rightWrist) = GetWrists(input);
        Vector3D<float>? ToModel(Posef? wrist) => wrist is Posef w ? space.ToModel(w.Position.ToVector3D()) : null;
        bodySolver.Solve(pose, structure, displacement, headRotation, ToModel(leftWrist), ToModel(rightWrist), input.LeftWeight, input.RightWeight);
    }

    internal float? ThirdPersonTrackingYaw(float bodyYaw)
    {
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null || characterBase->Skeleton == null)
        {
            return null;
        }
        return BodyYaw.ThirdPersonTrackingYaw(characterBase->Skeleton->Transform.Rotation.ToQuaternion(), bodyYaw);
    }

    internal SyncedPose? CaptureSyncPose(BodyTrackingFrame tracking, bool lean, bool seated)
    {
        if (!TryGetTrackedSkeleton(tracking.Yaw, out var skeleton, out var pose, out var structure, out var skeletonRotation, out var head))
        {
            return null;
        }
        var input = tracking.Input;
        var regions = input.Source switch
        {
            TrackingSource.Body => SyncRegions.UpperBody,
            TrackingSource.Hands or TrackingSource.Controllers => SyncRegions.Arms,
            _ => SyncRegions.None,
        };
        var headRotation = SyncSkeletonModifier.ComputeHeadRotation(skeleton->Transform.Rotation.ToQuaternion(), tracking.Yaw, tracking.HmdOrientation);
        var space = BodySpace(tracking, skeletonRotation, head);
        var crouch = 0f;
        Bone[] bones = [.. bodySolver.GetTouchedBones(structure!), .. bodySolver.GetCrouchBones(structure!)];
        var saved = BodySolver.SaveLocalTransforms(pose, bones);
        if (lean && input.Source != TrackingSource.Body)
        {
            regions |= SyncRegions.Spine;
            crouch = SolveSharedBody(tracking, pose, structure!, skeletonRotation, headRotation, space, seated);
        }
        ApplyTracking(input, tracking.RuntimeAdjustments, pose, structure!, space);
        var synced = syncSkeletonModifier.Capture(skeleton, regions, headRotation);
        if (synced != null)
        {
            synced.Crouch = crouch;
        }
        BodySolver.RestoreLocalTransforms(pose, bones, saved);
        return synced;
    }

    private bool TryGetTrackedSkeleton(float cameraYRotation, out Skeleton* skeleton, out hkaPose* pose, out SkeletonStructure? structure, out Quaternion<float> skeletonRotation, out Vector3D<float> head)
    {
        skeleton = null;
        pose = null;
        structure = null;
        skeletonRotation = Quaternion<float>.Identity;
        head = default;
        var characterBase = gameState.GetCharacterBase();
        if (characterBase == null)
        {
            return false;
        }
        skeleton = characterBase->Skeleton;
        if (skeleton == null)
        {
            return false;
        }
        pose = SkeletonModifier.GetPose(skeleton);
        if (pose == null)
        {
            return false;
        }
        structure = skeletonModifier.GetSkeletonStructure(skeleton);
        if (structure == null)
        {
            return false;
        }
        skeletonRotation = SyncSkeletonModifier.ToModelRotation(skeleton->Transform.Rotation.ToQuaternion(), cameraYRotation);
        if (GetHeadOffset() is not { } headPosition)
        {
            return false;
        }
        head = headPosition;
        return true;
    }

    private void ApplyTracking(TrackingInput input, RuntimeAdjustments runtimeAdjustments, hkaPose* pose, SkeletonStructure structure, HandSpace space)
    {
        if (input.Source == TrackingSource.None)
        {
            return;
        }
        if (input.Source == TrackingSource.Body)
        {
            bodySkeletonModifier.Apply(pose, structure, space.Rotation, input.BodyJoints!, input.HandPose);
            return;
        }
        var leftBones = BodySolver.GetArmBones(structure, true);
        var rightBones = BodySolver.GetArmBones(structure, false);
        var leftAnimated = BodySolver.SaveLocalTransforms(pose, leftBones);
        var rightAnimated = BodySolver.SaveLocalTransforms(pose, rightBones);
        if (input.Source == TrackingSource.Hands)
        {
            handTrackingSkeletonModifier.Apply(pose, structure, space, input.HandPose, runtimeAdjustments);
        }
        else
        {
            controllerTrackingSkeletonModifier.Apply(pose, structure, space, input.PalmPose);
        }
        if (input.LeftWeight < 1)
        {
            BodySolver.BlendLocalTransforms(pose, leftBones, leftAnimated, input.LeftWeight);
        }
        if (input.RightWeight < 1)
        {
            BodySolver.BlendLocalTransforms(pose, rightBones, rightAnimated, input.RightWeight);
        }
    }

    private static (Posef? left, Posef? right) GetWrists(TrackingInput input)
    {
        switch (input.Source)
        {
            case TrackingSource.Hands:
                return (
                    input.HandPose.LeftHand is { } left ? left[(int)HandJointEXT.WristExt].Pose : null,
                    input.HandPose.RightHand is { } right ? right[(int)HandJointEXT.WristExt].Pose : null);
            case TrackingSource.Controllers:
                return ControllerTrackingSkeletonModifier.GetWrists(input.PalmPose);
            default:
                return (null, null);
        }
    }

    internal void ResetCameraDirection()
    {
        var camera = gameState.GetActiveCamera();
        var character = gameState.getCharacterOrGpose();
        if (camera == null || character == null)
        {
            return;
        }
        camera->DirH = BodyYaw.CameraDirectionBehind(character->Rotation);
        camera->DirV = 0;
    }

    internal void ResetVerticalCameraRotation(float rotation)
    {
        var camera = gameState.GetActiveCamera();
        if (camera != null)
        {
            camera->DirV = rotation;
        }
    }

    internal void OnNamePlateUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        nameplateModifier.UpdateVRNameplates(context, handlers);
    }

}