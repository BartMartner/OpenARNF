#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;

/// <summary>
/// Where recordings and baselines live, and which recordings the current test run blesses. The bless list sits in
/// SessionState so it survives the domain reload into play mode; PlayerReplayMenu sets it and clears it when the
/// run finishes.
/// </summary>
public static class PlayerReplayBaselines
{
    public const string root = "Assets/Tests/PlayMode/PlayerReplay/";
    public const string recordingsFolder = root + "Recordings";
    public const string baselinesFolder = root + "Baselines";
    public const string recordingSuffix = ".replay.txt";
    public const string baselineSuffix = ".digest.txt";
    public const string blessAll = "*";

    private const string k_BlessKey = "PlayerReplay.Bless";

    public static string RecordingPath(string name) => recordingsFolder + "/" + name + recordingSuffix;
    public static string BaselinePath(string name) => baselinesFolder + "/" + name + baselineSuffix;
    public static string outputFolder => Path.Combine(Path.GetTempPath(), "PlayerReplay");

    public static string[] RecordingNames()
    {
        if (!Directory.Exists(recordingsFolder)) return Array.Empty<string>();
        return Directory.GetFiles(recordingsFolder, "*" + recordingSuffix)
            .Select(f => Path.GetFileName(f).Substring(0, Path.GetFileName(f).Length - recordingSuffix.Length))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>"*" for every recording, otherwise names separated by ';'. Empty when not blessing.</summary>
    public static string blessing
    {
        get => SessionState.GetString(k_BlessKey, "");
        set
        {
            if (string.IsNullOrEmpty(value)) SessionState.EraseString(k_BlessKey);
            else SessionState.SetString(k_BlessKey, value);
        }
    }

    public static bool IsBlessing(string name)
    {
        var names = blessing;
        return names == blessAll || names.Split(';').Contains(name);
    }

    public static string SaveActual(string name, string digest)
    {
        Directory.CreateDirectory(outputFolder);
        var path = Path.Combine(outputFolder, name + ".actual" + baselineSuffix);
        File.WriteAllText(path, digest);
        return path;
    }

    public static void WriteBaseline(string name, string digest)
    {
        Directory.CreateDirectory(baselinesFolder);
        File.WriteAllText(BaselinePath(name), digest);
    }
}
#endif
