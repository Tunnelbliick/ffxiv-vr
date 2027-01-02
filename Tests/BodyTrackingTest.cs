using Silk.NET.Maths;

namespace FfxivVR.Tests;

public class BodyTrackingTests
{
    private const double Frame = 1.0 / 90;

    private static void AssertClose(Vector3D<float> expected, Vector3D<float> actual, float within = 1E-3f)
    {
        Assert.That((expected - actual).Length, Is.LessThan(within), $"Expected {expected}, got {actual}");
    }

    [Test]
    public void SoftReachNeverPassesTheArmAndHasNoJump()
    {
        var previous = 0f;
        for (var distance = 0.01f; distance < 2; distance += 0.01f)
        {
            var reach = InverseKinematics.SoftReach(distance, 1);
            Assert.That(reach, Is.GreaterThanOrEqualTo(previous).And.LessThanOrEqualTo(1));
            Assert.That(reach - previous, Is.LessThan(0.0101f));
            previous = reach;
        }
    }

    [Test]
    public void ElbowsMoveSmoothlyAsTheHandSweeps()
    {
        var ik = new InverseKinematics();
        var shoulder = new Vector3D<float>(0.17f, 1.4f, 0);
        var restElbow = new Vector3D<float>(0.37f, 1.2f, 0.04f);
        var restHand = new Vector3D<float>(0.52f, 1.01f, 0.13f);
        Vector3D<float>? previous = null;
        for (var degrees = -60; degrees <= 80; degrees++)
        {
            var angle = float.DegreesToRadians(degrees);
            var reach = new Vector3D<float>(0, MathF.Sin(angle), MathF.Cos(angle)) * 0.8f;
            var rotations = ik.Solve2Bone(shoulder, restElbow, restHand, shoulder + reach * 0.53f, ArmPose.ElbowPole(reach, 1));
            var elbow = Vector3D.Transform(restElbow - shoulder, rotations.Upper);
            if (previous is { } last)
            {
                Assert.That((elbow - last).Length, Is.LessThan(0.02f), $"at {degrees}");
            }
            previous = elbow;
        }
    }

    [Test]
    public void ElbowsHangDownAndOutward()
    {
        var forward = new Vector3D<float>(0, 0, 0.7f);
        var left = InverseKinematics.PerpendicularPart(ArmPose.ElbowPole(forward, 1), Vector3D<float>.UnitZ);
        var right = InverseKinematics.PerpendicularPart(ArmPose.ElbowPole(forward, -1), Vector3D<float>.UnitZ);
        Assert.That(left.Y, Is.LessThan(-0.8f));
        Assert.That(left.X, Is.GreaterThan(0));
        Assert.That(right.X, Is.EqualTo(-left.X).Within(1E-5f));

        var atTheSide = InverseKinematics.PerpendicularPart(ArmPose.ElbowPole(new(0, -0.8f, 0), 1), -Vector3D<float>.UnitY);
        Assert.That(atTheSide.Z, Is.LessThan(-0.8f));
    }

    [Test]
    public void TurningTheHandSwivelsTheElbowWithoutFlipping()
    {
        var axis = Vector3D<float>.UnitX;
        Quaternion<float> Twist(float degrees) => Quaternion<float>.CreateFromAxisAngle(axis, float.DegreesToRadians(degrees));
        Assert.That(ArmPose.ElbowSwivel(Twist(0), axis), Is.EqualTo(0).Within(1E-5f));
        Assert.That(ArmPose.ElbowSwivel(Twist(90), axis), Is.EqualTo(ArmPose.MaxElbowSwivel).Within(1E-4f));
        Assert.That(ArmPose.ElbowSwivel(Twist(-90), axis), Is.EqualTo(-ArmPose.MaxElbowSwivel).Within(1E-4f));
        Assert.That(ArmPose.ElbowSwivel(Twist(179), axis), Is.EqualTo(ArmPose.ElbowSwivel(Twist(181), axis)).Within(0.05f));
    }

    [Test]
    public void TheAnchorIgnoresBobButFollowsSitting()
    {
        var anchor = new HeadAnchor();
        var standing = new Vector3D<float>(0, 1.5f, 0);
        var now = 10.0;
        anchor.Update(standing, AnchorFrame.World, now);
        var low = float.MaxValue;
        var high = float.MinValue;
        for (var i = 0; i < 900; i++)
        {
            now += Frame;
            var bob = 0.04f * (float)Math.Sin(now * 2 * Math.PI * 2.8);
            var y = anchor.Update(standing + new Vector3D<float>(0, bob, 0), AnchorFrame.World, now).Y;
            low = MathF.Min(low, y);
            high = MathF.Max(high, y);
        }
        Assert.That(high - low, Is.LessThan(0.01f));

        var sitting = new Vector3D<float>(0, 0.8f, -0.1f);
        for (var i = 0; i < 180; i++)
        {
            now += Frame;
            anchor.Update(sitting, AnchorFrame.World, now);
        }
        AssertClose(sitting, anchor.Update(sitting, AnchorFrame.World, now + Frame), 0.01f);
    }

