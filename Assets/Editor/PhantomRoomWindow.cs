using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Edits the rooms <see cref="PhantomRoomTrial"/> tries, so a door can be placed by clicking the cell it
/// sits on rather than by writing "R@1" and remembering which row is row 0.
///
/// It is a front end over PhantomRooms.txt, not a store of its own. The file stays the single source of
/// truth: a headless sweep reads it with no editor involved, it diffs, and a row of the demand report's
/// authoring queue still pastes straight into it. Editing here and editing the file are the same edit.
///
/// Comments in the file are preserved through a load and save - they are the only place an experiment's
/// intent gets written down, and a window that silently ate them would cost more than it saved.
/// </summary>
public sealed class PhantomRoomWindow : EditorWindow
{
    private static string SpecPath => LayoutInfo.PathTo(PhantomRoomTrial.SpecFile);
    private static string ResultPath => LayoutInfo.PathTo("PhantomRoomTrial.txt");

    /// <summary>One cell of the door grid, big enough to hit without being a button the eye has to parse.</summary>
    private const float CellSize = 22f;

    private readonly List<PhantomSpec> _specs = new List<PhantomSpec>();

    /// <summary>
    /// The file's comment lines, kept in order with the line they preceded, so saving puts them back where
    /// they were rather than at the top.
    /// </summary>
    private readonly List<(int before, string text)> _comments = new List<(int, string)>();

    private Vector2 _scroll;
    private Vector2 _resultScroll;
    private int _layouts = 100;
    private string _result;
    private bool _dirty;

    [MenuItem("MegaBeast/Layout Generation/Phantom Rooms")]
    public static void Open()
    {
        var window = GetWindow<PhantomRoomWindow>("Phantom Rooms");
        window.minSize = new Vector2(460, 400);
        window.Load();
    }

    private void OnEnable()
    {
        if (_specs.Count == 0) Load();
    }

    private void Load()
    {
        _specs.Clear();
        _comments.Clear();
        _dirty = false;

        if (!File.Exists(SpecPath)) return;

        foreach (var raw in File.ReadAllLines(SpecPath))
        {
            var text = PhantomRoomTrial.StripComment(raw);

            if (text.Length == 0)
            {
                //blank lines and comments both land here; only comments are worth keeping
                if (raw.Trim().Length > 0) _comments.Add((_specs.Count, raw.TrimEnd()));
                continue;
            }

            if (PhantomSpec.TryParse(text, out var spec)) _specs.Add(spec);
            else Debug.LogWarning($"[phantom] skipped a line the window could not read: \"{raw.Trim()}\"");
        }

        ReadResult();
    }

    private void Save()
    {
        var lines = new List<string>();

        for (var i = 0; i <= _specs.Count; i++)
        {
            foreach (var comment in _comments.Where(c => c.before == i)) lines.Add(comment.text);
            if (i < _specs.Count) lines.Add(_specs[i].ToLine());
        }

        LayoutInfo.Write(PhantomRoomTrial.SpecFile, string.Join(Environment.NewLine, lines) + Environment.NewLine);
        _dirty = false;
    }

    private void ReadResult() => _result = File.Exists(ResultPath) ? File.ReadAllText(ResultPath) : null;

    private void OnGUI()
    {
        DrawToolbar();

        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        for (var i = 0; i < _specs.Count; i++)
        {
            if (DrawSpec(_specs[i], i)) { _specs.RemoveAt(i); _dirty = true; break; }
        }

        if (_specs.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "No rooms to try. Add one, or paste a row from the demand report's authoring queue into " +
                LayoutInfo.Describe(PhantomRoomTrial.SpecFile) + " - the two use the same spelling.",
                MessageType.Info);
        }

        EditorGUILayout.EndScrollView();

        DrawRunBar();
        DrawResult();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        if (GUILayout.Button("Add Room", EditorStyles.toolbarButton, GUILayout.Width(80)))
        {
            _specs.Add(new PhantomSpec { up = { 0 }, right = { 0 }, down = { 0 }, left = { 0 } });
            _dirty = true;
        }

        using (new EditorGUI.DisabledScope(!_dirty))
        {
            if (GUILayout.Button("Save", EditorStyles.toolbarButton, GUILayout.Width(60))) Save();
        }

