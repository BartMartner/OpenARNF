using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the map maker's panels into Assets/Scenes/MapMaker.unity and its row prefabs into
/// Assets/Prefabs/UI/MapMaker, and wires every reference the runtime views need. Rebuilding replaces the panels
/// and prefabs it made, along with any restyling done to them.
/// </summary>
public static class MapMakerSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/MapMaker.unity";
    private const string PrefabFolder = "Assets/Prefabs/UI/MapMaker";
    private const float ToolbarHeight = 48;
    private const float PaletteWidth = 360;
    private const float InspectorWidth = 400;
    private const float IssuesHeight = 200;
    private const float PaletteRowHeight = 56;
    private const float IssueRowHeight = 32;
    private const float ChoiceRowHeight = 28;

    private static readonly string[] Generated =
    {
        "Toolbar", "Room Palette", "Inspector", "Issues", "Map File Dialog", "New Map Dialog", "Confirm", "Choice Popup",
    };

    private sealed class Prefabs
    {
        public RectTransform choiceRow;
        public RectTransform paletteRow;
        public RectTransform issueRow;
        public ItemOrderRowView itemOrderRow;
        public GateEditorView gateEditor;
        public DoorRowView doorRow;
        public TextMeshProUGUI issueLine;
        public Image patternRegion;
    }

    [MenuItem("MegaBeast/Map Maker/Build Scene UI")]
    public static void BuildFromMenu()
    {
        if (!EditorUtility.DisplayDialog("Build Map Maker UI",
                "Rebuild the map maker's panels and row prefabs? Any restyling done to them is replaced; the control prefabs in " +
                MapMakerUIKit.ControlFolder + " are kept.", "Rebuild", "Cancel"))
        {
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    public static void Build()
    {
        BuildPrefabs();

        var scene = EditorSceneManager.OpenScene(ScenePath);
        var prefabs = LoadPrefabs();
        var screen = Object.FindAnyObjectByType<MapMakerScreen>();
        var mapView = Object.FindAnyObjectByType<MapView>();
        var canvas = mapView.GetComponentInParent<Canvas>().transform;

        foreach (var name in Generated)
        {
            var old = canvas.Find(name);
            if (old) Object.DestroyImmediate(old.gameObject);
        }

        var oldNotice = mapView.transform.Find("Notice");
        if (oldNotice) Object.DestroyImmediate(oldNotice.gameObject);

        Wire(screen, "_mapView", mapView);
        Wire(screen, "_toolbar", BuildToolbar(canvas));
        Wire(screen, "_palette", BuildPalette(canvas, prefabs));
        Wire(screen, "_inspector", BuildInspector(canvas, prefabs));
        Wire(screen, "_issues", BuildIssues(canvas, prefabs));
        Wire(screen, "_notice", BuildNotice(mapView.transform));
        Wire(screen, "_fileDialog", BuildFileDialog(canvas, prefabs));
        Wire(screen, "_newMapDialog", BuildNewMapDialog(canvas, prefabs));
        Wire(screen, "_confirm", BuildConfirm(canvas));
        BuildChoicePopup(canvas, prefabs);

        Lightmapping.SetLightingSettingsForScene(scene, null);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    /// <summary>Sets a serialized field, by name, on a component.</summary>
    public static void Wire(Object target, string field, object value)
    {
        var serialized = new SerializedObject(target);
        var property = serialized.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name} has no field {field}");

        switch (value)
        {
            case Object reference:
                property.objectReferenceValue = reference;
                break;
            case float number:
                property.floatValue = number;
                break;
            case int number:
                property.intValue = number;
                break;
            case Object[] references:
                property.arraySize = references.Length;
                for (var i = 0; i < references.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = references[i];
                break;
            default:
                throw new ArgumentException($"Cannot wire a {value?.GetType().Name ?? "null"} to {field}");
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    #region Prefabs

    private static void BuildPrefabs()
    {
        Directory.CreateDirectory(PrefabFolder);
        MapMakerUIKit.EnsureControlPrefabs();
        Save(ChoiceRow(), "Choice Row");
        Save(PaletteRow(), "Palette Row");
        Save(IssueRow(), "Issue Row");
        Save(ItemOrderRow(), "Item Order Row");
        var gateEditor = Save(GateEditor(), "Gate Editor").GetComponent<GateEditorView>();
        Save(IssueLine(), "Issue Line");
        Save(DoorRow(gateEditor), "Door Row");
        Save(PatternRegion(), "Pattern Region");
    }

    /// <summary>The saved row prefabs, loaded from disk, since opening a scene unloads the ones just saved.</summary>
    private static Prefabs LoadPrefabs()
    {
        T Load<T>(string name) where T : Component =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{name}.prefab").GetComponent<T>();

        return new Prefabs
        {
            choiceRow = Load<RectTransform>("Choice Row"),
            paletteRow = Load<RectTransform>("Palette Row"),
            issueRow = Load<RectTransform>("Issue Row"),
            itemOrderRow = Load<ItemOrderRowView>("Item Order Row"),
            gateEditor = Load<GateEditorView>("Gate Editor"),
            issueLine = Load<TextMeshProUGUI>("Issue Line"),
            doorRow = Load<DoorRowView>("Door Row"),
            patternRegion = Load<Image>("Pattern Region"),
        };
    }

    private static GameObject Save(GameObject root, string name)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{name}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static RectTransform Root(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        return (RectTransform)go.transform;
    }

    private static GameObject ChoiceRow()
    {
        var root = Root("Choice Row");
        var background = root.gameObject.AddComponent<Image>();
        var button = root.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        var label = MapMakerUIKit.Label(root, "Option");
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        MapMakerUIKit.Fill(label.rectTransform, 8, 8);

        var view = root.gameObject.AddComponent<ChoiceRowView>();
        Wire(view, "_background", background);
        Wire(view, "_label", label);
        Wire(view, "_button", button);
        return root.gameObject;
    }

    private static GameObject PaletteRow()
    {
        var root = Root("Palette Row");
        root.sizeDelta = new Vector2(340, PaletteRowHeight - 2);
        var background = root.gameObject.AddComponent<Image>();
        background.color = MapMakerUIKit.SectionColor;
        var button = root.gameObject.AddComponent<Button>();
        button.targetGraphic = background;

        var picture = MapMakerUIKit.Rect("Picture", root);
        picture.anchorMin = picture.anchorMax = new Vector2(0, 0.5f);
        picture.pivot = new Vector2(0, 0.5f);
        picture.anchoredPosition = new Vector2(6, 0);
        picture.sizeDelta = new Vector2(84, 48);
        var rawImage = picture.gameObject.AddComponent<RawImage>();
        rawImage.raycastTarget = false;

        var text = MapMakerUIKit.Rect("Text", root);
        MapMakerUIKit.Fill(text, 96, 6, 4, 4);
        MapMakerUIKit.Column(text, 0).spacing = 0;
        var title = MapMakerUIKit.Label(text, "Room name", LabelStyle.Subheading);
        title.name = "Title";
        title.textWrappingMode = TextWrappingModes.NoWrap;
        title.overflowMode = TextOverflowModes.Ellipsis;
        var detail = MapMakerUIKit.SmallLabel(text, "Environment · Type · Doors");
        detail.name = "Detail";
        detail.textWrappingMode = TextWrappingModes.NoWrap;
        detail.overflowMode = TextOverflowModes.Ellipsis;

        var view = root.gameObject.AddComponent<PaletteRowView>();
        Wire(view, "_background", background);
        Wire(view, "_picture", rawImage);
        Wire(view, "_title", title);
        Wire(view, "_detail", detail);
        Wire(view, "_button", button);
        return root.gameObject;
    }

    private static GameObject IssueRow()
    {
        var root = Root("Issue Row");
        var background = root.gameObject.AddComponent<Image>();
        background.color = MapMakerUIKit.SectionColor;
        var button = root.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        var colors = button.colors;
        colors.disabledColor = Color.white;
        button.colors = colors;

        var label = MapMakerUIKit.Label(root, "Severity  Room  Message", LabelStyle.Small);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        MapMakerUIKit.Fill(label.rectTransform, 8, 8, 2, 2);

        var view = root.gameObject.AddComponent<IssueRowView>();
        Wire(view, "_label", label);
        Wire(view, "_button", button);
        return root.gameObject;
    }

    private static GameObject ItemOrderRow()
    {
        var root = Root("Item Order Row");
        MapMakerUIKit.Row(root);
        MapMakerUIKit.Size(root, -1, MapMakerUIKit.RowHeight);

        var index = MapMakerUIKit.SmallLabel(root, "0");
        index.name = "Index";
        MapMakerUIKit.Size(index, 22, -1);
        var item = MapMakerUIKit.Choice(root);
        var placed = MapMakerUIKit.SmallLabel(root, "placed");
        placed.name = "Placed";
        MapMakerUIKit.Size(placed, 52, -1);
        var up = MapMakerUIKit.Button(root, "▲", 30);
        var down = MapMakerUIKit.Button(root, "▼", 30);
        var remove = MapMakerUIKit.Button(root, "X", 30);

        var view = root.gameObject.AddComponent<ItemOrderRowView>();
        Wire(view, "_index", index);
        Wire(view, "_item", item);
        Wire(view, "_placed", placed);
        Wire(view, "_up", up);
        Wire(view, "_down", down);
        Wire(view, "_remove", remove);
        return root.gameObject;
    }

    private static GameObject GateEditor()
    {
        var root = Root("Gate Editor");
        root.gameObject.AddComponent<Image>().color = MapMakerUIKit.SectionColor;
        MapMakerUIKit.Column(root);

        var title = MapMakerUIKit.Label(root, "Traversal path", LabelStyle.Heading);
        title.name = "Title";

        var damageRow = MapMakerUIKit.HorizontalRow(root, "Damage Type");
        MapMakerUIKit.FieldLabel(damageRow, "Damage type");
        var damage = MapMakerUIKit.Choice(damageRow);

        var jump = MapMakerUIKit.SmallLabel(root, "Jump none");
        jump.name = "Jump";

        var abilities = new Toggle[GatedAbilities.inRollOrder.Length];
        for (var i = 0; i < abilities.Length; i++) abilities[i] = MapMakerUIKit.Toggle(root, GatedAbilities.inRollOrder[i].ToString());

        var resistanceRow = MapMakerUIKit.HorizontalRow(root, "Resistance");
        MapMakerUIKit.FieldLabel(resistanceRow, "Resistance");
        var resistance = MapMakerUIKit.Choice(resistanceRow);

        var view = root.gameObject.AddComponent<GateEditorView>();
        Wire(view, "_title", title);
        Wire(view, "_damageRow", damageRow.gameObject);
        Wire(view, "_damage", damage);
        Wire(view, "_jump", jump);
        Wire(view, "_abilities", (Object[])abilities);
        Wire(view, "_resistanceRow", resistanceRow.gameObject);
        Wire(view, "_resistance", resistance);
        return root.gameObject;
    }

    private static Toggle[] EffectToggles(Transform parent, string title, EnvironmentalEffect[] effects)
    {
        MapMakerUIKit.Label(parent, title, LabelStyle.Subheading);
        var toggles = new Toggle[effects.Length];
        for (var i = 0; i < effects.Length; i++) toggles[i] = MapMakerUIKit.Toggle(parent, effects[i].ToString());
        return toggles;
    }

    private static GameObject DoorRow(GateEditorView gatePrefab)
    {
        var root = Root("Door Row");
        MapMakerUIKit.Column(root, 0);

        var row = MapMakerUIKit.HorizontalRow(root);
        var label = MapMakerUIKit.Label(row, "Up @ (0, 0)");
        label.name = "Door";
        MapMakerUIKit.Size(label, -1, -1, 1);
        var connect = MapMakerUIKit.Button(row, "Connect", 100);
        var gate = MapMakerUIKit.Button(row, "Gate", 64);
        var disconnect = MapMakerUIKit.Button(row, "X", 30);

        var describe = MapMakerUIKit.SmallLabel(root, "no gate");
        describe.name = "Gate Summary";

        var editor = (GateEditorView)PrefabUtility.InstantiatePrefab(gatePrefab, root);
        editor.gameObject.SetActive(false);

        var view = root.gameObject.AddComponent<DoorRowView>();
        Wire(view, "_label", label);
        Wire(view, "_connect", connect);
        Wire(view, "_gate", gate);
        Wire(view, "_disconnect", disconnect);
        Wire(view, "_describe", describe);
        Wire(view, "_gateEditor", editor);
        return root.gameObject;
    }

    private static GameObject PatternRegion()
    {
        var root = Root("Pattern Region");
        var fill = root.gameObject.AddComponent<Image>();
        fill.raycastTarget = false;

        var label = MapMakerUIKit.Label(root, "Environment", LabelStyle.Small);
        label.color = MapMakerUIKit.Text;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.gameObject.AddComponent<Shadow>().effectColor = Color.black;
        MapMakerUIKit.Fill(label.rectTransform, 2, 2, 2, 2);
        return root.gameObject;
    }

    private static GameObject IssueLine()
    {
        var label = MapMakerUIKit.Label(null, "Issue", LabelStyle.Small);
        label.name = "Issue Line";
        return label.gameObject;
    }

    #endregion

    #region Panels

    private static MapMakerToolbar BuildToolbar(Transform canvas)
    {
        var panel = MapMakerUIKit.Panel("Toolbar", canvas, MapMakerUIKit.PanelColor, false);
        MapMakerUIKit.Anchor(panel, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -ToolbarHeight), Vector2.zero);
        panel.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(MapMakerUIKit.Padding, MapMakerUIKit.Padding, 9, 9);

        var toolbar = panel.gameObject.AddComponent<MapMakerToolbar>();
        Wire(toolbar, "_new", MapMakerUIKit.Button(panel, "New"));
        Wire(toolbar, "_open", MapMakerUIKit.Button(panel, "Open"));
        Wire(toolbar, "_save", MapMakerUIKit.Button(panel, "Save"));
        Wire(toolbar, "_saveAs", MapMakerUIKit.Button(panel, "Save As"));
        Wire(toolbar, "_undo", MapMakerUIKit.Button(panel, "Undo"));
        Wire(toolbar, "_redo", MapMakerUIKit.Button(panel, "Redo"));
        Wire(toolbar, "_connectAll", MapMakerUIKit.Button(panel, "Connect All"));
        Wire(toolbar, "_stampExpected", MapMakerUIKit.Button(panel, "Stamp Expected"));
        Wire(toolbar, "_autoValidate", MapMakerUIKit.Toggle(panel, "Auto-validate"));
        Wire(toolbar, "_validate", MapMakerUIKit.Button(panel, "Validate"));
        Wire(toolbar, "_playtest", MapMakerUIKit.Button(panel, "Playtest"));
        Wire(toolbar, "_frame", MapMakerUIKit.Button(panel, "Frame"));
        Wire(toolbar, "_zoomOut", MapMakerUIKit.Button(panel, "-", 32));
        var zoom = MapMakerUIKit.SmallLabel(panel, "1x");
        zoom.name = "Zoom";
        Wire(toolbar, "_zoom", zoom);
        Wire(toolbar, "_zoomIn", MapMakerUIKit.Button(panel, "+", 32));
        MapMakerUIKit.Spacer(panel);
        var name = MapMakerUIKit.SmallLabel(panel, "untitled");
        name.name = "Map Name";
        name.textWrappingMode = TextWrappingModes.NoWrap;
        Wire(toolbar, "_name", name);
        Wire(toolbar, "_exit", MapMakerUIKit.Button(panel, "Exit"));
        return toolbar;
    }

    private static RoomPalette BuildPalette(Transform canvas, Prefabs prefabs)
    {
        var panel = MapMakerUIKit.Panel("Room Palette", canvas, MapMakerUIKit.PanelColor);
        MapMakerUIKit.Anchor(panel, Vector2.zero, new Vector2(0, 1), new Vector2(0, IssuesHeight), new Vector2(PaletteWidth, -ToolbarHeight));

        var palette = panel.gameObject.AddComponent<RoomPalette>();
        Wire(palette, "_search", MapMakerUIKit.InputField(panel, "Search rooms or doors"));
        Wire(palette, "_environment", MapMakerUIKit.Choice(panel));
        Wire(palette, "_type", MapMakerUIKit.Choice(panel));
        var sizeRow = MapMakerUIKit.HorizontalRow(panel, "Size");
        MapMakerUIKit.SmallLabel(sizeRow, "Size");
        Wire(palette, "_size", MapMakerUIKit.InputField(sizeRow, "e.g. 2x1"));
        var count = MapMakerUIKit.SmallLabel(panel, "rooms");
        count.name = "Count";
        Wire(palette, "_count", count);
        Wire(palette, "_list", MapMakerUIKit.VirtualList(panel, "Rooms", prefabs.paletteRow, PaletteRowHeight));
        return palette;
    }

    private static MapMakerInspector BuildInspector(Transform canvas, Prefabs prefabs)
    {
        var panel = MapMakerUIKit.Panel("Inspector", canvas, MapMakerUIKit.PanelColor);
        MapMakerUIKit.Anchor(panel, new Vector2(1, 0), Vector2.one, new Vector2(-InspectorWidth, IssuesHeight), new Vector2(0, -ToolbarHeight));
        var inspector = panel.gameObject.AddComponent<MapMakerInspector>();
        var content = MapMakerUIKit.ScrollView(panel, "Scroll", out _);

        var map = MapMakerUIKit.Section(content, "Map", "Map");
        var size = MapMakerUIKit.SmallLabel(map, "Size");
        size.name = "Size";
        Wire(inspector, "_size", size);
        var modeRow = MapMakerUIKit.HorizontalRow(map, "Game Mode");
        MapMakerUIKit.FieldLabel(modeRow, "Game mode");
        Wire(inspector, "_gameMode", MapMakerUIKit.Choice(modeRow));
        MapMakerUIKit.Label(map, "Item order", LabelStyle.Subheading);
        Wire(inspector, "_itemOrder", MapMakerUIKit.Stack(map, "Item Order"));
        Wire(inspector, "_itemOrderRowPrefab", prefabs.itemOrderRow);
        var itemButtons = MapMakerUIKit.HorizontalRow(map, "Item Buttons");
        Wire(inspector, "_addItem", MapMakerUIKit.Button(itemButtons, "Add Item"));
        Wire(inspector, "_fromRooms", MapMakerUIKit.Button(itemButtons, "From Rooms"));
        var walk = MapMakerUIKit.SmallLabel(map, "Walk");
        walk.name = "Walk";
        Wire(inspector, "_walk", walk);

        var noSelection = MapMakerUIKit.SmallLabel(content, "Select a room to edit it. Click a door to join it to the door facing it; " +
                                                             "click a joined door to gate it.");
        noSelection.name = "No Selection";
        Wire(inspector, "_noSelection", noSelection.gameObject);

        var roomRoot = MapMakerUIKit.Stack(content, "Room");
        Wire(inspector, "_room", roomRoot.gameObject);

        var room = MapMakerUIKit.Section(roomRoot, "Details", "Room name");
        Wire(inspector, "_roomName", room.Find("Title").GetComponent<TextMeshProUGUI>());
        Wire(inspector, "_kind", Named(MapMakerUIKit.SmallLabel(room, "Environment · Type · Doors"), "Kind"));
        Wire(inspector, "_position", Named(MapMakerUIKit.SmallLabel(room, "Position"), "Position"));
        Wire(inspector, "_firstReached", Named(MapMakerUIKit.SmallLabel(room, "First reached"), "First Reached"));

        var actions = MapMakerUIKit.HorizontalRow(room, "Actions");
        Wire(inspector, "_setStart", MapMakerUIKit.Button(actions, "Set Start"));
        Wire(inspector, "_delete", MapMakerUIKit.Button(actions, "Delete"));

        var tools = MapMakerUIKit.HorizontalRow(room, "Generator Tools");
        var reroll = MapMakerUIKit.Button(tools, "Re-roll (00)");
        Wire(inspector, "_reroll", reroll);
        Wire(inspector, "_rerollLabel", reroll.GetComponentInChildren<TextMeshProUGUI>());
        Wire(inspector, "_anyEnvironment", MapMakerUIKit.Toggle(tools, "Any env"));
        var connectTo = MapMakerUIKit.Button(tools, "Pick a room...");
        Wire(inspector, "_connectTo", connectTo);
        Wire(inspector, "_connectToLabel", connectTo.GetComponentInChildren<TextMeshProUGUI>());
        Wire(inspector, "_swapFor", MapMakerUIKit.Choice(room));

        Wire(inspector, "_environmentStart", MapMakerUIKit.Toggle(room, "Environment start"));
        var itemRow = MapMakerUIKit.HorizontalRow(room, "Major Item");
        MapMakerUIKit.FieldLabel(itemRow, "Major item");
        Wire(inspector, "_majorItemRow", itemRow.gameObject);
        Wire(inspector, "_majorItem", MapMakerUIKit.Choice(itemRow));

        Wire(inspector, "_traversalEnvironments", (Object[])EffectToggles(room, "Traversal environment", MapMakerInspector.TraversalEnvironments));
        Wire(inspector, "_roomEffects", (Object[])EffectToggles(room, "Room effect", MapMakerInspector.RoomEffects));

        var expectedRow = MapMakerUIKit.HorizontalRow(room, "Expected Items");
        Wire(inspector, "_expectedLabel", MapMakerUIKit.FieldLabel(expectedRow, "Expected items", 220));
        Wire(inspector, "_expected", MapMakerUIKit.InputField(expectedRow, "", 80));
        Wire(inspector, "_altTileset", MapMakerUIKit.Toggle(room, "Alt tileset"));
        var paletteRow = MapMakerUIKit.HorizontalRow(room, "Alt Palette");
        MapMakerUIKit.FieldLabel(paletteRow, "Alt palette", 220);
        Wire(inspector, "_altPalette", MapMakerUIKit.InputField(paletteRow, "", 80));

        Wire(inspector, "_paths", MapMakerUIKit.Stack(roomRoot, "Traversal Paths"));
        Wire(inspector, "_gatePrefab", prefabs.gateEditor);

        var doors = MapMakerUIKit.Section(roomRoot, "Doors", "Doors");
        Wire(inspector, "_doors", MapMakerUIKit.Stack(doors, "Door List"));
        Wire(inspector, "_doorPrefab", prefabs.doorRow);

        var issues = MapMakerUIKit.Section(roomRoot, "Issues", "Issues");
        Wire(inspector, "_issuesSection", issues.gameObject);
        Wire(inspector, "_issues", MapMakerUIKit.Stack(issues, "Issue List"));
        Wire(inspector, "_issueLinePrefab", prefabs.issueLine);
        return inspector;
    }

    private static IssuesPanel BuildIssues(Transform canvas, Prefabs prefabs)
    {
        var panel = MapMakerUIKit.Panel("Issues", canvas, MapMakerUIKit.PanelColor);
        MapMakerUIKit.Anchor(panel, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, IssuesHeight));
        var issues = panel.gameObject.AddComponent<IssuesPanel>();
        var summary = MapMakerUIKit.Label(panel, "Validation", LabelStyle.Subheading);
        summary.name = "Summary";
        Wire(issues, "_summary", summary);
        Wire(issues, "_list", MapMakerUIKit.VirtualList(panel, "Issue List", prefabs.issueRow, IssueRowHeight));
        return issues;
    }

    private static TextMeshProUGUI BuildNotice(Transform viewport)
    {
        var notice = MapMakerUIKit.Label(viewport, "Notice", LabelStyle.Subheading);
        notice.name = "Notice";
        notice.alignment = TextAlignmentOptions.Top;
        MapMakerUIKit.Anchor(notice.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(0, -60), new Vector2(0, -12));
        notice.gameObject.AddComponent<Shadow>().effectColor = Color.black;
        return notice;
    }

    /// <summary>A darkened full-screen blocker with a centred box of the given width, sized to what it holds.</summary>
    private static RectTransform ModalBox(Transform canvas, string name, float width, out RectTransform blocker)
    {
        blocker = MapMakerUIKit.Fill(MapMakerUIKit.Rect(name, canvas));
        blocker.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.6f);

        var box = MapMakerUIKit.Panel("Dialog", blocker, MapMakerUIKit.PanelColor);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(width, 0);
        box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return box;
    }

    private static MapFileDialog BuildFileDialog(Transform canvas, Prefabs prefabs)
    {
        var box = ModalBox(canvas, "Map File Dialog", 560, out var blocker);
        var dialog = blocker.gameObject.AddComponent<MapFileDialog>();

        var title = MapMakerUIKit.Label(box, "Open map", LabelStyle.Heading);
        title.name = "Title";
        var list = MapMakerUIKit.VirtualList(box, "Maps", prefabs.choiceRow, ChoiceRowHeight);
        MapMakerUIKit.Size(list, -1, 360);
        var nameRow = MapMakerUIKit.HorizontalRow(box, "Name");
        MapMakerUIKit.FieldLabel(nameRow, "Name", 80);
        var name = MapMakerUIKit.InputField(nameRow, "Map name");

        var row = MapMakerUIKit.HorizontalRow(box, "Buttons");
        MapMakerUIKit.Spacer(row);
        var cancel = MapMakerUIKit.Button(row, "Cancel", 120);
        var confirm = MapMakerUIKit.Button(row, "Open", 120);

        Wire(dialog, "_title", title);
        Wire(dialog, "_list", list);
        Wire(dialog, "_name", name);
        Wire(dialog, "_confirm", confirm);
        Wire(dialog, "_confirmLabel", confirm.GetComponentInChildren<TextMeshProUGUI>());
        Wire(dialog, "_cancel", cancel);
        blocker.gameObject.SetActive(false);
        return dialog;
    }

    private static NewMapDialog BuildNewMapDialog(Transform canvas, Prefabs prefabs)
    {
        const float stepsWidth = 520;
        const float previewWidth = 500;
        const float previewHeight = 440;

        var box = ModalBox(canvas, "New Map Dialog", 560, out var blocker);
        var dialog = blocker.gameObject.AddComponent<NewMapDialog>();
        Wire(dialog, "_box", box);
        Wire(dialog, "_title", MapMakerUIKit.Label(box, "New map", LabelStyle.Heading));

        var body = MapMakerUIKit.Rect("Body", box);
        MapMakerUIKit.Row(body).childAlignment = TextAnchor.UpperLeft;

        var steps = MapMakerUIKit.Stack(body, "Steps");
        MapMakerUIKit.Size(steps, stepsWidth, -1);

        var order = MapMakerUIKit.Stack(steps, "Item Order Page");
        order.GetComponent<VerticalLayoutGroup>().spacing = MapMakerUIKit.Spacing;
        var modeRow = MapMakerUIKit.HorizontalRow(order, "Game Mode");
        MapMakerUIKit.FieldLabel(modeRow, "Game mode");
        Wire(dialog, "_mode", MapMakerUIKit.Choice(modeRow));
        var orderHeader = MapMakerUIKit.HorizontalRow(order, "Item Order Header");
        var orderLabel = MapMakerUIKit.Label(orderHeader, "Item order", LabelStyle.Subheading);
        MapMakerUIKit.Size(orderLabel, -1, -1, 1);
        Wire(dialog, "_rollItems", MapMakerUIKit.Button(orderHeader, "Roll"));
        Wire(dialog, "_itemOrder", MapMakerUIKit.Stack(order, "Item Order"));
        Wire(dialog, "_itemOrderRowPrefab", prefabs.itemOrderRow);
        Wire(dialog, "_orderPage", order.gameObject);

        var layout = MapMakerUIKit.Stack(steps, "Layout Page");
        layout.GetComponent<VerticalLayoutGroup>().spacing = MapMakerUIKit.Spacing;
        MapMakerUIKit.Label(layout, "Pick a layout pattern", LabelStyle.Subheading);
        var patterns = MapMakerUIKit.VirtualList(layout, "Patterns", prefabs.choiceRow, ChoiceRowHeight);
        MapMakerUIKit.Size(patterns, -1, previewHeight - 40);
        Wire(dialog, "_patternList", patterns);
        Wire(dialog, "_layoutPage", layout.gameObject);

        var environments = MapMakerUIKit.Stack(steps, "Environment Page");
        environments.GetComponent<VerticalLayoutGroup>().spacing = MapMakerUIKit.Spacing;
        MapMakerUIKit.Label(environments, "Pick the environment in each slot", LabelStyle.Subheading);
        var choices = new Object[EnvironmentSlots.Pairs.Length];
        var labels = new Object[EnvironmentSlots.Pairs.Length];
        for (var i = 0; i < choices.Length; i++)
        {
            var (first, second) = EnvironmentSlots.Pairs[i];
            var row = MapMakerUIKit.HorizontalRow(environments, $"{first} Slot");
            labels[i] = MapMakerUIKit.FieldLabel(row, $"{EnvironmentSlots.Name(first)} / {EnvironmentSlots.Name(second)}", 260);
            choices[i] = MapMakerUIKit.Choice(row);
        }

        Wire(dialog, "_environments", choices);
        Wire(dialog, "_environmentLabels", labels);
        Wire(dialog, "_environmentPage", environments.gameObject);

        Wire(dialog, "_preview", BuildPatternPreview(body, prefabs, previewWidth, previewHeight));

        var buttons = MapMakerUIKit.HorizontalRow(box, "Buttons");
        Wire(dialog, "_cancel", MapMakerUIKit.Button(buttons, "Cancel", 120));
        MapMakerUIKit.Spacer(buttons);
        Wire(dialog, "_blank", MapMakerUIKit.Button(buttons, "Blank Map", 140));
        Wire(dialog, "_back", MapMakerUIKit.Button(buttons, "Back", 120));
        Wire(dialog, "_next", MapMakerUIKit.Button(buttons, "Next", 120));
        Wire(dialog, "_generate", MapMakerUIKit.Button(buttons, "Generate", 140));

        blocker.gameObject.SetActive(false);
        return dialog;
    }

    private static PatternPreview BuildPatternPreview(Transform parent, Prefabs prefabs, float width, float height)
    {
        const float captionHeight = 24;

        var root = MapMakerUIKit.Rect("Pattern Preview", parent);
        root.gameObject.AddComponent<Image>().color = MapMakerUIKit.Field;
        MapMakerUIKit.Size(root, width, height);
        var preview = root.gameObject.AddComponent<PatternPreview>();

        var area = MapMakerUIKit.Fill(MapMakerUIKit.Rect("Area", root), 8, 8, 8, captionHeight + 8);
        var bounds = MapMakerUIKit.Rect("Bounds", area);
        bounds.gameObject.AddComponent<Image>().color = MapMakerUIKit.Background;

        var placeholder = MapMakerUIKit.Label(area, "Random pattern", LabelStyle.Subheading);
        placeholder.name = "Placeholder";
        placeholder.alignment = TextAlignmentOptions.Center;
        MapMakerUIKit.Fill(placeholder.rectTransform, 24, 24);

        var caption = MapMakerUIKit.Label(root, "Pattern", LabelStyle.Small);
        caption.name = "Caption";
        caption.alignment = TextAlignmentOptions.Center;
        MapMakerUIKit.Anchor(caption.rectTransform, Vector2.zero, new Vector2(1, 0), new Vector2(8, 4), new Vector2(-8, captionHeight + 4));

        Wire(preview, "_area", area);
        Wire(preview, "_bounds", bounds);
        Wire(preview, "_regionPrefab", prefabs.patternRegion);
        Wire(preview, "_placeholder", placeholder);
        Wire(preview, "_caption", caption);
        return preview;
    }

    private static ConfirmDialog BuildConfirm(Transform canvas)
    {
        var blocker = MapMakerUIKit.Fill(MapMakerUIKit.Rect("Confirm", canvas));
        blocker.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.6f);
        var dialog = blocker.gameObject.AddComponent<ConfirmDialog>();

        var box = MapMakerUIKit.Panel("Dialog", blocker, MapMakerUIKit.PanelColor);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(520, 0);
        box.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var question = MapMakerUIKit.Label(box, "Question?");
        question.name = "Question";
        var row = MapMakerUIKit.HorizontalRow(box, "Buttons");
        MapMakerUIKit.Spacer(row);
        var cancel = MapMakerUIKit.Button(row, "Cancel", 120);
        var confirm = MapMakerUIKit.Button(row, "Confirm", 120);

        Wire(dialog, "_question", question);
        Wire(dialog, "_confirm", confirm);
        Wire(dialog, "_confirmLabel", confirm.GetComponentInChildren<TextMeshProUGUI>());
        Wire(dialog, "_cancel", cancel);
        blocker.gameObject.SetActive(false);
        return dialog;
    }

    private static void BuildChoicePopup(Transform canvas, Prefabs prefabs)
    {
        var blocker = MapMakerUIKit.Fill(MapMakerUIKit.Rect("Choice Popup", canvas));
        var closeImage = blocker.gameObject.AddComponent<Image>();
        closeImage.color = Color.clear;
        var close = blocker.gameObject.AddComponent<Button>();
        close.targetGraphic = closeImage;
        var popup = blocker.gameObject.AddComponent<ChoicePopup>();

        var panel = MapMakerUIKit.Panel("Panel", blocker, MapMakerUIKit.PanelColor);
        panel.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(4, 4, 4, 4);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0, 1);
        panel.sizeDelta = new Vector2(320, 400);

        var filter = MapMakerUIKit.InputField(panel, "Filter");
        var list = MapMakerUIKit.VirtualList(panel, "Options", prefabs.choiceRow, ChoiceRowHeight);

        Wire(popup, "_panel", panel);
        Wire(popup, "_filter", filter);
        Wire(popup, "_list", list);
        Wire(popup, "_closeArea", close);
        Wire(popup, "_rowHeight", ChoiceRowHeight);
        blocker.gameObject.SetActive(false);
    }

    private static TextMeshProUGUI Named(TextMeshProUGUI label, string name)
    {
        label.name = name;
        return label;
    }

    #endregion
}
