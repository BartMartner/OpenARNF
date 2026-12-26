using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Helpers for drawing from collections with a seeded <see cref="MicrosoftRandom"/>. Kept as extensions
/// so callers can be plain static methods that take their random source as an argument, rather than
/// instance methods tethered to a generator's private RNG field.
/// </summary>
public static class MicrosoftRandomExtensions
{
    /// <summary>
    /// A random element of <paramref name="list"/>. Logs an error and returns default rather than
    /// throwing when the list is empty, and consumes no randomness in that case.
    /// </summary>
    public static T Pick<T>(this MicrosoftRandom random, IList<T> list)
    {
        if (list.Count <= 0)
        {
            Debug.LogError("PickRandom was passed an empty list!");
            return default(T);
        }

        return list[random.Range(0, list.Count)];
    }
}
