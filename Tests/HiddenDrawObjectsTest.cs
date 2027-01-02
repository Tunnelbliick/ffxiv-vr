using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace FfxivVR.Tests;

public unsafe class HiddenDrawObjectsTests
{
    private const byte Shown = 9;
    private const byte NotShown = 8;

    [Test]
    public void HidingOnlyClearsTheVisibleFlagAndShowingRestoresIt()
    {
        var hidden = new HiddenDrawObjects();
        var drawObject = new DrawObject { Flags = Shown };
        hidden.Hide(&drawObject);
        Assert.That(drawObject.Flags, Is.EqualTo(NotShown));
        hidden.Hide(&drawObject);
        hidden.Show(&drawObject, false);
        Assert.That(drawObject.Flags, Is.EqualTo(Shown));
    }

    [Test]
    public void DoesNotShowWhatTheGameHid()
    {
        var hidden = new HiddenDrawObjects();
        var alreadyHidden = new DrawObject { Flags = NotShown };
        hidden.Hide(&alreadyHidden);
        hidden.Show(&alreadyHidden, false);
        Assert.That(alreadyHidden.Flags, Is.EqualTo(NotShown));
        var hiddenLater = new DrawObject { Flags = Shown };
        hidden.Hide(&hiddenLater);
        hidden.Show(&hiddenLater, true);
        Assert.That(hiddenLater.Flags, Is.EqualTo(NotShown));
    }

    [Test]
    public void IgnoresMissingAndForgottenObjects()
    {
        var hidden = new HiddenDrawObjects();
        hidden.Hide(null);
        hidden.Show(null, false);
        var drawObject = new DrawObject { Flags = Shown };
        hidden.Hide(&drawObject);
        hidden.Forget();
        hidden.Show(&drawObject, false);
        Assert.That(drawObject.Flags, Is.EqualTo(NotShown));
    }
}