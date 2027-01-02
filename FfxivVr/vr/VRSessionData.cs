using Silk.NET.OpenXR;
using System;

namespace FfxivVR;

public class VRSessionData(
    View[] views,
    VRInputData vrInputData,
    VRCameraMode cameraMode,
    ViewScale viewScale
)
{
    public View[] Views = views;
    public VRCameraMode CameraMode = cameraMode;
    public ViewScale ViewScale { get; } = viewScale;
    private GameCamera? GameCamera = null;
    public VRInputData VRInputData { get; } = vrInputData;
    public NameplateAnchor[] NameplateAnchors = [];

    internal void ResetGameCamera()
    {
        GameCamera = null;
    }

    // Create it once per eye so we have consistent data
    public GameCamera? GetGameCamera(Func<GameCamera?> factory)
    {
        if (GameCamera is GameCamera g)
        {
            return g;
        }
        GameCamera = factory();
        return GameCamera;
    }

    public GameCamera? PeekGameCamera(Func<GameCamera?> factory)
    {
        return GameCamera ?? factory();
    }
}