using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Finds doors that keep the damage type the room authored but whose exit will not be offered Velocity.
///
/// <see cref="RoomTransitionTrigger.skipAssigningDoorDamageType"/> tells
/// <see cref="RoomTransitionTrigger.AssignExitAbstract"/> to leave the <see cref="Door"/> alone, so the
/// door keeps the immunities the room gave it instead of being recoloured to whatever the generator asked
/// for. That is the hidden door: a wall the player breaks through rather than a lock they open.
///
/// What the generator is allowed to ask of that door is a separate field on the same component,
/// <see cref="RoomTransitionTrigger.requiredExitLimitations"/>, and the two are authored one at a time. All
/// four door prefabs ship supportedDamageTypes as -5, which is everything except
/// <see cref="DamageType.Velocity"/> - right for an ordinary door and wrong for a door that skips, because
/// there the one damage type that opens the door is the one the exit refuses. Nothing notices: the room
/// imports, exports and plays, and the door is simply never placed where it can be used.
///
/// The edit made by hand in BuriedCity1x1HiddenDoorLeft01 was that field, -5 to 254. This is the second
/// pair of eyes for the rest of the corpus.
///
/// It scrapes scene text rather than opening scenes, for the reason set out in
/// <see cref="RoomSceneExitToggles"/> - opening all of them is minutes, and scraping the whole corpus is
/// seventeen seconds - and the same caveat applies: these are authored scalars on a component, which scene
/// yaml records exactly. The difference is that every RoomTransitionTrigger in the project lives inside a
/// door prefab, so a value here is a prefab default plus whatever the instance overrides, and both halves
/// have to be read.
/// </summary>
public static class DoorDamageTypeAudit
{
    public const string ScenesRoot = "Assets/Scenes/Rooms";

    /// <summary>One RoomTransitionTrigger inside a door prefab, with the values it ships.</summary>
    public sealed class DoorPrefab
    {
        public string assetPath;
        public string guid;

        /// <summary>The trigger's fileID inside the prefab, which is what an instance override targets.</summary>
        public string triggerAnchor;

        public bool skipAssigningDoorDamageType;
        public DamageType supportedDamageTypes;
        public Direction direction;
        public Int2D localGridPosition;

        public string name => Path.GetFileNameWithoutExtension(assetPath);
    }

    /// <summary>One door in one room scene, after the instance's overrides are laid over its prefab.</summary>
    public sealed class DoorAuthoring
    {
        public string sceneName;
        public string prefabName;
        public Direction direction;
        public Int2D localGridPosition;
        public bool skipAssigningDoorDamageType;
        public DamageType supportedDamageTypes;

        public override string ToString()
        {
            return $"{sceneName} {direction} at {localGridPosition} ({prefabName}) - skips assigning the " +
                   "door damage type, but requiredExitLimitations.supportedDamageTypes is " +
                   $"{(int)supportedDamageTypes}, which omits Velocity";
        }
    }

    // ---- the rule ------------------------------------------------------------------------------------

    /// <summary>
    /// Whether this door is the pairing that cannot work: the door keeps the damage type the room gave it,
    /// and the exit does not offer the damage type that opens it.
    ///
    /// Only Velocity is asked about. A skipping door is authored to be broken through, and
    /// <see cref="Constants.standardDoorImmunities"/> - Velocity - is what every door the generator
    /// recolours is immune to, so Velocity is the damage type the distinction is drawn on.
    /// </summary>
    public static bool ExitRefusesVelocity(DoorAuthoring door)
    {
        return door.skipAssigningDoorDamageType && !door.supportedDamageTypes.HasFlag(DamageType.Velocity);
    }

    public static List<DoorAuthoring> Findings(IEnumerable<DoorAuthoring> doors)
    {
        return doors.Where(ExitRefusesVelocity).ToList();
    }

    // ---- reading the prefabs -------------------------------------------------------------------------

