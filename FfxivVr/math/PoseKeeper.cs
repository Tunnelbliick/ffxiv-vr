using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace FfxivVR;

public unsafe class PoseKeeper
{
    private hkaPose* keptPose;
    private SkeletonStructure? keptStructure;
    private Bone[] bones = [];
    private hkQsTransformf[] original = [];
    private hkQsTransformf[] written = [];

    public void RestoreUnanimated(hkaPose* pose, SkeletonStructure structure)
    {
        if (pose == keptPose && structure == keptStructure)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                var local = bones[i].GetLocalTransforms(pose);
                if (IsSame(*local, written[i]))
                {
                    *local = original[i];
                }
            }
        }
        Forget();
    }

    public void Keep(hkaPose* pose, SkeletonStructure structure, Bone[] changedBones)
    {
        keptPose = pose;
        keptStructure = structure;
        bones = changedBones;
        original = BodySolver.SaveLocalTransforms(pose, changedBones);
        written = original;
    }

    public void MarkWritten()
    {
        if (keptPose != null)
        {
            written = BodySolver.SaveLocalTransforms(keptPose, bones);
        }
    }

    private void Forget()
    {
        keptPose = null;
        keptStructure = null;
        bones = [];
    }

    private static bool IsSame(hkQsTransformf a, hkQsTransformf b)
    {
        return a.Rotation.ToQuaternion() == b.Rotation.ToQuaternion() && a.Translation.ToVector3D() == b.Translation.ToVector3D();
    }
}