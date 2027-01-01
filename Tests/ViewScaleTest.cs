using Silk.NET.Maths;
using Silk.NET.OpenXR;

namespace FfxivVR.Tests;

public class ViewScaleTests
{
    private static readonly Fovf Fov = new(angleLeft: -0.9f, angleRight: 0.8f, angleUp: 0.85f, angleDown: -0.95f);

    private static View EyeView(Vector3D<float> position)
    {
        return new View
        {
            Type = StructureType.View,
            Pose = new Posef(Quaternion<float>.CreateFromYawPitchRoll(0.3f, -0.2f, 0.1f).ToQuaternionf(), position.ToVector3f()),
            Fov = Fov,
        };
    }

    private static VRCamera CreateCamera()
    {
        return new VRCamera(new Configuration(), null!, null!, null!, new CameraShake());
    }

    private static GameCamera CreateGameCamera()
    {
        return new GameCamera(new(10, 3, 5), new(10, 2, 2), new(10, 1.5f, 2), new(10, 1.5f, 2), null);
    }

    [Test]
    public void NormalHeightsKeepTheNormalNearPlane()
    {
        foreach (var size in new[] { 0.8f, 0.93f, 1f, 1.1f, 1.3f, 10f })
        {
            Assert.That(ViewScale.Create(size, true).NearPlane, Is.EqualTo(0.1f));
        }
    }

    [Test]
    public void NearPlaneShrinksWithASmallCharacterUpToALimit()
    {
        Assert.That(ViewScale.Create(0.5f, true).NearPlane, Is.EqualTo(0.05f).Within(1E-6f));
        Assert.That(ViewScale.Create(0.1f, true).NearPlane, Is.EqualTo(0.0125f).Within(1E-6f));
        Assert.That(ViewScale.Create(0.1f, false).NearPlane, Is.EqualTo(0.0125f).Within(1E-6f));
        Assert.That(ViewScale.Create(0.001f, true).NearPlane, Is.EqualTo(0.1f / 256).Within(1E-7f));
    }

    [Test]
    public void AMillimetreSizedCharacterSeesTheGroundAtItsFeet()
    {
        const float size = 0.0025f / 1.72f;
        var scale = ViewScale.Create(size, true);
        Assert.That(scale.WorldSize, Is.EqualTo(size));
        Assert.That(scale.NearPlane, Is.LessThan(1.6f * size / 4));
        Assert.That(ViewScale.Create(ViewScale.MinSize, true).UINearPlane, Is.LessThan(0.5f));
    }

    [Test]
    public void BrokenSizesFallBackToNormal()
    {
        foreach (var size in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            Assert.That(ViewScale.Create(size, true), Is.EqualTo(ViewScale.Default));
        }
        Assert.That(ViewScale.Create(1000, true).WorldSize, Is.EqualTo(ViewScale.MaxSize));
        Assert.That(ViewScale.Create(0.1f, false).WorldSize, Is.EqualTo(1));
    }

    [Test]
    public void EyeSeparationFollowsTheCharacterSize()
    {
        var camera = CreateCamera();
        var center = EyeView(Vector3D<float>.Zero);
        var eye = EyeView(new Vector3D<float>(0.032f, 0, 0));
        var normal = camera.ComputeEyeDeltaView(center, eye, ViewScale.Default);
        foreach (var size in new[] { 0.1f, 8f })
        {
            var scaled = camera.ComputeEyeDeltaView(center, eye, ViewScale.Create(size, true));
            Assert.That(scaled.M14, Is.EqualTo(normal.M14 * size).Within(1E-5f));
            Assert.That(scaled.M24, Is.EqualTo(normal.M24 * size).Within(1E-5f));
            Assert.That(scaled.M34, Is.EqualTo(normal.M34 * size).Within(1E-5f));
            Assert.That(scaled.M11, Is.EqualTo(normal.M11).Within(1E-6f));
        }
    }

    [Test]
    public void HeadMovementFollowsTheCharacterSize()
    {
        var camera = CreateCamera();
        var gameCamera = CreateGameCamera();
        var mode = new FirstPersonCamera(0);
        var head = new Vector3D<float>(0.2f, -0.1f, 0.4f);
        Vector3D<float> Moved(ViewScale scale) => camera.ComputeHeadWorldPosition(EyeView(head), EyeView(head), mode, gameCamera, scale) - gameCamera.FixedHeadPosition;
        var normal = Moved(ViewScale.Default);
        Assert.That(normal.Length, Is.EqualTo(head.Length).Within(1E-4f));
        Assert.That((Moved(ViewScale.Create(0.1f, true)) - normal * 0.1f).Length, Is.LessThan(1E-4f));
        Assert.That((Moved(ViewScale.Create(5, true)) - normal * 5).Length, Is.LessThan(1E-4f));
        Assert.That((Moved(ViewScale.Create(0.1f, false)) - normal).Length, Is.LessThan(1E-4f));
    }

