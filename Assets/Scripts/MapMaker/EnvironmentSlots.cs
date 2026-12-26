using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// The environment pairs a layout pattern can swap: each pattern is authored with the first of a pair, and a
/// generated map may put the second in its place. A choice per pair is Random, the first or the second; in a
/// pattern that holds both, choosing the second trades their regions.
/// </summary>
public static class EnvironmentSlots
{
    public const int Random = 0;
    public const int First = 1;
    public const int Second = 2;

    public static readonly (EnvironmentType first, EnvironmentType second)[] Pairs =
    {
        (EnvironmentType.Surface, EnvironmentType.ForestSlums),
        (EnvironmentType.Cave, EnvironmentType.CoolantSewers),
        (EnvironmentType.Factory, EnvironmentType.CrystalMines),
    };

    public static string Name(EnvironmentType environment) => Regex.Replace(environment.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

    /// <summary>Whether each pair is swapped, resolving Random choices with a coin flip from <paramref name="random"/>.</summary>
    public static bool[] Resolve(int[] choices, System.Random random)
    {
        var swaps = new bool[Pairs.Length];
        for (var i = 0; i < Pairs.Length; i++)
        {
            var choice = choices != null && i < choices.Length ? choices[i] : Random;
            swaps[i] = choice == Second || (choice == Random && random.Next(2) == 1);
        }

        return swaps;
    }

    /// <summary>A copy of <paramref name="pattern"/> with the given pairs swapped.</summary>
    public static LayoutPattern Apply(LayoutPattern pattern, bool[] swaps)
    {
        var copy = Object.Instantiate(pattern);
        copy.name = pattern.name;
        for (var i = 0; i < Pairs.Length && i < swaps.Length; i++)
        {
            if (swaps[i]) copy.SwapEnvironment(Pairs[i].first, Pairs[i].second);
        }

        return copy;
    }

    /// <summary>
    /// What the region a pattern authors as <paramref name="authored"/> becomes under <paramref name="choices"/>:
    /// the environment, or null when a Random choice leaves it open between the pair.
    /// </summary>
    public static EnvironmentType? Shown(EnvironmentType authored, int[] choices, out (EnvironmentType, EnvironmentType) pair)
    {
        for (var i = 0; i < Pairs.Length; i++)
        {
            pair = Pairs[i];
            if (authored != pair.Item1 && authored != pair.Item2) continue;

            var choice = choices != null && i < choices.Length ? choices[i] : Random;
            if (choice == Random) return null;
            if (choice == First) return authored;
            return authored == pair.Item1 ? pair.Item2 : pair.Item1;
        }

        pair = default;
        return authored;
    }
}
