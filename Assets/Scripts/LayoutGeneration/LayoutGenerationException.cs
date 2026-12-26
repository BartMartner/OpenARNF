using System;

/// <summary>
/// Thrown when generation has retried a layout so many times that continuing is pointless. Anything that
/// catches it should say the seed and the reason.
/// </summary>
public sealed class LayoutGenerationException : Exception
{
    public readonly int seed;
    public readonly int attempts;

    /// <summary>What the last attempt gave up on, as recorded where it gave up.</summary>
    public readonly string reason;

    public LayoutGenerationException(int seed, int attempts, string reason)
        : base($"Layout generation gave up on seed {seed} after {attempts} attempts. " +
               $"Last failure: {reason}")
    {
        this.seed = seed;
        this.attempts = attempts;
        this.reason = reason;
    }
}