    /// <summary>Every RoomTransitionTrigger authored in a prefab. Expected to be the four door prefabs.</summary>
    public static List<DoorPrefab> ReadDoorPrefabs()
    {
        var scriptGuid = GuidOf(typeof(RoomTransitionTrigger));
        var pattern = Encoding.ASCII.GetBytes(scriptGuid);
        var prefabs = new List<DoorPrefab>();

        foreach (var path in Directory.GetFiles("Assets", "*.prefab", SearchOption.AllDirectories))
        {
            var text = ReadIfItMentions(path, pattern);
            if (text == null) continue;

            var asset = path.Replace('\\', '/');
            prefabs.AddRange(ReadDoorPrefab(text, asset, AssetDatabase.AssetPathToGUID(asset), scriptGuid));
        }

        return prefabs;
    }

    /// <summary>Pulls the triggers out of one prefab's text. Public so the tests can hand it yaml.</summary>
    public static List<DoorPrefab> ReadDoorPrefab(string prefabText, string assetPath, string assetGuid,
        string scriptGuid)
    {
        prefabText = prefabText.Replace("\r\n", "\n");

        var key = ScriptKey + scriptGuid;
        var prefabs = new List<DoorPrefab>();
        var from = 0;

        while (true)
        {
            var found = prefabText.IndexOf(key, from, StringComparison.Ordinal);
            if (found < 0) break;

            from = found + key.Length;

            var document = DocumentAround(prefabText, found, out var anchor);
            if (anchor == null) continue;

            prefabs.Add(new DoorPrefab
            {
                assetPath = assetPath,
                guid = assetGuid,
                triggerAnchor = anchor,
                skipAssigningDoorDamageType = ReadInt(document, 0, "  ", "skipAssigningDoorDamageType") != 0,
                direction = (Direction)ReadInt(document, 0, "  ", "direction"),
                localGridPosition = ReadInt2D(document, 0, "  ", "localGridPosition"),
                supportedDamageTypes = (DamageType)ReadInt(document,
                    FieldIndex(document, 0, "  ", "requiredExitLimitations"), "    ", "supportedDamageTypes"),
            });
        }

        return prefabs;
    }

    // ---- reading the scenes --------------------------------------------------------------------------

    /// <summary>Every door in every scene under <paramref name="root"/>.</summary>
    public static List<DoorAuthoring> ReadAll(string root, IReadOnlyCollection<DoorPrefab> prefabs)
    {
        var patterns = prefabs.Select(p => p.guid).Distinct().Select(Encoding.ASCII.GetBytes).ToList();
        var doors = new List<DoorAuthoring>();

        foreach (var path in Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories))
        {
            var text = ReadIfItMentions(path, patterns);
            if (text == null) continue;

            doors.AddRange(ReadScene(text, Path.GetFileNameWithoutExtension(path), prefabs));
        }