    [Test]
    public void TheAnchorSnapsWhenMounting()
    {
        var anchor = new HeadAnchor();
        anchor.Update(new(0, 1.5f, 0), AnchorFrame.World, 1);
        var riding = new Vector3D<float>(0, 2, 0.3f);
        AssertClose(riding, anchor.Update(riding, AnchorFrame.Mount, 1 + Frame));
    }

    [Test]
    public void ARiderTurnedByTheirSeatKeepsTheViewOnTheirHead()
    {
        var anchor = new HeadAnchor();
        var head = new Vector3D<float>(0, 1.5f, 0);
        var now = 1.0;
        anchor.Update(head, AnchorFrame.World, now);
        for (var i = 0; i < 90; i++)
        {
            now += Frame;
            var turn = Quaternion<float>.CreateFromYawPitchRoll(i * 0.05f, i * 0.03f, 0);
            var world = Vector3D.Transform(head, turn);
            var local = Vector3D.Transform(world, turn.Inverse());
            AssertClose(world, Vector3D.Transform(anchor.Update(local, AnchorFrame.Body, now), turn));
        }
    }

    [Test]
    public void TheViewFollowsAPlaceTheBodyIsMovedToBeforeDrawing()
    {
        var placement = new LatePlacement();
        var seat = new Vector3D<float>(4, 15, 2);
        var late = new Vector3D<float>(0.1f, 0.02f, 0);
        for (var i = 0; i < 3; i++)
        {
            placement.Sample(7, seat);
            placement.Measure(7, seat + late);
        }
        AssertClose(late, placement.Shift);
    }

    [Test]
    public void OneJumpOrAnotherBodyDoesNotMoveTheView()
    {
        var placement = new LatePlacement();
        var seat = new Vector3D<float>(4, 15, 2);
        placement.Sample(7, seat);
        placement.Measure(7, seat);
        placement.Sample(7, seat);
        placement.Measure(7, seat + new Vector3D<float>(0, 20, 0));
        AssertClose(Vector3D<float>.Zero, placement.Shift);
        placement.Sample(7, seat);
        placement.Measure(8, seat + new Vector3D<float>(0, 20, 0));
        AssertClose(Vector3D<float>.Zero, placement.Shift);
        placement.Measure(7, seat);
        AssertClose(Vector3D<float>.Zero, placement.Shift);
    }

    [TestCase(1f)]
    [TestCase(0.0015f)]
    public void ACharacterDrawnElsewhereIsCarried(float size)
    {
        var position = new Vector3D<float>(1, 2, 3);
        Assert.That(CarriedState.IsAway(position, position + new Vector3D<float>(0, 0.1f * size, 0), size), Is.False);
        Assert.That(CarriedState.IsAway(position, position + new Vector3D<float>(1.7f, 15.7f, 0), size), Is.True);
    }

    [Test]
    public void AHeldBowIsNotAStepButWalkingAwayIs()
    {
        var bow = new BodyOrigin();
        var step = new BodyOrigin();
        var seated = new BodyOrigin();
        for (var i = 0; i < 900; i++)
        {
            bow.Update(new(0, -0.15f, -0.3f), false, i * Frame);
            step.Update(new(0, 0, -0.3f), false, i * Frame);
            seated.Update(new(0, 0, -0.3f), true, i * Frame);
        }
        AssertClose(Vector3D<float>.Zero, bow.Update(new(0, -0.15f, -0.3f), false, 10.01));
        AssertClose(Vector3D<float>.Zero, seated.Update(new(0, 0, -0.3f), true, 10.01));
        Assert.That(step.Update(new(0, 0, -0.3f), false, 10.01).Z, Is.EqualTo(-0.2f).Within(0.01f));
    }

    [Test]
    public void TheBodyNeverTrailsFurtherThanALean()
    {
        var origin = new BodyOrigin();
        var head = new Vector3D<float>(2, -0.3f, 1);
        var body = origin.Update(head, true, 0);
        Assert.That(new Vector2D<float>(head.X - body.X, head.Z - body.Z).Length, Is.EqualTo(BodyIK.MaxHorizontalLean).Within(1E-4f));
    }

