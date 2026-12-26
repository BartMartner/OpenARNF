using UnityEngine;

public class PlayerActivatedItem : ScriptableObject
{
    public Sprite icon;
    public MajorItem item;
    public float energyCost;

    protected Player _player;
    protected PlayerStats _stats;
    protected PlayerAttack _attack;
    protected PlayerPowers _powers;
    protected PlayerItems _items;
    protected PlayerWallet _wallet;
    protected PlayerFollowers _followerGroup;
    protected PlayerMapTracker _mapTracker;
    protected AnimatorAudio _animatorAudio;

    public virtual void Update() { }
    public virtual void ButtonDown() { }
    public virtual void Button() { }
    public virtual void ButtonUp() { }

    public virtual ActivatedItemPickUp Unequip(Vector3 position, Transform parent, bool setJustSpawned = true)
    {
        if (_player)
        {
            _items.activatedItem = null;
            var pickUp = Instantiate(Resources.Load<ActivatedItemPickUp>("MajorItemPickUps/" + item), position, Quaternion.identity, parent);
            pickUp.justSpawned = setJustSpawned;
            Destroy(this);
            return pickUp;
        }

        return null;
    }

    /// <summary>
    /// A ScriptableObject cannot GetComponent, so the player resolves these once here and subclasses
    /// use them directly rather than reaching back through _player each time.
    /// </summary>
    public virtual void Initialize(Player player)
    {
        _player = player;
        _stats = player.GetComponent<PlayerStats>();
        _attack = player.GetComponent<PlayerAttack>();
        _powers = player.GetComponent<PlayerPowers>();
        _items = player.GetComponent<PlayerItems>();
        _wallet = player.GetComponent<PlayerWallet>();
        _followerGroup = player.GetComponent<PlayerFollowers>();
        _mapTracker = player.GetComponent<PlayerMapTracker>();
        _animatorAudio = player.GetComponent<AnimatorAudio>();
    }

    public virtual bool Usable()
    {
        return _player.energy >= energyCost && !_player.inMenu;
    }
}
