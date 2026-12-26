using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;

/// <summary>
/// Reads the exit toggles out of room scenes for <see cref="RoomExitToggleAudit"/>.
///
/// It scrapes the scene files rather than opening them. Opening all 841 is around thirteen minutes and
/// cannot be a test; scraping is a couple of seconds over the corpus, which is what lets the audit run
/// beside everything else. That trade is only safe because of what is being read: these are authored
/// scalars on a component - a direction, a grid position, whether a reference was filled in - and scene
/// yaml records those exactly. It would not be safe for anything positional or geometric, where the value
/// in the file is relative to a parent and only means something once the scene is loaded.
///
/// The one thing scraping cannot see is a component inside a prefab, whose fields live in the prefab and
/// arrive as override entries. Neither of these lives in a prefab today, and
/// <see cref="PrefabsCarryingToggles"/> is the tripwire for the day one does, rather than letting the
/// audit quietly go half blind.
/// </summary>
public static class RoomSceneExitToggles
{
    public const string ScenesRoot = "Assets/Scenes/Rooms";

    /// <summary>
    /// Every scene under <paramref name="root"/>, keyed by scene name, with the toggles it carries.
    ///
    /// Scenes with no toggles get an empty entry rather than being left out: the keys are what says which
    /// rooms were actually looked at, and a room whose scene went unread must not be asked whether its
    /// doors have toggles.
    /// </summary>
    public static Dictionary<string, RoomExitToggleAudit.SceneAuthoring> ReadAll(string root)
    {
        var guids = ToggleGuids();
        var patterns = AsciiPatterns(guids.Keys);
        var authoring = new Dictionary<string, RoomExitToggleAudit.SceneAuthoring>();

        foreach (var path in Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories))
        {
            var text = ReadIfItMentions(path, patterns);

            authoring[Path.GetFileNameWithoutExtension(path)] = text == null
                ? new RoomExitToggleAudit.SceneAuthoring()
                : Read(text, guids);
        }

