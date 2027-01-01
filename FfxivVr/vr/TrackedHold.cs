using System;

namespace FfxivVR;

public class TrackedHold<T> where T : class
{
    public const double HoldSeconds = 0.15;
    public const double FadeOutSeconds = 0.35;
    public const double FadeInSeconds = 0.2;

    private T? held;
    private float weight;
    private double lastSeen;
    private double? lastUpdate;

    public (T? value, float weight) Update(T? value, double now)
    {
        var dt = lastUpdate is double last ? Math.Max(0, now - last) : 0;
        lastUpdate = now;
        if (value != null)
        {
            held = value;
            lastSeen = now;
            weight = MathF.Min(1, weight + (float)(dt / FadeInSeconds));
        }
        else if (held != null && now - lastSeen > HoldSeconds)
        {
            weight = MathF.Max(0, weight - (float)(dt / FadeOutSeconds));
            if (weight <= 0)
            {
                held = null;
            }
        }
        return (held, weight);
    }
}