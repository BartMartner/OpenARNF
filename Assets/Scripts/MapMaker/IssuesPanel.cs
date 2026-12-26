using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// The validation results along the bottom of the map maker: a count of errors and warnings, then one row per
/// issue. Clicking a row selects its room and centres the map on it.
/// </summary>
public sealed class IssuesPanel : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI _summary;
    [SerializeField] private VirtualList _list;
    [SerializeField] private Color _error = new(1f, 0.47f, 0.4f);
    [SerializeField] private Color _warning = new(1f, 0.8f, 0.33f);
    [SerializeField] private Color _info = new(0.6f, 0.62f, 0.66f);

    private MapMakerScreen _screen;
    private int _drawnVersion = -1;

    private MapMakerSession session => _screen.session;

    public void Init(MapMakerScreen screen)
    {
        _screen = screen;
        _list.Init(BindRow);
    }

    private void LateUpdate()
    {
        if (_screen == null || _drawnVersion == session.version) return;
        _drawnVersion = session.version;

        var errors = session.issues.Count(i => i.severity == LayoutIssueSeverity.Error);
        var warnings = session.issues.Count(i => i.severity == LayoutIssueSeverity.Warning);
        var verdict = errors == 0 && session.reachability != null ? "  -  playable" : "";
        _summary.text = session.autoValidate || session.reachability != null
            ? $"Validation: {errors} errors, {warnings} warnings{verdict}"
            : "Validation is off - press Validate";

        _list.SetCount(session.issues.Count);
    }

    private void BindRow(GameObject go, int index)
    {
        var issue = session.issues[index];
        var colour = issue.severity == LayoutIssueSeverity.Error ? _error :
            issue.severity == LayoutIssueSeverity.Warning ? _warning : _info;
        var where = issue.room == null ? "" : $"<b>{issue.room.assignedRoomInfo?.sceneName}</b> {issue.room.gridPosition}  ";
        var text = $"<color=#{ColorUtility.ToHtmlStringRGB(colour)}>{issue.severity}</color>  {where}{issue.message}";

        var room = issue.room;
        go.GetComponent<IssueRowView>().Bind(text, room == null ? null : () =>
        {
            session.selected = room;
            session.selectedExit = null;
            _screen.mapView.Frame(room);
        });
    }
}
