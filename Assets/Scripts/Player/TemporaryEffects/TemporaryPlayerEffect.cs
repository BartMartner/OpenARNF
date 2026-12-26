using UnityEngine;

/// <summary>
/// Base for the timed buffs. These are added to the player's own GameObject, so each one resolves
/// what it needs with GetComponent rather than having it threaded through Equip - otherwise every
/// caller pays for a parameter only one subclass cares about.
///
/// Deliberately no [RequireComponent]: these are only ever added at runtime, so the attribute buys
/// nothing at edit time and would make AddComponent on the wrong object silently attach a Player.
/// </summary>
public class TemporaryPlayerEffect : MonoBehaviour
{
    protected Player _player;
    protected PlayerStats _stats;
    protected PlayerPowers _powers;
    protected AnimatorAudio _animatorAudio;
    protected bool _equipped;
    protected float _duration;

    protected virtual void Awake()
    {
        _player = GetComponent<Player>();
        _stats = GetComponent<PlayerStats>();
        _powers = GetComponent<PlayerPowers>();
        _animatorAudio = GetComponent<AnimatorAudio>();
    }

    protected virtual void Update()
    {
        if (!_equipped) { return; }

        if (_player.state != DamageableState.Alive ||
            (AchievementScreen.instance && AchievementScreen.instance.visible) ||
            (PauseMenu.instance && PauseMenu.instance.visible) ||
            _player.inMenu ||
            (BossFightUI.instance && BossFightUI.instance.getReadyVisible))
        {
            return;
        }

        _duration -= Time.deltaTime;
        if (_duration <= 0) { Unequip(); }
    }

    public virtual void Equip(float duration)
    {
        _equipped = true;
        _duration = duration;
    }

    public virtual void Unequip()
    {
        _equipped = false;
        Destroy(this);
    }

    private void OnDestroy()
    {
        //if Destroy somehow gets called from someplace other then Unequip
        if (_equipped) Unequip();
    }
}
