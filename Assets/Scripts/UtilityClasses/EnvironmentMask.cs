using System;
using Newtonsoft.Json;

/// <summary>EnvironmentType as a set, one bit per member: EnvironmentType.Cave is 1 &lt;&lt; 1.</summary>
[Flags]
[JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
public enum EnvironmentMask
{
    None = 0,
    Surface = 1 << 0,
    Cave = 1 << 1,
    Factory = 1 << 2,
    BuriedCity = 1 << 3,
    BeastGuts = 1 << 4,
    Glitch = 1 << 5,
    ForestSlums = 1 << 6,
    GreyBox = 1 << 7,
    CoolantSewers = 1 << 8,
    CrystalMines = 1 << 9,
}

public static class EnvironmentMasks
{
    /// <summary>Every environment.</summary>
    public const EnvironmentMask All = (EnvironmentMask)((1 << 10) - 1);

    public static bool Includes(this EnvironmentMask mask, EnvironmentType type)
    {
        return (mask & (EnvironmentMask)(1 << (int)type)) != 0;
    }
}
