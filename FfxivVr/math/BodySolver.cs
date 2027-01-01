using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using Silk.NET.Maths;
using System.Collections.Generic;

namespace FfxivVR;

public unsafe class BodySolver(
    SkeletonModifier skeletonModifier,
    InverseKinematics ik
)
{
    private static readonly string[] SpineBones = [HumanBones.SpineA, HumanBones.SpineB, HumanBones.SpineC];
    private readonly Dictionary<SkeletonStructure, Bone[]> touchedBones = new();

    public Bone[] GetTouchedBones(SkeletonStructure structure)
    {
        if (touchedBones.TryGetValue(structure, out var cached))
        {
            return cached;
        }
        var bones = new List<Bone>();
        string[] torso = [.. SpineBones, HumanBones.Neck, HumanBones.ShoulderLeft, HumanBones.ShoulderRight];
        foreach (var name in torso)
        {
            if (structure.GetBone(name) is Bone bone)
            {
                bones.Add(bone);
            }
        }
        bones.AddRange(GetArmBones(structure, true));
        bones.AddRange(GetArmBones(structure, false));
        var result = bones.ToArray();
        touchedBones[structure] = result;
        return result;
    }

    public static Bone[] GetArmBones(SkeletonStructure structure, bool left)
    {
        if (structure.GetBone(left ? HumanBones.ArmLeft : HumanBones.ArmRight) is not Bone arm)
        {
            return [];
        }
        return [arm, .. structure.GetDescendants(arm, b => !b.Contains(HumanBones.WeaponBoneSubstring))];
    }

    public static void BlendLocalTransforms(hkaPose* pose, Bone[] bones, hkQsTransformf[] from, float weight)
    {
        for (int i = 0; i < bones.Length; i++)
        {
            var local = bones[i].GetLocalTransforms(pose);
            var start = from[i];
            local->Rotation = Quaternion<float>.Slerp(start.Rotation.ToQuaternion(), local->Rotation.ToQuaternion(), weight).ToQuaternion();
            local->Translation.X = float.Lerp(start.Translation.X, local->Translation.X, weight);
            local->Translation.Y = float.Lerp(start.Translation.Y, local->Translation.Y, weight);
            local->Translation.Z = float.Lerp(start.Translation.Z, local->Translation.Z, weight);
        }
    }

    public static hkQsTransformf[] SaveLocalTransforms(hkaPose* pose, Bone[] bones)
    {
        var saved = new hkQsTransformf[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            saved[i] = *bones[i].GetLocalTransforms(pose);
        }
        return saved;
    }

    public static void RestoreLocalTransforms(hkaPose* pose, Bone[] bones, hkQsTransformf[] saved)
    {
        for (int i = 0; i < bones.Length; i++)
        {
            *bones[i].GetLocalTransforms(pose) = saved[i];
        }
    }

    public Vector3D<float>? RestFacePosition(hkaPose* pose, SkeletonStructure structure, Quaternion<float> head)
    {
        if (structure.GetBone(HumanBones.Neck) is not Bone neck || structure.GetBone(HumanBones.Face) is not Bone face)
        {
            return null;
        }
        return neck.GetModelTransforms(pose)->Translation.ToVector3D() + FaceOffset(structure, neck, face, head);
    }

    private static Vector3D<float> FaceOffset(SkeletonStructure structure, Bone neck, Bone face, Quaternion<float> head)
    {
        var neckRotation = SyncSkeletonModifier.NeckRotation(head) * structure.GetReferenceModelRotation(neck);
        return Vector3D.Transform(face.ReferencePose.Translation.ToVector3D(), neckRotation);
    }

    private const float MaxPelvisDropShare = 0.6f;
    private const float MinPelvisDrop = 0.005f;

    public Bone[] GetCrouchBones(SkeletonStructure structure)
    {
        string[] names = [HumanBones.Abdomen, HumanBones.LegLeftA, HumanBones.LegLeftC, HumanBones.LegLeftD, HumanBones.LegRightA, HumanBones.LegRightC, HumanBones.LegRightD, HumanBones.Face];
        var bones = new List<Bone>();
        foreach (var name in names)
        {
            if (structure.GetBone(name) is Bone bone)
            {
                bones.Add(bone);
            }
        }
        return bones.ToArray();
    }

    public void Crouch(hkaPose* pose, SkeletonStructure structure, Quaternion<float> head, Vector3D<float> target)
    {
        if (structure.GetBone(HumanBones.Abdomen) is not Bone abdomen
            || structure.GetBone(HumanBones.SpineA) is not Bone spine
            || structure.GetBone(HumanBones.SpineC) is not Bone chest
            || GetLeg(structure, HumanBones.LegLeftA, HumanBones.LegLeftC, HumanBones.LegLeftD) is not { } left
            || GetLeg(structure, HumanBones.LegRightA, HumanBones.LegRightC, HumanBones.LegRightD) is not { } right
            || structure.GetParent(abdomen) is not Bone parent
            || !structure.IsAncestor(abdomen, spine)
            || !structure.IsAncestor(abdomen, left.Thigh)
            || !structure.IsAncestor(abdomen, right.Thigh)
            || RestFacePosition(pose, structure, head) is not { } face)
        {
            return;
        }
        var upright = BodyIK.Uprightness(chest.GetModelTransforms(pose)->Rotation.ToQuaternion() * structure.GetReferenceModelRotation(chest).Inverse());
        var leftFoot = *left.Foot.GetModelTransforms(pose);
        var rightFoot = *right.Foot.GetModelTransforms(pose);
        var hip = left.Thigh.GetModelTransforms(pose)->Translation.ToVector3D();
        var maxDrop = (hip.Y - leftFoot.Translation.Y) * MaxPelvisDropShare;
        var drop = BodyIK.PelvisDrop(spine.GetModelTransforms(pose)->Translation.ToVector3D(), face, target, maxDrop) * upright;
        if (drop < MinPelvisDrop)
        {
            return;
        }
        var offset = Vector3D.Transform(new Vector3D<float>(0, -drop, 0), parent.GetModelTransforms(pose)->Rotation.ToQuaternion().Inverse());
        var local = abdomen.GetLocalTransforms(pose);
        local->Translation.X += offset.X;
        local->Translation.Y += offset.Y;
        local->Translation.Z += offset.Z;
        PlantFoot(pose, left, leftFoot);
        PlantFoot(pose, right, rightFoot);
    }

    private record Leg(Bone Thigh, Bone Calf, Bone Foot);

    private static Leg? GetLeg(SkeletonStructure structure, string thighName, string calfName, string footName)
    {
        if (structure.GetBone(thighName) is not Bone thigh
            || structure.GetBone(calfName) is not Bone calf
            || structure.GetBone(footName) is not Bone foot
            || !structure.IsAncestor(thigh, calf)
            || !structure.IsAncestor(calf, foot))
        {
            return null;
        }
        return new Leg(thigh, calf, foot);
    }

    private void PlantFoot(hkaPose* pose, Leg leg, hkQsTransformf planted)
    {
        var thigh = *leg.Thigh.GetModelTransforms(pose);
        var calf = *leg.Calf.GetModelTransforms(pose);
        var foot = *leg.Foot.GetModelTransforms(pose);
        var hipPosition = thigh.Translation.ToVector3D();
        var kneePosition = calf.Translation.ToVector3D();
        var footPosition = foot.Translation.ToVector3D();
        var toFoot = footPosition - hipPosition;
        if (toFoot.Length < 1E-3f)
        {
            return;
        }
        var direction = Vector3D.Normalize(toFoot);
        var kneeBend = kneePosition - hipPosition - direction * Vector3D.Dot(kneePosition - hipPosition, direction);
        var pole = kneeBend + Vector3D<float>.UnitZ * 0.05f;
        var rotations = ik.Solve2Bone(hipPosition, kneePosition, footPosition, planted.Translation.ToVector3D(), pole);
        skeletonModifier.SetModelRotation(leg.Thigh, pose, rotations.Upper * thigh.Rotation.ToQuaternion(), 1);
        skeletonModifier.SetModelRotation(leg.Calf, pose, rotations.Lower * calf.Rotation.ToQuaternion(), 1);
        skeletonModifier.SetModelRotation(leg.Foot, pose, planted.Rotation.ToQuaternion(), 1);
    }

    public void Solve(hkaPose* pose, SkeletonStructure structure, Vector3D<float> displacement, Quaternion<float> head, Vector3D<float>? leftWrist, Vector3D<float>? rightWrist, float leftWeight, float rightWeight)
    {
        if (structure.GetBone(HumanBones.Neck) is not Bone neck || structure.GetBone(HumanBones.Face) is not Bone face)
        {
            return;
        }
        var spine = new Bone[SpineBones.Length];
        var joints = new Vector3D<float>[SpineBones.Length];
        var rotations = new Quaternion<float>[SpineBones.Length];
        for (int i = 0; i < SpineBones.Length; i++)
        {
            if (structure.GetBone(SpineBones[i]) is not Bone bone)
            {
                return;
            }
            var transforms = bone.GetModelTransforms(pose);
            spine[i] = bone;
            joints[i] = transforms->Translation.ToVector3D();
            rotations[i] = transforms->Rotation.ToQuaternion();
        }
        var neckPosition = neck.GetModelTransforms(pose)->Translation.ToVector3D();
        var faceOffset = FaceOffset(structure, neck, face, head);
        var target = neckPosition + faceOffset + displacement;
        var chestRest = rotations[^1] * structure.GetReferenceModelRotation(spine[^1]).Inverse();
        var upright = BodyIK.Uprightness(chestRest);
        if (upright <= 0)
        {
            return;
        }

        var deltas = BodyIK.SolveSpine(joints, neckPosition, faceOffset, target, SyncSkeletonModifier.ClampHeadRotation(head), chestRest);
        for (int i = 0; i < spine.Length; i++)
        {
            skeletonModifier.SetModelRotation(spine[i], pose, deltas[i] * rotations[i], upright);
        }
        var chest = deltas[^1] * chestRest;
        skeletonModifier.SetModelRotation(neck, pose, SyncSkeletonModifier.NeckRotation(head, chest) * structure.GetReferenceModelRotation(neck), upright);

        AssistShoulder(pose, structure, HumanBones.ShoulderLeft, HumanBones.ArmLeft, HumanBones.ForearmLeft, HumanBones.HandLeft, leftWrist, leftWeight);
        AssistShoulder(pose, structure, HumanBones.ShoulderRight, HumanBones.ArmRight, HumanBones.ForearmRight, HumanBones.HandRight, rightWrist, rightWeight);
    }

    private void AssistShoulder(hkaPose* pose, SkeletonStructure structure, string shoulderName, string armName, string forearmName, string handName, Vector3D<float>? wrist, float weight)
    {
        if (wrist is not { } target)
        {
            return;
        }
        if (structure.GetBone(shoulderName) is not Bone shoulder
            || structure.GetBone(armName) is not Bone arm
            || structure.GetBone(forearmName) is not Bone forearm
            || structure.GetBone(handName) is not Bone hand)
        {
            return;
        }
        var shoulderTransforms = shoulder.GetModelTransforms(pose);
        var shoulderPosition = shoulderTransforms->Translation.ToVector3D();
        var shoulderRotation = shoulderTransforms->Rotation.ToQuaternion();
        var armPosition = arm.GetModelTransforms(pose)->Translation.ToVector3D();
        var forearmPosition = forearm.GetModelTransforms(pose)->Translation.ToVector3D();
        var handPosition = hand.GetModelTransforms(pose)->Translation.ToVector3D();
        var armLength = (forearmPosition - armPosition).Length + (handPosition - forearmPosition).Length;
        var assist = BodyIK.ShoulderAssist(shoulderPosition, armPosition, armLength, target);
        skeletonModifier.SetModelRotation(shoulder, pose, assist * shoulderRotation, weight);
    }
}