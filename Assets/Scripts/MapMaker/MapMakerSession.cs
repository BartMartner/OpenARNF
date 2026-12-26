using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// One map being edited by hand: the layout, the room catalogue it draws from, the selection, undo and
/// redo, and the validation of the layout as it stands. Every edit the mapmaker offers is a method here, apart
/// from how it is drawn and how input reaches it. Undo is a stack of json snapshots of the layout.
/// </summary>
public sealed class MapMakerSession
{
    public const int MaxUndo = 60;

    public RoomLayout layout { get; private set; }

    /// <summary>The file the map was loaded from or last saved to, or null for an unsaved map.</summary>
    public string path { get; private set; }

    /// <summary>True when the map has edits its file does not.</summary>
    public bool dirty { get; private set; }

    /// <summary>Increases with every change to the layout, so a view can tell when to redraw.</summary>
    public int version { get; private set; }

    public RoomAbstract selected;
    public ExitAbstract selectedExit;

    public bool autoValidate = true;
    public List<LayoutIssue> issues { get; private set; } = new();
    public LayoutReachability reachability { get; private set; }
    public HashSet<RoomAbstract> roomsWithErrors { get; private set; } = new();

    public IReadOnlyList<RoomInfo> catalog => _catalog;
    private Dictionary<EnvironmentType, RoomLists> catalogLists { get; }
    public Dictionary<MajorItem, MajorItemInfo> traversalItems { get; }

    /// <summary>Every traversal item, by name, for choosing an item order.</summary>
    public MajorItem[] traversalItemChoices { get; }

    public bool canUndo => _undo.Count > 0;
    public bool canRedo => _redo.Count > 0;

    private readonly List<RoomInfo> _catalog;
    private readonly Dictionary<string, RoomInfo> _catalogByName = new();
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();

    private List<RoomInfo> _alternatives;
    private (RoomAbstract room, int version, bool anyEnvironment) _alternativesFor;

    public MapMakerSession(IEnumerable<RoomInfo> catalog, Dictionary<MajorItem, MajorItemInfo> traversalItems)
    {
        _catalog = catalog
            .Where(info => info != null && !string.IsNullOrEmpty(info.sceneName))
            .OrderBy(info => info.environmentType).ThenBy(info => info.sceneName)
            .ToList();

        foreach (var info in _catalog) _catalogByName[info.sceneName] = info;
        catalogLists = RoomCatalog.Sort(_catalog, null);

        this.traversalItems = traversalItems ?? new Dictionary<MajorItem, MajorItemInfo>();
        traversalItemChoices = this.traversalItems.Keys.OrderBy(i => i.ToString()).ToArray();

        NewLayout(RoomLayout.standardWidth, RoomLayout.standardHeight);
    }

    /// <summary>A session over every room in Resources/RoomData and every traversal item.</summary>
    public static MapMakerSession FromResources()
    {
        var rooms = Resources.LoadAll<TextAsset>("RoomData")
            .Select(file => JsonConvert.DeserializeObject<RoomInfo>(file.text));
        var items = MajorItemPools.Sort(Resources.LoadAll<MajorItemInfo>("MajorItemInfos/TraversalItems")).traversalItems;
        return new MapMakerSession(rooms, items);
    }

    #region Files

    public static string Serialize(RoomLayout layout) =>
        JsonConvert.SerializeObject(layout, Formatting.None, JsonSettings.write);

    public static RoomLayout Deserialize(string json) =>
        JsonConvert.DeserializeObject<RoomLayout>(json, JsonSettings.write);

    private RoomInfo FindRoom(string sceneName) =>
        sceneName != null && _catalogByName.TryGetValue(sceneName, out var info) ? info : null;

    public void NewLayout(int width, int height)
    {
        Replace(LayoutAuthoring.NewLayout(width, height), null, false);
    }

    /// <summary>
    /// Opens a map file. Rooms whose scenes are no longer in the catalogue keep the data they were saved
    /// with; <paramref name="missing"/> counts them.
    /// </summary>
    public bool Load(string file, out int missing, out string error)
    {
        missing = 0;
        RoomLayout loaded;
        try
        {
            loaded = Deserialize(File.ReadAllText(file));
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }

        if (loaded == null)
        {
            error = "the file holds no layout";
            return false;
        }

        missing = Rebind(loaded);
        Replace(loaded, file, false);
        error = null;
        return true;
    }

