using Silk.NET.OpenXR;

namespace FfxivVR;

public class EyeRender(
    Eye eye,
    View view,
    ViewScale viewScale
)
{
    public Eye Eye { get; } = eye;
    public View View { get; } = view;
    public ViewScale ViewScale { get; } = viewScale;
}