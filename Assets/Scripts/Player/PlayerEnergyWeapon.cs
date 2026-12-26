using UnityEngine;

public abstract class PlayerEnergyWeapon : ScriptableObject
{
    public Sprite icon;
    public Color barColor;
    public MajorItem item;

    protected Player _player;   
    protected PlayerAiming _aiming;
    protected PlayerStats _stats;
    protected PlayerAttack _attack;
    protected PlayerItems _items;
    protected PlayerWallet _wallet;
    protected AnimatorAudio _animatorAudio;
    public bool allowSpinJumping;
    protected bool _allowTurning;
    public bool allowTurning => _allowTurning;
    public float minEnergy;

    // Update is called once per frame

    /// <summary>
    /// A ScriptableObject cannot GetComponent, so the player resolves these once here and subclasses
    /// use them directly rather than reaching back through _player each time.
    /// </summary>
    public virtual void Initialize(Player player)
    {
        _player = player;
        _aiming = player.GetComponent<PlayerAiming>();
        _stats = player.GetComponent<PlayerStats>();
        _attack = player.GetComponent<PlayerAttack>();
        _items = player.GetComponent<PlayerItems>();
        _wallet = player.GetComponent<PlayerWallet>();
        _animatorAudio = player.GetComponent<AnimatorAudio>();
    }

    public virtual void Update() { }
    public virtual void OnAttackDown() { }
    public virtual void OnAttackUp() { }
    /// <summary>Whether a release of the attack button fires, and so uncurls a spin.</summary>
    public virtual bool uncurlsOnAttackUp => false;
    public virtual void OnSelect() { }
    public virtual void OnDeselect() { }
    public virtual void Stop() { }
    public virtual void ImmediateStop() { Stop(); }
    public virtual bool Usable() { return _player && _player.energy >= minEnergy; }
}
