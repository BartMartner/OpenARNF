using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Damageable delegates work to siblings on the same object - flashing to a <see cref="Flasher"/>,
/// one-shot audio to an <see cref="AnimatorAudio"/> - and holds no null check for any of them, so every
/// Damageable in the project needs each one beside it.
///
/// This cannot be checked by loading the asset. RequireComponent makes the editor add the missing
/// component in memory as a prefab loads, so a loaded prefab always looks correct while the file it came
/// from has nothing. The scan reads the serialized yaml instead.
///
/// The list comes from Damageable's own RequireComponent attributes, so adding another one here is
/// enough to have it covered.
/// </summary>
public class DamageableSiblingTests
{
    private static readonly Regex Anchor = new(@"--- !u!(\d+) &(\d+)");
    private static readonly Regex ScriptGuid = new(@"m_Script: \{fileID: 11500000, guid: ([0-9a-f]{32})");
    private static readonly Regex GameObjectRef = new(@"m_GameObject: \{fileID: (\d+)\}");
    private static readonly Regex PrefabInstanceRef = new(@"m_PrefabInstance: \{fileID: (\d+)\}");

    private static IEnumerable<Type> RequiredSiblings =>
        typeof(Damageable).GetCustomAttributes<RequireComponent>(true)
            .SelectMany(a => new[] { a.m_Type0, a.m_Type1, a.m_Type2 })
            .Where(t => t != null)
            .Distinct();

    [Test, TestCaseSource(nameof(RequiredSiblings))]
    public void EveryDamageableHasItBesideIt(Type sibling)
    {
        var missing = FilesMissing(sibling).ToArray();

        Assert.That(missing, Is.Empty,
            missing.Length + " files hold a Damageable with no " + sibling.Name +
            " on the same GameObject:\n  " + string.Join("\n  ", missing.Take(25)));
    }

    /// <summary>
    /// Every prefab or scene holding a GameObject that has an authored Damageable and no
    /// <paramref name="sibling"/>. Stripped prefab-instance entries are skipped - they inherit
    /// whatever the prefab has.
    /// </summary>
    private static IEnumerable<string> FilesMissing(Type sibling)
    {
        var damageableGuids = GuidsFor(
            TypeCache.GetTypesDerivedFrom<Damageable>().Append(typeof(Damageable)).ToArray());
        var siblingGuid = GuidsFor(new[] { sibling }).Single();

        var paths = AssetDatabase.FindAssets("t:Prefab t:Scene")
            .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(p => p);

        foreach (var path in paths)
        {
            if (!File.Exists(path)) { continue; }

            var withDamageable = new HashSet<string>();
            var withSibling = new HashSet<string>();

            foreach (var (classId, body) in Blocks(File.ReadAllText(path)))
            {
                if (classId != "114") { continue; }

                var script = ScriptGuid.Match(body);
                if (!script.Success) { continue; }

                var instance = PrefabInstanceRef.Match(body);
                if (instance.Success && instance.Groups[1].Value != "0") { continue; }

                var owner = GameObjectRef.Match(body);
                if (!owner.Success || owner.Groups[1].Value == "0") { continue; }

                var guid = script.Groups[1].Value;
                if (damageableGuids.Contains(guid)) { withDamageable.Add(owner.Groups[1].Value); }
                else if (guid == siblingGuid) { withSibling.Add(owner.Groups[1].Value); }
            }

            withDamageable.ExceptWith(withSibling);
            if (withDamageable.Count > 0) { yield return path; }
        }
    }

    private static IEnumerable<(string classId, string body)> Blocks(string text)
    {
        var parts = Anchor.Split(text);
        for (var i = 1; i + 2 < parts.Length; i += 3)
        {
            yield return (parts[i], parts[i + 2]);
        }
    }

    private static HashSet<string> GuidsFor(IReadOnlyCollection<Type> types)
    {
        var wanted = new HashSet<Type>(types);
        var guids = new HashSet<string>();

        foreach (var path in AssetDatabase.FindAssets("t:MonoScript").Select(AssetDatabase.GUIDToAssetPath).Distinct())
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            if (script && wanted.Contains(script.GetClass()))
            {
                guids.Add(AssetDatabase.AssetPathToGUID(path));
            }
        }

        return guids;
    }
}
