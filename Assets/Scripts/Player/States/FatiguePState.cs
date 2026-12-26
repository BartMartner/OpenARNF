using UnityEngine;

/// <summary>
/// Collapsed from fatigue. The player shakes it off by mashing buttons and working the stick, or by enough
/// presses after enough time.
/// </summary>
public class FatiguePState : PlayerState
{
    private const float k_RecoveryNeeded = 0.25f;

    protected float amount = 1;
    protected PlayerAnimatorDriver animatorDriver;

    private int _inputs;
    private bool _inputThisFrame;
    private float _recovery;
    private float _time;

    public override bool incapacitated => true;

    public override void OnEnter(Player player, PlayerState previous)
    {
        base.OnEnter(player, previous);
        if (previous is FatiguePState fatigue)
        {
            amount = fatigue.amount;
            animatorDriver = fatigue.animatorDriver;
            return;
        }

        animatorDriver = player.GetComponent<PlayerAnimatorDriver>();
        if (player.spiderForm) { player.ToggleSpiderForm(); }
        else { player.ResetAnimatorAndCollision(); }

        var weapon = player.GetComponent<PlayerWeaponWheel>().selected;
        if (weapon != null) { weapon.Stop(); }
    }

    /// <summary>Fatigue applied again while fatigued sets the player back to the start.</summary>
    public void Refresh() => amount = 1;

    public override void Update()
    {
        player.JustGravity();
        if (player.morphing) { return; }

        Struggle();
        if (_recovery >= k_RecoveryNeeded || _inputThisFrame && _time > 3 && _inputs > 10)
        {
            player.SetState(new FatigueRecoveryPState());
        }
    }

    public override void FixedUpdate() { }

    private void Struggle()
    {
        _inputThisFrame = false;
        _time += Time.deltaTime;

        var controller = player.controller;
        var x = controller.GetAxis("Horizontal");
        var y = controller.GetAxis("Vertical");
        var axisDelta = Mathf.Abs(x - input.x) + Mathf.Abs(y - input.y);
        input.x = x;
        input.y = y;

        if (amount < 1) { amount += Time.deltaTime * 0.75f; }
        if (axisDelta > 0.5f) { Shake(); }
        if (controller.GetAnyButtonDown()) { Shake(); }

        amount = Mathf.Clamp(amount, 0.4f, 1f);
        animatorDriver.SetFatigue(true, amount);
    }

    private void Shake()
    {
        _inputThisFrame = true;
        _inputs++;
        _recovery += Time.deltaTime;
        amount -= 60 * amount * Time.deltaTime;
    }
}
