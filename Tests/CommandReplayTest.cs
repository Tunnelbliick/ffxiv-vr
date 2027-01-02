namespace FfxivVR.Tests;

public class CommandReplayTests
{
    [Test]
    public void OnlyReportsAReplayWhileItRuns()
    {
        var replay = new CommandReplay();
        var during = false;
        Assert.That(replay.IsReplaying, Is.False);
        replay.Run(() => during = replay.IsReplaying);
        Assert.That(during, Is.True);
        Assert.That(replay.IsReplaying, Is.False);
    }

    [Test]
    public void AFailedReplayDoesNotStayActive()
    {
        var replay = new CommandReplay();
        Assert.Throws<InvalidOperationException>(() => replay.Run(() => throw new InvalidOperationException()));
        Assert.That(replay.IsReplaying, Is.False);
    }
}