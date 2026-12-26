using System;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The map maker scene's root: creates the session, starts the panels around the map view, and holds what the
/// panels share - the room being stamped, the room a Connect To starts from, and whether re-rolls may draw from
/// any environment. Opens the map named by <see cref="pendingMapPath"/> when one is set, picks up the map that was
/// being edited when coming back from a playtest, and otherwise starts on the new map dialog, or a generated seed
/// in the editor.
/// </summary>
public sealed class MapMakerScreen : MonoBehaviour
{
    private const float NoticeSeconds = 2.5f;
    private const float ValidateAfterSeconds = 0.5f;

    /// <summary>The map file the next opening of the scene loads, or null for a blank map.</summary>
    public static string pendingMapPath;

    [SerializeField] private MapView _mapView;
    [SerializeField] private MapMakerToolbar _toolbar;
    [SerializeField] private RoomPalette _palette;
    [SerializeField] private MapMakerInspector _inspector;
    [SerializeField] private IssuesPanel _issues;
    [SerializeField] private ConfirmDialog _confirm;
    [SerializeField] private MapFileDialog _fileDialog;
    [SerializeField] private NewMapDialog _newMapDialog;
    [SerializeField] private TextMeshProUGUI _notice;

    [Tooltip("Editor only: when above zero and no map is pending, the scene opens on this generated seed.")]
    [SerializeField] private int _debugSeed;

    public MapMakerSession session { get; private set; }
    public MapView mapView => _mapView;

    /// <summary>The room the next click on empty grid places, or null.</summary>
    [NonSerialized] public RoomInfo stamp;

    /// <summary>The room a Connect To starts from while waiting for its target, or null.</summary>
    [NonSerialized] public RoomAbstract connectFrom;

    public bool rerollAnyEnvironment;

    /// <summary>The map being edited while a playtest runs, with the view it was seen at.</summary>
    private static (MapMakerSession session, int zoom, Vector2 pan)? _kept;

    private float _noticeUntil;
    private MapMakerShortcuts _shortcuts;
    private int _seenVersion = -1;
    private float _lastChange;
    private CursorLockMode _gameCursorLock;
    private bool _gameCursorVisible;

