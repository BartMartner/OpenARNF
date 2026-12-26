/// <summary>This frame's movement axes, already adjusted for gravity, mirror mode and confusion.</summary>
public struct MovementInput
{
    public float x;
    public float y;
    public float absX;
    public float absY;
    /// <summary>Held mostly downward.</summary>
    public bool crouch;
    public bool lockPosition;
}
