using Silk.NET.Maths;

namespace FfxivVR;

public class LatePlacement
{
    private nint sampledBody;
    private Vector3D<float> sampledPosition;
    private Vector3D<float>? lastMove;

    public Vector3D<float> Shift { get; private set; }

    public void Sample(nint body, Vector3D<float> position)
    {
        sampledBody = body;
        sampledPosition = position;
    }

    public void Measure(nint body, Vector3D<float> drawnPosition)
    {
        Vector3D<float>? move = body != 0 && body == sampledBody && float.IsFinite((drawnPosition - sampledPosition).Length)
            ? drawnPosition - sampledPosition
            : null;
        Shift = move is { } current && lastMove is { } previous
            ? (current.Length < previous.Length ? current : previous)
            : Vector3D<float>.Zero;
        lastMove = move;
        sampledBody = 0;
    }
}