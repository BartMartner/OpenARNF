using System.IO;
using UnityEngine;

/// <summary>
/// The "Layout Info" folder at the repo root, where the layout tools put what they produce.
///
/// Outside Assets on purpose. These files are read by people, not by the game: nothing loads them at
/// runtime, and leaving them in Assets earns each one a .meta file, an importer pass and a place in the
/// asset database for no benefit. They are still checked in - a report's diff is the record of what an
/// authoring session or a generation change actually moved.
///
/// Test fixtures are the other thing and stay in Assets/Editor/Tests: LayoutGoldenBaseline.txt is asserted
/// against rather than read, so it belongs beside the test that asserts it.
/// </summary>
public static class LayoutInfo
{
    /// <summary>The folder itself. Application.dataPath is the Assets folder, so its parent is the project.</summary>
    public static string Folder =>
        Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Layout Info"));

    public static string PathTo(string fileName) => Path.Combine(Folder, fileName);

    /// <summary>Writes one file into the folder, creating it if this is the first thing to land there.</summary>
    public static string Write(string fileName, string contents)
    {
        Directory.CreateDirectory(Folder);
        var path = PathTo(fileName);
        File.WriteAllText(path, contents);
        return path;
    }

    /// <summary>The path as it reads in a log line - relative to the project, rather than the whole absolute path.</summary>
    public static string Describe(string fileName) => $"Layout Info/{fileName}";
}
