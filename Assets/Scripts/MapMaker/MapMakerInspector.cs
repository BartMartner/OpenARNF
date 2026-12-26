using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The panel down the right of the map maker: the map's settings and item order, then the selected room - its
/// details, generator tools, fields, the gate on each traversal path, its doors with the selected door's gate,
/// and its issues. Refreshed in place whenever the layout or the selection changes; rows for the item order,
/// paths, doors and issues are pooled.
/// </summary>
public sealed class MapMakerInspector : MonoBehaviour
{
    [Header("Map")]
    [SerializeField] private TextMeshProUGUI _size;
    [SerializeField] private ChoiceButton _gameMode;
    [SerializeField] private RectTransform _itemOrder;
    [SerializeField] private ItemOrderRowView _itemOrderRowPrefab;
    [SerializeField] private Button _addItem;
    [SerializeField] private Button _fromRooms;
    [SerializeField] private TextMeshProUGUI _walk;

    [Header("Room")]
    [SerializeField] private GameObject _noSelection;
    [SerializeField] private GameObject _room;
    [SerializeField] private TextMeshProUGUI _roomName;
    [SerializeField] private TextMeshProUGUI _kind;
    [SerializeField] private TextMeshProUGUI _position;
    [SerializeField] private TextMeshProUGUI _firstReached;
    [SerializeField] private Button _setStart;
    [SerializeField] private Button _delete;
    [SerializeField] private Button _reroll;
    [SerializeField] private TextMeshProUGUI _rerollLabel;
    [SerializeField] private Toggle _anyEnvironment;
    [SerializeField] private Button _connectTo;
    [SerializeField] private TextMeshProUGUI _connectToLabel;
    [SerializeField] private ChoiceButton _swapFor;
    [SerializeField] private Toggle _environmentStart;
    [SerializeField] private GameObject _majorItemRow;
    [SerializeField] private ChoiceButton _majorItem;
    [Tooltip("One toggle per effect in TraversalEnvironments, in that order.")]
    [SerializeField] private Toggle[] _traversalEnvironments = Array.Empty<Toggle>();
    [Tooltip("One toggle per effect in RoomEffects, in that order.")]
    [SerializeField] private Toggle[] _roomEffects = Array.Empty<Toggle>();
    [SerializeField] private TextMeshProUGUI _expectedLabel;
    [SerializeField] private TMP_InputField _expected;
    [SerializeField] private Toggle _altTileset;
    [SerializeField] private TMP_InputField _altPalette;

    [Header("Paths, doors and issues")]
    [SerializeField] private RectTransform _paths;
    [SerializeField] private GateEditorView _gatePrefab;
    [SerializeField] private RectTransform _doors;
    [SerializeField] private DoorRowView _doorPrefab;
    [SerializeField] private GameObject _issuesSection;
    [SerializeField] private RectTransform _issues;
    [SerializeField] private TextMeshProUGUI _issueLinePrefab;
    [SerializeField] private Color _error = new(1f, 0.47f, 0.4f);
    [SerializeField] private Color _warning = new(1f, 0.8f, 0.33f);
    [SerializeField] private Color _info = new(0.6f, 0.62f, 0.66f);

    public static readonly GameMode[] Modes = { GameMode.Normal, GameMode.MegaMap };
    /// <summary>Effects that change how a room can be traversed, and the resistances a gate can require.</summary>
    public static readonly EnvironmentalEffect[] TraversalEnvironments =
    {
        EnvironmentalEffect.Heat, EnvironmentalEffect.Darkness, EnvironmentalEffect.Confusion, EnvironmentalEffect.Underwater,
    };

    /// <summary>Effects that only change how a room looks.</summary>
    public static readonly EnvironmentalEffect[] RoomEffects =
    {
        EnvironmentalEffect.Fog, EnvironmentalEffect.Strobe, EnvironmentalEffect.Pulse,
    };

