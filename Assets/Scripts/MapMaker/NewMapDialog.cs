using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// How a map starts, in three steps: the game mode and item order, or a blank map; then the layout pattern, or
/// Random; then the environment in each of the pattern's swappable slots, or Random. The item order has the
/// mode's fixed number of slots and starts rolled; it can be re-rolled, or edited slot by slot, each slot offering
/// only what the generator would allow after the slots above it. A slot can be cleared, and an item a change above
/// has made impossible is shown invalid; the order must be full and valid to go on. Steps two and three show the
/// pattern in a preview beside them. Lives in the scene, inactive until shown.
/// </summary>
public sealed class NewMapDialog : MonoBehaviour
{
    private const int OrderStep = 0;
    private const int LayoutStep = 1;
    private const int EnvironmentStep = 2;
    private static readonly string[] StepTitles = { "Item order", "Layout", "Environments" };

    [SerializeField] private RectTransform _box;
    [SerializeField] private float _narrowWidth = 560;
    [SerializeField] private float _wideWidth = 1080;
    [SerializeField] private TextMeshProUGUI _title;

    [Header("Item order")]
    [SerializeField] private GameObject _orderPage;
    [SerializeField] private ChoiceButton _mode;
    [SerializeField] private RectTransform _itemOrder;
    [SerializeField] private ItemOrderRowView _itemOrderRowPrefab;
    [SerializeField] private Button _rollItems;

    [Header("Layout")]
    [SerializeField] private GameObject _layoutPage;
    [SerializeField] private VirtualList _patternList;
    [SerializeField] private Color _rowColor = new(0.27f, 0.27f, 0.32f);
    [SerializeField] private Color _pickedRowColor = new(0.3f, 0.45f, 0.65f);

    [Header("Environments")]
    [SerializeField] private GameObject _environmentPage;
    [Tooltip("One choice per EnvironmentSlots.Pairs entry, in that order.")]
    [SerializeField] private ChoiceButton[] _environments = Array.Empty<ChoiceButton>();
    [SerializeField] private TextMeshProUGUI[] _environmentLabels = Array.Empty<TextMeshProUGUI>();

    [Header("Preview and buttons")]
    [SerializeField] private PatternPreview _preview;
    [SerializeField] private Button _cancel;
    [SerializeField] private Button _blank;
    [SerializeField] private Button _back;
    [SerializeField] private Button _next;
    [SerializeField] private Button _generate;

    private static readonly GameMode[] Modes = { GameMode.Normal, GameMode.MegaMap };
    private static readonly List<string> ModeNames = Modes.Select(m => m.ToString()).ToList();

    private MapMakerScreen _screen;
    private UIPool<ItemOrderRowView> _rows;
    private int _step;
    private int _modeIndex;
    private List<LayoutPattern> _patterns = new();
    private int _patternIndex;
    private List<MajorItem> _order = new();
    private readonly int[] _environmentChoices = new int[EnvironmentSlots.Pairs.Length];

    private MapMakerSession session => _screen.session;
    private GameMode mode => Modes[_modeIndex];

    /// <summary>The chosen pattern, or null for Random.</summary>
    private LayoutPattern pattern => _patternIndex > 0 ? _patterns[_patternIndex - 1] : null;

    /// <summary>The pattern the item order is sized for; every pattern of a mode takes the same items.</summary>
    private LayoutPattern sizingPattern => pattern ? pattern : _patterns.FirstOrDefault();

    private bool orderValid
    {
        get
        {
            var count = sizingPattern ? sizingPattern.traversalItemCount : 0;
            if (count == 0 || _order.Count != count) return false;
            for (var i = 0; i < count; i++)
            {
                if (_order[i] == MajorItem.None || !SlotChoices(i).Contains(_order[i])) return false;
            }

            return true;
        }
    }

    /// <summary>What slot <paramref name="slot"/> may hold after the filled slots above it, by name.</summary>
    private List<MajorItem> SlotChoices(int slot)
    {
        var before = _order.Take(slot).Where(i => i != MajorItem.None).ToList();
        return session.ItemOrderChoices(sizingPattern, slot, before).OrderBy(i => i.ToString()).ToList();
    }

    public void Init(MapMakerScreen screen)
    {
        _screen = screen;
        _rows = new UIPool<ItemOrderRowView>(_itemOrderRowPrefab, _itemOrder);
        _patternList.Init(BindPatternRow);

        _cancel.onClick.AddListener(() => gameObject.SetActive(false));
        _blank.onClick.AddListener(StartBlank);
        _back.onClick.AddListener(() => GoTo(_step - 1));
        _next.onClick.AddListener(() => GoTo(_step + 1));
        _generate.onClick.AddListener(Generate);
        _rollItems.onClick.AddListener(() => { RollItems(); Refresh(); });

        for (var i = 0; i < _environmentLabels.Length && i < EnvironmentSlots.Pairs.Length; i++)
        {
            var (first, second) = EnvironmentSlots.Pairs[i];
            _environmentLabels[i].text = $"{EnvironmentSlots.Name(first)} / {EnvironmentSlots.Name(second)}";
        }
    }

