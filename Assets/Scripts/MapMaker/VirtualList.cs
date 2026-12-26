using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A scrolling list of fixed-height rows that only keeps the rows in view: as it scrolls, rows that leave the
/// view are moved to where they are needed and bound to the item now there. Rows are instances of
/// <see cref="_rowPrefab"/>.
/// </summary>
[RequireComponent(typeof(ScrollRect))]
public sealed class VirtualList : MonoBehaviour
{
    [SerializeField] private RectTransform _rowPrefab;
    [SerializeField] private float _rowHeight = 32;

    private ScrollRect _scroll;
    private Action<GameObject, int> _bindRow;
    private int _count;
    private readonly List<GameObject> _rows = new();
    private readonly Dictionary<GameObject, int> _bound = new();

    private RectTransform content => _scroll.content;

    public void Init(Action<GameObject, int> bindRow)
    {
        _scroll = GetComponent<ScrollRect>();
        _bindRow = bindRow;
        _scroll.onValueChanged.AddListener(_ => Refresh());
    }

    public void SetCount(int count)
    {
        _count = count;
        content.sizeDelta = new Vector2(content.sizeDelta.x, count * _rowHeight);
        _bound.Clear();
        Refresh();
    }

    /// <summary>Rebinds every visible row, for when the items changed but not their number.</summary>
    public void Rebind()
    {
        _bound.Clear();
        Refresh();
    }

    public void ScrollToTop() => content.anchoredPosition = Vector2.zero;

    private void OnRectTransformDimensionsChange()
    {
        if (_scroll) Refresh();
    }

    private void Refresh()
    {
        if (_bindRow == null) return;

        var needed = Mathf.Min(_count, Mathf.CeilToInt(_scroll.viewport.rect.height / _rowHeight) + 2);
        while (_rows.Count < needed)
        {
            var row = Instantiate(_rowPrefab, content);
            row.anchorMin = new Vector2(0, 1);
            row.anchorMax = new Vector2(1, 1);
            row.pivot = new Vector2(0.5f, 1);
            row.sizeDelta = new Vector2(0, _rowHeight - 2);
            _rows.Add(row.gameObject);
        }

        var first = Mathf.Clamp(Mathf.FloorToInt(content.anchoredPosition.y / _rowHeight), 0, Mathf.Max(0, _count - needed));
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var index = first + i;
            var visible = i < needed && index < _count;
            row.SetActive(visible);
            if (!visible) continue;

            ((RectTransform)row.transform).anchoredPosition = new Vector2(0, -index * _rowHeight);
            if (_bound.TryGetValue(row, out var boundIndex) && boundIndex == index) continue;

            _bindRow(row, index);
            _bound[row] = index;
        }
    }
}