    /// <summary>Fullscreen play hides and locks the cursor; the map maker needs it.</summary>
    private void OnEnable()
    {
        _gameCursorLock = Cursor.lockState;
        _gameCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnDisable()
    {
        Cursor.lockState = _gameCursorLock;
        Cursor.visible = _gameCursorVisible;
    }

    private void Start()
    {
        var kept = _kept;
        _kept = null;
        session = kept?.session ?? MapMakerSession.FromResources();

        var path = pendingMapPath;
        pendingMapPath = null;
        var startOnNewMap = false;
        if (kept == null)
        {
            if (!string.IsNullOrEmpty(path))
            {
                if (!session.Load(path, out _, out var error)) Debug.LogError($"[map maker] could not open {path}: {error}");
            }
#if UNITY_EDITOR
            else if (_debugSeed > 0)
            {
                if (!session.ImportSeed(_debugSeed, out var generationError)) Debug.LogException(generationError);
            }
#endif
            else
            {
                startOnNewMap = true;
            }
        }

        session.deferValidation = true;
        _shortcuts = new MapMakerShortcuts();

        _notice.gameObject.SetActive(false);
        _toolbar.Init(this);
        _palette.Init(this);
        _inspector.Init(this);
        _issues.Init(this);
        _newMapDialog.Init(this);
        _mapView.DoorRefused += reason => Notify("Can't connect: " + reason);
        _mapView.Bind(this);

        if (kept != null) _mapView.SetView(kept.Value.zoom, kept.Value.pan);
        if (startOnNewMap) _newMapDialog.Show(false);
    }

    private void OnDestroy() => _shortcuts?.Dispose();

    private void Update()
    {
        if (_notice.gameObject.activeSelf && Time.unscaledTime > _noticeUntil) _notice.gameObject.SetActive(false);
        if (session == null) return;

        HandleShortcuts();

        if (_seenVersion != session.version)
        {
            _seenVersion = session.version;
            _lastChange = Time.unscaledTime;
        }
        else if (session.validationPending && Time.unscaledTime - _lastChange >= ValidateAfterSeconds)
        {
            session.RunValidation();
            _seenVersion = session.version;
        }
    }

    private void HandleShortcuts()
    {
        if (_shortcuts.Pressed(_shortcuts.save)) Save();
        if (_shortcuts.Pressed(_shortcuts.undo)) session.Undo();
        if (_shortcuts.Pressed(_shortcuts.redo)) session.Redo();

        if (_shortcuts.Pressed(_shortcuts.delete) && session.selected != null &&
            session.layout.roomAbstracts.Contains(session.selected))
        {
            session.DeleteRoom(session.selected);
        }

        if (_shortcuts.Pressed(_shortcuts.frame))
        {
            if (session.selected != null && session.layout.roomAbstracts.Contains(session.selected)) _mapView.Frame(session.selected);
            else _mapView.FrameAll();
        }

        if (_shortcuts.Pressed(_shortcuts.cancel)) Cancel();
        if (_shortcuts.Pressed(_shortcuts.zoomIn)) _mapView.ZoomAboutCentre(_mapView.zoom + 1);
        if (_shortcuts.Pressed(_shortcuts.zoomOut)) _mapView.ZoomAboutCentre(_mapView.zoom - 1);

        var pan = _shortcuts.PanThisFrame();
        if (pan != Vector2.zero) _mapView.Pan(pan);
    }

    /// <summary>Drops whatever is in progress - a dragged room, a Connect To, the stamp - or else the selection.</summary>
    private void Cancel()
    {
        if (_mapView.CancelMove()) return;

        if (connectFrom != null || stamp != null)
        {
            connectFrom = null;
            stamp = null;
            _mapView.HideGhost();
            return;
        }

        session.selected = null;
        session.selectedExit = null;
    }

    #region Files and playtest

    public void NewMap() => ConfirmDiscard(() => _newMapDialog.Show(true));

    public void Open() => ConfirmDiscard(() => _fileDialog.ShowOpen(path =>
    {
        if (!session.Load(path, out var missing, out var error))
        {
            Notify("Could not open " + CustomMaps.DisplayName(path) + ": " + error);
            return;
        }

        _mapView.FrameAll();
        if (missing > 0) Notify($"{missing} rooms are no longer in the game and keep the data they were saved with");
    }));

    /// <summary>Saves to the map's file, or asks for a name when it has none yet.</summary>
    public void Save()
    {
        if (string.IsNullOrEmpty(session.path))
        {
            SaveAs();
            return;
        }

        SaveTo(session.path);
    }

    public void SaveAs()
    {
        var name = string.IsNullOrEmpty(session.path) ? "" : CustomMaps.DisplayName(session.path);
        _fileDialog.ShowSave(name, path =>
        {
            if (path != session.path && File.Exists(path))
            {
                Confirm($"Replace the map {CustomMaps.DisplayName(path)}?", "Replace", () => SaveTo(path));
                return;
            }

            SaveTo(path);
        });
    }

    private void SaveTo(string path)
    {
        try
        {
            session.Save(path);
            Notify("Saved " + CustomMaps.DisplayName(path));
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Notify("Could not save: " + e.Message);
        }
    }

    public void Playtest()
    {
        session.RunValidation();
        var errors = session.ErrorCount;
        if (errors > 0) Confirm($"This map has {errors} validation errors. Play it anyway?", "Play anyway", StartPlaytest);
        else StartPlaytest();
    }

    private void StartPlaytest()
    {
        var path = Path.Combine(Application.temporaryCachePath, "MapMakerPlaytest" + CustomMaps.Extension);
        session.WriteCopy(path);

        _kept = (session, _mapView.zoom, _mapView.panPosition);
        var mode = session.layout.gameMode == GameMode.MegaMap ? GameMode.MegaMap : GameMode.Normal;
        if (MapMakerPlaytest.Start(path, mode)) return;

        _kept = null;
        Notify("Playtests need the save manager - open the map maker from the start screen");
    }

    public void Exit() => ConfirmDiscard(() => SceneManager.LoadScene(MapMakerPlaytest.StartScene));

    /// <summary>
    /// Asks, then clears every room in an environment's region and generates it afresh as
    /// <paramref name="replacement"/>; undo brings the old rooms back.
    /// </summary>
    public void ReRollEnvironment(EnvironmentType environment, EnvironmentType replacement)
    {
        if (!session.CanReRollEnvironment(environment, out var reason))
        {
            Notify(reason);
            return;
        }

        var name = EnvironmentSlots.Name(environment);
        var generating = replacement == environment ? "new rooms" : EnvironmentSlots.Name(replacement) + " in its place";
        Confirm($"Clear every room in the {name} region and generate {generating}? Doors to the rest of the map will need reconnecting.",
            "Clear and Re-roll", () =>
            {
                session.ReRollEnvironment(environment, replacement, UnityEngine.Random.Range(0, int.MaxValue), out var message);
                Notify(message);
            });
    }

    #endregion

    /// <summary>Shows a short message over the top of the map for a few seconds.</summary>
    public void Notify(string message)
    {
        _notice.text = message;
        _notice.gameObject.SetActive(true);
        _noticeUntil = Time.unscaledTime + NoticeSeconds;
    }

    public void Confirm(string question, string confirmLabel, Action onConfirm) => _confirm.Ask(question, confirmLabel, onConfirm);

    /// <summary>Runs <paramref name="discard"/> at once when the map has no unsaved edits, otherwise after asking.</summary>
    public void ConfirmDiscard(Action discard)
    {
        if (!session.dirty) discard();
        else Confirm("Discard unsaved changes to this map?", "Discard", discard);
    }
}