    [Test]
    public void HandsKeepTheirDistanceToTheViewWhenItIsLocked()
    {
        var rotation = MathFactory.YRotation(0.7f);
        var eye = new Vector3D<float>(0.3f, -0.1f, 0.2f);
        var hand = new Vector3D<float>(0.1f, -0.3f, -0.4f);
        var locked = new HandSpace(new(0, 1.6f, 0), eye, 1, rotation);
        AssertClose(Vector3D.Transform(hand, rotation), locked.ToModel(eye + hand) - locked.Origin);
    }

    [Test]
    public void CrouchingLowersThePelvisAndBowingDoesNot()
    {
        var spine = new Vector3D<float>(0, 1, 0);
        var face = new Vector3D<float>(0, 1.6f, 0);
        Assert.That(BodyIK.PelvisDrop(spine, face, face, 0.5f), Is.EqualTo(0).Within(1E-4f));
        Assert.That(BodyIK.PelvisDrop(spine, face, face - new Vector3D<float>(0, 0.3f, 0), 0.5f), Is.EqualTo(0.3f).Within(1E-4f));
        Assert.That(BodyIK.PelvisDrop(spine, face, face - new Vector3D<float>(0, 2, 0), 0.5f), Is.EqualTo(0.5f).Within(1E-4f));
        var bow = spine + new Vector3D<float>(0, MathF.Cos(0.8f), MathF.Sin(0.8f)) * 0.6f;
        Assert.That(BodyIK.PelvisDrop(spine, face, bow, 0.5f), Is.EqualTo(0).Within(1E-4f));
    }

    [Test]
    public void TurningPastBehindDoesNotFlipTheHead()
    {
        Assert.That(SyncSkeletonModifier.LimitYaw(0.5f), Is.EqualTo(0.5f));
        Assert.That(SyncSkeletonModifier.LimitYaw(float.DegreesToRadians(100)), Is.EqualTo(float.DegreesToRadians(80)).Within(1E-4f));
        var before = SyncSkeletonModifier.LimitYaw(float.DegreesToRadians(179));
        var after = SyncSkeletonModifier.LimitYaw(float.DegreesToRadians(-179));
        Assert.That(before - after, Is.LessThan(0.05f));
    }

    [Test]
    public void TheChestTakesOverWhenTheNeckIsFullyTurned()
    {
        Assert.That(BodyIK.ChestYaw(0.2f), Is.EqualTo(0.06f).Within(1E-4f));
        Assert.That(BodyIK.ChestYaw(-float.DegreesToRadians(80)), Is.EqualTo(-float.DegreesToRadians(35)).Within(1E-4f));
    }

    [Test]
    public void LyingDownTurnsTheSpineSolverOff()
    {
        Assert.That(BodyIK.Uprightness(Quaternion<float>.Identity), Is.EqualTo(1));
        Assert.That(BodyIK.Uprightness(MathFactory.XRotation(-MathF.PI / 2)), Is.EqualTo(0));
    }

    [Test]
    public void TiltedMountsKeepHandsInWorldDirections()
    {
        var skeleton = MathFactory.YRotation(0.6f) * MathFactory.XRotation(0.5f);
        var toModel = SyncSkeletonModifier.ToModelRotation(skeleton, 1.1f);
        var hand = new Vector3D<float>(0.2f, -0.3f, -0.5f);
        var world = Vector3D.Transform(Vector3D.Transform(hand, toModel), skeleton);
        AssertClose(Vector3D.Transform(hand, MathFactory.YRotation(1.1f)), world);
    }

    [Test]
    public void ALostHandIsHeldThenFadedAndEasesBackIn()
    {
        var hold = new TrackedHold<string>();
        var now = 0.0;
        for (; now < 1; now += Frame)
        {
            hold.Update("a", now);
        }
        Assert.That(hold.Update(null, now += 0.1), Is.EqualTo(("a", 1f)));
        var (value, weight) = hold.Update(null, now += 0.15);
        Assert.That(value, Is.EqualTo("a"));
        Assert.That(weight, Is.GreaterThan(0).And.LessThan(1));
        Assert.That(hold.Update(null, now += 1).value, Is.Null);
        Assert.That(hold.Update("b", now += Frame).weight, Is.LessThan(0.2f));
    }

    [Test]
    public void TheHeadsetCameraSitsAtTheEyesAndKeepsHeadMovement()
    {
        var camera = new GameCamera(new(0, 2, 3), new(0, 2, 0), null, new(5, 5, 5), 0, new Vector3D<float>(1, 1.5f, 2));
        var mode = new HeadsetFirstPersonCamera(0.1f, 2);
        AssertClose(new Vector3D<float>(1, 1.5f + 0.15f + 0.1f, 2 - 0.16f), mode.GetCameraPosition(camera));
        Assert.That(mode.UseHeadMovement, Is.True);
    }
}