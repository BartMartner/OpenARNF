using System.Collections.Generic;
using System.Linq;

/// <summary>
/// The gate inside an item room, between its doors and its item. The room itself is always free to enter.
/// <see cref="RoomInfo.itemGate"/> is what the scene can demand, <see cref="RoomAbstract.itemGateRequirements"/>
/// what one layout demands of it.
/// </summary>
public static class ItemGates
{
    /// <summary>Whether these limitations stop a player who has no items.</summary>
    public static bool IsGate(TraversalLimitations limitations) =>
        limitations != null &&
        (NeedsDamageType(limitations) ||
         limitations.requiredJumpHeight > Constants.startingMaxJumpHeight ||
         limitations.requiresElevatedSmallGaps ||
         GatedAbilities.inRollOrder.Any(ability => limitations.Requires(ability)));

    private static bool NeedsDamageType(TraversalLimitations limitations) =>
        limitations.supportedDamageTypes != 0 && !limitations.supportedDamageTypes.HasFlag(DamageType.Generic);

    /// <summary>The first capability index that gets past the gate, or -1 if none does.</summary>
    public static int OpensAt(TraversalLimitations gate, TraversalRequirements requirements,
        List<TraversalCapabilities> capabilities) =>
        capabilities.FindIndex(c => requirements.CapabilitiesSufficient(c) &&
                                    (!gate.requiresElevatedSmallGaps || c.canTraverseElevatedSmallGaps));

    /// <summary>
    /// Every way to set the gate so that it is shut at <paramref name="arrivalIndex"/> and opens by
    /// <paramref name="maxIndex"/>: one per damage type it supports, or just one when it needs none.
    /// </summary>
    public static List<TraversalRequirements> Locks(TraversalLimitations gate,
        List<TraversalCapabilities> capabilities, int arrivalIndex, int maxIndex)
    {
        var options = new List<TraversalRequirements>();
        if (NeedsDamageType(gate))
        {
            foreach (var damageType in gate.supportedDamageTypes.GetFlags().Where(d => d != 0))
            {
                var option = LayoutAuthoring.MinimalRequirements(gate);
                option.requiredDamageType = damageType;
                options.Add(option);
            }
        }
        else
        {
            options.Add(LayoutAuthoring.MinimalRequirements(gate));
        }

        return options.Where(option =>
        {
            var opensAt = OpensAt(gate, option, capabilities);
            return opensAt > arrivalIndex && opensAt <= maxIndex;
        }).ToList();
    }
}
