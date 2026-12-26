using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The control prefabs a label is made from.</summary>
public enum LabelStyle
{
    Body,
    Subheading,
    Heading,
    Small,
}

/// <summary>
/// Builds uGUI objects for <see cref="MapMakerSceneBuilder"/>: panels, rows, labels, buttons, toggles, text
/// fields, choice buttons and scroll views, laid out by layout groups and coloured from the constants here.
/// Labels, buttons, choice buttons, toggles and text fields are instances of the control prefabs in <see cref="ControlFolder"/>, which
/// are created when missing and otherwise left as they are, so restyling them restyles every panel.
/// </summary>
public static class MapMakerUIKit
{
    public const string ControlFolder = "Assets/Prefabs/UI/MapMaker/Controls";

    public const float FontSize = 18;
    public const float SmallFontSize = 15;
    public const float HeaderFontSize = 20;
    public const float RowHeight = 30;
    public const float Spacing = 6;
    public const int Padding = 8;

    public static readonly Color Text = new(0.9f, 0.9f, 0.92f);
    public static readonly Color DimText = new(0.6f, 0.62f, 0.66f);
    public static readonly Color Background = new(0.08f, 0.08f, 0.1f);
    public static readonly Color PanelColor = new(0.15f, 0.15f, 0.18f);
    public static readonly Color SectionColor = new(0.19f, 0.19f, 0.23f);
    public static readonly Color Control = new(0.27f, 0.27f, 0.32f);
    public static readonly Color Field = new(0.1f, 0.1f, 0.12f);

    public static Sprite StandardSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
    public static Sprite BackgroundSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
    public static Sprite InputFieldSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd");
    public static Sprite CheckmarkSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd");
    public static Sprite DropdownArrowSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/DropdownArrow.psd");
    public static Sprite MaskSprite => AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UIMask.psd");

    private static TMP_DefaultControls.Resources TMPResources => new()
    {
        standard = StandardSprite,
        background = BackgroundSprite,
        inputField = InputFieldSprite,
        checkmark = CheckmarkSprite,
        dropdown = DropdownArrowSprite,
        mask = MaskSprite,
    };