        return authoring;
    }

    /// <summary>Prefabs carrying one of the toggles, which the scene scrape would not see. Expected empty.</summary>
    public static List<string> PrefabsCarryingToggles()
    {
        var patterns = AsciiPatterns(ToggleGuids().Keys);

        return Directory.GetFiles("Assets", "*.prefab", SearchOption.AllDirectories)
            .Where(path => ReadIfItMentions(path, patterns) != null)
            .ToList();
    }

    /// <summary>Pulls the toggles out of one scene's text.</summary>
    public static RoomExitToggleAudit.SceneAuthoring Read(string sceneText, Dictionary<string, Type> guids)
    {
        var authoring = new RoomExitToggleAudit.SceneAuthoring();

        /* Three quarters of the room scenes are checked in with crlf endings, and every field below is
         * found by the newline and indent in front of it. Normalising once here is what lets the rest of
         * this file assume one shape. */
        sceneText = sceneText.Replace("\r\n", "\n");

        /* Seeking the handful of guids beats splitting the file into documents: a room scene runs to
         * thousands of them and a few megabytes, and at most a dozen are ever one of these components. */
        foreach (var pair in guids)
        {
            var from = 0;

            while (true)
            {
                var found = sceneText.IndexOf(pair.Key, from, StringComparison.Ordinal);
                if (found < 0) break;

                from = found + pair.Key.Length;

                //the guid also appears wherever something merely references the script asset
                if (!IsScriptOf(sceneText, found)) continue;

                ReadComponent(authoring, DocumentAround(sceneText, found), pair.Value);
            }
        }

        return authoring;
    }

    private static void ReadComponent(RoomExitToggleAudit.SceneAuthoring authoring, string document,
        Type component)
    {
        if (component == typeof(ExitObjectToggle))
        {
            var at = FieldIndex(document, 0, "  ", "exitRequirements");
            if (at >= 0) authoring.exitObjectToggles.Add(ReadExitLimitations(document, at, "    "));
            return;
        }

        authoring.traversalToggles.Add(new RoomExitToggleAudit.TraversalToggle
        {
            component = component.Name,
            direction = (Direction)ReadInt(document, 0, "  ", "direction"),
            localGridPosition = ReadInt2D(document, 0, "  ", "localGridPosition"),
            presents = Presents(document),
        });
    }

    /// <summary>The one yaml document containing <paramref name="index"/>, bounded by its neighbours.</summary>
    private static string DocumentAround(string sceneText, int index)
    {
        const string Separator = "--- !u!";

        var start = sceneText.LastIndexOf(Separator, index, StringComparison.Ordinal);
        start = start < 0 ? 0 : start + Separator.Length;

        var end = sceneText.IndexOf(Separator, index, StringComparison.Ordinal);

        return end < 0 ? sceneText.Substring(start) : sceneText.Substring(start, end - start);
    }

    /// <summary>
    /// Which abilities the toggle has geometry for. VersatileTraversalToggle carries one field per ability
    /// and null-checks each, so an empty one is a branch that was deliberately not drawn.
    /// </summary>
    private static GatedAbility Presents(string document)
    {
        var presents = GatedAbility.None;
        if (IsAssigned(document, "smallGap")) presents |= GatedAbility.GroundedSmallGaps;
        if (IsAssigned(document, "ignoreTerrain")) presents |= GatedAbility.ShotIgnoresTerrain;
        if (IsAssigned(document, "phaseWall")) presents |= GatedAbility.PhaseThroughWalls;

        return presents;
    }

    /// <summary>The guid of every component this audit reads, to the type it belongs to.</summary>
    public static Dictionary<string, Type> ToggleGuids()
    {
        var types = new[]
        {
            typeof(VersatileTraversalToggle), typeof(ExitObjectToggle),
        };

        return types.ToDictionary(GuidOf, type => type);
    }

    private static string GuidOf(Type type)
    {
        foreach (var guid in AssetDatabase.FindAssets($"t:MonoScript {type.Name}"))
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            if (script != null && script.GetClass() == type) return guid;
        }

        throw new Exception($"No MonoScript found for {type.Name} - the audit cannot identify it in a scene");
    }

    // ---- yaml ----------------------------------------------------------------------------------------

    /// <summary>
    /// The file's text if one of the guids appears in it, otherwise null. The corpus is over a gigabyte
    /// and the hundred-odd files that matter are the only ones worth decoding, so the test runs on the
    /// bytes.
    /// </summary>
    private static string ReadIfItMentions(string path, List<byte[]> patterns)
    {
        var bytes = File.ReadAllBytes(path);
        var span = new ReadOnlySpan<byte>(bytes);

        foreach (var pattern in patterns)
        {
            if (span.IndexOf(pattern.AsSpan()) >= 0) return Encoding.UTF8.GetString(bytes);
        }

        return null;
    }

    private static List<byte[]> AsciiPatterns(IEnumerable<string> guids)
    {
        return guids.Select(Encoding.ASCII.GetBytes).ToList();
    }

    private const string ScriptKey = "m_Script: {fileID: 11500000, guid: ";

    /// <summary>
    /// Whether the guid at <paramref name="at"/> is a component's own script rather than something
    /// pointing at the script asset, which is the difference between a toggle and a mention of one.
    /// </summary>
    private static bool IsScriptOf(string sceneText, int at)
    {
        return at >= ScriptKey.Length &&
               string.CompareOrdinal(sceneText, at - ScriptKey.Length, ScriptKey, 0, ScriptKey.Length) == 0;
    }

    private static ExitLimitations ReadExitLimitations(string document, int at, string indent)
    {
        var limitations = new ExitLimitations
        {
            localGridPosition = ReadInt2D(document, at, indent, "localGridPosition"),
            direction = (Direction)ReadInt(document, at, indent, "direction"),
            unsafeEntry = ReadBool(document, at, indent, "unsafeEntry"),
        };

        var toExitAt = FieldIndex(document, at, indent, "toExit");
        if (toExitAt < 0) return limitations;

        var inner = indent + "  ";
        limitations.toExit = new TraversalLimitations
        {
            supportedDamageTypes = (DamageType)ReadInt(document, toExitAt, inner, "supportedDamageTypes"),
            requiredJumpHeight = ReadFloat(document, toExitAt, inner, "requiredJumpHeight"),
            requiresElevatedSmallGaps = ReadBool(document, toExitAt, inner, "requiresElevatedSmallGaps"),
            phaseProof = ReadBool(document, toExitAt, inner, "phaseProof"),
            requiresGroundedSmallGaps = ReadBool(document, toExitAt, inner, "requiresGroundedSmallGaps"),
            supportsGroundedSmallGaps = ReadBool(document, toExitAt, inner, "supportsGroundedSmallGaps"),
            requiresShotIgnoresTerrain = ReadBool(document, toExitAt, inner, "requiresShotIgnoresTerrain"),
            supportsShotIgnoresTerrain = ReadBool(document, toExitAt, inner, "supportsShotIgnoresTerrain"),
            requiresPhaseThroughWalls = ReadBool(document, toExitAt, inner, "requiresPhaseThroughWalls"),
            supportsPhaseThroughWalls = ReadBool(document, toExitAt, inner, "supportsPhaseThroughWalls"),
        };

        return limitations;
    }

    /// <summary>
    /// Where a field's line starts, searching forward from <paramref name="from"/>. The indent is part of
    /// the match, which is what keeps a nested field of the same name from answering for its parent.
    /// </summary>
    private static int FieldIndex(string document, int from, string indent, string name)
    {
        return document.IndexOf("\n" + indent + name + ":", from, StringComparison.Ordinal);
    }

    private static string Scalar(string document, int from, string indent, string name)
    {
        var at = FieldIndex(document, from, indent, name);
        if (at < 0) return null;

        var start = at + indent.Length + name.Length + 2;
        var end = document.IndexOf('\n', start);

        return (end < 0 ? document.Substring(start) : document.Substring(start, end - start)).Trim();
    }

    private static Int2D ReadInt2D(string document, int from, string indent, string name)
    {
        var at = FieldIndex(document, from, indent, name);
        if (at < 0) return Int2D.zero;

        var inner = indent + "  ";
        return new Int2D(ReadInt(document, at, inner, "x"), ReadInt(document, at, inner, "y"));
    }

    private static int ReadInt(string document, int from, string indent, string name)
    {
        return int.TryParse(Scalar(document, from, indent, name), out var value) ? value : 0;
    }

    private static float ReadFloat(string document, int from, string indent, string name)
    {
        return float.TryParse(Scalar(document, from, indent, name),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : 0f;
    }

    private static bool ReadBool(string document, int from, string indent, string name)
    {
        return ReadInt(document, from, indent, name) != 0;
    }

    private static bool IsAssigned(string document, string name)
    {
        var value = Scalar(document, 0, "  ", name);
        return value != null && value != "{fileID: 0}";
    }
}
