using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using Silk.NET.Maths;
using System;
using System.Collections.Generic;

namespace FfxivVR;

public unsafe class SkeletonModifier(
    Logger logger,
    InverseKinematics ik
)
{

    // This returns the position relative to the model that is where the VR local origin is
    public Vector3D<float>? GetHeadPosition(Skeleton* skeleton)
    {
        var pose = GetPose(skeleton);
        if (pose == null)
        {
            return null;
        }
        var structure = GetSkeletonStructure(skeleton);
        if (structure == null)
        {
            return null;
        }
        if (structure.GetBone(HumanBones.Neck) is not Bone neckBone)
        {
            return null;
        }
        var transforms = neckBone.GetModelTransforms(pose);
        if (transforms == null)
        {
            return null;
        }
        if (structure.GetBone(HumanBones.Face) is not Bone face)
        {
            return null;
        }
        // Use the reference pose for the face and rotate using the neck
        var neckVector = Vector3D.Transform(face.ReferencePose.Translation.ToVector3D(), transforms->Rotation.ToQuaternion());
        return transforms->Translation.ToVector3D() + neckVector;
    }


    public static hkaPose* GetPose(Skeleton* skeleton)
    {
        var partial = skeleton->PartialSkeletons;
        if (partial == null)
        {
            return null;
        }
        return partial->GetHavokPose(0);
    }

    private Dictionary<string, SkeletonStructure> SkeletonStructures = new();
    public SkeletonStructure? GetSkeletonStructure(Skeleton* skeleton)
    {
        var havokSkeleton = GetHavokSkeleton(skeleton);
        if (havokSkeleton == null)
        {
            return null;
        }
        var key = skeleton->PartialSkeletons->SkeletonResourceHandle->FileName.ToString();
        if (!SkeletonStructures.ContainsKey(key))
        {
            // Test in Alexander - The Fist of the Son for the morph
            logger.Debug($"New skeleton {key} found with {havokSkeleton->Bones.Length} bones");
            SkeletonStructures[key] = new SkeletonStructure(havokSkeleton);
        }
        return SkeletonStructures[key];
    }

    public hkaSkeleton* GetHavokSkeleton(Skeleton* skeleton)
    {
        if (skeleton == null)
        {
            return null;
        }
        var partial = skeleton->PartialSkeletons;
        if (partial == null)
        {
            return null;
        }
        var handle = partial->SkeletonResourceHandle;
        if (handle == null)
        {
            return null;
        }
        return handle->HavokSkeleton;
    }

    internal void HideHead(Skeleton* skeleton, bool hideNeck)
    {
        var pose = GetPose(skeleton);
        if (pose == null)
        {
            return;
        }
        var structure = GetSkeletonStructure(skeleton);
        if (structure == null)
        {
            return;
        }
        if (structure.GetBone(HumanBones.SpineC) is not Bone spine)
        {
            return;
        }
        if (structure.GetBone(HumanBones.Neck) is not Bone neck)
        {
            return;
        }
        var spineTransform = spine.GetModelTransforms(pose);
        var children = structure.GetDescendants(neck, null);
        foreach (var child in children)
        {
            var childTransform = child.GetModelTransforms(pose);
            childTransform->Translation = spineTransform->Translation;
            childTransform->Translation.Z -= 0.05f;
            childTransform->Scale.X = 0.001f;
            childTransform->Scale.Y = 0.001f;
            childTransform->Scale.Z = 0.001f;
        }
        if (hideNeck)
        {
            var neckLocal = neck.GetLocalTransforms(pose);
            neckLocal->Scale.X = 0.001f;
            neckLocal->Scale.Y = 0.001f;
            neckLocal->Scale.Z = 0.001f;
        }
    }

    public void ResetPoseTree(hkaPose* pose, SkeletonStructure structure, string bone, Func<string, bool> filter)
    {
        if (structure.GetBone(bone) is not Bone realBone)
        {
            return;
        }
        ResetPose(realBone, pose);
        structure.GetDescendants(realBone, filter).ForEach(b =>
        {
            ResetPose(b, pose);
        });
    }
    private void ResetPose(Bone bone, hkaPose* pose)
    {
        var local = bone.GetLocalTransforms(pose);
        *local = bone.ReferencePose;
    }

    public void ResetRotationTree(hkaPose* pose, SkeletonStructure structure, string boneName, Func<string, bool> filter, float weight)
    {
        if (structure.GetBone(boneName) is not Bone root)
        {
            return;
        }
        ResetRotation(root, pose, weight);
        foreach (var bone in structure.GetDescendants(root, filter))
        {
            ResetRotation(bone, pose, weight);
        }
    }

    private void ResetRotation(Bone bone, hkaPose* pose, float weight)
    {
        var local = bone.GetLocalTransforms(pose);
        local->Rotation = Quaternion<float>.Slerp(local->Rotation.ToQuaternion(), bone.ReferencePose.Rotation.ToQuaternion(), weight).ToQuaternion();
    }

    public void SetModelRotation(Bone bone, hkaPose* pose, Quaternion<float> target, float weight)
    {
        var current = bone.GetModelTransforms(pose)->Rotation.ToQuaternion();
        var blended = Quaternion<float>.Slerp(current, target, weight);
        var local = bone.GetLocalTransforms(pose);
        local->Rotation = Quaternion<float>.Normalize(local->Rotation.ToQuaternion() * current.Inverse() * blended).ToQuaternion();
    }

    private const float WristTwistFraction = 0.5f;

    public void DistributeWristTwist(Bone hand, Bone wrist, hkaPose* pose)
    {
        var forearmAxis = Vector3D.Normalize(hand.ReferencePose.Translation.ToVector3D());
        var handRest = hand.ReferencePose.Rotation.ToQuaternion();
        var handLocal = hand.GetLocalTransforms(pose)->Rotation.ToQuaternion();
        var twist = (handLocal * handRest.Inverse()).GetTwist(forearmAxis);
        var partialTwist = Quaternion<float>.Slerp(Quaternion<float>.Identity, twist, WristTwistFraction);
        wrist.GetLocalTransforms(pose)->Rotation = (partialTwist * wrist.ReferencePose.Rotation.ToQuaternion()).ToQuaternion();
    }

    private Quaternion<float> y180 = MathFactory.YRotation(float.DegreesToRadians(180));

    private static readonly string[] LeftArm = [HumanBones.ArmLeft, HumanBones.ForearmLeft, HumanBones.HandLeft, HumanBones.WristLeft];
    private static readonly string[] RightArm = [HumanBones.ArmRight, HumanBones.ForearmRight, HumanBones.HandRight, HumanBones.WristRight];

    public void UpdateArm(hkaPose* pose, SkeletonStructure structure, bool left, Vector3D<float> target, Quaternion<float> handOrientation, Quaternion<float> skeletonRotation)
    {
        var names = left ? LeftArm : RightArm;
        if (structure.GetBone(names[0]) is not Bone arm
            || structure.GetBone(names[1]) is not Bone forearm
            || structure.GetBone(names[2]) is not Bone hand
            || structure.GetBone(names[3]) is not Bone wrist
            || structure.GetBone(HumanBones.SpineC) is not Bone spine)
        {
            return;
        }
        var spineTransforms = spine.GetModelTransforms(pose);
        var chest = Quaternion<float>.Normalize(spineTransforms->Rotation.ToQuaternion() * structure.GetReferenceModelRotation(spine).Inverse());
        var toChest = chest.Inverse();
        var armPosition = arm.GetModelTransforms(pose)->Translation.ToVector3D();
        var forearmPosition = forearm.GetModelTransforms(pose)->Translation.ToVector3D();
        var handPosition = hand.GetModelTransforms(pose)->Translation.ToVector3D();
        var armRotation = arm.GetModelTransforms(pose)->Rotation.ToQuaternion();
        var forearmRotation = forearm.GetModelTransforms(pose)->Rotation.ToQuaternion();
        var armLength = (forearmPosition - armPosition).Length + (handPosition - forearmPosition).Length;
        if (armLength <= 0)
        {
            return;
        }

        var side = Vector3D.Transform(armPosition - spineTransforms->Translation.ToVector3D(), toChest).X;
        var reach = Vector3D.Transform(target - armPosition, toChest) / armLength;
        var pole = Vector3D.Transform(ArmPose.ElbowPole(reach, MathF.Sign(side)), chest);
        var rotations = ik.Solve2Bone(armPosition, forearmPosition, handPosition, target, pole);
        SetModelRotation(arm, pose, rotations.Upper * armRotation, 1);
        SetModelRotation(forearm, pose, rotations.Lower * forearmRotation, 1);

        var flipHand = left ? -90 : 90;
        var handRotation = Quaternion<float>.Normalize(skeletonRotation
            * handOrientation
            * y180
            * MathFactory.YRotation(float.DegreesToRadians(-90))
            * MathFactory.XRotation(float.DegreesToRadians(flipHand)));
        SwivelElbow(pose, arm, forearm, hand, handRotation);
        SetModelRotation(hand, pose, handRotation, 1);
        DistributeWristTwist(hand, wrist, pose);
    }

    private void SwivelElbow(hkaPose* pose, Bone arm, Bone forearm, Bone hand, Quaternion<float> handRotation)
    {
        var armTransforms = arm.GetModelTransforms(pose);
        var armRotation = armTransforms->Rotation.ToQuaternion();
        var toHand = hand.GetModelTransforms(pose)->Translation.ToVector3D() - armTransforms->Translation.ToVector3D();
        if (toHand.Length < 1E-3f)
        {
            return;
        }
        var forearmRotation = forearm.GetModelTransforms(pose)->Rotation.ToQuaternion();
        var forearmAxis = Vector3D.Normalize(hand.ReferencePose.Translation.ToVector3D());
        var twist = forearmRotation.Inverse() * handRotation * hand.ReferencePose.Rotation.ToQuaternion().Inverse();
        var swivel = Quaternion<float>.CreateFromAxisAngle(Vector3D.Normalize(toHand), ArmPose.ElbowSwivel(twist, forearmAxis));
        SetModelRotation(arm, pose, swivel * armRotation, 1);
    }

    public Matrix4X4<float>? GetMountTransform(Character* mountObject)
    {
        if (mountObject == null)
        {
            return null;
        }
        var mountBase = (CharacterBase*)mountObject->DrawObject;
        if (mountBase == null)
        {
            return null;
        }
        var skeleton = mountBase->Skeleton;
        if (skeleton == null)
        {
            return null;
        }
        var structure = GetSkeletonStructure(skeleton);
        if (structure == null)
        {
            return null;
        }
        if (structure.GetBone(MountBones.RiderPosition) is not Bone riderPositionBone)
        {
            return null;
        }
        var partial = skeleton->PartialSkeletons;
        if (partial == null)
        {
            return null;
        }
        var pose = partial->GetHavokPose(0);
        if (pose == null)
        {
            return null;
        }
        var transforms = riderPositionBone.GetModelTransforms(pose);
        var boneRotation = transforms->Rotation.ToQuaternion();
        var mountRotation = skeleton->Transform.Rotation.ToQuaternion();

        var scaled = Vector3D.Transform(transforms->Translation.ToVector3D(), Matrix4X4.CreateScale(mountObject->DrawObject->Scale.ToVector3D()));
        return MathFactory.CreateScaleRotationTranslationMatrix(transforms->Scale.ToVector3D(), boneRotation, scaled) *
            Matrix4X4.CreateFromQuaternion(mountRotation);
    }
}