    #region Containers

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    /// <summary>Stretches a rect over its parent, inset by the given offsets.</summary>
    public static RectTransform Fill(RectTransform rect, float left = 0, float right = 0, float top = 0, float bottom = 0)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
        return rect;
    }

    public static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    /// <summary>A filled panel that stacks its children top to bottom, or left to right.</summary>
    public static RectTransform Panel(string name, Transform parent, Color color, bool vertical = true)
    {
        var rect = Rect(name, parent);
        rect.gameObject.AddComponent<Image>().color = color;
        if (vertical) Column(rect);
        else Row(rect);
        return rect;
    }

    public static VerticalLayoutGroup Column(RectTransform rect, int padding = Padding)
    {
        var group = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(padding, padding, padding, padding);
        group.spacing = Spacing;
        group.childControlWidth = true;
        group.childControlHeight = true;
        group.childForceExpandWidth = true;
        group.childForceExpandHeight = false;
        return group;
    }

    public static HorizontalLayoutGroup Row(RectTransform rect, int padding = 0)
    {
        var group = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
        group.padding = new RectOffset(padding, padding, padding, padding);
        group.spacing = Spacing;
        group.childAlignment = TextAnchor.MiddleLeft;
        group.childControlWidth = true;
        group.childControlHeight = true;
        group.childForceExpandWidth = false;
        group.childForceExpandHeight = false;
        return group;
    }

    /// <summary>A horizontal row inside a column, one row high.</summary>
    public static RectTransform HorizontalRow(Transform parent, string name = "Row")
    {
        var rect = Rect(name, parent);
        Row(rect);
        Size(rect, -1, RowHeight);
        return rect;
    }

    /// <summary>A section of a column with its own background, sized to what it holds.</summary>
    public static RectTransform Section(Transform parent, string name, string title = null)
    {
        var rect = Panel(name, parent, SectionColor);
        if (title != null) Label(rect, title, LabelStyle.Heading).name = "Title";
        rect.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return rect;
    }

    /// <summary>A plain container that stacks its children and grows to fit them, for pooled rows.</summary>
    public static RectTransform Stack(Transform parent, string name)
    {
        var rect = Rect(name, parent);
        Column(rect, 0);
        return rect;
    }

    /// <summary>Fixes a control's preferred width and height; -1 leaves either to the layout.</summary>
    public static LayoutElement Size(Component control, float width, float height, float flexibleWidth = -1)
    {
        var element = control.GetComponent<LayoutElement>() ?? control.gameObject.AddComponent<LayoutElement>();
        if (width >= 0) element.preferredWidth = element.minWidth = width;
        if (height >= 0) element.preferredHeight = element.minHeight = height;
        element.flexibleWidth = flexibleWidth;
        return element;
    }

    public static void Spacer(Transform parent) => Size(Rect("Space", parent), -1, -1, 1);

    #endregion

    #region Controls

    #region Control prefabs

    private const string LabelPrefab = "Label";
    private const string ButtonPrefab = "Button";
    private const string ChoicePrefab = "Choice";
    private const string TogglePrefab = "Toggle";
    private const string InputFieldPrefab = "Input Field";

    private static string PrefabName(LabelStyle style) => style switch
    {
        LabelStyle.Subheading => "Subheading",
        LabelStyle.Heading => "Heading",
        LabelStyle.Small => "Small Label",
        _ => LabelPrefab,
    };

    private static string ControlPath(string name) => $"{ControlFolder}/{name}.prefab";

    public static GameObject ControlPrefab(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(ControlPath(name)) ?? throw new FileNotFoundException(ControlPath(name));

    public static GameObject ControlPrefab(LabelStyle style) => ControlPrefab(PrefabName(style));

    /// <summary>An instance of a control prefab under <paramref name="parent"/>.</summary>
    public static T Spawn<T>(GameObject prefab, Transform parent) where T : Component
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        return instance.GetComponent<T>();
    }

    /// <summary>Creates whichever control prefabs do not exist yet; existing ones are kept as they are.</summary>
    public static void EnsureControlPrefabs()
    {
        Directory.CreateDirectory(ControlFolder);

        if (!File.Exists(ControlPath(LabelPrefab))) SaveControl(NewLabel(), LabelPrefab);
        EnsureLabelVariant(LabelStyle.Subheading, label => label.fontStyle = FontStyles.Bold);
        EnsureLabelVariant(LabelStyle.Heading, label =>
        {
            label.fontSize = HeaderFontSize;
            label.fontStyle = FontStyles.Bold;
        });
        EnsureLabelVariant(LabelStyle.Small, label =>
        {
            label.fontSize = SmallFontSize;
            label.color = DimText;
        });

        if (!File.Exists(ControlPath(ButtonPrefab))) SaveControl(NewButton(), ButtonPrefab);
        if (!File.Exists(ControlPath(ChoicePrefab))) SaveControl(NewChoice(), ChoicePrefab);
        if (!File.Exists(ControlPath(TogglePrefab))) SaveControl(NewToggle(), TogglePrefab);
        if (!File.Exists(ControlPath(InputFieldPrefab))) SaveControl(NewInputField(), InputFieldPrefab);
    }

    private static void SaveControl(GameObject root, string name)
    {
        PrefabUtility.SaveAsPrefabAsset(root, ControlPath(name));
        UnityEngine.Object.DestroyImmediate(root);
    }

    private static void EnsureLabelVariant(LabelStyle style, Action<TextMeshProUGUI> restyle)
    {
        var name = PrefabName(style);
        if (File.Exists(ControlPath(name))) return;

        var label = Spawn<TextMeshProUGUI>(ControlPrefab(LabelPrefab), null);
        label.name = name;
        restyle(label);
        SaveControl(label.gameObject, name);
    }

    private static GameObject NewLabel()
    {
        var rect = Rect(LabelPrefab, null);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = FontSize;
        label.color = Text;
        label.text = "Label";
        label.textWrappingMode = TextWrappingModes.Normal;
        label.raycastTarget = false;
        rect.gameObject.AddComponent<LayoutElement>();
        return rect.gameObject;
    }

    private static GameObject NewButton()
    {
        var rect = Rect(ButtonPrefab, null);
        rect.sizeDelta = new Vector2(120, RowHeight);
        var background = rect.gameObject.AddComponent<Image>();
        background.sprite = StandardSprite;
        background.type = Image.Type.Sliced;
        background.color = Control;

        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = background;

        var label = Label(rect, "Button");
        label.name = "Label";
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        Fill(label.rectTransform, 6, 6);

        var element = rect.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = element.minHeight = RowHeight;
        return rect.gameObject;
    }

    private static GameObject NewChoice()
    {
        var button = Spawn<Button>(ControlPrefab(ButtonPrefab), null);
        button.name = ChoicePrefab;

        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        label.text = "-";
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.overflowMode = TextOverflowModes.Ellipsis;
        Fill(label.rectTransform, 8, 24);

        var arrow = Rect("Arrow", button.transform);
        arrow.anchorMin = arrow.anchorMax = new Vector2(1, 0.5f);
        arrow.pivot = new Vector2(1, 0.5f);
        arrow.anchoredPosition = new Vector2(-6, 0);
        arrow.sizeDelta = new Vector2(16, 16);
        var arrowImage = arrow.gameObject.AddComponent<Image>();
        arrowImage.sprite = DropdownArrowSprite;
        arrowImage.color = DimText;
        arrowImage.raycastTarget = false;

        button.GetComponent<LayoutElement>().flexibleWidth = 1;
        var choice = button.gameObject.AddComponent<ChoiceButton>();
        MapMakerSceneBuilder.Wire(choice, "_label", label);
        return button.gameObject;
    }

    private static GameObject NewToggle()
    {
        var rect = Rect(TogglePrefab, null);
        rect.sizeDelta = new Vector2(160, RowHeight);
        var toggle = rect.gameObject.AddComponent<Toggle>();

        var box = Rect("Box", rect);
        box.anchorMin = box.anchorMax = new Vector2(0, 0.5f);
        box.pivot = new Vector2(0, 0.5f);
        box.sizeDelta = new Vector2(20, 20);
        var boxImage = box.gameObject.AddComponent<Image>();
        boxImage.sprite = StandardSprite;
        boxImage.type = Image.Type.Sliced;
        boxImage.color = Field;

        var check = Rect("Check", box);
        Fill(check, 2, 2, 2, 2);
        var checkImage = check.gameObject.AddComponent<Image>();
        checkImage.sprite = CheckmarkSprite;
        checkImage.color = Text;

        var label = Label(rect, "Toggle");
        label.name = "Label";
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        Fill(label.rectTransform, 28);

        toggle.targetGraphic = boxImage;
        toggle.graphic = checkImage;
        var element = rect.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = element.minHeight = RowHeight;
        return rect.gameObject;
    }

    private static GameObject NewInputField()
    {
        var go = TMP_DefaultControls.CreateInputField(TMPResources);
        go.name = InputFieldPrefab;
        go.GetComponent<Image>().color = Field;

        var field = go.GetComponent<TMP_InputField>();
        foreach (var text in go.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = FontSize;
            text.color = Text;
        }

        if (field.placeholder is TextMeshProUGUI hint)
        {
            hint.text = "";
            hint.color = DimText;
        }

        var element = go.AddComponent<LayoutElement>();
        element.preferredHeight = element.minHeight = RowHeight;
        element.flexibleWidth = 1;
        return go;
    }

    #endregion

    public static TextMeshProUGUI Label(Transform parent, string text, LabelStyle style = LabelStyle.Body)
    {
        var label = Spawn<TextMeshProUGUI>(ControlPrefab(style), parent);
        label.text = text;
        return label;
    }

    public static TextMeshProUGUI SmallLabel(Transform parent, string text) => Label(parent, text, LabelStyle.Small);

    /// <summary>A label fixed to a width, for the left of a field row.</summary>
    public static TextMeshProUGUI FieldLabel(Transform row, string text, float width = 140)
    {
        var label = Label(row, text);
        Size(label, width, -1);
        return label;
    }

    /// <summary>A Button prefab instance; without a width it is as wide as its text.</summary>
    public static Button Button(Transform parent, string text, float width = -1)
    {
        var button = Spawn<Button>(ControlPrefab(ButtonPrefab), parent);
        button.name = "Button " + text;
        var label = button.GetComponentInChildren<TextMeshProUGUI>();
        label.text = text;

        var element = button.GetComponent<LayoutElement>();
        element.preferredWidth = element.minWidth = width < 0 ? label.GetPreferredValues(text).x + 24 : width;
        return button;
    }

    /// <summary>A Toggle prefab instance as wide as its box and text.</summary>
    public static Toggle Toggle(Transform parent, string text)
    {
        var toggle = Spawn<Toggle>(ControlPrefab(TogglePrefab), parent);
        toggle.name = "Toggle " + text;
        var label = toggle.GetComponentInChildren<TextMeshProUGUI>();
        label.text = text;

        var element = toggle.GetComponent<LayoutElement>();
        element.preferredWidth = element.minWidth = label.GetPreferredValues(text).x + 32;
        return toggle;
    }

    /// <summary>An Input Field prefab instance; without a width it stretches to fill its row.</summary>
    public static TMP_InputField InputField(Transform parent, string placeholder = "", float width = -1)
    {
        var field = Spawn<TMP_InputField>(ControlPrefab(InputFieldPrefab), parent);
        field.name = "Field";
        if (!string.IsNullOrEmpty(placeholder) && field.placeholder is TextMeshProUGUI hint) hint.text = placeholder;

        if (width >= 0)
        {
            var element = field.GetComponent<LayoutElement>();
            element.preferredWidth = element.minWidth = width;
            element.flexibleWidth = -1;
        }

        return field;
    }

    /// <summary>A button with a <see cref="ChoiceButton"/>, its label on the left and an arrow on the right.</summary>
    public static ChoiceButton Choice(Transform parent, float width = -1)
    {
        var choice = Spawn<ChoiceButton>(ControlPrefab(ChoicePrefab), parent);
        if (width >= 0)
        {
            var element = choice.GetComponent<LayoutElement>();
            element.preferredWidth = element.minWidth = width;
            element.flexibleWidth = -1;
        }

        return choice;
    }

    /// <summary>A vertical scroll view whose content stacks its children and grows to fit them.</summary>
    public static RectTransform ScrollView(Transform parent, string name, out ScrollRect scrollRect)
    {
        var go = DefaultControls.CreateScrollView(new DefaultControls.Resources { standard = StandardSprite, background = BackgroundSprite });
        go.name = name;
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = Color.clear;

        scrollRect = go.GetComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 40;
        if (scrollRect.horizontalScrollbar) UnityEngine.Object.DestroyImmediate(scrollRect.horizontalScrollbar.gameObject);
        scrollRect.horizontalScrollbar = null;
        scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

        var content = scrollRect.content;
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1);
        Column(content, 0);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var element = go.AddComponent<LayoutElement>();
        element.flexibleHeight = 1;
        element.flexibleWidth = 1;
        return content;
    }

    /// <summary>A scroll view with a <see cref="VirtualList"/> of <paramref name="rowPrefab"/> rows.</summary>
    public static VirtualList VirtualList(Transform parent, string name, RectTransform rowPrefab, float rowHeight)
    {
        ScrollView(parent, name, out var scroll);
        var content = scroll.content;
        UnityEngine.Object.DestroyImmediate(content.GetComponent<ContentSizeFitter>());
        UnityEngine.Object.DestroyImmediate(content.GetComponent<VerticalLayoutGroup>());
        scroll.scrollSensitivity = rowHeight * 2;

        var list = scroll.gameObject.AddComponent<VirtualList>();
        MapMakerSceneBuilder.Wire(list, "_rowPrefab", rowPrefab);
        MapMakerSceneBuilder.Wire(list, "_rowHeight", rowHeight);
        return list;
    }

    #endregion
}
