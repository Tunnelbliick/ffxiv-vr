using Silk.NET.Maths;
using System;

namespace FfxivVR;

// Need to be careful here as the game camera values change slightly between the left and right frame rendering
public class GameCamera(Vector3D<float> position, Vector3D<float> lookAt, Vector3D<float>? headPosition, Vector3D<float> fixedHeadPosition, float? yRotation, Vector3D<float>? headAnchor = null)
{
    public readonly Vector3D<float> GameCameraForwardVector = lookAt - position;

    public Vector3D<float> Position { get; } = position;
    public Vector3D<float> LookAt { get; } = lookAt;
    public Vector3D<float>? HeadPosition { get; } = headPosition;
    public Vector3D<float> FixedHeadPosition { get; } = fixedHeadPosition;
    public Vector3D<float>? HeadAnchor { get; } = headAnchor;

    public float? YRotation = yRotation;

    public GameCamera Moved(Vector3D<float> offset)
    {
        return new GameCamera(Position + offset, LookAt + offset, HeadPosition, FixedHeadPosition, YRotation, HeadAnchor);
    }

    public virtual float GetYRotation()
    {
        return YRotation ?? -MathF.PI / 2 - MathF.Atan2(GameCameraForwardVector.Z, GameCameraForwardVector.X);
    }

}

// Gets the origin view position of the VR camera, VR view offsets are applied afterwards
public abstract class VRCameraMode
{

    public abstract Vector3D<float> GetCameraPosition(GameCamera gameCamera);

    // Most camera won't change the rotation so provide a default implementation
    public virtual float GetYRotation(GameCamera gameCamera)
    {
        return gameCamera.GetYRotation();
    }

    public virtual Matrix4X4<float> GetRotationMatrix(GameCamera gameCamera)
    {
        return Matrix4X4.CreateRotationY(GetYRotation(gameCamera));
    }
    public virtual bool ShouldLockCameraVerticalRotation { get; } = false;
    public virtual bool UseHeadMovement { get; } = true;
    public virtual Vector3D<float> ShakeOffsetAxes { get; } = Vector3D<float>.Zero;
}

class OrbitCamera() : VRCameraMode
{
    public override Vector3D<float> GetCameraPosition(GameCamera gameCamera) { return gameCamera.Position; }

    public override Matrix4X4<float> GetRotationMatrix(GameCamera gameCamera)
    {
        var cameraFacing = gameCamera.Position - gameCamera.LookAt;
        var angle = MathF.Asin(cameraFacing.Y / cameraFacing.Length);
        return Matrix4X4.CreateRotationX(-angle) * Matrix4X4.CreateRotationY(GetYRotation(gameCamera));
    }
}

class LevelOrbitCamera() : VRCameraMode
{
    public override Vector3D<float> GetCameraPosition(GameCamera gameCamera) { return gameCamera.Position; }

    public override Vector3D<float> ShakeOffsetAxes { get; } = Vector3D<float>.UnitY;
}


public class FirstPersonCamera : VRCameraMode
{
    private readonly float heightOffset;

    public FirstPersonCamera(float heightOffset)
    {
        this.heightOffset = heightOffset;
    }

    public override Vector3D<float> GetCameraPosition(GameCamera gameCamera)
    {
        var pos = gameCamera.FixedHeadPosition;
        pos.Y += heightOffset;
        return pos;
    }

    public override Vector3D<float> ShakeOffsetAxes { get; } = Vector3D<float>.One;
}

class FollowingFirstPersonCamera : VRCameraMode
{
    private readonly float heightOffset;

    public FollowingFirstPersonCamera(float heightOffset)
    {
        this.heightOffset = heightOffset;
    }

    public override Vector3D<float> GetCameraPosition(GameCamera gameCamera)
    {
        Vector3D<float> pos = gameCamera.HeadPosition is Vector3D<float> headPosition ? headPosition : gameCamera.FixedHeadPosition;
        pos.Y += heightOffset;
        return pos;
    }

    public override Vector3D<float> ShakeOffsetAxes { get; } = Vector3D<float>.One;
}

public class HeadsetFirstPersonCamera(float heightOffset, float characterSize) : VRCameraMode
{
    public override Vector3D<float> GetCameraPosition(GameCamera gameCamera)
    {
        var position = gameCamera.FixedHeadPosition;
        if (gameCamera.HeadAnchor is { } anchor)
        {
            position = anchor + Vector3D.Transform(BodyIK.EyeOffset * characterSize, MathFactory.YRotation(gameCamera.GetYRotation()));
        }
        position.Y += heightOffset;
        return position;
    }

    public override Vector3D<float> ShakeOffsetAxes { get; } = Vector3D<float>.One;
}

class BodyTrackingCamera : FollowingFirstPersonCamera
{
    public BodyTrackingCamera(float heightOffset) : base(heightOffset) { }
    public override bool UseHeadMovement { get; } = false;
}

class LockedFloorCamera : VRCameraMode
{
    public LockedFloorCamera(float groundPosition, float height, float distance, float worldScale, float sideOffset, float forwardOffset)
    {
        GroundPosition = groundPosition;
        Height = height;
        Distance = distance;
        WorldScale = worldScale;
        SideOffset = sideOffset;
        ForwardOffset = forwardOffset;
    }
    public float GroundPosition { get; }
    public float Height { get; }
    public float Distance { get; }
    public float WorldScale { get; }
    public float SideOffset { get; }
    public float ForwardOffset { get; }

    public override Vector3D<float> GetCameraPosition(GameCamera gameCamera)
    {
        var forward = -Vector3D<float>.UnitZ;
        var right = Vector3D.Cross(forward, Vector3D<float>.UnitY);
        var rotation = MathFactory.YRotation(gameCamera.GetYRotation());
        var basePos = gameCamera.LookAt - Vector3D.Transform(forward * Distance, rotation);
        var offset = Vector3D.Transform(right * SideOffset + forward * ForwardOffset, rotation);
        var pos = basePos + offset;
        pos.Y = GroundPosition + Height / WorldScale;
        return pos;
    }

    public override bool ShouldLockCameraVerticalRotation { get; } = true;

    public override Vector3D<float> ShakeOffsetAxes { get; } = Vector3D<float>.UnitY;
}