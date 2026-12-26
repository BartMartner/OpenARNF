using UnityEngine;

/// <summary>Standing, walking or running on the ground.</summary>
public class StandPState : GroundedPState
{
    private const float k_UncrouchTime = 0.1f;

    private readonly float _uncrouchedAt;

    /// <param name="uncrouched">Entered by standing up from a crouch.</param>
    public StandPState(bool uncrouched = false)
    {
        justUncrouched = uncrouched;
        _uncrouchedAt = Time.time;
    }

    /// <summary>Stood up from a crouch a moment ago.</summary>
    public bool justUncrouched { get; private set; }

    protected override PlayerState Exits() =>
        base.Exits() ?? (!justLanded && wantsCrouch ? new CrouchPState() : null);

    public override void Update()
    {
        if (justUncrouched && Time.time - _uncrouchedAt >= k_UncrouchTime) { justUncrouched = false; }
        base.Update();
    }
}