    private static readonly MajorItem[] MajorItems = (MajorItem[])Enum.GetValues(typeof(MajorItem));
    private static readonly List<string> ModeNames = Modes.Select(m => m.ToString()).ToList();
    private static readonly List<string> MajorItemNames = MajorItems.Select(m => m.ToString()).ToList();

    private MapMakerScreen _screen;
    private UIPool<ItemOrderRowView> _itemOrderRows;
    private UIPool<GateEditorView> _pathRows;
    private UIPool<DoorRowView> _doorRows;
    private UIPool<TextMeshProUGUI> _issueLines;
    private List<string> _traversalItemNames;

    private int _drawnVersion = -1;
    private RoomAbstract _drawnRoom;
    private ExitAbstract _drawnExit;
    private RoomAbstract _drawnConnectFrom;
    private bool _drawnAnyEnvironment;

    private MapMakerSession session => _screen.session;
    private RoomLayout layout => _screen.session.layout;

    /// <summary>The selected room, read when a control is used rather than when it was set up.</summary>
    private RoomAbstract room => session.selected;

    public void Init(MapMakerScreen screen)
    {
        _screen = screen;
        _itemOrderRows = new UIPool<ItemOrderRowView>(_itemOrderRowPrefab, _itemOrder);
        _pathRows = new UIPool<GateEditorView>(_gatePrefab, _paths);
        _doorRows = new UIPool<DoorRowView>(_doorPrefab, _doors);
        _issueLines = new UIPool<TextMeshProUGUI>(_issueLinePrefab, _issues);
        _traversalItemNames = session.traversalItemChoices.Select(c => c.ToString()).ToList();

        _addItem.onClick.AddListener(() =>
        {
            var choices = session.traversalItemChoices;
            if (choices.Length == 0) return;
            var order = layout.itemOrder ?? new List<MajorItem>();
            var next = choices.FirstOrDefault(c => !order.Contains(c));
            session.EditItemOrder(o => o.Add(next));
        });
        _fromRooms.onClick.AddListener(session.ItemOrderFromRooms);

        _setStart.onClick.AddListener(() => session.SetStartingRoom(room));
        _delete.onClick.AddListener(() => session.DeleteRoom(room));
        _reroll.onClick.AddListener(() =>
        {
            if (!session.ReRoll(room, null, _screen.rerollAnyEnvironment)) _screen.Notify("No other scene fits this slot");
        });
        _anyEnvironment.onValueChanged.AddListener(on => _screen.rerollAnyEnvironment = on);
        _connectTo.onClick.AddListener(() => _screen.connectFrom = _screen.connectFrom == room ? null : room);

        _environmentStart.onValueChanged.AddListener(on => session.Edit(() => room.isEnvironmentStart = on));
        ListenToEffects(_traversalEnvironments, TraversalEnvironments);
        ListenToEffects(_roomEffects, RoomEffects);

        _expected.onEndEdit.AddListener(text =>
        {
            var max = Math.Max(0, layout.itemOrder?.Count ?? 0);
            if (int.TryParse(text, out var value) && value != room.expectedCapabilitiesIndex)
                session.Edit(() => room.expectedCapabilitiesIndex = Mathf.Clamp(value, 0, max));
            else _expected.SetTextWithoutNotify(room.expectedCapabilitiesIndex.ToString());
        });
        _altTileset.onValueChanged.AddListener(on => session.Edit(() => room.useAltTileset = on));
        _altPalette.onEndEdit.AddListener(text =>
        {
            if (int.TryParse(text, out var value) && value != room.altPalette) session.Edit(() => room.altPalette = value);
            else _altPalette.SetTextWithoutNotify(room.altPalette.ToString());
        });
    }

    private void ListenToEffects(Toggle[] toggles, EnvironmentalEffect[] effects)
    {
        for (var i = 0; i < toggles.Length && i < effects.Length; i++)
        {
            var flag = effects[i];
            toggles[i].onValueChanged.AddListener(on => session.Edit(() =>
                room.environmentalEffect = on ? room.environmentalEffect | flag : room.environmentalEffect & ~flag));
        }
    }

