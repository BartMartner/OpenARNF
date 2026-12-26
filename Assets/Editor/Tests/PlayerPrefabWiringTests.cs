using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// DeathmatchPlayer.prefab is a standalone duplicate of Player.prefab, not a variant - same twelve
/// GameObjects, no shared fileIDs, every value authored twice. So every field moved off Player has to
/// be migrated into two unrelated files, and nothing in the compiler or the rest of the suite notices
/// a miss.
///
/// These tests guard against a component whose references are wired on Player.prefab alone, which leaves
/// Deathmatch building it at runtime with null references that throw on first use.
/// </summary>
public class PlayerPrefabWiringTests
{
    private static readonly string[] PlayerPrefabs =
    {
        "Assets/Prefabs/Player.prefab",
        "Assets/Prefabs/Deathmatch/DeathmatchPlayer.prefab",
    };

    // the components Player.Awake calls RequireComponent for
    private static readonly System.Type[] RequiredComponents =
    {
        typeof(PlayerMapTracker), typeof(PlayerStats), typeof(PlayerWallet), typeof(PlayerRegen),
        typeof(PlayerFollowers), typeof(PlayerLookCamera), typeof(PlayerSaveSync),
        typeof(PlayerAiming), typeof(PlayerAnimatorDriver), typeof(PlayerWeaponWheel),
        typeof(PlayerAttack), typeof(PlayerPowers), typeof(PlayerSpecialMoves),
        typeof(PlayerItems),
    };

    private static GameObject Load(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(prefab, Is.Not.Null, path + " could not be loaded");
        return prefab;
    }

    [Test, TestCaseSource(nameof(PlayerPrefabs))]
    public void EveryRequiredComponentIsOnThePrefab(string path)
    {
        var prefab = Load(path);
        var missing = RequiredComponents.Where(t => !prefab.GetComponent(t)).Select(t => t.Name).ToArray();

        Assert.That(missing, Is.Empty,
            path + " is missing " + string.Join(", ", missing) +
            ". Player requires these rather than adding them at runtime, because a component added " +
            "at runtime would lose whatever was authored on it.");
    }

    /// <summary>
    /// Catches a component whose object references are wired on one prefab and not the other. Reflection
    /// rather than a hand-written list, so it covers fields added later without anyone updating this.
    /// </summary>
    [Test, TestCaseSource(nameof(PlayerPrefabs))]
    public void NoSerializedReferenceOnThoseComponentsIsLeftUnwired(string path)
    {
        var prefab = Load(path);
        var unwired = new List<string>();

        foreach (var type in RequiredComponents)
        {
            var component = prefab.GetComponent(type);
            if (!component) { continue; } //reported by the test above

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!typeof(Object).IsAssignableFrom(field.FieldType)) { continue; }
                if (field.IsDefined(typeof(System.NonSerializedAttribute), false)) { continue; }

                if (field.GetValue(component) as Object == null)
                {
                    unwired.Add(type.Name + "." + field.Name);
                }
            }
        }

        Assert.That(unwired, Is.Empty,
            path + " has unwired references: " + string.Join(", ", unwired));
    }

    [Test]
    public void TheTwoPrefabsAgreeOnTheirAuthoredTuningValues()
    {
        // they are separate files with no inheritance between them, so these can drift apart
        // silently; if a difference is ever deliberate, split this test rather than deleting it
        var player = Load(PlayerPrefabs[0]);
        var deathmatch = Load(PlayerPrefabs[1]);
        var c = player.GetComponent<PlayerAnimatorDriver>();
        var d = deathmatch.GetComponent<PlayerAnimatorDriver>();
        Assert.That(d.runSpeed, Is.EqualTo(c.runSpeed), "runSpeed");
        Assert.That(d.spiderFormSpeed, Is.EqualTo(c.spiderFormSpeed), "spiderFormSpeed");
    }
}
