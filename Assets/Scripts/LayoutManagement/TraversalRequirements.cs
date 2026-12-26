using Newtonsoft.Json;
using System;
using System.Text;
using UnityEngine;

/// <summary>
/// For what is in a layout. Matched to TraversalLimitations.
/// </summary>
[Serializable]
public class TraversalRequirements
{
    [JsonProperty(PropertyName = "reqDmg")]
    public DamageType requiredDamageType = 0;
    [JsonProperty(PropertyName = "minJmp")]
    public float minEffectiveJumpHeight;
    [JsonProperty(PropertyName = "maxJmp")]
    public float maxEffectiveJumpHeight = Constants.startingMaxJumpHeight;

    [JsonProperty(PropertyName = "minWtrJmp")]
    public float minWaterJumpHeight;
    [JsonProperty(PropertyName = "maxWtrJmp")]
    public float maxWaterJumpHeight = Constants.startingMaxJumpHeight * 0.5f;

    [JsonProperty(PropertyName = "reqGap")]
    public bool requiresGroundedSmallGaps;

    [JsonProperty(PropertyName = "supIgnT")]
    public bool supportsShotIgnoresTerrain;

    [JsonProperty(PropertyName = "reqIgnT")]
    public bool requiresShotIgnoresTerrain;

    [JsonProperty(PropertyName = "envRes")]
    public EnvironmentalEffect requiredEnvironmentalResistance;

    [JsonProperty(PropertyName = "reqPhsW")]
    public bool requiresPhaseThroughWalls;

    [JsonProperty(PropertyName = "reqPhsSf")]
    public bool requiresPhaseProof;

    public TraversalRequirements() { }

    public TraversalRequirements(TraversalRequirements requirements)
    {
        requiredDamageType = requirements.requiredDamageType;
        minEffectiveJumpHeight = requirements.minEffectiveJumpHeight;
        maxEffectiveJumpHeight = requirements.maxEffectiveJumpHeight;
        minWaterJumpHeight = requirements.minWaterJumpHeight;
        maxWaterJumpHeight = requirements.maxWaterJumpHeight;
        requiresGroundedSmallGaps = requirements.requiresGroundedSmallGaps;
        supportsShotIgnoresTerrain = requirements.supportsShotIgnoresTerrain;
        requiresShotIgnoresTerrain = requirements.requiresShotIgnoresTerrain;
        requiresPhaseThroughWalls = requirements.requiresPhaseThroughWalls;
        requiredEnvironmentalResistance = requirements.requiredEnvironmentalResistance;
        requiresPhaseProof = requirements.requiresPhaseProof;
    }

    public bool CapabilitiesSufficient(TraversalCapabilities capabilities)
    {
        if (minEffectiveJumpHeight > capabilities.effectiveJumpHeight) return false;

        if (minWaterJumpHeight > capabilities.waterJumpHeight) return false;

        foreach (var ability in GatedAbilities.inRollOrder)
        {
            if (this.Requires(ability) && !capabilities.Has(ability)) return false;
        }

        if (requiredDamageType != 0 && requiredDamageType != DamageType.Generic && !capabilities.damageTypes.HasFlag(requiredDamageType)) return false;

        if (requiredEnvironmentalResistance != 0 && !capabilities.environmentalResistance.HasFlag(requiredEnvironmentalResistance)) return false;

        return true;
    }

    /// <summary>
    /// Exclusively used for checking if lastGainedAffordance is only environmental
    /// </summary>
    /// <returns></returns>
    public bool JustEnvironmental()
    {
        if (requiredEnvironmentalResistance == EnvironmentalEffect.None)
        {
            return false;
        }
        else
        {
            return requiredDamageType is 0 or DamageType.Generic &&
                    minEffectiveJumpHeight == 0 && Mathf.Approximately(maxEffectiveJumpHeight, Constants.startingMaxJumpHeight) &&
                    requiredEnvironmentalResistance != EnvironmentalEffect.Underwater && //There might be a way to check min/max WaterJumpHeight but this seems safer
                    !requiresGroundedSmallGaps && !requiresShotIgnoresTerrain && !requiresPhaseThroughWalls;
        }
    }

    public override string ToString()
    {
        var stringBuilder = new StringBuilder();
        if (requiredDamageType != DamageType.Generic) { stringBuilder.AppendLine("requiredDamageType: " + requiredDamageType); }
        stringBuilder.AppendLine("minEffectiveJumpHeight: " + minEffectiveJumpHeight);
        stringBuilder.AppendLine("maxEffectiveJumpHeight: " + maxEffectiveJumpHeight);
        if (requiresGroundedSmallGaps) { stringBuilder.AppendLine("requiresGroundedSmallGaps: " + requiresGroundedSmallGaps); }
        if (supportsShotIgnoresTerrain) { stringBuilder.AppendLine("supportsShotIgnoresTerrain: " + supportsShotIgnoresTerrain); }
        if (requiresShotIgnoresTerrain) { stringBuilder.AppendLine("requiresShotIgnoresTerrain: " + requiresShotIgnoresTerrain); }
        if (requiresPhaseThroughWalls) { stringBuilder.AppendLine("requiresPhaseThroughWalls: " + requiresPhaseThroughWalls); }
        /*Omitting this is what made "no room can carry this gate" unreadable: it silently halves the pool by
         * excluding everything that is not phaseProof, and nothing in the printout said so.*/
        if (requiresPhaseProof) { stringBuilder.AppendLine("requiresPhaseProof: " + requiresPhaseProof); }
        if (requiredEnvironmentalResistance != EnvironmentalEffect.None) { stringBuilder.AppendLine("requiredEnvironmentalResistance: " + requiredEnvironmentalResistance); }
        return stringBuilder.ToString();
    }
}
