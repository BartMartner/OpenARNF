using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>
/// The catalogue down the left of the map maker: search and filters over every room, one row per room. Clicking
/// a row makes it the stamp, placed once by the next click on the map; clicking it again clears the stamp, and
/// dragging it onto the map places it.
/// </summary>
public sealed class RoomPalette : MonoBehaviour
{
    [SerializeField] private TMP_InputField _search;
    [SerializeField] private ChoiceButton _environment;
    [SerializeField] private ChoiceButton _type;
    [SerializeField] private TMP_InputField _size;
    [SerializeField] private TextMeshProUGUI _count;
    [SerializeField] private VirtualList _list;
    [SerializeField] private Color _rowColor = new(0.19f, 0.19f, 0.23f);
    [SerializeField] private Color _stampColor = new(0.25f, 0.4f, 0.6f);

    private static readonly EnvironmentType[] Environments = (EnvironmentType[])Enum.GetValues(typeof(EnvironmentType));
    private static readonly RoomType[] Types = (RoomType[])Enum.GetValues(typeof(RoomType));
    private static readonly List<string> EnvironmentNames = new[] { "All environments" }.Concat(Environments.Select(e => e.ToString())).ToList();
    private static readonly List<string> TypeNames = new[] { "All room types" }.Concat(Types.Select(t => t.ToString())).ToList();

    private MapMakerScreen _screen;
    private List<RoomInfo> _filtered = new();
    private RoomInfo _drawnStamp;
    private int _environmentIndex;
    private int _typeIndex;

    public void Init(MapMakerScreen screen)
    {
        _screen = screen;
        _list.Init(BindRow);
        _search.onValueChanged.AddListener(_ => Refresh());
        _size.onValueChanged.AddListener(_ => Refresh());
        SetFilters();
        Refresh();
    }

    private void SetFilters()
    {
        _environment.Set(EnvironmentNames, _environmentIndex, i => { _environmentIndex = i; SetFilters(); Refresh(); });
        _type.Set(TypeNames, _typeIndex, i => { _typeIndex = i; SetFilters(); Refresh(); });
    }

    private void LateUpdate()
    {
        if (_screen == null || _drawnStamp == _screen.stamp) return;
        _drawnStamp = _screen.stamp;
        _list.Rebind();
    }

    private void Refresh()
    {
        var search = _search.text.Trim();
        var size = _size.text.Trim();
        _filtered = _screen.session.catalog.Where(info =>
                (_environmentIndex == 0 || info.environmentType == Environments[_environmentIndex - 1]) &&
                (_typeIndex == 0 || info.roomType == Types[_typeIndex - 1]) &&
                (size.Length == 0 || $"{info.size.x}x{info.size.y}" == size) &&
                (search.Length == 0 || info.sceneName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                 RoomConfiguration.Of(info).DoorLabel().IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0))
            .ToList();

        _count.text = $"{_filtered.Count} rooms - click one to stamp it";
        _list.SetCount(_filtered.Count);
        _list.ScrollToTop();
    }

    private void BindRow(GameObject go, int index)
    {
        var info = _filtered[index];
        go.GetComponent<PaletteRowView>().Bind(info, info == _screen.stamp ? _stampColor : _rowColor,
            () => _screen.stamp = _screen.stamp == info ? null : info,
            position => _screen.mapView.DragFromPalette(info, position),
            position => _screen.mapView.DropFromPalette(info, position));
    }
}
