using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The strip across the top of the map maker: new, open, save and save as, undo and redo, joining doors,
/// validation, playtest, framing and zoom, the map's name, and exit.
/// </summary>
public sealed class MapMakerToolbar : MonoBehaviour
{
    [SerializeField] private Button _new;
    [SerializeField] private Button _open;
    [SerializeField] private Button _save;
    [SerializeField] private Button _saveAs;
    [SerializeField] private Button _undo;
    [SerializeField] private Button _redo;
    [SerializeField] private Button _connectAll;
    [SerializeField] private Button _stampExpected;
    [SerializeField] private Toggle _autoValidate;
    [SerializeField] private Button _validate;
    [SerializeField] private Button _playtest;
    [SerializeField] private Button _frame;
    [SerializeField] private Button _zoomOut;
    [SerializeField] private TextMeshProUGUI _zoom;
    [SerializeField] private Button _zoomIn;
    [SerializeField] private TextMeshProUGUI _name;
    [SerializeField] private Button _exit;

    private MapMakerScreen _screen;

    private MapMakerSession session => _screen.session;

    public void Init(MapMakerScreen screen)
    {
        _screen = screen;

        _new.onClick.AddListener(_screen.NewMap);
        _open.onClick.AddListener(_screen.Open);
        _save.onClick.AddListener(_screen.Save);
        _saveAs.onClick.AddListener(_screen.SaveAs);
        _undo.onClick.AddListener(session.Undo);
        _redo.onClick.AddListener(session.Redo);
        _connectAll.onClick.AddListener(() => _screen.Notify($"Joined {session.ConnectAll()} doors"));
        _stampExpected.onClick.AddListener(() => _screen.Notify($"Updated {session.StampExpected()} rooms"));

        _autoValidate.SetIsOnWithoutNotify(session.autoValidate);
        _autoValidate.onValueChanged.AddListener(on =>
        {
            session.autoValidate = on;
            if (on) session.Revalidate();
        });
        _validate.onClick.AddListener(session.RunValidation);
        _playtest.onClick.AddListener(_screen.Playtest);
        _exit.onClick.AddListener(_screen.Exit);

        _frame.onClick.AddListener(_screen.mapView.FrameAll);
        _zoomOut.onClick.AddListener(() => _screen.mapView.ZoomAboutCentre(_screen.mapView.zoom - 1));
        _zoomIn.onClick.AddListener(() => _screen.mapView.ZoomAboutCentre(_screen.mapView.zoom + 1));
    }

    private void LateUpdate()
    {
        if (_screen == null) return;

        _undo.interactable = session.canUndo;
        _redo.interactable = session.canRedo;
        _stampExpected.interactable = session.reachability != null;
        _zoom.text = _screen.mapView.zoom + "x";
        var name = string.IsNullOrEmpty(session.path) ? "untitled" : Path.GetFileNameWithoutExtension(session.path);
        _name.text = (session.dirty ? "* " : "") + name;
    }
}
