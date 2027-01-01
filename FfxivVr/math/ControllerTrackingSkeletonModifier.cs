using FFXIVClientStructs.Havok.Animation.Rig;
using Silk.NET.Maths;
using Silk.NET.OpenXR;

namespace FfxivVR;

public unsafe class ControllerTrackingSkeletonModifier(
    SkeletonModifier skeletonModifier
)
{
    internal void Apply(hkaPose* pose, SkeletonStructure structure, HandSpace space, PalmPose palmPose)
    {
        var (leftWrist, rightWrist) = GetWrists(palmPose);
        ApplyArm(pose, structure, space, true, leftWrist);
        ApplyArm(pose, structure, space, false, rightWrist);
    }

    private void ApplyArm(hkaPose* pose, SkeletonStructure structure, HandSpace space, bool left, Posef? wrist)
    {
        if (wrist is not Posef w)
        {
            return;
        }
        skeletonModifier.ResetPoseTree(pose, structure, left ? HumanBones.ArmLeft : HumanBones.ArmRight, b => !b.Contains(HumanBones.WeaponBoneSubstring));
        skeletonModifier.UpdateArm(pose, structure, left, space.ToModel(w.Position.ToVector3D()), w.Orientation.ToQuaternion(), space.Rotation);
    }

    internal static (Posef? left, Posef? right) GetWrists(PalmPose palmPose)
    {
        Posef? left = palmPose.LeftPalm is Posef leftController ? ControllerToWrist(leftController, MathFactory.ZRotation(float.DegreesToRadians(90))) : null;
        Posef? right = palmPose.RightPalm is Posef rightController ? ControllerToWrist(rightController, MathFactory.ZRotation(float.DegreesToRadians(-90))) : null;
        return (left, right);
    }

    private static Posef ControllerToWrist(Posef leftController, Quaternion<float> rotation)
    {
        var wristRotation = leftController.Orientation.ToQuaternion() * rotation;
        var wristPosition = leftController.Position.ToVector3D() - Vector3D.Transform(new Vector3D<float>(0, 0, -0.08f), wristRotation);
        return new Posef(wristRotation.ToQuaternionf(), wristPosition.ToVector3f());
    }
}