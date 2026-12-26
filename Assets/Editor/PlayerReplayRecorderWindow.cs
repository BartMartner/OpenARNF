using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Records a player replay from a real controller: pick a course, station and items, press Record, play in the
/// Game view, then Stop &amp; Save. Verify replays the saved recording and checks it matches what was played exactly.
/// </summary>
public class PlayerReplayRecorderWindow : EditorWindow
{
    private static readonly string[] k_Prefabs = { "Assets/Prefabs/Player.prefab", "Assets/Prefabs/Deathmatch/DeathmatchPlayer.prefab" };

    [SerializeField] private string _name = "";
    [SerializeField] private string _scene = PlayerReplayBaselines.root + "Scenes/PlayerCourse.unity";
    [SerializeField] private string _station = "Runway";
    [SerializeField] private int _prefab;
    [SerializeField] private string _items = "";
    [SerializeField] private bool _wallJump = true;
    [SerializeField] private string _lastSaved = "";

    [MenuItem("MegaBeast/Player Replay/Recorder...")]
    public static void Open() => GetWindow<PlayerReplayRecorderWindow>("Player Replay Recorder");

    private void OnInspectorUpdate()
    {
        if (EditorApplication.isPlaying || PlayerReplayMenu.verifying) Repaint();
    }

    private void OnGUI()
    {
        var session = PlayerReplayLiveSession.current;
        if (EditorApplication.isPlaying && session != null)
        {
            DrawSession(session);
            return;
        }

        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawSetup();
        }

        DrawVerify();
    }

    private void DrawSetup()
    {
        _name = EditorGUILayout.TextField("Name", _name);

        var scenes = Directory.Exists(PlayerReplayBaselines.root + "Scenes")
            ? Directory.GetFiles(PlayerReplayBaselines.root + "Scenes", "*.unity").Select(p => p.Replace('\\', '/')).ToArray()
            : new string[0];
        var sceneIndex = EditorGUILayout.Popup("Course", Math.Max(0, Array.IndexOf(scenes, _scene)),
            scenes.Select(Path.GetFileNameWithoutExtension).ToArray());
        if (scenes.Length > 0) _scene = scenes[sceneIndex];

        using (new EditorGUILayout.HorizontalScope())
        {
            _station = EditorGUILayout.TextField(new GUIContent("Station", "A marker under Stations, or \"x,y\"."), _station);
            var picked = EditorGUILayout.Popup(-1, PlayerCourseBuilder.stationNames, GUILayout.Width(20));
            if (picked >= 0) _station = PlayerCourseBuilder.stationNames[picked];
        }

        _prefab = EditorGUILayout.Popup("Prefab", _prefab, k_Prefabs.Select(Path.GetFileNameWithoutExtension).ToArray());
        _items = EditorGUILayout.TextField(new GUIContent("Items", "MajorItem names separated by spaces."), _items);
        _wallJump = EditorGUILayout.Toggle("Wall Jump", _wallJump);

        var error = Validate();
        if (error != null) EditorGUILayout.HelpBox(error, MessageType.Info);
        EditorGUILayout.HelpBox("Play in the Game view (click it first so it has keyboard focus). Gamepad works too. " +
                                "The game runs at a fixed 60 fps; Stop & Save when done.", MessageType.None);

        using (new EditorGUI.DisabledScope(error != null))
        {
            if (GUILayout.Button("Record")) Record();
        }
    }

    private void DrawSession(PlayerReplayLiveSession session)
    {
        EditorGUILayout.LabelField("Recording", session.recording.name, EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Status", session.status);
        EditorGUILayout.LabelField("Frames", $"{session.frames} ({session.frames * session.recording.dt:0.0} s)");
        using (new EditorGUI.DisabledScope(!session.isRecording))
        {
            if (GUILayout.Button("Stop && Save", GUILayout.Height(30)))
            {
                _lastSaved = session.recording.name;
                session.Stop();
            }

            if (GUILayout.Button("Discard"))
            {
                _lastSaved = "";
                session.Discard();
            }
        }
    }

    private void DrawVerify()
    {
        if (string.IsNullOrEmpty(_lastSaved)) return;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Last saved", _lastSaved);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || PlayerReplayMenu.verifying ||
                                           !File.Exists(PlayerReplayBaselines.RecordingPath(_lastSaved))))
        {
            if (GUILayout.Button("Verify")) PlayerReplayMenu.Verify(_lastSaved);
        }

        var result = PlayerReplayMenu.verifyResult;
        if (result.Length > 0) EditorGUILayout.HelpBox(result, result.Contains("exactly. ") ? MessageType.Info : MessageType.Warning);
    }

    private string Validate()
    {
        if (string.IsNullOrWhiteSpace(_name)) return "Name the recording.";
        if (_name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || _name.Contains(' ')) return "The name must be a valid file name without spaces.";
        if (!File.Exists(_scene)) return "Pick a course scene.";
        if (string.IsNullOrWhiteSpace(_station)) return "Pick a station.";

        foreach (var item in Items())
        {
            if (!Enum.TryParse<MajorItem>(item, out _)) return $"'{item}' is not a MajorItem.";
        }

        return null;
    }

    private string[] Items() => _items.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

    private void Record()
    {
        if (File.Exists(PlayerReplayBaselines.RecordingPath(_name)) &&
            !EditorUtility.DisplayDialog("Overwrite recording?", $"{_name} already exists. Recording replaces it and its baseline.",
                "Overwrite", "Cancel"))
        {
            return;
        }

        var header = new PlayerReplayRecording
        {
            name = _name,
            scene = _scene,
            station = _station.Trim(),
            prefab = k_Prefabs[_prefab],
            wallJump = _wallJump
        };
        header.items.AddRange(Items());

        _lastSaved = _name;
        PlayerReplayMenu.Record(header);
    }
}