    /// <summary>Opens the dialog on its first step; Cancel is offered only when there is a map to go back to.</summary>
    public void Show(bool canCancel)
    {
        _cancel.gameObject.SetActive(canCancel);
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        SetMode(_modeIndex);
        GoTo(OrderStep);
    }

    private void GoTo(int step)
    {
        _step = Mathf.Clamp(step, OrderStep, EnvironmentStep);
        if (_step == LayoutStep)
        {
            _patternList.SetCount(_patterns.Count + 1);
            _patternList.ScrollToTop();
        }

        Refresh();
    }

    private void SetMode(int index)
    {
        _modeIndex = index;
        _patterns = MapMakerSession.Patterns(mode);
        _patternIndex = 0;
        RollItems();
        Refresh();
    }

    private void RollItems()
    {
        var sizing = sizingPattern;
        _order = sizing ? session.RollItemOrder(sizing, UnityEngine.Random.Range(0, int.MaxValue)) : new List<MajorItem>();
    }

    private void Refresh()
    {
        _title.text = $"New map - {StepTitles[_step]} ({_step + 1} of {StepTitles.Length})";
        _orderPage.SetActive(_step == OrderStep);
        _layoutPage.SetActive(_step == LayoutStep);
        _environmentPage.SetActive(_step == EnvironmentStep);
        _preview.gameObject.SetActive(_step != OrderStep);
        _box.sizeDelta = new Vector2(_step == OrderStep ? _narrowWidth : _wideWidth, _box.sizeDelta.y);

        _blank.gameObject.SetActive(_step == OrderStep);
        _back.gameObject.SetActive(_step != OrderStep);
        _next.gameObject.SetActive(_step != EnvironmentStep);
        _generate.gameObject.SetActive(_step == EnvironmentStep);
        _next.interactable = orderValid;
        _generate.interactable = orderValid;

        switch (_step)
        {
            case OrderStep:
                RefreshOrder();
                break;
            case LayoutStep:
                _patternList.Rebind();
                _preview.Show(pattern, null);
                break;
            case EnvironmentStep:
                for (var i = 0; i < _environments.Length && i < _environmentChoices.Length; i++)
                {
                    var (first, second) = EnvironmentSlots.Pairs[i];
                    var options = new List<string> { "Random", EnvironmentSlots.Name(first), EnvironmentSlots.Name(second) };
                    var index = i;
                    _environments[i].Set(options, _environmentChoices[i], picked =>
                    {
                        _environmentChoices[index] = picked;
                        Refresh();
                    });
                }

                _preview.Show(pattern, _environmentChoices, "Random pattern - each environment applies to whichever pattern is rolled");
                break;
        }
    }

    private void RefreshOrder()
    {
        _mode.Set(ModeNames, _modeIndex, SetMode);

        var rows = _rows.Show(_order.Count);
        for (var i = 0; i < _order.Count; i++)
        {
            var index = i;
            var options = SlotChoices(i);
            var invalid = _order[i] != MajorItem.None && !options.Contains(_order[i]);
            if (invalid) options.Insert(0, _order[i]);

            rows[i].Bind(i, _order.Count, options.Select(o => o.ToString()).ToList(), options.IndexOf(_order[i]), null,
                picked => { _order[index] = options[picked]; Refresh(); },
                () => { (_order[index - 1], _order[index]) = (_order[index], _order[index - 1]); Refresh(); },
                () => { (_order[index + 1], _order[index]) = (_order[index], _order[index + 1]); Refresh(); },
                () => { _order[index] = MajorItem.None; Refresh(); },
                invalid);
        }
    }

    private void BindPatternRow(GameObject go, int index)
    {
        var text = index == 0 ? "Random pattern" : PatternName(_patterns[index - 1]);
        go.GetComponent<ChoiceRowView>().Bind(text, index == _patternIndex ? _pickedRowColor : _rowColor, () =>
        {
            _patternIndex = index;
            Refresh();
        });
    }

    private static string PatternName(LayoutPattern p) => $"{p.name} ({p.width} x {p.height})";

    /// <summary>A blank map as large as the mode's largest pattern.</summary>
    private void StartBlank()
    {
        gameObject.SetActive(false);
        var width = _patterns.Count > 0 ? _patterns.Max(p => p.width) : RoomLayout.standardWidth;
        var height = _patterns.Count > 0 ? _patterns.Max(p => p.height) : RoomLayout.standardHeight;
        session.NewLayout(width, height);
        session.layout.gameMode = mode;
        _screen.mapView.FrameAll();
    }

    private void Generate()
    {
        if (!session.Generate(mode, pattern, new List<MajorItem>(_order), (int[])_environmentChoices.Clone(),
                UnityEngine.Random.Range(0, int.MaxValue), out var error))
        {
            Debug.LogException(error);
            _screen.Notify("Generation failed - try another item order, layout or environment");
            return;
        }

        gameObject.SetActive(false);
        _screen.mapView.FrameAll();
    }
}
