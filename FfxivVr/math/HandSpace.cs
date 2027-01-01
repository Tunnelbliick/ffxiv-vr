using Silk.NET.Maths;

namespace FfxivVR;

public readonly record struct HandSpace(Vector3D<float> Origin, Vector3D<float> Reference, float Scale, Quaternion<float> Rotation)
{
    public Vector3D<float> ToModel(Vector3D<float> position)
    {
        return Origin + Vector3D.Transform((position - Reference) * Scale, Rotation);
    }
}