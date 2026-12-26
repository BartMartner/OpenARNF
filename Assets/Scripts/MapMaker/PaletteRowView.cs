using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One room in the <see cref="RoomPalette"/>: its tile map, name, and environment, type and doors. Clicking it
/// stamps it; dragging it sideways carries it out onto the map, while dragging up or down scrolls the list.
/// </summary>
public sealed class PaletteRowView : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler,
    IEndDragHandler
{
    [SerializeField] private Image _background;
    [SerializeField] private RawImage _picture;
    [SerializeField] private TextMeshProUGUI _title;
    [SerializeField] private TextMeshProUGUI _detail;
    [SerializeField] private Button _button;
    [SerializeField] private Vector2 _pictureBox = new(84, 48);

    private Action<Vector2> _onDrag;
    private Action<Vector2> _onDrop;
    private ScrollRect _scroll;
    private bool _carrying;

    public void Bind(RoomInfo info, Color background, Action onClick, Action<Vector2> onDrag, Action<Vector2> onDrop)
    {
        _background.color = background;
        _title.text = info.sceneName;
        _detail.text = $"{info.environmentType} · {info.roomType} · {RoomConfiguration.Of(info)}";

        var texture = RoomTileMaps.Texture(info.sceneName, info.environmentType);
        _picture.texture = texture ? texture : Texture2D.whiteTexture;
        _picture.color = texture ? Color.white : new Color(0.35f, 0.35f, 0.35f);

        var width = info.size.x * Constants.roomWidth;
        var height = info.size.y * Constants.roomHeight;
        var scale = Mathf.Min(_pictureBox.x / width, _pictureBox.y / height);
        _picture.rectTransform.sizeDelta = new Vector2(width * scale, height * scale);

        _button.onClick.RemoveAllListeners();
        _button.onClick.AddListener(() => onClick());
        _onDrag = onDrag;
        _onDrop = onDrop;
    }

    private ScrollRect scroll => _scroll ? _scroll : _scroll = GetComponentInParent<ScrollRect>();

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        if (scroll) ExecuteEvents.Execute(scroll.gameObject, eventData, ExecuteEvents.initializePotentialDrag);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        _carrying = Mathf.Abs(eventData.delta.x) > Mathf.Abs(eventData.delta.y);
        if (!_carrying && scroll) ExecuteEvents.Execute(scroll.gameObject, eventData, ExecuteEvents.beginDragHandler);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_carrying) _onDrag?.Invoke(eventData.position);
        else if (scroll) ExecuteEvents.Execute(scroll.gameObject, eventData, ExecuteEvents.dragHandler);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (_carrying) _onDrop?.Invoke(eventData.position);
        else if (scroll) ExecuteEvents.Execute(scroll.gameObject, eventData, ExecuteEvents.endDragHandler);
        _carrying = false;
    }
}
