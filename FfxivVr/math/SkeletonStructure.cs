using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using Silk.NET.Maths;
using System;
using System.Collections.Generic;

namespace FfxivVR;

public unsafe class SkeletonStructure
{
    // https://docs.google.com/spreadsheets/d/1kIKvVsW3fOnVeTi9iZlBDqJo6GWVn6K6BCUIRldEjhw/edit?gid=489002051#gid=489002051
    private List<Bone> bonesByInternalIndex;
    private Dictionary<string, Bone> bonesByType;
    public SkeletonStructure(hkaSkeleton* skeleton)
    {
        if (skeleton == null)
        {
            throw new ArgumentNullException("skeleton was null");
        }
        bonesByInternalIndex = new List<Bone>();
        bonesByType = new Dictionary<string, Bone>();
        for (int boneIndex = 0; boneIndex < skeleton->Bones.Length; boneIndex++)
        {
            var name = skeleton->Bones[boneIndex].Name.String ?? "unknown";
            var parent = boneIndex == 0 ? -1 : skeleton->ParentIndices[boneIndex];
            if (parent >= bonesByInternalIndex.Count)
            {
                parent = -1;
            }
            var bone = new Bone(
                index: boneIndex,
                referencePose: skeleton->ReferencePose[boneIndex],
                name: name!,
                parent: parent
            );
            if (parent >= 0)
            {
                bonesByInternalIndex[parent].Children.Add(boneIndex);
            }
            bonesByInternalIndex.Add(bone);
            bonesByType[name] = bone;
        }
    }

    internal Bone? GetBone(string boneName)
    {
        return bonesByType.GetValueOrDefault(boneName);
    }

    internal Bone? GetParent(Bone bone)
    {
        return bone.Parent >= 0 ? bonesByInternalIndex[bone.Parent] : null;
    }

    internal bool IsAncestor(Bone ancestor, Bone bone)
    {
        for (var parent = bone.Parent; parent >= 0; parent = bonesByInternalIndex[parent].Parent)
        {
            if (parent == ancestor.Index)
            {
                return true;
            }
        }
        return false;
    }

    private Dictionary<int, Quaternion<float>> referenceModelRotations = new();
    public Quaternion<float> GetReferenceModelRotation(Bone bone)
    {
        if (referenceModelRotations.TryGetValue(bone.Index, out var cached))
        {
            return cached;
        }
        var rotation = bone.ReferencePose.Rotation.ToQuaternion();
        if (bone.Parent >= 0)
        {
            rotation = GetReferenceModelRotation(bonesByInternalIndex[bone.Parent]) * rotation;
        }
        referenceModelRotations[bone.Index] = rotation;
        return rotation;
    }

    public Vector3D<float> GetReferenceModelPosition(Bone bone)
    {
        var position = bone.ReferencePose.Translation.ToVector3D();
        if (bone.Parent < 0)
        {
            return position;
        }
        var parent = bonesByInternalIndex[bone.Parent];
        return GetReferenceModelPosition(parent) + Vector3D.Transform(position, GetReferenceModelRotation(parent));
    }

    public List<Bone> GetChildren(Bone bone, Func<string, bool>? filter)
    {
        var children = bonesByInternalIndex[bone.Index].Children;
        var list = new List<Bone>(children.Count);
        foreach (var child in children)
        {
            if (filter?.Invoke(bonesByInternalIndex[child].Name) ?? true)
            {
                list.Add(bonesByInternalIndex[child]);
            }
        }
        return list;
    }

    public List<Bone> GetDescendants(Bone bone, Func<string, bool>? filter)
    {
        var bones = GetChildren(bone, filter);
        for (int i = 0; i < bones.Count; i++)
        {
            var children = bonesByInternalIndex[bones[i].Index].Children;
            bones.EnsureCapacity(bones.Count + children.Count);
            foreach (var child in children)
            {
                if (filter?.Invoke(bonesByInternalIndex[child].Name) ?? true)
                {
                    bones.Add(bonesByInternalIndex[child]);
                }
            }
        }
        return bones;
    }
}
public unsafe class Bone(int index, hkQsTransformf referencePose, string name, int parent)
{
    internal readonly int Index = index;
    internal readonly int Parent = parent;
    internal List<int> Children = new List<int>();
    internal readonly hkQsTransformf ReferencePose = referencePose;
    public readonly string Name = name;

    public hkQsTransformf* GetModelTransforms(hkaPose* pose)
    {
        return pose->AccessBoneModelSpace(Index, hkaPose.PropagateOrNot.DontPropagate);
    }
    public hkQsTransformf* GetLocalTransforms(hkaPose* pose)
    {
        return pose->AccessBoneLocalSpace(Index);
    }
}