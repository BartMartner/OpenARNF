using UnityEngine;

/// <summary>
/// Health and energy regeneration counters. The two ticks are driven separately from
/// <see cref="Player.UpdateAlive"/> because they sit at different points in it - health regenerates
/// before the morph check, energy after the frame's spending has happened - and the gap between them
/// is not empty.
/// </summary>
public class PlayerRegen : MonoBehaviour
{
    private float _healthCounter;
    private float _energyCounter;
    private float _bonusEnergyCounter;
    private float _itemEnergyCounter;

    private const float _energyRegenTime = 5f;

    public float regenerationRate { get; set; }
    public float bonusRegenerationRate { get; set; }
    public float itemEnergyRegenRate { get; set; }
    public float bonusEnergyRegenRate { get; set; }

    public int TickHealth(float health, float maxHealth) =>
        TickHealth(health, maxHealth, regenerationRate + bonusRegenerationRate);

    public int TickEnergy(float energy, float maxEnergy, float energyRegenTimeMod) =>
        TickEnergy(energy, maxEnergy, energyRegenTimeMod, bonusEnergyRegenRate, itemEnergyRegenRate);

    /// <summary>
    /// How many health points have accrued this frame. Returns rather than grants, so the counters
    /// can be exercised without a player to spend them on.
    /// </summary>
    public int TickHealth(float health, float maxHealth, float regenerationRate)
    {
        if (health < maxHealth && regenerationRate > 0)
        {
            _healthCounter += regenerationRate * Time.deltaTime;
            if (_healthCounter > 1)
            {
                _healthCounter -= 1;
                return 1;
            }
        }
        return 0;
    }

    /// <summary>
    /// How many energy points have accrued this frame, from up to three independent counters: the
    /// base trickle, the bonus regen rate and the item regen rate.
    /// </summary>
    public int TickEnergy(float energy, float maxEnergy, float energyRegenTimeMod,
        float bonusRegenerationRate, float itemEnergyRegenRate)
    {
        var granted = 0;

        if (energy < maxEnergy)
        {
            _energyCounter += Time.deltaTime;
            var time = (_energyRegenTime + energy + Mathf.Clamp(energy - 2, 0, 99)) * energyRegenTimeMod;
            if (_energyCounter > (time))
            {
                _energyCounter = 0;
                granted++;
            }

            if (bonusRegenerationRate > 0)
            {
                _bonusEnergyCounter += Time.deltaTime;
                var bonusEnergyRegenTime = 1 / bonusRegenerationRate;
                if (_bonusEnergyCounter > bonusEnergyRegenTime)
                {
                    granted++;
                    _bonusEnergyCounter -= bonusEnergyRegenTime;
                }
            }

            if (!(itemEnergyRegenRate > 0)) return granted;
            _itemEnergyCounter += Time.deltaTime;
            var itemEnergyRegenTime = 1 / itemEnergyRegenRate;
            if (!(_itemEnergyCounter > itemEnergyRegenTime)) return granted;
            granted++;
            _itemEnergyCounter -= itemEnergyRegenTime;
        }
        else
        {
            _energyCounter = 0;
            _bonusEnergyCounter = 0;
        }

        return granted;
    }

}
