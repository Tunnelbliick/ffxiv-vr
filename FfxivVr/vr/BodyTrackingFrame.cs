using Silk.NET.Maths;
using Silk.NET.OpenXR;

namespace FfxivVR;

public enum TrackingSource
{
    None,
    Body,
    Hands,
    Controllers,
}

public record TrackingInput(
    TrackingSource Source,
    HandPose HandPose,
    PalmPose PalmPose,
    BodyJointLocationFB[]? BodyJoints,
    float LeftWeight,
    float RightWeight);

public record BodyTrackingFrame(
    TrackingInput Input,
    RuntimeAdjustments RuntimeAdjustments,
    float Yaw,
    Vector3D<float> EyeCenter,
    Quaternion<float> HmdOrientation,
    Vector3D<float> BodyOrigin);