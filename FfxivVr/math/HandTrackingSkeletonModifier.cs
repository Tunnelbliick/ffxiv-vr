using FFXIVClientStructs.Havok.Animation.Rig;
using Silk.NET.Maths;
using Silk.NET.OpenXR;
using System.Collections.Generic;

namespace FfxivVR;

public unsafe class HandTrackingSkeletonModifier(
    SkeletonModifier skeletonModifier
)
{
    class HandJoint(HandJointEXT joint, string leftBone, string rightBone)
    {
        public HandJointEXT Joint { get; } = joint;
        public string LeftBone { get; } = leftBone;
        public string RightBone { get; } = rightBone;
    }
    // https://docs.unity3d.com/Packages/com.unity.xr.hands@1.1/manual/hand-data/xr-hand-data-model.html
    private List<HandJoint> HandJoints = new List<HandJoint>() {
        new HandJoint(HandJointEXT.LittleProximalExt,  HumanBones.PinkyFingerLeftA, HumanBones.PinkyFingerRightA),
        new HandJoint(HandJointEXT.RingProximalExt,  HumanBones.RingFingerLeftA, HumanBones.RingFingerRightA),
        new HandJoint(HandJointEXT.MiddleProximalExt,  HumanBones.MiddleFingerLeftA, HumanBones.MiddleFingerRightA),
        new HandJoint(HandJointEXT.IndexProximalExt,  HumanBones.IndexFingerLeftA, HumanBones.IndexFingerRightA),
        new HandJoint(HandJointEXT.ThumbProximalExt,  HumanBones.ThumbLeftA, HumanBones.ThumbRightA),

        new HandJoint(HandJointEXT.LittleIntermediateExt,  HumanBones.PinkyFingerLeftB, HumanBones.PinkyFingerRightB),
        new HandJoint(HandJointEXT.RingIntermediateExt,  HumanBones.RingFingerLeftB, HumanBones.RingFingerRightB),
        new HandJoint(HandJointEXT.MiddleIntermediateExt,  HumanBones.MiddleFingerLeftB, HumanBones.MiddleFingerRightB),
        new HandJoint(HandJointEXT.IndexIntermediateExt,  HumanBones.IndexFingerLeftB, HumanBones.IndexFingerRightB),
        new HandJoint(HandJointEXT.ThumbDistalExt,  HumanBones.ThumbLeftB, HumanBones.ThumbRightB),
    };
    public void Apply(hkaPose* pose, SkeletonStructure structure, HandSpace space, HandPose handPose, RuntimeAdjustments runtimeAdjustments)
    {
        ApplyArm(pose, structure, space, true, handPose.LeftHand, runtimeAdjustments);
        ApplyArm(pose, structure, space, false, handPose.RightHand, runtimeAdjustments);
    }

    private void ApplyArm(hkaPose* pose, SkeletonStructure structure, HandSpace space, bool left, HandJointLocationEXT[]? hand, RuntimeAdjustments runtimeAdjustments)
    {
        if (hand == null)
        {
            return;
        }
        skeletonModifier.ResetPoseTree(pose, structure, left ? HumanBones.ArmLeft : HumanBones.ArmRight, b => !b.Contains(HumanBones.WeaponBoneSubstring));
        var wrist = hand[(int)HandJointEXT.WristExt].Pose.Position.ToVector3D();
        var palm = hand[(int)HandJointEXT.PalmExt].Pose.Orientation.ToQuaternion();
        skeletonModifier.UpdateArm(pose, structure, left, space.ToModel(wrist), palm, space.Rotation);
        foreach (var joint in HandJoints)
        {
            UpdateHandBone(hand, joint.Joint, left ? joint.LeftBone : joint.RightBone, pose, structure, runtimeAdjustments, space.Rotation);
        }
    }

    private void UpdateHandBone(HandJointLocationEXT[] hand, HandJointEXT joint, string type, hkaPose* pose, SkeletonStructure skeletonStructure, RuntimeAdjustments runtimeAdjustments, Quaternion<float> skeletonRotation)
    {
        var jointRotation = hand[(int)joint].Pose.Orientation.ToQuaternion();

        var adjustments = Quaternion<float>.Identity;
        if (type == HumanBones.ThumbLeftA || type == HumanBones.ThumbLeftB)
        {
            adjustments = runtimeAdjustments.ThumbRotation;
        }
        else if (type == HumanBones.ThumbRightA || type == HumanBones.ThumbRightB)
        {
            adjustments = runtimeAdjustments.ThumbRotation.Inverse();
        }

        if (skeletonStructure.GetBone(type) is not Bone bone)
        {
            return;
        }
        var globalRotation = bone.GetModelTransforms(pose)->Rotation.ToQuaternion();
        var localTransforms = bone.GetLocalTransforms(pose);

        localTransforms->Rotation = (localTransforms->Rotation.ToQuaternion()
            * Quaternion<float>.Inverse(globalRotation)
            * skeletonRotation
            * jointRotation
            * MathFactory.YRotation(float.DegreesToRadians(180))
            * adjustments
            * MathFactory.YRotation(float.DegreesToRadians(-90))
            ).ToQuaternion();
    }
}