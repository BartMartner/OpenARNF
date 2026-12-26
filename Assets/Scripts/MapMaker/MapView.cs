using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Draws a <see cref="MapMakerSession"/>'s layout in uGUI: each room as its tile map, its doors, icons, and the
/// selection and error outlines, over a grid and the environments' regions. Everything is laid out at one unit
/// per tile, so a cell is 24 x 14, and zoom scales the whole map by a whole number, keeping the art pixel
/// exact. Sits on the masked viewport and takes its pointer events: the wheel zooms about the pointer, a middle
/// or Alt+left drag pans. A left click selects a room or clicks a door, places the stamp once on empty grid, or picks
/// the target of a Connect To; a left drag moves a room, and a right click opens the room's menu. The room and
/// door under the pointer are highlighted, a door flashes red when a click on it is refused, and a ghost shows
/// where a stamped or dragged room would land.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class MapView : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler,
    IPointerClickHandler, IPointerMoveHandler, IPointerExitHandler
{
    public const int MinZoom = 1;
    public const int MaxZoom = 8;

    private const float CellWidth = Constants.roomWidth;
    private const float CellHeight = Constants.roomHeight;
    private const float DoorLength = 4f;
    private const float DoorDepth = 1f;
    private const float IconSize = 8f;

    private static readonly Color GridLine = new(1, 1, 1, 0.15f);
    private static readonly Color SelectedOutline = Color.white;
    private static readonly Color ErrorOutline = new(1f, 0.25f, 0.2f);
    private static readonly Color OpenDoor = new(1, 1, 1, 0.35f);
    private static readonly Color HoveredDoor = new(1f, 0.85f, 0.2f, 0.7f);
    private static readonly Color SelectedDoor = new(0.3f, 0.9f, 1f);
    private static readonly Color HoveredRoom = new(1, 1, 1, 0.45f);
    private static readonly Color GhostValid = new(0.3f, 1f, 0.4f);
    private static readonly Color GhostInvalid = new(1f, 0.3f, 0.3f);
    private const float DoorHitMargin = 2f;
    private static readonly Color RefusedDoor = new(1f, 0.2f, 0.2f, 0.85f);
    private const float RefusedFlashSeconds = 0.5f;

    /// <summary>The map's root: pivot and anchors top-left, scaled by the zoom.</summary>
    [SerializeField] private RectTransform _content;

    public MapMakerSession session { get; private set; }
    private MapMakerScreen _screen;
    public int zoom { get; private set; } = 2;

    /// <summary>Raised when a door is clicked and the session could not join it, with the reason.</summary>
    public event Action<string> DoorRefused;

    private readonly List<GameObject> _regions = new();
    private Dictionary<string, GameObject> _roomVisuals = new();
    private readonly List<Sprite> _roomIcons = new();
    private readonly System.Text.StringBuilder _signature = new();
    private RectTransform _selection;
    private RectTransform _selectedDoor;
    private RectTransform _roomHover;
    private RoomAbstract _hoveredRoom;
    private RectTransform _ghost;
    private Image _ghostFill;
    private (Int2D topLeft, Int2D size, RoomAbstract ignoring)? _ghostShown;
    private RoomAbstract _moving;
    private Int2D _moveGrab;
    private RawImage _grid;
    private Texture2D _gridTexture;
    private int _drawnVersion = -1;
    private RoomAbstract _drawnSelection;
    private ExitAbstract _drawnSelectedExit;
    private bool _panning;
    private Image _hover;
    private float _refusedUntil;

    private RectTransform viewport => (RectTransform)transform;

    public void Bind(MapMakerScreen screen)
    {
        _screen = screen;
        session = screen.session;
        _drawnVersion = -1;
        FrameAll();
    }

    private void LateUpdate()
    {
        if (session == null) return;
        if (_hover && _hover.enabled) _hover.color = Time.unscaledTime < _refusedUntil ? RefusedDoor : HoveredDoor;
        if (_drawnVersion != session.version)
        {
            Redraw();
            _drawnVersion = session.version;
        }
        else if (_drawnSelection == session.selected && _drawnSelectedExit == session.selectedExit)
        {
            return;
        }

        UpdateSelection();
        _drawnSelection = session.selected;
        _drawnSelectedExit = session.selectedExit;
    }

    private void OnDestroy()
    {
        if (_gridTexture) Destroy(_gridTexture);
    }

    #region Coordinates

    /// <summary>The top-left corner of a grid cell, in the content's units. Grid y runs up, content y down.</summary>
    public Vector2 CellToLocal(Int2D cell) =>
        new(cell.x * CellWidth, -(session.layout.height - 1 - cell.y) * CellHeight);

    public Int2D LocalToCell(Vector2 local) =>
        new(Mathf.FloorToInt(local.x / CellWidth), session.layout.height - 1 - Mathf.FloorToInt(-local.y / CellHeight));

    private bool ScreenToLocal(Vector2 screen, Camera eventCamera, out Vector2 local) =>
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screen, eventCamera, out local);

    #endregion

    #region Drawing

    /// <summary>
    /// Brings the drawing in line with the layout. A room's drawing is kept while everything it shows is unchanged
    /// - its scene, place, doors, gates, icons and errors - so an edit rebuilds only the rooms it touched, and
    /// undo finds most rooms already drawn.
    /// </summary>
    private void Redraw()
    {
        var layout = session.layout;
        _content.sizeDelta = new Vector2(layout.width * CellWidth, layout.height * CellHeight);
        DrawGrid(layout);

        foreach (var go in _regions) Destroy(go);
        _regions.Clear();
        foreach (var limit in layout.environmentLimits)
        {
            var rect = limit.Value;
            var topLeft = CellToLocal(new Int2D((int)rect.xMin, (int)rect.yMax - 1));
            _regions.Add(Outline("Region " + limit.Key, topLeft, new Vector2(rect.width * CellWidth, rect.height * CellHeight),
                1f, EnvironmentColor(limit.Key, 0.6f)));
        }

        var kept = new Dictionary<string, GameObject>();
        foreach (var room in layout.roomAbstracts)
        {
            var key = Signature(room);
            if (_roomVisuals.Remove(key, out var drawn) && drawn) kept[key] = drawn;
            else kept[key] = DrawRoom(room);
        }

        foreach (var stale in _roomVisuals.Values) Destroy(stale);
        _roomVisuals = kept;
    }

    private string Signature(RoomAbstract room)
    {
        var s = _signature.Clear();
        s.Append(room.assignedRoomInfo.sceneName).Append('|').Append(room.gridPosition.x).Append(',').Append(room.gridPosition.y)
            .Append('|').Append(session.roomsWithErrors.Contains(room))
            .Append('|').Append(room.gridPosition == session.layout.startingPosition || room.isStartingRoom)
            .Append('|').Append(room.branchRoom).Append(room.isEnvironmentStart).Append('|').Append(room.majorItem);
        foreach (var exit in room.exits)
        {
            s.Append('|').Append(exit.direction).Append(exit.localGridPosition.x).Append(',').Append(exit.localGridPosition.y)
                .Append(':').Append(LayoutAuthoringValidation.Describe(exit.toExit));
        }

        return s.ToString();
    }

    /// <summary>
    /// Moves the selection outlines onto the selected room and door, above every room. The room's outline sits
    /// just outside it, clear of its doors.
    /// </summary>
    private void UpdateSelection()
    {
        if (!_selection)
        {
            _selection = Rect("Selected room", _content);
            _selectedDoor = Rect("Selected door", _content);
        }

        var room = session.selected;
        var shown = room != null && session.layout.roomAbstracts.Contains(room);
        _selection.gameObject.SetActive(shown);
        if (shown)
        {
            var size = new Vector2(room.width * CellWidth + 2, room.height * CellHeight + 2);
            Place(_selection, CellToLocal(room.gridPosition) + new Vector2(-1, 1), size);
            ClearChildren(_selection);
            Outline("Selected", _selection, size, 1f, SelectedOutline);
            _selection.SetAsLastSibling();
        }

        var exit = session.selectedExit;
        var door = shown && exit != null
            ? room.assignedRoomInfo.possibleExits.Find(d => d.direction == exit.direction && d.localGridPosition == exit.localGridPosition)
            : null;
        _selectedDoor.gameObject.SetActive(door != null);
        if (door != null)
        {
            var rect = DoorRect(room, door, DoorDepth);
            var size = rect.size + new Vector2(2, 2);
            Place(_selectedDoor, CellToLocal(room.gridPosition) + rect.position + new Vector2(-1, 1), size);
            ClearChildren(_selectedDoor);
            Outline("Selected door", _selectedDoor, size, 1f, SelectedDoor);
            _selectedDoor.SetAsLastSibling();
        }

        if (_hover) _hover.transform.SetAsLastSibling();
    }

    private static void ClearChildren(Transform parent)
    {
        for (var i = parent.childCount - 1; i >= 0; i--) Destroy(parent.GetChild(i).gameObject);
    }

    private void DrawGrid(RoomLayout layout)
    {
        if (!_grid)
        {
            _gridTexture = new Texture2D((int)CellWidth, (int)CellHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.DontSave,
            };

            var pixels = new Color32[(int)(CellWidth * CellHeight)];
            for (var y = 0; y < (int)CellHeight; y++)
            {
                for (var x = 0; x < (int)CellWidth; x++)
                {
                    pixels[y * (int)CellWidth + x] = x == 0 || y == (int)CellHeight - 1 ? (Color32)GridLine : new Color32(0, 0, 0, 0);
                }
            }

            _gridTexture.SetPixels32(pixels);
            _gridTexture.Apply(false, false);

            _grid = Rect("Grid", _content).gameObject.AddComponent<RawImage>();
            _grid.texture = _gridTexture;
            _grid.raycastTarget = false;
        }

        var size = new Vector2(layout.width * CellWidth, layout.height * CellHeight);
        Place(_grid.rectTransform, Vector2.zero, size);
        _grid.uvRect = new Rect(0, 0, layout.width, layout.height);
    }

    private GameObject DrawRoom(RoomAbstract room)
    {
        var info = room.assignedRoomInfo;
        var topLeft = CellToLocal(room.gridPosition);
        var size = new Vector2(room.width * CellWidth, room.height * CellHeight);

        var root = Rect(info.sceneName, _content);
        Place(root, topLeft, size);

        var picture = root.gameObject.AddComponent<RawImage>();
        picture.raycastTarget = false;
        var texture = RoomTileMaps.Texture(room);
        if (texture)
        {
            picture.texture = texture;
        }
        else
        {
            picture.texture = Texture2D.whiteTexture;
            picture.color = EnvironmentColor(info.environmentType, 1f);
        }

        foreach (var door in info.possibleExits) DrawDoor(root, room, door);
        DrawIcons(root, room, size);

        if (session.roomsWithErrors.Contains(room)) Outline("Error", root, size, 1f, ErrorOutline);
        return root.gameObject;
    }

    private void DrawDoor(RectTransform root, RoomAbstract room, ExitLimitations door)
    {
        var exit = MapMakerSession.ExitAt(room, door);
        var topOrBottom = door.direction is Direction.Up or Direction.Down;
        var style = LayoutMapStyle.instance;

        var color = exit == null ? OpenDoor : LayoutMapStyle.DoorColor(exit.toExit);
        var sprite = exit != null && style ? style.DoorSprite(exit.toExit, topOrBottom) : null;
        if (sprite != null && style && sprite == style.plain) sprite = null;

        var rect = DoorRect(room, door, sprite != null ? DoorDepth * 1.5f : DoorDepth);
        var go = Rect("Door " + door.direction, root);
        Place(go, rect.position, rect.size);

        var image = go.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.color = color;
        if (sprite != null) image.sprite = sprite;
    }

    /// <summary>A door's marker, in its room's units: centred on the wall the door is in, inside the room.</summary>
    public Rect DoorRect(RoomAbstract room, ExitLimitations door, float depth)
    {
        var cellTopLeft = CellToLocal(room.GetGridPosition(door.localGridPosition)) - CellToLocal(room.gridPosition);
        var centre = cellTopLeft + new Vector2(CellWidth / 2, -CellHeight / 2);

        switch (door.direction)
        {
            case Direction.Up:
                return new Rect(centre.x - DoorLength / 2, cellTopLeft.y, DoorLength, depth);
            case Direction.Down:
                return new Rect(centre.x - DoorLength / 2, cellTopLeft.y - CellHeight + depth, DoorLength, depth);
            case Direction.Left:
                return new Rect(cellTopLeft.x, centre.y + DoorLength / 2, depth, DoorLength);
            default:
                return new Rect(cellTopLeft.x + CellWidth - depth, centre.y + DoorLength / 2, depth, DoorLength);
        }
    }

    private void DrawIcons(RectTransform root, RoomAbstract room, Vector2 size)
    {
        var style = LayoutMapStyle.instance;
        if (!style) return;

        var icons = new List<(Sprite sprite, Color color)>();
        if (room.gridPosition == session.layout.startingPosition || room.isStartingRoom) icons.Add((style.startIcon, Color.white));
        else if (room.branchRoom || room.isEnvironmentStart) icons.Add((style.branchIcon, room.isEnvironmentStart ? Color.green : Color.white));
        if (room.majorItem != MajorItem.None) icons.Add((style.MajorItemIcon(room.majorItem), LayoutMapStyle.MajorItemColor(room.majorItem)));
        style.RoomIcons(room.assignedRoomInfo, _roomIcons);
        foreach (var icon in _roomIcons) icons.Add((icon, Color.white));
        icons.RemoveAll(icon => !icon.sprite);

        const float gap = 1f;
        var x = (size.x - (icons.Count * IconSize + (icons.Count - 1) * gap)) / 2;
        var y = -(size.y - IconSize) / 2;
        foreach (var (sprite, color) in icons)
        {
            var go = Rect("Icon", root);
            Place(go, new Vector2(Mathf.Round(x), Mathf.Round(y)), new Vector2(IconSize, IconSize));
            var image = go.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = sprite;
            image.color = color;
            image.preserveAspect = true;
            x += IconSize + gap;
        }
    }

    private GameObject Outline(string name, Vector2 topLeft, Vector2 size, float width, Color color)
    {
        var root = Rect(name, _content);
        Place(root, topLeft, size);
        Outline(name, root, size, width, color);
        return root.gameObject;
    }

    private static void Outline(string name, RectTransform parent, Vector2 size, float width, Color color)
    {
        void Edge(Vector2 position, Vector2 edgeSize)
        {
            var edge = Rect(name, parent);
            Place(edge, position, edgeSize);
            var image = edge.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
        }

        Edge(Vector2.zero, new Vector2(size.x, width));
        Edge(new Vector2(0, -size.y + width), new Vector2(size.x, width));
        Edge(Vector2.zero, new Vector2(width, size.y));
        Edge(new Vector2(size.x - width, 0), new Vector2(width, size.y));
    }

    private static Color EnvironmentColor(EnvironmentType environment, float alpha)
    {
        var style = LayoutMapStyle.instance;
        var color = style ? style.EnvironmentColor(environment) : new Color(0.35f, 0.35f, 0.35f);
        color.a = alpha;
        return color;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        return rect;
    }

    /// <summary>Positions a top-left-anchored rect by its top-left corner, in its parent's units.</summary>
    private static void Place(RectTransform rect, Vector2 topLeft, Vector2 size)
    {
        rect.anchoredPosition = topLeft;
        rect.sizeDelta = size;
    }

    #endregion

    #region Zoom and pan

    public void SetZoom(int next, Vector2 aboutScreen, Camera eventCamera)
    {
        next = Mathf.Clamp(next, MinZoom, MaxZoom);
        if (next == zoom) return;

        ScreenToLocal(aboutScreen, eventCamera, out var before);
        zoom = next;
        _content.localScale = new Vector3(zoom, zoom, 1);
        ScreenToLocal(aboutScreen, eventCamera, out var after);
        Pan((after - before) * zoom);
    }

    public Vector2 panPosition => _content.anchoredPosition;

    /// <summary>Puts the view back to a zoom and pan it was at.</summary>
    public void SetView(int nextZoom, Vector2 pan)
    {
        zoom = Mathf.Clamp(nextZoom, MinZoom, MaxZoom);
        _content.localScale = new Vector3(zoom, zoom, 1);
        _content.anchoredPosition = pan;
    }

    /// <summary>Zooms about the middle of the view.</summary>
    public void ZoomAboutCentre(int next)
    {
        var corners = new Vector3[4];
        viewport.GetWorldCorners(corners);
        SetZoom(next, RectTransformUtility.WorldToScreenPoint(null, (corners[0] + corners[2]) / 2), null);
    }

    public void Pan(Vector2 delta)
    {
        var position = _content.anchoredPosition + delta;
        _content.anchoredPosition = new Vector2(Mathf.Round(position.x), Mathf.Round(position.y));
    }

    /// <summary>Centres a room in the view at the current zoom.</summary>
    public void Frame(RoomAbstract room)
    {
        var centre = CellToLocal(room.gridPosition) + new Vector2(room.width * CellWidth, -room.height * CellHeight) / 2;
        var view = viewport.rect.size;
        var position = new Vector2(view.x / 2, -view.y / 2) - centre * zoom;
        _content.anchoredPosition = new Vector2(Mathf.Round(position.x), Mathf.Round(position.y));
    }

    /// <summary>Picks the largest zoom that shows every room, and centres them.</summary>
    public void FrameAll()
    {
        if (session == null) return;

        var rooms = session.layout.roomAbstracts;
        int minX = 0, maxX = session.layout.width, minY = 0, maxY = session.layout.height;
        if (rooms.Count > 0)
        {
            minX = int.MaxValue;
            maxX = int.MinValue;
            minY = int.MaxValue;
            maxY = int.MinValue;
            foreach (var room in rooms)
            {
                minX = Mathf.Min(minX, room.gridPosition.x);
                maxX = Mathf.Max(maxX, room.gridPosition.x + room.width);
                minY = Mathf.Min(minY, room.gridPosition.y - room.height + 1);
                maxY = Mathf.Max(maxY, room.gridPosition.y + 1);
            }
        }

        var size = new Vector2((maxX - minX) * CellWidth, (maxY - minY) * CellHeight);
        var view = viewport.rect.size;
        zoom = MinZoom;
        for (var z = MaxZoom; z >= MinZoom; z--)
        {
            if (size.x * z > view.x || size.y * z > view.y) continue;
            zoom = z;
            break;
        }

        _content.localScale = new Vector3(zoom, zoom, 1);
        var topLeft = CellToLocal(new Int2D(minX, maxY - 1)) * zoom;
        var centred = (view - size * zoom) / 2;
        var position = new Vector2(centred.x - topLeft.x, -centred.y - topLeft.y);
        _content.anchoredPosition = new Vector2(Mathf.Round(position.x), Mathf.Round(position.y));
    }

    public void OnScroll(PointerEventData eventData)
    {
        var step = eventData.scrollDelta.y > 0 ? 1 : eventData.scrollDelta.y < 0 ? -1 : 0;
        if (step != 0) SetZoom(zoom + step, eventData.position, eventData.pressEventCamera ?? eventData.enterEventCamera);
    }

    private static bool AltHeld()
    {
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        return keyboard != null && keyboard.altKey.isPressed;
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _panning = eventData.button == PointerEventData.InputButton.Middle ||
                   (eventData.button == PointerEventData.InputButton.Left && AltHeld());
        if (_panning || eventData.button != PointerEventData.InputButton.Left || session == null) return;
        if (!CellAt(eventData.pressPosition, out var cell)) return;

        var room = session.layout.GetRoomAtPositon(cell);
        if (room == null) return;

        _moving = room;
        _moveGrab = new Int2D(cell.x - room.gridPosition.x, cell.y - room.gridPosition.y);
        session.selected = room;
        session.selectedExit = null;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_panning)
        {
            Pan(eventData.delta / viewport.lossyScale.x);
            return;
        }

        if (_moving != null && CellAt(eventData.position, out var cell))
        {
            ShowGhost(new Int2D(cell.x - _moveGrab.x, cell.y - _moveGrab.y), new Int2D(_moving.width, _moving.height), _moving);
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        _panning = false;
        if (_moving == null) return;

        if (CellAt(eventData.position, out var cell))
        {
            var target = new Int2D(cell.x - _moveGrab.x, cell.y - _moveGrab.y);
            if (target != _moving.gridPosition && !session.MoveRoom(_moving, target)) _screen.Notify("It doesn't fit there");
        }

        _moving = null;
        HideGhost();
    }

    /// <summary>Cancels a room being dragged, leaving it where it was.</summary>
    public bool CancelMove()
    {
        if (_moving == null) return false;
        _moving = null;
        HideGhost();
        return true;
    }

    /// <summary>The grid cell under a screen point, when the point is over the map.</summary>
    public bool CellAt(Vector2 screenPoint, out Int2D cell)
    {
        cell = default;
        if (session == null || !RectTransformUtility.RectangleContainsScreenPoint(viewport, screenPoint, null)) return false;
        if (!ScreenToLocal(screenPoint, null, out var local)) return false;

        cell = LocalToCell(local);
        return true;
    }

    #endregion

    #region Ghost

    /// <summary>Outlines where a room of <paramref name="size"/> would land, green where it fits and red where not.</summary>
    public void ShowGhost(Int2D topLeft, Int2D size, RoomAbstract ignoring)
    {
        if (_ghostShown is { } shown && shown.topLeft == topLeft && shown.size == size && shown.ignoring == ignoring &&
            _ghost.gameObject.activeSelf) return;
        _ghostShown = (topLeft, size, ignoring);

        if (!_ghost)
        {
            _ghost = Rect("Ghost", _content);
            _ghostFill = _ghost.gameObject.AddComponent<Image>();
            _ghostFill.raycastTarget = false;
        }

        var fits = LayoutAuthoring.CanPlace(session.layout, size, topLeft, ignoring);
        var colour = fits ? GhostValid : GhostInvalid;
        var extent = new Vector2(size.x * CellWidth, size.y * CellHeight);
        _ghost.gameObject.SetActive(true);
        Place(_ghost, CellToLocal(topLeft), extent);
        _ghostFill.color = new Color(colour.r, colour.g, colour.b, 0.2f);
        ClearChildren(_ghost);
        Outline("Ghost", _ghost, extent, 1f, colour);
        _ghost.SetAsLastSibling();
    }

    public void HideGhost()
    {
        _ghostShown = null;
        if (_ghost) _ghost.gameObject.SetActive(false);
    }

    /// <summary>Shows where a room dragged out of the palette would land, while the pointer is over the map.</summary>
    public void DragFromPalette(RoomInfo info, Vector2 screenPoint)
    {
        if (CellAt(screenPoint, out var cell)) ShowGhost(cell, info.size, null);
        else HideGhost();
    }

    /// <summary>Places a room dropped from the palette, when it was dropped over the map.</summary>
    public void DropFromPalette(RoomInfo info, Vector2 screenPoint)
    {
        HideGhost();
        if (!CellAt(screenPoint, out var cell)) return;
        if (session.PlaceRoom(info, cell) == null) _screen.Notify("It doesn't fit there");
    }

    #endregion

    #region Clicks

    public void OnPointerClick(PointerEventData eventData)
    {
        if (session == null || eventData.dragging) return;
        if (!ScreenToLocal(eventData.position, eventData.pressEventCamera, out var local)) return;

        var cell = LocalToCell(local);
        var room = session.layout.GetRoomAtPositon(cell);

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            OpenMenu(eventData.position, cell, room, room == null ? null : DoorUnder(room, local));
            return;
        }

        if (eventData.button != PointerEventData.InputButton.Left) return;

        if (_screen.connectFrom != null)
        {
            var from = _screen.connectFrom;
            _screen.connectFrom = null;
            if (room != null && room != from)
            {
                var result = session.Connect(from, room, UnityEngine.Random.Range(0, int.MaxValue));
                _screen.Notify(MapMakerSession.Explain(result));
            }

            return;
        }

        if (room == null)
        {
            if (_screen.stamp != null)
            {
                PlaceStamp(_screen.stamp, cell);
                return;
            }

            session.selected = null;
            session.selectedExit = null;
            return;
        }

        var door = DoorUnder(room, local);
        if (door != null)
        {
            if (!session.ClickDoor(room, door, out var reason))
            {
                _refusedUntil = Time.unscaledTime + RefusedFlashSeconds;
                DoorRefused?.Invoke(reason);
            }

            return;
        }

        session.selected = room;
        session.selectedExit = null;
    }

    /// <summary>The right-click menu: what can be done to the room and door under the pointer, or to the empty cell.</summary>
    /// <summary>Places the stamped room and stops stamping, or says why it cannot go there.</summary>
    private void PlaceStamp(RoomInfo stamp, Int2D cell)
    {
        if (session.PlaceRoom(stamp, cell) == null)
        {
            _screen.Notify("It doesn't fit there");
            return;
        }

        _screen.stamp = null;
        HideGhost();
    }

    private void OpenMenu(Vector2 screenPoint, Int2D cell, RoomAbstract room, ExitLimitations door)
    {
        var labels = new List<string>();
        var actions = new List<Action>();

        void Add(string label, Action action)
        {
            labels.Add(label);
            actions.Add(action);
        }

        if (room == null)
        {
            if (_screen.stamp != null)
            {
                var stamp = _screen.stamp;
                Add("Place " + stamp.sceneName, () => PlaceStamp(stamp, cell));
                Add("Stop stamping", () => _screen.stamp = null);
            }

            foreach (var environment in session.ReRollRegionsAt(cell))
            {
                foreach (var replacement in session.ReRollReplacements(environment))
                {
                    var label = replacement == environment
                        ? "Clear and Re-roll " + EnvironmentSlots.Name(environment)
                        : $"Clear and Re-roll {EnvironmentSlots.Name(environment)} as {EnvironmentSlots.Name(replacement)}";
                    Add(label, () => _screen.ReRollEnvironment(environment, replacement));
                }
            }

            if (labels.Count == 0) return;
        }
        else
        {
            session.selected = room;
            var exit = door == null ? null : MapMakerSession.ExitAt(room, door);
            if (exit != null) Add("Disconnect door", () => session.Disconnect(room, exit));
            Add("Set starting room", () => session.SetStartingRoom(room));
            Add(room.isEnvironmentStart ? "Clear environment start" : "Make environment start", () => session.ToggleEnvironmentStart(room));
            Add("Connect all doors", () => _screen.Notify($"Joined {session.ConnectAll(new[] { room })} doors"));
            Add("Disconnect all doors", () => session.DisconnectAll(room));
            Add("Connect to...", () => _screen.connectFrom = room);
            Add("Re-roll", () =>
            {
                if (!session.ReRoll(room, null, _screen.rerollAnyEnvironment)) _screen.Notify("No other scene fits this slot");
            });
            Add("Use as stamp", () => _screen.stamp = room.assignedRoomInfo);
            Add("Delete", () => session.DeleteRoom(room));
        }

        ChoicePopup.ShowAt(GetComponentInParent<Canvas>(), screenPoint, labels, i => actions[i]());
    }

    /// <summary>
    /// A door marker grown by <see cref="DoorHitMargin"/> on every side but the one the door faces, so it stays
    /// inside its room, in the content's units: what a click on the door must land in.
    /// </summary>
    public Rect DoorHitRect(RoomAbstract room, ExitLimitations door)
    {
        var roomTopLeft = CellToLocal(room.gridPosition);
        var rect = DoorRect(room, door, DoorDepth);
        const float m = DoorHitMargin;

        var xMin = roomTopLeft.x + rect.x - (door.direction == Direction.Left ? 0 : m);
        var xMax = roomTopLeft.x + rect.x + rect.width + (door.direction == Direction.Right ? 0 : m);
        var yMax = roomTopLeft.y + rect.y + (door.direction == Direction.Up ? 0 : m);
        var yMin = roomTopLeft.y + rect.y - rect.height - (door.direction == Direction.Down ? 0 : m);
        return UnityEngine.Rect.MinMaxRect(xMin, yMin, xMax, yMax);
    }

    /// <summary>The door of a room whose hit rect holds a point in the content's units.</summary>
    public ExitLimitations DoorUnder(RoomAbstract room, Vector2 local)
    {
        foreach (var door in room.assignedRoomInfo.possibleExits)
        {
            if (DoorHitRect(room, door).Contains(local)) return door;
        }

        return null;
    }

    public void OnPointerMove(PointerEventData eventData)
    {
        if (session == null || !ScreenToLocal(eventData.position, eventData.enterEventCamera, out var local))
        {
            HideHover();
            return;
        }

        var cell = LocalToCell(local);
        var room = session.layout.GetRoomAtPositon(cell);
        var door = room == null ? null : DoorUnder(room, local);
        ShowRoomHover(door == null ? room : null);

        if (_moving == null)
        {
            if (_screen.stamp != null && room == null) ShowGhost(cell, _screen.stamp.size, null);
            else HideGhost();
        }

        if (door == null)
        {
            if (_hover) _hover.enabled = false;
            return;
        }

        if (!_hover)
        {
            _hover = Rect("Hovered door", _content).gameObject.AddComponent<Image>();
            _hover.raycastTarget = false;
        }

        var hit = DoorHitRect(room, door);
        Place(_hover.rectTransform, new Vector2(hit.xMin, hit.yMax), hit.size);
        _hover.enabled = true;
        _hover.transform.SetAsLastSibling();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HideHover();
        if (_moving == null) HideGhost();
    }

    private void HideHover()
    {
        if (_hover) _hover.enabled = false;
        ShowRoomHover(null);
    }

    /// <summary>Outlines the room under the pointer, or nothing when <paramref name="room"/> is null.</summary>
    private void ShowRoomHover(RoomAbstract room)
    {
        if (room == _hoveredRoom && _roomHover && _roomHover.gameObject.activeSelf == (room != null)) return;
        _hoveredRoom = room;

        if (!_roomHover) _roomHover = Rect("Hovered room", _content);
        _roomHover.gameObject.SetActive(room != null);
        if (room == null) return;

        var size = new Vector2(room.width * CellWidth, room.height * CellHeight);
        Place(_roomHover, CellToLocal(room.gridPosition), size);
        ClearChildren(_roomHover);
        Outline("Hovered", _roomHover, size, 1f, HoveredRoom);
        _roomHover.SetAsLastSibling();
        if (_selection) _selection.SetAsLastSibling();
        if (_selectedDoor) _selectedDoor.SetAsLastSibling();
    }

    #endregion
}