    private static void ShowEffects(Toggle[] toggles, EnvironmentalEffect[] effects, EnvironmentalEffect value)
    {
        for (var i = 0; i < toggles.Length && i < effects.Length; i++) toggles[i].SetIsOnWithoutNotify(value.HasFlag(effects[i]));
    }

    private void LateUpdate()
    {
        if (_screen == null) return;

        var layoutChanged = _drawnVersion != session.version;
        var roomChanged = layoutChanged || _drawnRoom != session.selected || _drawnExit != session.selectedExit ||
                          _drawnConnectFrom != _screen.connectFrom || _drawnAnyEnvironment != _screen.rerollAnyEnvironment;

        _drawnVersion = session.version;
        _drawnRoom = session.selected;
        _drawnExit = session.selectedExit;
        _drawnConnectFrom = _screen.connectFrom;
        _drawnAnyEnvironment = _screen.rerollAnyEnvironment;

        if (layoutChanged) RefreshMap();
        if (roomChanged) RefreshRoom();
    }

    #region Map

    private void RefreshMap()
    {
        _size.text = $"Size {layout.width} x {layout.height}";
        _gameMode.Set(ModeNames, Math.Max(0, Array.IndexOf(Modes, layout.gameMode)),
            i => session.Edit(() => layout.gameMode = Modes[i]));

        var order = layout.itemOrder ?? new List<MajorItem>();
        var choices = session.traversalItemChoices;
        var rows = _itemOrderRows.Show(order.Count);
        for (var i = 0; i < order.Count; i++)
        {
            var index = i;
            var placed = layout.roomAbstracts.Any(r => r.majorItem == order[index]);
            rows[i].Bind(i, order.Count, _traversalItemNames, Array.IndexOf(choices, order[i]), placed,
                picked => session.ReplaceOrderItem(index, choices[picked]),
                () => session.EditItemOrder(o => (o[index - 1], o[index]) = (o[index], o[index - 1])),
                () => session.EditItemOrder(o => (o[index + 1], o[index]) = (o[index], o[index + 1])),
                () => session.EditItemOrder(o => o.RemoveAt(index)));
        }

        var walk = session.reachability;
        _walk.gameObject.SetActive(walk != null);
        if (walk != null)
        {
            _walk.text = $"Walk: {walk.finalCapabilityIndex}/{order.Count} items, {walk.unreachableRooms.Count} unreachable, " +
                         $"{walk.softLocks.Count} soft locks";
        }
    }

    #endregion

    #region Room

    private void RefreshRoom()
    {
        var selected = room != null && layout.roomAbstracts.Contains(room);
        _noSelection.SetActive(!selected);
        _room.SetActive(selected);
        if (!selected) return;

        var info = room.assignedRoomInfo;
        var target = room;
        _roomName.text = info.sceneName;
        _kind.text = $"{info.environmentType} · {info.roomType} · {RoomConfiguration.Of(info)}";
        _position.text = $"Position {room.gridPosition}";
        _firstReached.gameObject.SetActive(session.reachability != null);
        if (session.reachability != null)
        {
            var at = session.reachability.FirstReachedAt(room);
            _firstReached.text = "First reached " + (at < 0 ? "never" : $"with {at} items");
        }

        _setStart.interactable = room.gridPosition != layout.startingPosition;

        var alternatives = session.Alternatives(room, _screen.rerollAnyEnvironment);
        _rerollLabel.text = $"Re-roll ({alternatives.Count})";
        _reroll.interactable = alternatives.Count > 0;
        _anyEnvironment.SetIsOnWithoutNotify(_screen.rerollAnyEnvironment);
        _connectToLabel.text = _screen.connectFrom == room ? "Pick a room..." : "Connect To...";

        _swapFor.gameObject.SetActive(alternatives.Count > 0);
        var swapOptions = new List<string> { "Swap for..." };
        swapOptions.AddRange(alternatives.Select(a => a.sceneName));
        _swapFor.Set(swapOptions, 0, i => session.ReRoll(target, alternatives[i - 1], _screen.rerollAnyEnvironment));

        _environmentStart.SetIsOnWithoutNotify(room.isEnvironmentStart);
        var itemRoom = info.roomType == RoomType.ItemRoom;
        _majorItemRow.SetActive(itemRoom);
        if (itemRoom)
        {
            _majorItem.Set(MajorItemNames, Array.IndexOf(MajorItems, room.majorItem),
                i => session.Edit(() => target.majorItem = MajorItems[i]));
        }

        ShowEffects(_traversalEnvironments, TraversalEnvironments, room.environmentalEffect);
        ShowEffects(_roomEffects, RoomEffects, room.environmentalEffect);

        _expectedLabel.text = $"Expected items (0-{Math.Max(0, layout.itemOrder?.Count ?? 0)})";
        _expected.SetTextWithoutNotify(room.expectedCapabilitiesIndex.ToString());
        _altTileset.SetIsOnWithoutNotify(room.useAltTileset);
        _altPalette.SetTextWithoutNotify(room.altPalette.ToString());

        RefreshPaths(info, target);
        RefreshDoors(info, target);
        RefreshIssues(target);
    }

