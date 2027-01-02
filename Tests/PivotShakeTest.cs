using Silk.NET.Maths;

namespace FfxivVR.Tests;

public class PivotShakeTests
{
    private static readonly Vector3D<float> Head = new(100, 5, 100);
    private static readonly Vector3D<float> Arm = new(0, 1, 4);

    private static Vector3D<float> Stomp(float amplitude, float t, float phase = 1)
    {
        if (t < 0)
        {
            return Vector3D<float>.Zero;
        }
        var a = amplitude * MathF.Exp(-t / 0.35f);
        return new Vector3D<float>(0.5f * a * MathF.Sin(26 * MathF.PI * t + phase), a * MathF.Sin(36 * MathF.PI * t), 0.5f * a * MathF.Sin(22 * MathF.PI * t + 2 * phase));
    }

    private record Result(float Shown, float RawLeft, float Offset, float AfterEnd);

    private static Result Run(float amplitude, float size, Vector3D<float> speed = default, bool carried = false, float rate = 120)
    {
        var shake = new CameraShake();
        float shown = 0, rawLeft = 0, offset = 0;
        for (int frame = 0; frame < rate * 4; frame++)
        {
            var time = frame / rate;
            var head = Head + speed * time;
            var shift = Stomp(amplitude, time - 1);
            var lookAt = head + shift;
            shake.Update(lookAt, head, lookAt + Arm * size, null, time, size, carried);
            if (time > 1 && time < 2.2f)
            {
                shown = MathF.Max(shown, shake.Pivot.Length);
                offset = MathF.Max(offset, shake.Offset.Length);
            }
            if (time > 1.06f && time < 2)
            {
                rawLeft = MathF.Max(rawLeft, (shift - shake.RawPivotShake(lookAt)).Length);
            }
        }
        return new Result(shown, rawLeft, offset, shake.Pivot.Length);
    }

    [Test]
    public void StompsShowAtEverySizeAndStrength()
    {
        foreach (var (amplitude, size) in new[] { (0.017f, 0.0015f), (0.05f, 1f), (0.3f, 1f), (1.5f, 1f), (3f, 1f), (1.5f, 0.0015f) })
        {
            var result = Run(amplitude, size);
            Assert.That(result.Shown, Is.InRange(0.15f, 1.0001f), $"{amplitude} at size {size}");
            Assert.That(result.RawLeft, Is.LessThan(amplitude * 0.25f), $"{amplitude} at size {size}");
            Assert.That(result.Offset, Is.LessThan(amplitude * 0.05f), $"{amplitude} at size {size}");
            Assert.That(result.AfterEnd, Is.EqualTo(0));
        }
    }

    [Test]
    public void StompsShowWhileCarriedAtSpeed()
    {
        var result = Run(0.3f, 0.0015f, new Vector3D<float>(8, 0, 0), carried: true);
        Assert.That(result.Shown, Is.GreaterThan(0.3f));
        Assert.That(result.RawLeft, Is.LessThan(0.1f));
    }

    [Test]
    public void MovingWithoutShakeShowsNothing()
    {
        foreach (var carried in new[] { false, true })
        {
            var result = Run(0, 1, new Vector3D<float>(8, 2, 0), carried);
            Assert.That(result.Shown, Is.EqualTo(0));
            Assert.That(result.RawLeft, Is.LessThan(0.02f));
        }
    }

    [Test]
    public void ASingleJumpOfTheCameraIsNotAShake()
    {
        var shake = new PivotShake();
        for (int frame = 0; frame < 240; frame++)
        {
            var lookAt = Head + (frame > 60 ? new Vector3D<float>(0, 2, 0) : Vector3D<float>.Zero);
            shake.Update(lookAt, lookAt + Arm, Head, 1, frame / 120.0);
            Assert.That(shake.Shake, Is.EqualTo(Vector3D<float>.Zero));
        }
    }

    [Test]
    public void LookAtOnlyShakeKeepsItsOwnPath()
    {
        var shake = new CameraShake();
        var peak = 0f;
        for (int frame = 0; frame < 120; frame++)
        {
            var lookAt = Head + Stomp(0.1f, frame / 120f - 0.1f);
            shake.Update(lookAt, Head, Head + Arm, null, frame / 120.0);
            peak = MathF.Max(peak, shake.Offset.Length);
            Assert.That(shake.Pivot.Length, Is.LessThan(1E-4f));
            Assert.That(shake.RawPivotShake(lookAt).Length, Is.LessThan(1E-4f));
        }
        Assert.That(peak, Is.GreaterThan(0.05f));
    }

    [Test]
    public void BothEyesOfAFrameShowTheSameShake()
    {
        var shake = new CameraShake();
        var shown = Vector3D<float>.Zero;
        for (int tick = 0; tick < 200; tick++)
        {
            var second = tick % 2 == 1;
            var lookAt = Head + Stomp(0.3f, tick / 200f - 0.2f);
            shake.Update(lookAt, Head, lookAt + Arm, null, tick / 200.0, sameFrame: second);
            if (second)
            {
                Assert.That(shake.Pivot, Is.EqualTo(shown));
            }
            shown = shake.Pivot;
        }
    }

    [Test]
    public void TheShownShakeStaysWithinItsLimits()
    {
        var shake = new CameraShake();
        for (int frame = 0; frame < 200; frame++)
        {
            var lookAt = Head + Stomp(3, frame / 120f - 0.2f);
            shake.Update(lookAt, Head, lookAt + Arm, null, frame / 120.0);
            Assert.That(shake.ScaledPivotOffset(10).Length, Is.LessThanOrEqualTo(CameraShake.MaxPivotOffset + 1E-5f));
            Assert.That(shake.ScaledPivotOffset(0).Length, Is.EqualTo(0));
            Assert.That(shake.PivotRotationMatrix(0, 1), Is.EqualTo(Matrix4X4<float>.Identity));
        }
    }

    [Test]
    public void TheDebugButtonShakesTheWholeCamera()
    {
        var shake = new CameraShake();
        Matrix4X4.Invert(Matrix4X4.CreateTranslation(Head + Arm), out var view);
        shake.Update(Head, Head, Head + Arm, view, 0);
        shake.StartTest(ShakeSource.Pivot, 0);
        var peak = 0f;
        for (int frame = 1; frame < 120; frame++)
        {
            shake.Update(Head, Head, Head + Arm, view, frame / 120.0);
            peak = MathF.Max(peak, shake.Pivot.Length);
            Assert.That(shake.RawPivotShake(Head).Length, Is.LessThan(0.05f));
            Assert.That(shake.EyeOffset.Length, Is.LessThan(1E-3f));
        }
        Assert.That(peak, Is.GreaterThan(0.3f));
    }
}
