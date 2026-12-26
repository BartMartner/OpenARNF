using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// Hand-built maps, in the save game's own layout json. Player-made ones are files the map maker saves in the Maps
/// folder under persistentDataPath, known by path. Built-in ones ship read-only in StreamingAssets/Maps, known by
/// <see cref="BuiltInPrefix"/> and their name, since the install folder can move between runs.
/// </summary>
public static class CustomMaps
{
    public const string Extension = ".json";

    public const string BuiltInPrefix = "builtin:";

    public static string BuiltInFolder => Application.streamingAssetsPath + "/Maps";

    public static string Folder => Application.persistentDataPath + "/Maps";

    /// <summary>Every player-made map file, by name.</summary>
    public static List<string> Paths() => FilesIn(Folder);

    /// <summary>The id of every built-in map, by name.</summary>
    public static List<string> BuiltInIds() =>
        FilesIn(BuiltInFolder).Select(path => BuiltInPrefix + Path.GetFileNameWithoutExtension(path)).ToList();

    private static List<string> FilesIn(string folder)
    {
        if (!Directory.Exists(folder)) return new List<string>();
        return Directory.GetFiles(folder, "*" + Extension)
            .OrderBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool IsBuiltIn(string map) => map.StartsWith(BuiltInPrefix, StringComparison.Ordinal);

    /// <summary>The file behind a built-in map's id or a player-made map's path.</summary>
    public static string FilePath(string map) =>
        IsBuiltIn(map) ? Path.Combine(BuiltInFolder, map.Substring(BuiltInPrefix.Length) + Extension) : map;

    public static string DisplayName(string map) => Path.GetFileNameWithoutExtension(FilePath(map));

    /// <summary>The layout in a map, set up to play as a Normal or MegaMap run, or null if it cannot be read.</summary>
    public static RoomLayout Load(string map)
    {
        var path = FilePath(map);
        try
        {
            if (!File.Exists(path))
            {
                Debug.LogError($"Custom map not found: {path}");
                return null;
            }

            var layout = JsonConvert.DeserializeObject<RoomLayout>(File.ReadAllText(path), JsonSettings.write);
            if (layout == null || layout.roomAbstracts == null || layout.roomAbstracts.Count == 0)
            {
                Debug.LogError($"Custom map has no rooms: {path}");
                return null;
            }

            layout.password = null;
            if (layout.gameMode != GameMode.MegaMap) layout.gameMode = GameMode.Normal;
            return layout;
        }
        catch (Exception e)
        {
            Debug.LogError($"Custom map could not be read: {path}\n{e}");
            return null;
        }
    }
}
