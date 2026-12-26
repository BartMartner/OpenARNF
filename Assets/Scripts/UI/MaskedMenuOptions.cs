using UnityEngine;

/// <summary>Scrolls <see cref="content"/> behind its masked parent to keep the selected option in view.</summary>
public class MaskedMenuOptions : MenuOptions
{
    public RectTransform content;

    [Tooltip("How much of the list stays visible above and below the selected option.")]
    public float margin = 24;

    private void LateUpdate()
    {
        if (_selectedMenuOptionIndex >= menuOptions.Count || !selectedMenuOption) return;

        var row = (RectTransform)selectedMenuOption.transform;
        var middle = -(row.localPosition.y + row.rect.center.y);
        var reach = row.rect.height / 2 + margin;
        var viewHeight = ((RectTransform)content.parent).rect.height;

        var y = content.anchoredPosition.y;
        y = Mathf.Clamp(y, middle + reach - viewHeight, middle - reach);
        y = Mathf.Clamp(y, 0, Mathf.Max(0, content.rect.height - viewHeight));
        content.anchoredPosition = new Vector2(content.anchoredPosition.x, y);
    }
}
