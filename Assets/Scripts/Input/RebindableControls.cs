using System.Collections.Generic;

public enum ControlCategory
{
    Default,
    CoOp
}

public enum ControlPole
{
    None,
    Positive,
    Negative
}

public class RebindableControl
{
    public string control;
    public string label;
    public string action;
    public ControlPole pole;
    public ControlCategory category;
    public bool gamepadAssignable = true;
    public string stickAction;
}

/// <summary>
/// The controls a player can rebind. Each control is named the way glyph lookups name it, and resolves to an
/// input action plus, for the two halves of an axis action, a pole.
/// </summary>
public static class RebindableControls
{
    private static readonly Dictionary<ControlCategory, List<RebindableControl>> ByCategory = new();
    private static readonly Dictionary<string, RebindableControl> ByControl = new();

    private static readonly (string first, string second)[] DefaultStickPairs =
    {
        ("Vertical", "WeaponsVertical"),
        ("Horizontal", "WeaponsHorizontal")
    };

    private static readonly (string first, string second)[] CoOpStickPairs =
    {
        ("CoOpMoveVertical", "CoOpShootVertical"),
        ("CoOpMoveHorizontal", "CoOpShootHorizontal")
    };

    static RebindableControls()
    {
        Add(ControlCategory.Default, "Up", "Up", "Vertical", ControlPole.Positive);
        Add(ControlCategory.Default, "Down", "Down", "Vertical", ControlPole.Negative);
        Add(ControlCategory.Default, "Left", "Left", "Horizontal", ControlPole.Negative);
        Add(ControlCategory.Default, "Right", "Right", "Horizontal", ControlPole.Positive);
        Add(ControlCategory.Default, "Jump", "Jump");
        Add(ControlCategory.Default, "Attack", "Attack");
        Add(ControlCategory.Default, "SpecialMove", "Special Move");
        Add(ControlCategory.Default, "ActivatedItem", "Item");
        Add(ControlCategory.Default, "AngleUp", "Angle Up");
        Add(ControlCategory.Default, "AngleDown", "Angle Down");
        Add(ControlCategory.Default, "PageLeft", "Prev. Weapon");
        Add(ControlCategory.Default, "PageRight", "Next Weapon");
        Add(ControlCategory.Default, "WeaponWheel", "Weapon Wheel", stickAction: "WeaponsVertical");
        Add(ControlCategory.Default, "WeaponsUp", "Wheel Up", "WeaponsVertical", ControlPole.Positive, false);
        Add(ControlCategory.Default, "WeaponsDown", "Wheel Down", "WeaponsVertical", ControlPole.Negative, false);
        Add(ControlCategory.Default, "WeaponsLeft", "Wheel Left", "WeaponsHorizontal", ControlPole.Negative, false);
        Add(ControlCategory.Default, "WeaponsRight", "Wheel Right", "WeaponsHorizontal", ControlPole.Positive, false);
        Add(ControlCategory.Default, "WeaponsCancel", "Wheel Cancel");
        Add(ControlCategory.Default, "LockPosition", "Lock Position");
        Add(ControlCategory.Default, "ExpandMap", "Expand Map");
        Add(ControlCategory.Default, "Pause", "Pause");

        Add(ControlCategory.CoOp, "CoOpMoveUp", "Move Up", "CoOpMoveVertical", ControlPole.Positive);
        Add(ControlCategory.CoOp, "CoOpMoveDown", "Move Down", "CoOpMoveVertical", ControlPole.Negative);
        Add(ControlCategory.CoOp, "CoOpMoveLeft", "Move Left", "CoOpMoveHorizontal", ControlPole.Negative);
        Add(ControlCategory.CoOp, "CoOpMoveRight", "Move Right", "CoOpMoveHorizontal", ControlPole.Positive);
        Add(ControlCategory.CoOp, "CoOpShootUp", "Shoot Up", "CoOpShootVertical", ControlPole.Positive);
        Add(ControlCategory.CoOp, "CoOpShootDown", "Shoot Down", "CoOpShootVertical", ControlPole.Negative);
        Add(ControlCategory.CoOp, "CoOpShootLeft", "Shoot Left", "CoOpShootHorizontal", ControlPole.Negative);
        Add(ControlCategory.CoOp, "CoOpShootRight", "Shoot Right", "CoOpShootHorizontal", ControlPole.Positive);
        Add(ControlCategory.CoOp, "CoOpTeleport", "Teleport");
        Add(ControlCategory.CoOp, "CoOpEnterGame", "Join/Leave");
    }

    public static IReadOnlyList<RebindableControl> GetControls(ControlCategory category) => ByCategory[category];

    /// <summary>
    /// The pairs of axis actions whose gamepad sticks trade places when a category's sticks are swapped.
    /// </summary>
    public static IReadOnlyList<(string first, string second)> GetStickPairs(ControlCategory category)
    {
        return category == ControlCategory.CoOp ? CoOpStickPairs : DefaultStickPairs;
    }

    public static string GetStickAction(RebindableControl rebindable)
    {
        return rebindable.stickAction ?? (rebindable.pole != ControlPole.None ? rebindable.action : null);
    }

    public static bool TryGet(string control, out RebindableControl rebindable) => ByControl.TryGetValue(control, out rebindable);

    public static string GetActionName(string control) => ByControl.TryGetValue(control, out var rebindable) ? rebindable.action : control;

    public static ControlPole GetPole(string control) => ByControl.TryGetValue(control, out var rebindable) ? rebindable.pole : ControlPole.None;

    public static string GetMapName(ControlCategory category) => category == ControlCategory.CoOp ? "CoOp" : "Default";

    private static void Add(ControlCategory category, string control, string label, string action = null, ControlPole pole = ControlPole.None, bool gamepadAssignable = true, string stickAction = null)
    {
        var rebindable = new RebindableControl
        {
            control = control,
            label = label,
            action = action ?? control,
            pole = pole,
            category = category,
            gamepadAssignable = gamepadAssignable,
            stickAction = stickAction
        };

        if (!ByCategory.TryGetValue(category, out var list))
        {
            list = new List<RebindableControl>();
            ByCategory[category] = list;
        }

        list.Add(rebindable);
        ByControl[control] = rebindable;
    }
}