        return doors;
    }

    /// <summary>
    /// The doors in one scene's text.
    ///
    /// Two serialisations are in the corpus. The template and greybox scenes predate Unity's prefab rewrite
    /// and file an instance as a <c>Prefab</c> document with an <c>m_ParentPrefab</c>; everything else is a
    /// <c>PrefabInstance</c> with an <c>m_SourcePrefab</c>. Both are read, because the templates are what a
    /// new room is copied from - a wrong value there is a wrong value in everything drawn from it, and no
    /// export ever looks at a template to complain about it.
    /// </summary>
    public static List<DoorAuthoring> ReadScene(string sceneText, string sceneName,
        IReadOnlyCollection<DoorPrefab> prefabs)
    {
        /* Three quarters of the room scenes are checked in with crlf endings, and every field below is
         * found by the newline and indent in front of it. */
        sceneText = sceneText.Replace("\r\n", "\n");

        var byGuid = prefabs.GroupBy(p => p.guid).ToDictionary(g => g.Key, g => g.ToList());
        var doors = new List<DoorAuthoring>();
        var from = 0;

        while (true)
        {
            var found = sceneText.IndexOf(InstanceHeader, from, StringComparison.Ordinal);
            if (found < 0) break;

            from = found + InstanceHeader.Length;

            var instance = DocumentAround(sceneText, from, out _);
            var source = SourcePrefabGuid(instance);

            if (source == null || !byGuid.TryGetValue(source, out var sourced)) continue;

            doors.AddRange(sourced.Select(prefab => ReadInstance(instance, sceneName, prefab)));
        }

        return doors;
    }

    /// <summary>One prefab instance's trigger: the prefab's values, with the instance's overrides applied.</summary>
    private static DoorAuthoring ReadInstance(string instance, string sceneName, DoorPrefab prefab)
    {
        var door = new DoorAuthoring
        {
            sceneName = sceneName,
            prefabName = prefab.name,
            direction = prefab.direction,
            localGridPosition = prefab.localGridPosition,
            skipAssigningDoorDamageType = prefab.skipAssigningDoorDamageType,
            supportedDamageTypes = prefab.supportedDamageTypes,
        };

        /* An override names both the component's fileID inside the prefab and the prefab that fileID
         * belongs to, and both have to match: one instance carries overrides for its Transform and its Door
         * in the same list, and "direction" is not a field only the trigger has. */
        var target = prefab.triggerAnchor + ", guid: " + prefab.guid;
        var from = 0;

        while (true)
        {
            var at = instance.IndexOf(TargetKey, from, StringComparison.Ordinal);
            if (at < 0) break;

            from = at + TargetKey.Length;

            var lineEnd = instance.IndexOf('\n', from);
            if (lineEnd < 0) break;

            if (string.CompareOrdinal(instance, from, target, 0, target.Length) != 0) continue;

            var path = Prefixed(instance, lineEnd + 1, "propertyPath:", out var pathEnd);
            if (path == null) continue;

            var value = Prefixed(instance, pathEnd + 1, "value:", out _);
            if (value == null) continue;

            Apply(door, path, value);
        }

        return door;
    }

    private static void Apply(DoorAuthoring door, string propertyPath, string value)
    {
        switch (propertyPath)
        {
            case "skipAssigningDoorDamageType":
                door.skipAssigningDoorDamageType = ParseInt(value) != 0;
                break;
            case "requiredExitLimitations.supportedDamageTypes":
                door.supportedDamageTypes = (DamageType)ParseInt(value);
                break;
            case "direction":
                door.direction = (Direction)ParseInt(value);
                break;
            case "localGridPosition.x":
                door.localGridPosition.x = ParseInt(value);
                break;
            case "localGridPosition.y":
                door.localGridPosition.y = ParseInt(value);
                break;
        }
    }

    // ---- blind spots ---------------------------------------------------------------------------------

    /// <summary>
    /// Scenes authoring a RoomTransitionTrigger directly rather than as a door prefab instance. None today,
    /// and the scrape would have no prefab to take defaults from if one appeared.
    /// </summary>
    public static List<string> ScenesWithLooseTriggers(string root)
    {
        var pattern = Encoding.ASCII.GetBytes(ScriptKey + GuidOf(typeof(RoomTransitionTrigger)));

        return Directory.GetFiles(root, "*.unity", SearchOption.AllDirectories)
            .Where(path => ReadIfItMentions(path, pattern) != null)
            .Select(Path.GetFileNameWithoutExtension)
            .ToList();
    }

    /// <summary>
    /// Prefabs holding a door prefab inside them. None today. One would reach a scene as a nested instance,
    /// whose overrides this scan would not find, so this is the tripwire rather than letting the audit
    /// quietly go part blind.
    /// </summary>
    public static List<string> PrefabsNestingDoors(IReadOnlyCollection<DoorPrefab> prefabs)
    {
        var own = new HashSet<string>(prefabs.Select(p => p.assetPath));
        var patterns = prefabs.Select(p => p.guid).Distinct().Select(Encoding.ASCII.GetBytes).ToList();

        return Directory.GetFiles("Assets", "*.prefab", SearchOption.AllDirectories)
            .Select(path => path.Replace('\\', '/'))
            .Where(path => !own.Contains(path))
            .Where(path => ReadIfItMentions(path, patterns) != null)
            .ToList();
    }

    // ---- running it ----------------------------------------------------------------------------------

    [MenuItem("MegaBeast/Layout Generation/Audit Door Damage Types")]
    public static void RunOverEveryRoom() => Run(ScenesRoot);

    /// <summary>
    /// The same audit over one folder of the Project window. A full pass decodes the whole scene corpus,
    /// which is over a gigabyte, so scoping it to what is being worked on is the difference between a check
    /// that gets run and one that does not.
    /// </summary>
    [MenuItem("MegaBeast/Layout Generation/Audit Door Damage Types in Selected Folder")]
    public static void RunOverSelectedFolder() => Run(SelectedFolder());

    [MenuItem("MegaBeast/Layout Generation/Audit Door Damage Types in Selected Folder", true)]
    private static bool AFolderIsSelected() => SelectedFolder() != null;

    private static string SelectedFolder()
    {
        return Selection.assetGUIDs
            .Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(AssetDatabase.IsValidFolder);
    }

    public static void Run(string root)
    {
        var prefabs = ReadDoorPrefabs();
        var doors = ReadAll(root, prefabs);
        var findings = Findings(doors);
        var skipping = doors.Count(door => door.skipAssigningDoorDamageType);

        var report = new StringBuilder();
        report.AppendLine($"Door damage type audit over {root}: {doors.Count} doors, {skipping} of them " +
                          $"skipping the assigned damage type, {findings.Count} " +
                          $"{(findings.Count == 1 ? "finding" : "findings")}.");

        report.AppendLine().AppendLine(
            $"--- Skips assigning, and its exit does not support Velocity: {findings.Count} ---");

        foreach (var finding in findings.OrderBy(finding => finding.sceneName))
        {
            report.AppendLine("    " + finding);
        }

        AppendBlindSpots(report, root, prefabs);

        Debug.Log(report.ToString());
    }

    private static void AppendBlindSpots(StringBuilder report, string root, List<DoorPrefab> prefabs)
    {
        report.AppendLine().AppendLine($"--- Door prefabs read: {prefabs.Count} ---");

        foreach (var prefab in prefabs.OrderBy(prefab => prefab.name))
        {
            var velocity = prefab.supportedDamageTypes.HasFlag(DamageType.Velocity) ? "supports" : "omits";
            report.AppendLine($"    {prefab.name}: skipAssigningDoorDamageType " +
                              $"{prefab.skipAssigningDoorDamageType}, supportedDamageTypes " +
                              $"{(int)prefab.supportedDamageTypes} ({velocity} Velocity)");
        }

        var loose = ScenesWithLooseTriggers(root);
        var nesting = PrefabsNestingDoors(prefabs);

        report.AppendLine().AppendLine("--- What the scrape cannot see ---");
        report.AppendLine($"    scenes authoring a trigger outside a door prefab: {loose.Count}");

        foreach (var scene in loose)
        {
            report.AppendLine("        " + scene);
        }

        report.AppendLine($"    prefabs holding a door prefab inside them: {nesting.Count}");

        foreach (var path in nesting)
        {
            report.AppendLine("        " + path);
        }
    }

    // ---- yaml ----------------------------------------------------------------------------------------

    private const string ScriptKey = "m_Script: {fileID: 11500000, guid: ";
    private const string Separator = "--- !u!";
    private const string InstanceHeader = "--- !u!1001 &";
    private const string TargetKey = "- target: {fileID: ";

    /// <summary>
    /// The file's text if one of the patterns appears in it, otherwise null. The corpus is over a gigabyte,
    /// so the test runs on the bytes.
    /// </summary>
    private static string ReadIfItMentions(string path, IReadOnlyCollection<byte[]> patterns)
    {
        var bytes = File.ReadAllBytes(path);
        var span = new ReadOnlySpan<byte>(bytes);

        foreach (var pattern in patterns)
        {
            if (span.IndexOf(pattern.AsSpan()) >= 0) return Encoding.UTF8.GetString(bytes);
        }

        return null;
    }

    private static string ReadIfItMentions(string path, byte[] pattern)
    {
        return ReadIfItMentions(path, new[] { pattern });
    }

    /// <summary>
    /// The one yaml document containing <paramref name="index"/>, bounded by its neighbours, and the anchor
    /// it is filed under - which is the fileID an instance override names.
    /// </summary>
    private static string DocumentAround(string text, int index, out string anchor)
    {
        anchor = null;

        var header = text.LastIndexOf(Separator, index, StringComparison.Ordinal);
        var start = 0;

        if (header >= 0)
        {
            var headerEnd = text.IndexOf('\n', header);
            start = headerEnd < 0 ? text.Length : headerEnd + 1;

            var amp = text.IndexOf('&', header);
            if (amp >= 0 && amp < start)
            {
                var end = amp + 1;
                while (end < text.Length && char.IsDigit(text[end])) end++;
                if (end > amp + 1) anchor = text.Substring(amp + 1, end - amp - 1);
            }
        }

        var next = text.IndexOf(Separator, index, StringComparison.Ordinal);

        return next < 0 ? text.Substring(start) : text.Substring(start, next - start);
    }

    /// <summary>Which prefab an instance document came from, in either serialisation.</summary>
    private static string SourcePrefabGuid(string instance)
    {
        return GuidAfter(instance, "\n  m_SourcePrefab:") ?? GuidAfter(instance, "\n  m_ParentPrefab:");
    }

    private static string GuidAfter(string text, string key)
    {
        const string GuidKey = "guid: ";

        var at = text.IndexOf(key, StringComparison.Ordinal);
        if (at < 0) return null;

        var guid = text.IndexOf(GuidKey, at, StringComparison.Ordinal);
        if (guid < 0) return null;

        guid += GuidKey.Length;
        var end = guid;
        while (end < text.Length && char.IsLetterOrDigit(text[end])) end++;

        return end > guid ? text.Substring(guid, end - guid) : null;
    }

    /// <summary>
    /// The line at <paramref name="start"/> with <paramref name="prefix"/> stripped, or null if it carries
    /// something else. A modification's propertyPath and value are the two lines after its target.
    /// </summary>
    private static string Prefixed(string text, int start, string prefix, out int lineEnd)
    {
        lineEnd = text.IndexOf('\n', start);
        if (lineEnd < 0) lineEnd = text.Length;

        var line = text.Substring(start, lineEnd - start).Trim();

        return line.StartsWith(prefix, StringComparison.Ordinal)
            ? line.Substring(prefix.Length).Trim()
            : null;
    }

    /// <summary>
    /// Where a field's line starts, searching forward from <paramref name="from"/>. The indent is part of
    /// the match, which is what keeps a nested field of the same name from answering for its parent.
    /// </summary>
    private static int FieldIndex(string document, int from, string indent, string name)
    {
        return from < 0
            ? -1
            : document.IndexOf("\n" + indent + name + ":", from, StringComparison.Ordinal);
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
        return ParseInt(Scalar(document, from, indent, name));
    }

    private static int ParseInt(string value)
    {
        return int.TryParse(value, out var parsed) ? parsed : 0;
    }

    private static string GuidOf(Type type)
    {
        /* Scoped on purpose. An unscoped t: filter walks every room scene and every atlas they draw from,
         * which is minutes in a project this size. */
        foreach (var guid in AssetDatabase.FindAssets("t:MonoScript " + type.Name, new[] { "Assets/Scripts" }))
        {
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            if (script != null && script.GetClass() == type) return guid;
        }

        throw new Exception($"No MonoScript found for {type.Name} - the audit cannot identify it in a scene");
    }
}