    [Test]
    public void UIStaysPutAndSortsAgainstTheWorldAtEverySize()
    {
        var camera = CreateCamera();
        var view = EyeView(Vector3D<float>.Zero);
        var panel = new Vector4D<float>(Vector3D.Transform(new Vector3D<float>(0.2f, -0.1f, -1.2f), view.Pose.Orientation.ToQuaternion()), 1);
        var normal = Project(panel, camera.ComputeVRViewProjectionMatrix(view, ViewScale.Default));
        foreach (var size in new[] { 0.05f, 0.1f, 0.5f, 3f, 20f })
        {
            var scale = ViewScale.Create(size, true);
            var ui = Project(panel, camera.ComputeVRViewProjectionMatrix(view, scale));
            Assert.That(ui.X, Is.EqualTo(normal.X).Within(1E-4f));
            Assert.That(ui.Y, Is.EqualTo(normal.Y).Within(1E-4f));

            var inGame = new Vector4D<float>(0.2f * size, -0.1f * size, -1.2f * size, 1);
            var game = Project(inGame, VRCamera.ComputeGameProjectionMatrix(view, scale).ToMatrix4X4());
            Assert.That(ui.X, Is.EqualTo(game.X).Within(1E-4f));
            Assert.That(ui.Z, Is.EqualTo(game.Z).Within(1E-4f));
            Assert.That(ui.Z, Is.InRange(0f, 1f));
        }
    }

    private static Vector3D<float> Project(Vector4D<float> point, Matrix4X4<float> projection)
    {
        var clip = Vector4D.Transform(point, projection);
        return new Vector3D<float>(clip.X, clip.Y, clip.Z) / clip.W;
    }

    [Test]
    public void FieldOfViewDoesNotChangeWithSize()
    {
        var view = EyeView(Vector3D<float>.Zero);
        var normal = VRCamera.ComputeGameProjectionMatrix(view, ViewScale.Default);
        var tiny = VRCamera.ComputeGameProjectionMatrix(view, ViewScale.Create(0.05f, true));
        Assert.That(tiny.M11, Is.EqualTo(normal.M11).Within(1E-4f));
        Assert.That(tiny.M22, Is.EqualTo(normal.M22).Within(1E-4f));
        Assert.That(tiny.M31, Is.EqualTo(normal.M31).Within(1E-4f));
        Assert.That(tiny.M32, Is.EqualTo(normal.M32).Within(1E-4f));
    }

    [Test]
    public void CameraOffsetFollowsTheScale()
    {
        Assert.That(HeadHeight.ScaleCameraOffset(1.6f, 1.5f, 1), Is.EqualTo(1.6f));
        Assert.That(HeadHeight.ScaleCameraOffset(1.6f, 1.5f, 0.1f), Is.EqualTo(0.16f).Within(1E-5f));
        Assert.That(HeadHeight.ScaleCameraOffset(1.6f, 1.5f, 10), Is.EqualTo(16f).Within(1E-4f));
    }

    [Test]
    public void AnAlreadyScaledCameraOffsetIsLeftAlone()
    {
        Assert.That(HeadHeight.ScaleCameraOffset(0.17f, 1.5f, 0.1f), Is.EqualTo(0.17f));
        Assert.That(HeadHeight.ScaleCameraOffset(14f, 1.5f, 10), Is.EqualTo(14f));
    }

    [Test]
    public void AMountKeepsItsHeightUnderATinyRider()
    {
        Assert.That(HeadHeight.ScaleCameraOffset(3, 1.5f, 0.1f), Is.EqualTo(1.65f).Within(1E-5f));
        Assert.That(HeadHeight.ScaleCameraOffset(0, 1.5f, 0.1f), Is.EqualTo(0));
        Assert.That(HeadHeight.ScaleCameraOffset(1.6f, 0, 0.1f), Is.EqualTo(1.6f));
    }

    [Test]
    public void FirstPersonHoldsADistanceTheGameAllows()
    {
        Assert.That(FirstPersonManager.HoldDistance(1.5f, 20), Is.EqualTo(2));
        Assert.That(FirstPersonManager.HoldDistance(10, 200), Is.EqualTo(10));
        Assert.That(FirstPersonManager.HoldDistance(0.1f, 1), Is.EqualTo(0.9f).Within(1E-5f));
        Assert.That(FirstPersonManager.HoldDistance(0, 0), Is.EqualTo(2));
        Assert.That(FirstPersonManager.HoldDistance(float.NaN, 20), Is.EqualTo(2));
    }

    [Test]
    public void GrowingDoesNotLeaveFirstPerson()
    {
        Assert.That(FirstPersonManager.IsZoomedOut(11, held: 10, hold: 11), Is.False);
        Assert.That(FirstPersonManager.IsZoomedOut(10, held: 11, hold: 10), Is.False);
        Assert.That(FirstPersonManager.IsZoomedOut(2.75f, held: 2, hold: 2), Is.True);
    }
}