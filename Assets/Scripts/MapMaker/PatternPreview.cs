using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A layout pattern drawn small: its bounds, and a labelled box per environment region coloured as the map view
/// colours that environment. Regions are pooled instances of <see cref="_regionPrefab"/>, a filled Image with a
/// label child. Without a pattern it shows <see cref="_placeholder"/> instead.
/// </summary>
public sealed class PatternPreview : MonoBehaviour
{
    private const float RandomAlpha = 0.35f;

    [SerializeField] private RectTransform _area;
    [SerializeField] private RectTransform _bounds;
    [SerializeField] private Image _regionPrefab;
    [SerializeField] private TextMeshProUGUI _placeholder;
    [SerializeField] private TextMeshProUGUI _caption;

    private UIPool<Image> _regions;
    private LayoutPattern _pattern;
    private int[] _environmentChoices;
    private bool _shown;

    /// <summary>
    /// Draws <paramref name="pattern"/> with each region as <paramref name="environmentChoices"/> makes it, or as
    /// authored when null; a region left open by a Random choice is drawn faint and names both options.
    /// </summary>
    public void Show(LayoutPattern pattern, int[] environmentChoices, string placeholder = "Random pattern")
    {
        _pattern = pattern;
        _environmentChoices = environmentChoices;
        _shown = true;
        _placeholder.text = placeholder;
        Draw();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_shown) Draw();
    }

    private void Draw()
    {
        _regions ??= new UIPool<Image>(_regionPrefab, _bounds);
        var pattern = _pattern;
        var environmentChoices = _environmentChoices;

        _placeholder.gameObject.SetActive(!pattern);
        _bounds.gameObject.SetActive(pattern);
        _caption.gameObject.SetActive(pattern);
        if (!pattern) return;

        _caption.text = $"{pattern.name} - {pattern.width} x {pattern.height}, {pattern.traversalItemCount} items";

        var area = _area.rect.size;
        var scale = Mathf.Min(area.x / pattern.width, area.y / pattern.height);
        _bounds.anchorMin = _bounds.anchorMax = _bounds.pivot = new Vector2(0.5f, 0.5f);
        _bounds.anchoredPosition = Vector2.zero;
        _bounds.sizeDelta = new Vector2(pattern.width, pattern.height) * scale;

        var regions = _regions.Show(pattern.environmentLimits.Count);
        for (var i = 0; i < pattern.environmentLimits.Count; i++)
        {
            var limit = pattern.environmentLimits[i];
            var region = regions[i];
            var shown = environmentChoices == null ? limit.type : EnvironmentSlots.Shown(limit.type, environmentChoices, out _);

            var colour = Colour(shown ?? limit.type);
            colour.a = shown.HasValue ? 1 : RandomAlpha;
            region.color = colour;

            var label = region.GetComponentInChildren<TextMeshProUGUI>(true);
            label.text = shown.HasValue ? EnvironmentSlots.Name(shown.Value) : RandomLabel(limit.type);

            var rect = (RectTransform)region.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(limit.bounds.xMin, -(pattern.height - limit.bounds.yMax)) * scale;
            rect.sizeDelta = limit.bounds.size * scale;
        }
    }

    private static string RandomLabel(EnvironmentType authored)
    {
        EnvironmentSlots.Shown(authored, null, out var pair);
        return $"{EnvironmentSlots.Name(pair.Item1)} or\n{EnvironmentSlots.Name(pair.Item2)}";
    }

    private static Color Colour(EnvironmentType environment)
    {
        var style = LayoutMapStyle.instance;
        return style ? style.EnvironmentColor(environment) : new Color(0.35f, 0.35f, 0.35f);
    }
}