        if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(60))) Load();

        GUILayout.FlexibleSpace();
        GUILayout.Label(_dirty ? "unsaved changes" : LayoutInfo.Describe(PhantomRoomTrial.SpecFile),
            EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();
    }

    /// <summary>Draws one room. Returns true when its remove button was hit.</summary>
    private bool DrawSpec(PhantomSpec spec, int index)
    {
        var remove = false;
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label($"{index + 1}.", GUILayout.Width(22));
        GUILayout.Label(spec.Label(), EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Remove", GUILayout.Width(64))) remove = true;
        EditorGUILayout.EndHorizontal();

        EditorGUI.BeginChangeCheck();

        EditorGUILayout.BeginHorizontal();
        spec.environment = (EnvironmentType)EditorGUILayout.EnumPopup(spec.environment, GUILayout.Width(110));

        var width = Mathf.Clamp(EditorGUILayout.IntField(spec.size.x, GUILayout.Width(30)), 1, 6);
        GUILayout.Label("x", GUILayout.Width(10));
        var height = Mathf.Clamp(EditorGUILayout.IntField(spec.size.y, GUILayout.Width(30)), 1, 6);

        GUILayout.Label("copies", GUILayout.Width(46));
        spec.copies = Mathf.Max(1, EditorGUILayout.IntField(spec.copies, GUILayout.Width(30)));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        if (width != spec.size.x || height != spec.size.y) Resize(spec, width, height);

        EditorGUILayout.BeginHorizontal();
        DrawDoorGrid(spec);
        GUILayout.Space(12);
        DrawDoorButtons(spec);
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        DrawPath(spec);

        if (EditorGUI.EndChangeCheck()) _dirty = true;

        EditorGUILayout.EndVertical();
        return remove;
    }

    /// <summary>
    /// The room as a grid with a door toggle on every edge cell, laid out the way the room is: the top row
    /// of toggles is the room's top side. Row 0 is the bottom, matching local grid positions, which is the
    /// convention this window exists to stop people having to hold in their head.
    /// </summary>
    private void DrawDoorGrid(PhantomSpec spec)
    {
        EditorGUILayout.BeginVertical(GUILayout.Width((spec.size.x + 2) * CellSize));

        for (var y = spec.size.y; y >= -1; y--)
        {
            EditorGUILayout.BeginHorizontal();

            for (var x = -1; x <= spec.size.x; x++)
            {
                //the four corners are outside every side
                var outsideX = x < 0 || x >= spec.size.x;
                var outsideY = y < 0 || y >= spec.size.y;

                if (outsideX && outsideY) { GUILayout.Space(CellSize); continue; }

                if (!outsideX && !outsideY)
                {
                    //the room's own cell - shown so the shape reads, never a door
                    GUI.Label(GUILayoutUtility.GetRect(CellSize, CellSize), GUIContent.none,
                        EditorStyles.helpBox);
                    continue;
                }

                var side = outsideY ? (y < 0 ? Direction.Down : Direction.Up) : (x < 0 ? Direction.Left : Direction.Right);
                var cell = outsideY ? x : y;
                DrawDoorToggle(spec, side, cell);
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// One door, cycling none - optional - required on each click. Required is drawn filled, because the
    /// difference matters: an optional door may be connected, a required one has to be or the room cannot
    /// be placed at all.
    /// </summary>
    private void DrawDoorToggle(PhantomSpec spec, Direction side, int cell)
    {
        var doors = Doors(spec, side);
        var present = doors.Contains(cell);
        var isRequired = spec.IsRequired(side, cell);
        var rect = GUILayoutUtility.GetRect(CellSize, CellSize);

        var previous = GUI.backgroundColor;
        if (isRequired) GUI.backgroundColor = new Color(1f, 0.6f, 0.2f);

        //the arrow says which way out, so a toggle reads without counting rows
        var label = present ? Arrow(side) : "";
        var clicked = GUI.Button(rect, label, isRequired ? RequiredStyle : EditorStyles.miniButton);
        GUI.backgroundColor = previous;

        if (!clicked) return;

        if (!present)
        {
            doors.Add(cell);
            doors.Sort();
        }
        else if (!isRequired)
        {
            spec.SetRequired(side, cell, true);
        }
        else
        {
            spec.SetRequired(side, cell, false);
            doors.Remove(cell);
        }

        _dirty = true;
    }

    /// <summary>Bold, so a required door is told apart by shape as well as by colour.</summary>
    private static GUIStyle RequiredStyle =>
        _requiredStyle ??= new GUIStyle(EditorStyles.miniButton) { fontStyle = FontStyle.Bold };

    private static GUIStyle _requiredStyle;

    private static string Arrow(Direction side)
    {
        switch (side)
        {
            case Direction.Up: return "↑";
            case Direction.Down: return "↓";
            case Direction.Left: return "←";
            default: return "→";
        }
    }

    private static List<int> Doors(PhantomSpec spec, Direction side)
    {
        switch (side)
        {
            case Direction.Up: return spec.up;
            case Direction.Right: return spec.right;
            case Direction.Down: return spec.down;
            default: return spec.left;
        }
    }

    private void DrawDoorButtons(PhantomSpec spec)
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(96));

        if (GUILayout.Button("All exits"))
        {
            Fill(spec.up, spec.size.x);
            Fill(spec.down, spec.size.x);
            Fill(spec.left, spec.size.y);
            Fill(spec.right, spec.size.y);
            spec.required.Clear();
            _dirty = true;
        }

        if (GUILayout.Button("Clear"))
        {
            spec.up.Clear();
            spec.right.Clear();
            spec.down.Clear();
            spec.left.Clear();
            spec.required.Clear();
            _dirty = true;
        }

        GUILayout.Label(spec.DoorLabel(), EditorStyles.miniLabel);
        GUILayout.Label("click: off, optional, required", EditorStyles.miniLabel);

        var required = spec.RequiredDoors().Count();
        if (required > PhantomSpec.MaxRequiredForPathExtension)
        {
            /*Worth saying here rather than letting the trial report 0.00 with no reason: past two, the room
             * is refused by path extension outright and can only arrive by replacement.*/
            EditorGUILayout.HelpBox($"{required} required doors - past " +
                                    $"{PhantomSpec.MaxRequiredForPathExtension}, path extension refuses " +
                                    "the room, so ReplaceRooms is the only way in. It will still get " +
                                    "placed; read its count against the report's replaced column.",
                MessageType.Warning);
        }

        EditorGUILayout.EndVertical();
    }

    private static void Fill(List<int> doors, int count)
    {
        doors.Clear();
        for (var cell = 0; cell < count; cell++) doors.Add(cell);
    }

    private void DrawPath(PhantomSpec spec)
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("traversal path", GUILayout.Width(90));

        using (new EditorGUI.DisabledScope(!spec.CanHavePath))
        {
            spec.path = (PhantomSpec.PathKind)EditorGUILayout.EnumPopup(
                spec.CanHavePath ? spec.path : PhantomSpec.PathKind.None, GUILayout.Width(80));

            if (spec.path == PhantomSpec.PathKind.Jump)
            {
                GUILayout.Label("jump", GUILayout.Width(34));
                spec.pathJump = Mathf.Max(0f, EditorGUILayout.FloatField(spec.pathJump, GUILayout.Width(40)));
            }
        }

        if (!spec.CanHavePath) GUILayout.Label("a 1x1 cannot be split", EditorStyles.miniLabel);
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }

    /// <summary>Keeps doors on cells the room still has after a resize, rather than silently holding invalid ones.</summary>
    private void Resize(PhantomSpec spec, int width, int height)
    {
        spec.size = new Int2D(width, height);
        spec.up.RemoveAll(cell => cell >= width);
        spec.down.RemoveAll(cell => cell >= width);
        spec.left.RemoveAll(cell => cell >= height);
        spec.right.RemoveAll(cell => cell >= height);
        spec.required.RemoveWhere(door => !spec.DoorsOn(door.side).Contains(door.cell));
        if (!spec.CanHavePath) spec.path = PhantomSpec.PathKind.None;
        _dirty = true;
    }

    private void DrawRunBar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label("layouts", EditorStyles.miniLabel, GUILayout.Width(50));
        _layouts = Mathf.Clamp(EditorGUILayout.IntField(_layouts, EditorStyles.toolbarTextField,
            GUILayout.Width(60)), 1, 10000);

        if (GUILayout.Button("100", EditorStyles.toolbarButton, GUILayout.Width(40))) _layouts = 100;
        if (GUILayout.Button("1000", EditorStyles.toolbarButton, GUILayout.Width(44))) _layouts = 1000;

        GUILayout.FlexibleSpace();

        using (new EditorGUI.DisabledScope(_specs.Count == 0))
        {
            if (GUILayout.Button("Run Trial", EditorStyles.toolbarButton, GUILayout.Width(80))) Run();
        }

        EditorGUILayout.EndHorizontal();

        if (_layouts >= 1000)
        {
            /*Two sweeps of a thousand is around five minutes with the editor's main thread blocked. The
             * progress bar can be cancelled, but headless is the better way to spend that time.*/
            EditorGUILayout.HelpBox(
                $"{_layouts} layouts runs twice - once without the phantoms - and blocks the editor for " +
                "minutes. Headless is kinder:\nUnity.exe -batchmode -quit -projectPath . -executeMethod " +
                "PhantomRoomTrial.Run1000", MessageType.Info);
        }
    }

    private void Run()
    {
        //the trial reads the file, so what is on screen has to be what is on disk before it starts
        Save();
        PhantomRoomTrial.Run(_layouts);
        ReadResult();
    }

    private void DrawResult()
    {
        if (string.IsNullOrEmpty(_result)) return;

        /*Only the placement table, which is what the window is for - whether the rooms on screen got used.
         * The repeat rates and the noise floor are a reading exercise, and they are in the file.*/
        var start = _result.IndexOf("--- were the phantoms used?", StringComparison.Ordinal);
        var text = start < 0 ? _result : _result.Substring(start);

        EditorGUILayout.LabelField("Last trial", EditorStyles.boldLabel);
        _resultScroll = EditorGUILayout.BeginScrollView(_resultScroll, GUILayout.Height(150));
        EditorGUILayout.TextArea(text, EditorStyles.label);
        EditorGUILayout.EndScrollView();

        //outside Assets, so there is no asset to open - hand it to whatever opens .txt
        if (GUILayout.Button("Open full report")) EditorUtility.OpenWithDefaultApp(ResultPath);
    }
}
