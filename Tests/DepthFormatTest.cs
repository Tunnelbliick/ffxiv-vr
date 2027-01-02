using Silk.NET.DXGI;

namespace FfxivVR.Tests;

public class DepthFormatTests
{
    [Test]
    public void KnowsTheViewsOfBothDepthFormats()
    {
        Assert.That(ResourceFactory.DepthViewFormats(Format.FormatR24G8Typeless), Is.EqualTo((Format.FormatD24UnormS8Uint, Format.FormatR24UnormX8Typeless)));
        Assert.That(ResourceFactory.DepthViewFormats(Format.FormatR32G8X24Typeless), Is.EqualTo((Format.FormatD32FloatS8X24Uint, Format.FormatR32FloatX8X24Typeless)));
        Assert.That(ResourceFactory.DepthViewFormats(Format.FormatR8G8B8A8Unorm), Is.Null);
    }
}