    /// <summary>Finishes the layout and writes it to <paramref name="file"/>, which becomes the map's file.</summary>
    public void Save(string file)
    {
        LayoutAuthoring.Finish(layout);
        version++;
        File.WriteAllText(file, JsonConvert.SerializeObject(layout, Formatting.Indented, JsonSettings.write));
        path = file;
        dirty = false;
    }

    /// <summary>Finishes the layout and writes it to <paramref name="file"/> without making it the map's file.</summary>
    public void WriteCopy(string file)
    {
        LayoutAuthoring.Finish(layout);
        version++;
        File.WriteAllText(file, Serialize(layout));
    }

    /// <summary>Replaces the map with a generated seed, for editing. False, with the exception, when generation fails.</summary>
    public bool ImportSeed(int seed, out Exception error)
    {
        RoomLayout generated;
        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;
            generated = new LayoutGenerator().GenerateStandardLayout(seed);
        }
        catch (Exception e)
        {
            error = e;
            return false;
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }

        var copy = Deserialize(Serialize(generated));
        copy.patternName = generated.pattern ? generated.pattern.name.Replace("(Clone)", "").Trim() : null;
        Rebind(copy);
        Replace(copy, null, true);
        error = null;
        return true;
    }

    /// <summary>
    /// Replaces the map with a generated one, for editing: <paramref name="mode"/>'s rules, the given pattern
    /// (or one rolled from the mode's), item order (or one rolled to fit the pattern), and a choice per
    /// <see cref="EnvironmentSlots.Pairs"/> entry (all Random when null). The map has no password.
    /// False, with the exception, when generation fails.
    /// </summary>
    public bool Generate(GameMode mode, LayoutPattern pattern, List<MajorItem> itemOrder, int[] environmentChoices, int seed,
        out Exception error)
    {
        var copy = GenerateCopy(mode, pattern, itemOrder, environmentChoices, seed, out error);
        if (copy == null) return false;

        Replace(copy, null, true);
        return true;
    }

    /// <summary>
    /// A generated layout bound to the catalogue, without touching the map; null, with the exception, when
    /// generation fails. It records its pattern's name so its environments can be re-rolled later.
    /// </summary>
    private RoomLayout GenerateCopy(GameMode mode, LayoutPattern pattern, List<MajorItem> itemOrder,
        int[] environmentChoices, int seed, out Exception error)
    {
        var random = new System.Random(seed);
        if (!pattern)
        {
            var patterns = Patterns(mode);
            pattern = patterns[random.Next(patterns.Count)];
        }

        var chosen = EnvironmentSlots.Apply(pattern, EnvironmentSlots.Resolve(environmentChoices, random));
        var generated = new RoomLayout { gameMode = mode };
        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;
            new LayoutGenerator().PopulateLayout(seed, generated, null, itemOrder, null, chosen, swapEnvironments: false)
                .RunToCompletion();
        }
        catch (Exception e)
        {
            error = e;
            return null;
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
            if (Application.isPlaying) UnityEngine.Object.Destroy(chosen);
            else UnityEngine.Object.DestroyImmediate(chosen);
        }

        var copy = Deserialize(Serialize(generated));
        copy.password = null;
        copy.patternName = pattern.name;
        Rebind(copy);
        error = null;
        return copy;
    }

    #region Environment re-roll

    private const int ReRollAttempts = 8;

    /// <summary>The environments a cell lies in the re-roll region of; none for a map with no known pattern.</summary>
    public List<EnvironmentType> ReRollRegionsAt(Int2D cell)
    {
        var pattern = EnvironmentReroll.FindPattern(layout);
        if (!pattern) return new List<EnvironmentType>();

        var choices = EnvironmentReroll.DetectChoices(layout, pattern);
        var centre = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
        return layout.environmentLimits.Keys
            .Where(e => EnvironmentReroll.Region(pattern, choices, e) is { } region && region.Contains(centre))
            .ToList();
    }

    /// <summary>
    /// Whether <paramref name="environment"/> can be cleared and re-rolled: the map must name the pattern it was
    /// generated from, the pattern must give the environment a region, and the item order must still fit it.
    /// </summary>
    public bool CanReRollEnvironment(EnvironmentType environment, out string reason)
    {
        var pattern = EnvironmentReroll.FindPattern(layout);
        if (!pattern)
        {
            reason = "Only generated maps can re-roll an environment";
            return false;
        }

        if (EnvironmentReroll.Region(pattern, EnvironmentReroll.DetectChoices(layout, pattern), environment) == null)
        {
            reason = $"This map's pattern has no {EnvironmentSlots.Name(environment)} region";
            return false;
        }

        var order = layout.itemOrder ?? new List<MajorItem>();
        if (order.Count != pattern.traversalItemCount || order.Distinct().Count() != order.Count)
        {
            reason = $"The item order needs {pattern.traversalItemCount} different items to re-roll";
            return false;
        }

        reason = null;
        return true;
    }

    /// <summary>
    /// What <paramref name="environment"/>'s region can be re-rolled as: itself, and the other environment of its
    /// pair when the map's pattern can take either.
    /// </summary>
    public List<EnvironmentType> ReRollReplacements(EnvironmentType environment)
    {
        var replacements = new List<EnvironmentType> { environment };
        var pattern = EnvironmentReroll.FindPattern(layout);
        if (pattern && EnvironmentReroll.Alternative(pattern, environment) is { } alternative) replacements.Add(alternative);
        return replacements;
    }

    /// <summary>
    /// Clears every room in <paramref name="environment"/>'s region and puts in its place that region, generated as
    /// <paramref name="replacement"/> (one of <see cref="ReRollReplacements"/>), from a fresh generation of the
    /// map's pattern, item order and environments. Doors between it and the rest of the map are not joined; the
    /// player reconnects it. Tries a few seeds for one whose rooms fit around the rooms that stay; when none does,
    /// takes the one that lands on the fewest rooms outside the region and clears those too. False, with the
    /// reason, only when no generation succeeds.
    /// </summary>
    public bool ReRollEnvironment(EnvironmentType environment, EnvironmentType replacement, int seed, out string message)
    {
        if (!CanReRollEnvironment(environment, out message)) return false;
        if (!ReRollReplacements(environment).Contains(replacement))
        {
            message = $"The {EnvironmentSlots.Name(environment)} region cannot become {EnvironmentSlots.Name(replacement)}";
            return false;
        }

        var pattern = EnvironmentReroll.FindPattern(layout);
        var detected = EnvironmentReroll.DetectChoices(layout, pattern);
        var region = EnvironmentReroll.Region(pattern, detected, environment).Value;
        var choices = EnvironmentReroll.WithReplacement(detected, replacement);
        var order = new List<MajorItem>(layout.itemOrder);
        var random = new System.Random(seed);

        RoomLayout best = null;
        HashSet<RoomAbstract> bestOverlapped = null;
        for (var attempt = 0; attempt < ReRollAttempts; attempt++)
        {
            var candidate = GenerateCopy(layout.gameMode, pattern, order, choices, random.Next(), out _);
            if (candidate == null) continue;

            var overlapped = EnvironmentReroll.Overlapped(layout, candidate, region);
            if (overlapped == null || (bestOverlapped != null && overlapped.Count >= bestOverlapped.Count)) continue;

            best = candidate;
            bestOverlapped = overlapped;
            if (overlapped.Count == 0) break;
        }

        if (best == null)
        {
            message = $"Could not generate a new {EnvironmentSlots.Name(replacement)}";
            return false;
        }

        var placed = 0;
        Edit(() => placed = EnvironmentReroll.Transplant(layout, best, region, environment, replacement, bestOverlapped));
        if (selected != null && !layout.roomAbstracts.Contains(selected))
        {
            selected = null;
            selectedExit = null;
        }

        message = $"Re-rolled {EnvironmentSlots.Name(replacement)}: {placed} rooms" +
                  (bestOverlapped.Count > 0 ? $", clearing {bestOverlapped.Count} rooms at its edge" : "") +
                  " - reconnect it to its neighbours";
        return true;
    }

    #endregion

    /// <summary>The layout patterns a game mode may generate from.</summary>
    public static List<LayoutPattern> Patterns(GameMode mode) =>
        Resources.LoadAll<LayoutPattern>("LayoutPatterns/").Where(p => p.allowedGameModes.HasFlag(mode)).OrderBy(p => p.name).ToList();

    private static readonly List<AchievementID> AllAchievements = Enum.GetValues(typeof(AchievementID)).Cast<AchievementID>().ToList();

    /// <summary>A random item order of the length <paramref name="pattern"/> hands out.</summary>
    public List<MajorItem> RollItemOrder(LayoutPattern pattern, int seed) =>
        LayoutExtensions.GenerateItemOrder(seed, pattern, AllAchievements, traversalItems);

    /// <summary>
    /// The items slot <paramref name="slot"/> of <paramref name="pattern"/>'s item order may hold after the items
    /// <paramref name="before"/> it, by the generator's own rules, with every achievement unlocked.
    /// </summary>
    public List<MajorItem> ItemOrderChoices(LayoutPattern pattern, int slot, IReadOnlyList<MajorItem> before) =>
        LayoutExtensions.ItemOrderChoices(slot, before, pattern.traversalItemCount, pattern, AllAchievements, traversalItems)
            .Select(i => i.type).ToList();

    /// <summary>
    /// Points each room back at the catalogue's current copy of its scene data. Returns how many rooms had
    /// no copy in the catalogue.
    /// </summary>
    private int Rebind(RoomLayout target)
    {
        var missing = 0;
        foreach (var room in target.roomAbstracts)
        {
            var info = FindRoom(room.assignedRoomInfo?.sceneName);
            if (info != null) room.assignedRoomInfo = info;
            else missing++;
        }

        return missing;
    }

    private void Replace(RoomLayout next, string file, bool isDirty)
    {
        layout = next;
        layout.itemOrder ??= new List<MajorItem>();
        path = file;
        dirty = isDirty;
        selected = null;
        selectedExit = null;
        _undo.Clear();
        _redo.Clear();
        Revalidate();
    }

    #endregion

    #region History

    /// <summary>Records the layout as it is, before an edit changes it.</summary>
    private void Snapshot()
    {
        PushUndo(Serialize(layout));
    }

    /// <summary>Marks the layout changed and revalidates it.</summary>
    private void Edited()
    {
        dirty = true;
        Revalidate();
    }

    /// <summary>Snapshots, applies an edit, and marks the layout changed.</summary>
    public void Edit(Action edit)
    {
        Snapshot();
        edit();
        Edited();
    }

    public void Undo() => StepHistory(_undo, _redo);

    public void Redo() => StepHistory(_redo, _undo);

    private void PushUndo(string snapshot)
    {
        _undo.Add(snapshot);
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private void StepHistory(List<string> from, List<string> to)
    {
        if (from.Count == 0) return;

        var selectedAt = selected?.gridPosition;
        to.Add(Serialize(layout));
        layout = Deserialize(from[^1]);
        from.RemoveAt(from.Count - 1);
        Rebind(layout);

        selected = selectedAt.HasValue ? layout.GetRoomAtPositon(selectedAt.Value) : null;
        selectedExit = null;
        Edited();
    }

    #endregion

    #region Validation

    /// <summary>
    /// When set, an edit only marks validation as pending, and whoever drives the session runs it with
    /// <see cref="RunValidation"/> once edits pause.
    /// </summary>
    public bool deferValidation;

    /// <summary>True when the layout changed since it was last validated and validation was deferred.</summary>
    public bool validationPending { get; private set; }

    /// <summary>Marks the layout changed, and validates it when auto-validate is on.</summary>
    public void Revalidate()
    {
        if (autoValidate && !deferValidation)
        {
            RunValidation();
            return;
        }

        validationPending = autoValidate;
        version++;
    }

    public void RunValidation()
    {
        version++;
        validationPending = false;
        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;
            issues = LayoutAuthoringValidation.Validate(layout, out var walk);
            reachability = walk;
        }
        catch (Exception e)
        {
            issues = new List<LayoutIssue> { new(LayoutIssueSeverity.Error, null, "Validation threw: " + e.Message) };
            reachability = null;
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }

        issues = issues.OrderBy(i => i.severity).ToList();
        roomsWithErrors = new HashSet<RoomAbstract>(issues
            .Where(i => i.severity == LayoutIssueSeverity.Error && i.room != null)
            .Select(i => i.room));
    }

    public int ErrorCount => issues.Count(i => i.severity == LayoutIssueSeverity.Error);

    #endregion

    #region Rooms and doors

    /// <summary>Places a room with its top-left cell at <paramref name="topLeft"/>, or returns null where it does not fit.</summary>
    public RoomAbstract PlaceRoom(RoomInfo info, Int2D topLeft)
    {
        if (!LayoutAuthoring.CanPlace(layout, info.size, topLeft)) return null;

        Snapshot();
        var room = LayoutAuthoring.Place(layout, info, topLeft, UnityEngine.Random.Range(0, int.MaxValue));
        if (layout.roomAbstracts.Count == 1) LayoutAuthoring.SetStartingRoom(layout, room);

        selected = room;
        selectedExit = null;
        Edited();
        return room;
    }

    public bool MoveRoom(RoomAbstract room, Int2D topLeft)
    {
        if (topLeft == room.gridPosition ||
            !LayoutAuthoring.CanPlace(layout, new Int2D(room.width, room.height), topLeft, room)) return false;

        Edit(() => LayoutAuthoring.Move(layout, room, topLeft));
        return true;
    }

    public void DeleteRoom(RoomAbstract room)
    {
        Edit(() => LayoutAuthoring.Remove(layout, room));
        if (selected == room) selected = null;
        selectedExit = null;
    }

    /// <summary>
    /// Selects a joined door, or joins an open one to the door facing it. False, with the reason, when
    /// nothing faces it.
    /// </summary>
    public bool ClickDoor(RoomAbstract room, ExitLimitations door, out string reason)
    {
        reason = null;
        selected = room;

        var existing = ExitAt(room, door);
        if (existing != null)
        {
            selectedExit = existing;
            return true;
        }

        var before = Serialize(layout);
        if (!LayoutAuthoring.TryConnect(layout, room, door, out reason))
        {
            selectedExit = null;
            return false;
        }

        PushUndo(before);
        selectedExit = room.exits.Last();
        Edited();
        return true;
    }

    public void Disconnect(RoomAbstract room, ExitAbstract exit)
    {
        Edit(() => LayoutAuthoring.Disconnect(layout, room, exit));
        if (selectedExit == exit) selectedExit = null;
    }

    public void DisconnectAll(RoomAbstract room)
    {
        Edit(() => LayoutAuthoring.DisconnectAll(layout, room));
        selectedExit = null;
    }

    /// <summary>Joins every open door that has a door facing it, on the given rooms or the whole map. Returns how many.</summary>
    public int ConnectAll(IEnumerable<RoomAbstract> rooms = null)
    {
        var joined = 0;
        Edit(() => joined = LayoutAuthoring.ConnectEverything(layout, rooms));
        return joined;
    }

    public void SetStartingRoom(RoomAbstract room) => Edit(() => LayoutAuthoring.SetStartingRoom(layout, room));

    public void ToggleEnvironmentStart(RoomAbstract room) => Edit(() => room.isEnvironmentStart = !room.isEnvironmentStart);

    /// <summary>Sets each room's expected item count to when the walk first reaches it. Returns how many changed.</summary>
    public int StampExpected()
    {
        if (reachability == null) return 0;

        var changed = 0;
        Edit(() => changed = LayoutAuthoring.StampExpectedCapabilities(layout, reachability));
        return changed;
    }

    public static ExitAbstract ExitAt(RoomAbstract room, ExitLimitations door) =>
        room.exits.FirstOrDefault(e => e.direction == door.direction && e.localGridPosition == door.localGridPosition);

    #endregion

    #region Item order

    /// <summary>Applies an edit to the item order and recomputes the capabilities each item brings.</summary>
    public void EditItemOrder(Action<List<MajorItem>> edit)
    {
        Edit(() =>
        {
            edit(layout.itemOrder ??= new List<MajorItem>());
            RecomputeCapabilities();
        });
    }

    /// <summary>
    /// Puts <paramref name="item"/> in slot <paramref name="index"/> of the item order, swapping it with the
    /// slot's old item everywhere: rooms holding the old item take the new one, and a slot or room already
    /// holding the new item takes the old one.
    /// </summary>
    public void ReplaceOrderItem(int index, MajorItem item)
    {
        var order = layout.itemOrder;
        if (order == null || index < 0 || index >= order.Count || order[index] == item) return;

        var old = order[index];
        EditItemOrder(o =>
        {
            var other = o.IndexOf(item);
            if (other >= 0) o[other] = old;
            o[index] = item;

            foreach (var room in layout.roomAbstracts)
            {
                if (old != MajorItem.None && room.majorItem == old) room.majorItem = item;
                else if (room.majorItem == item) room.majorItem = old;
            }
        });
    }

    /// <summary>Orders the traversal items placed in rooms by each room's expected item count.</summary>
    public void ItemOrderFromRooms()
    {
        EditItemOrder(order =>
        {
            var placed = layout.roomAbstracts
                .Where(r => traversalItems.ContainsKey(r.majorItem))
                .OrderBy(r => r.expectedCapabilitiesIndex)
                .Select(r => r.majorItem)
                .ToList();
            order.Clear();
            order.AddRange(placed);
        });
    }

    private void RecomputeCapabilities()
    {
        var order = (layout.itemOrder ?? new List<MajorItem>()).Where(traversalItems.ContainsKey).ToList();
        layout.traversalCapabilities = LayoutExtensions.GetTraversalCapabilities(order, traversalItems);
        layout.traversalItemCount = order.Count;
    }

    #endregion

    #region Generator tools

    /// <summary>The scenes that could stand in for a room, recomputed only after the layout changes.</summary>
    public List<RoomInfo> Alternatives(RoomAbstract room, bool anyEnvironment)
    {
        var key = (room, version, anyEnvironment);
        if (_alternatives == null || _alternativesFor != key)
        {
            _alternatives = LayoutAuthoring.Alternatives(layout, room, _catalog, anyEnvironment);
            _alternativesFor = key;
        }

        return _alternatives;
    }

    /// <summary>Puts <paramref name="info"/> in the room's place, or a random stand-in when it is null. False when nothing fits.</summary>
    public bool ReRoll(RoomAbstract room, RoomInfo info, bool anyEnvironment)
    {
        var alternatives = Alternatives(room, anyEnvironment);
        if (alternatives.Count == 0) return false;

        Edit(() => LayoutAuthoring.Reassign(layout, room,
            info ?? alternatives[UnityEngine.Random.Range(0, alternatives.Count)]));
        selected = room;
        return true;
    }

    /// <summary>
    /// Has generation build the rooms between two rooms, from <paramref name="from"/>'s environment. On any
    /// result but Connected the layout is put back as it was.
    /// </summary>
    public LayoutPathFilling.ConnectResult Connect(RoomAbstract from, RoomAbstract to, int seed)
    {
        var before = Serialize(layout);
        if (layout.traversalCapabilities is not { Count: > 0 }) RecomputeCapabilities();

        LayoutPathFilling.ConnectResult result;

        var previous = Debug.unityLogger.logEnabled;
        try
        {
            Debug.unityLogger.logEnabled = false;
            result = LayoutPathFilling.ConnectRooms(layout, catalogLists, from, to, new MicrosoftRandom(seed));
        }
        catch (Exception e)
        {
            Debug.unityLogger.logEnabled = previous;
            Debug.LogException(e);
            result = LayoutPathFilling.ConnectResult.Failed;
        }
        finally
        {
            Debug.unityLogger.logEnabled = previous;
        }

        if (result != LayoutPathFilling.ConnectResult.Connected)
        {
            layout = Deserialize(before);
            Rebind(layout);
            selected = null;
            selectedExit = null;
            Revalidate();
            return result;
        }

        PushUndo(before);
        Edited();
        return result;
    }

    public static string Explain(LayoutPathFilling.ConnectResult result) => result switch
    {
        LayoutPathFilling.ConnectResult.Connected => "Connected",
        LayoutPathFilling.ConnectResult.AlreadyConnected => "Those rooms are already joined",
        LayoutPathFilling.ConnectResult.NoRoute => "No free route between them",
        LayoutPathFilling.ConnectResult.NoCapabilities => "Set an item order first",
        _ => "Generation couldn't fill that route - try again or clear space",
    };

    #endregion
}
