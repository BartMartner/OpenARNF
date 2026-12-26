public class TemporaryRegeneration : TemporaryPlayerEffect
{
    private float _rate;
    private PlayerRegen _regen;

    protected override void Awake()
    {
        base.Awake();
        _regen = GetComponent<PlayerRegen>();
    }

    public override void Equip(float duration)
    {
        throw new System.Exception(
            "TemporaryRegeneration should be equipped using Equip(float duration, float rate)");
    }

    public void Equip(float duration, float rate)
    {
        base.Equip(duration);
        _rate = rate;
        _regen.bonusRegenerationRate += _rate;
    }

    public override void Unequip()
    {
        _regen.bonusRegenerationRate -= _rate;
        base.Unequip();
    }
}
