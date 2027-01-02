namespace FfxivVR;

public class CommandReplay
{
    public bool IsReplaying { get; private set; }

    public void Run(System.Action replay)
    {
        IsReplaying = true;
        try
        {
            replay();
        }
        finally
        {
            IsReplaying = false;
        }
    }
}