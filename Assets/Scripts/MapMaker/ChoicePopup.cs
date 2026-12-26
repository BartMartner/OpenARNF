using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The list a <see cref="ChoiceButton"/> opens, shown under the button with a filter field for long lists, and
/// wide enough for its longest option. Picking an option or clicking outside the list closes it. One lives in the scene, inactive until shown.
/// </summary>
public sealed class ChoicePopup : MonoBehaviour
{
    private const int FilterAbove = 12;
    private const int MaxVisibleRows = 14;

    [SerializeField] private RectTransform _panel;
    [SerializeField] private TMP_InputField _filter;
    [SerializeField] private VirtualList _list;
    [SerializeField] private Button _closeArea;
    [SerializeField] private float _rowHeight = 28;
    [SerializeField] private float _minWidth = 320;
    [SerializeField] private Color _rowColor = new(0.19f, 0.19f, 0.23f);
    [SerializeField] private Color _currentRowColor = new(0.25f, 0.4f, 0.6f);

    private static ChoicePopup _instance;

    private IList<string> _options = Array.Empty<string>();
    private List<int> _shown = new();
    private int _current;
    private Action<int> _onPick;
    private bool _initialized;

    private void Awake() => Init();

    private void Init()
    {
        if (_initialized) return;
        _initialized = true;
        _instance = this;
        _list.Init(BindRow);
        _filter.onValueChanged.AddListener(_ => Refilter());
        _closeArea.onClick.AddListener(Close);
    }

    public static void Show(RectTransform anchor, IList<string> options, int current, Action<int> onPick)
    {
        if (!_instance)
        {
            var canvas = anchor.GetComponentInParent<Canvas>().rootCanvas;
            var popup = canvas.GetComponentInChildren<ChoicePopup>(true);
            if (!popup) return;
            popup.Init();
        }

        _instance.Open(anchor, options, current, onPick);
    }

    /// <summary>Opens the list as a menu with its top-left corner at a screen point, with no option marked current.</summary>
    public static void ShowAt(Canvas canvas, Vector2 screenPoint, IList<string> options, Action<int> onPick)
    {
        if (!_instance)
        {
            var popup = canvas.rootCanvas.GetComponentInChildren<ChoicePopup>(true);
            if (!popup) return;
            popup.Init();
        }

        var root = (RectTransform)_instance.transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPoint, null, out var local);
        _instance.Open(local, 0, options, -1, onPick);
    }

    private void Open(RectTransform anchor, IList<string> options, int current, Action<int> onPick)
    {
        var root = (RectTransform)transform;
        var corners = new Vector3[4];
        anchor.GetWorldCorners(corners);
        Open(root.InverseTransformPoint(corners[0]), anchor.rect.width, options, current, onPick);
    }

    /// <summary>Opens the list with its top-left corner at <paramref name="below"/>, in this object's local units.</summary>
    private void Open(Vector2 below, float anchorWidth, IList<string> options, int current, Action<int> onPick)
    {
        _options = options;
        _current = current;
        _onPick = onPick;

        gameObject.SetActive(true);
        transform.SetAsLastSibling();

        var filtered = options.Count > FilterAbove;
        _filter.gameObject.SetActive(filtered);
        _filter.SetTextWithoutNotify("");

        var root = (RectTransform)transform;
        var height = Mathf.Min(options.Count, MaxVisibleRows) * _rowHeight + 12 + (filtered ? ((RectTransform)_filter.transform).rect.height + 6 : 0);
        var longest = options.Count == 0 ? 0 : options.Max(o => _filter.textComponent.GetPreferredValues(o).x);
        var width = Mathf.Max(_minWidth, anchorWidth, longest + 40);
        var x = Mathf.Clamp(below.x, root.rect.xMin, root.rect.xMax - width);
        var y = Mathf.Max(below.y, root.rect.yMin + height);

        _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
        _panel.pivot = new Vector2(0, 1);
        _panel.anchoredPosition = new Vector2(x, y);
        _panel.sizeDelta = new Vector2(width, height);

        Canvas.ForceUpdateCanvases();
        Refilter();
        if (filtered) _filter.ActivateInputField();
    }

    private void Refilter()
    {
        var filter = _filter.text.Trim();
        _shown = Enumerable.Range(0, _options.Count)
            .Where(i => filter.Length == 0 || _options[i].IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();
        _list.SetCount(_shown.Count);
        _list.ScrollToTop();
    }

    private void Close() => gameObject.SetActive(false);

    private void BindRow(GameObject go, int index)
    {
        var row = go.GetComponent<ChoiceRowView>();
        var option = _shown[index];
        row.Bind(_options[option], option == _current ? _currentRowColor : _rowColor, () =>
        {
            Close();
            if (option != _current) _onPick?.Invoke(option);
        });
    }
}