    private void RefreshPaths(RoomInfo info, RoomAbstract target)
    {
        var count = Math.Min(info.traversalPaths.Count, target.traversalPathRequirements.Count);
        var gated = info.hasItemGate && target.itemGateRequirements != null;
        var rows = _pathRows.Show(gated ? count + 1 : count);
        for (var p = 0; p < count; p++)
        {
            var index = p;
            var path = info.traversalPaths[p];
            rows[p].Bind($"Traversal path {p}" + (path.reciprocal ? " (reciprocal)" : " (one-way)"),
                target.traversalPathRequirements[p], path.limitations, true,
                edited => session.Edit(() => target.traversalPathRequirements[index] = edited));
        }

        if (gated)
        {
            rows[count].Bind("Item gate", target.itemGateRequirements, info.itemGate, false,
                edited => session.Edit(() => target.itemGateRequirements = edited));
        }
    }

    private void RefreshDoors(RoomInfo info, RoomAbstract target)
    {
        var doors = info.possibleExits
            .OrderBy(d => d.direction).ThenBy(d => d.localGridPosition.x).ThenBy(d => d.localGridPosition.y).ToList();
        var rows = _doorRows.Show(doors.Count);

        for (var i = 0; i < doors.Count; i++)
        {
            var door = doors[i];
            var exit = MapMakerSession.ExitAt(target, door);
            var flags = (info.HasRequiredExitMatch(door) ? " (required)" : "") + (door.unsafeEntry ? " (unsafe entry)" : "");
            var selected = exit != null && exit == session.selectedExit;

            rows[i].Bind($"{door.direction} @ {door.localGridPosition}{flags}", exit != null, selected,
                exit == null ? "" : LayoutAuthoringValidation.Describe(exit.toExit),
                () =>
                {
                    if (!session.ClickDoor(target, door, out var reason)) _screen.Notify("Can't connect: " + reason);
                },
                () =>
                {
                    session.selected = target;
                    session.selectedExit = session.selectedExit == exit ? null : exit;
                },
                () => session.Disconnect(target, exit));

            if (selected)
            {
                rows[i].OpenGateEditor().Bind(null, exit.toExit, door.toExit, false, edited => session.Edit(() => exit.toExit = edited));
            }
        }
    }

    private void RefreshIssues(RoomAbstract target)
    {
        var issues = session.issues.Where(i => i.room == target).ToList();
        _issuesSection.SetActive(issues.Count > 0);
        var lines = _issueLines.Show(issues.Count);
        for (var i = 0; i < issues.Count; i++)
        {
            lines[i].text = issues[i].message;
            lines[i].color = issues[i].severity == LayoutIssueSeverity.Error ? _error :
                issues[i].severity == LayoutIssueSeverity.Warning ? _warning : _info;
        }
    }

    #endregion
}
