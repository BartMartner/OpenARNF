using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// Tests for TraversalLimitations.CanSatisfyRequirements.
///
/// The question the method answers: a room (or exit, or traversal path) has authored limitations - what it
/// demands of the player and what it can be configured to demand - and the layout has picked requirements it
/// wants that spot to enforce. Can these limitations be made to enforce those requirements?
///
/// The contract the tests below pin down, field by field:
///  - null requirements: always satisfiable.
///  - requiredJumpHeight must fall inside the requirements' jump band, INCLUSIVE at both ends. Falling below
///    the minimum fails just as hard as exceeding the maximum: the band says "the door here must demand
///    roughly this much jump", not "at most this much".
///  - the band used is the water band when requiredEnvironmentalResistance has the flag Underwater.
///  - groundedSmallGaps and phaseThroughWalls match bidirectionally: if the requirements ask for the
///    affordance the limitations must support or require it, and if the requirements do NOT ask for it the
///    limitations must not require it (a room that forces the player through a gap can't stand in for a
///    requirement that doesn't grant one).
///  - shotIgnoresTerrain matches the same way in the first direction, but the reverse direction is answered
///    by the requirements' SUPPORTS flag rather than its requires flag: limitations that require
///    shot-ignores-terrain need requirements that merely support it. TraversalRequirements.
///    supportsShotIgnoresTerrain exists for lastGainedAffordance, which is where that slack is used.
///  - requiresPhaseProof only bites when the requirements also ask for grounded small gaps or
///    shot-ignores-terrain; on its own it is a no-op.
///  - requiredDamageType 0 means "any", otherwise supportedDamageTypes must contain EVERY requested flag.
///    Failing the damage check is survivable in exactly one case: limitations that require
///    shot-ignores-terrain against requirements that support it.
///
/// Every test starts from default-constructed objects, whose field initializers already satisfy each other
/// (see Defaults_SatisfyEachOther), and changes only the fields under test, so a failure names its cause.
/// </summary>
public class TraversalLimitationsCanSatisfyRequirementsTests
{
    /// <summary>TraversalRequirements.maxEffectiveJumpHeight defaults to this.</summary>
    private const float DefaultMaxJump = Constants.startingMaxJumpHeight;

    /// <summary>TraversalRequirements.maxWaterJumpHeight defaults to this - half the land maximum.</summary>
    private const float DefaultMaxWaterJump = Constants.startingMaxJumpHeight * 0.5f;

    #region Baseline

    [Test]
    public void Defaults_SatisfyEachOther()
    {
        // Nothing below is meaningful unless the unmodified pair passes: every other test reads as
        // "defaults, except ...".
        Assert.That(new TraversalLimitations().CanSatisfyRequirements(new TraversalRequirements()), Is.True);
    }

    [Test]
    public void NullRequirements_AreAlwaysSatisfiable()
    {
        // A spot with no requirements imposes nothing, so even the most demanding limitations satisfy it.
        var demanding = new TraversalLimitations
        {
            requiredJumpHeight = 999f,
            requiresGroundedSmallGaps = true,
            requiresShotIgnoresTerrain = true,
            requiresPhaseThroughWalls = true,
            supportedDamageTypes = 0,
        };

        Assert.That(demanding.CanSatisfyRequirements(null), Is.True);
    }

    #endregion

    #region Jump height band - land

    [TestCase(0f, TestName = "CanSatisfy_JumpHeight_AtBandMinimum_IsSatisfiable")]
    [TestCase(2f, TestName = "CanSatisfy_JumpHeight_InsideBand_IsSatisfiable")]
    [TestCase(4f, TestName = "CanSatisfy_JumpHeight_AtBandMaximum_IsSatisfiable")]
    public void CanSatisfyRequirements_JumpHeightInsideBand_IsSatisfiable(float requiredJumpHeight)
    {
        // Both ends are inclusive: the comparisons are strict (< min, > max).
        var limitations = new TraversalLimitations { requiredJumpHeight = requiredJumpHeight };
        var requirements = new TraversalRequirements { minEffectiveJumpHeight = 0f, maxEffectiveJumpHeight = 4f };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_JumpHeightAboveBandMaximum_IsNotSatisfiable()
    {
        var limitations = new TraversalLimitations { requiredJumpHeight = 4.01f };
        var requirements = new TraversalRequirements { maxEffectiveJumpHeight = 4f };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    [Test]
    public void CanSatisfyRequirements_JumpHeightBelowBandMinimum_IsNotSatisfiable()
    {
        // The band is a target, not a ceiling. A door that only needs a 1 unit jump cannot stand in for a
        // requirement that the player prove a 3 unit jump.
        var limitations = new TraversalLimitations { requiredJumpHeight = 1f };
        var requirements = new TraversalRequirements
        {
            minEffectiveJumpHeight = 3f,
            maxEffectiveJumpHeight = 5f,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    [Test]
    public void CanSatisfyRequirements_JumpHeightAtTheDefaultMaximum_IsSatisfiable()
    {
        // Guards the default band against a change that would reject the highest jump it is meant to allow.
        var limitations = new TraversalLimitations { requiredJumpHeight = DefaultMaxJump };

        Assert.That(limitations.CanSatisfyRequirements(new TraversalRequirements()), Is.True);
    }

    #endregion

    #region Jump height band - water

    [Test]
    public void CanSatisfyRequirements_UnderwaterRequirements_UseTheWaterBand()
    {
        // A jump the land band allows but the (halved) water band does not: the same limitations flip on the
        // environmental resistance alone.
        var limitations = new TraversalLimitations { requiredJumpHeight = DefaultMaxWaterJump + 1f };

        var land = new TraversalRequirements();
        var water = new TraversalRequirements
        {
            requiredEnvironmentalResistance = EnvironmentalEffect.Underwater,
        };

        Assert.That(limitations.CanSatisfyRequirements(land), Is.True, "land band should allow this jump");
        Assert.That(limitations.CanSatisfyRequirements(water), Is.False, "water band should reject this jump");
    }

    [TestCase(0f, TestName = "CanSatisfy_WaterJumpHeight_AtBandMinimum_IsSatisfiable")]
    [TestCase(1.5f, TestName = "CanSatisfy_WaterJumpHeight_InsideBand_IsSatisfiable")]
    [TestCase(3f, TestName = "CanSatisfy_WaterJumpHeight_AtBandMaximum_IsSatisfiable")]
    public void CanSatisfyRequirements_UnderwaterJumpHeightInsideWaterBand_IsSatisfiable(float requiredJumpHeight)
    {
        var limitations = new TraversalLimitations { requiredJumpHeight = requiredJumpHeight };
        var requirements = new TraversalRequirements
        {
            requiredEnvironmentalResistance = EnvironmentalEffect.Underwater,
            minWaterJumpHeight = 0f,
            maxWaterJumpHeight = 3f,
            // deliberately hostile land band: it must not be consulted
            minEffectiveJumpHeight = 100f,
            maxEffectiveJumpHeight = 200f,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_UnderwaterJumpHeightBelowWaterBandMinimum_IsNotSatisfiable()
    {
        var limitations = new TraversalLimitations { requiredJumpHeight = 0.5f };
        var requirements = new TraversalRequirements
        {
            requiredEnvironmentalResistance = EnvironmentalEffect.Underwater,
            minWaterJumpHeight = 2f,
            maxWaterJumpHeight = 3f,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    [TestCase(EnvironmentalEffect.None, TestName = "CanSatisfy_NoResistance_UsesLandBand")]
    [TestCase(EnvironmentalEffect.Heat, TestName = "CanSatisfy_HeatResistance_UsesLandBand")]
    [TestCase(EnvironmentalEffect.Darkness, TestName = "CanSatisfy_DarknessResistance_UsesLandBand")]
    public void CanSatisfyRequirements_NonUnderwaterResistance_UsesTheLandBand(EnvironmentalEffect resistance)
    {
        var limitations = new TraversalLimitations { requiredJumpHeight = 5f };
        var requirements = new TraversalRequirements
        {
            requiredEnvironmentalResistance = resistance,
            minEffectiveJumpHeight = 4f,
            maxEffectiveJumpHeight = 6f,
            // a water band that would reject 5 - it must not be consulted
            maxWaterJumpHeight = 1f,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_UnderwaterCombinedWithAnotherResistance()
    {
        var limitations = new TraversalLimitations { requiredJumpHeight = 5f };
        var requirements = new TraversalRequirements
        {
            requiredEnvironmentalResistance = EnvironmentalEffect.Underwater | EnvironmentalEffect.Heat,
            minEffectiveJumpHeight = 4f,
            maxEffectiveJumpHeight = 6f,
            maxWaterJumpHeight = 1f,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    #endregion

    #region Grounded small gaps - bidirectional match

    // requirementRequires, limitationSupports, limitationRequires, expected
    [TestCase(false, false, false, true, TestName = "CanSatisfy_Gaps_NeitherSideInvolved_IsSatisfiable")]
    [TestCase(false, true, false, true, TestName = "CanSatisfy_Gaps_UnwantedSupportIsHarmless")]
    [TestCase(false, false, true, false, TestName = "CanSatisfy_Gaps_ForcedGapWithoutRequirement_IsNotSatisfiable")]
    [TestCase(false, true, true, false, TestName = "CanSatisfy_Gaps_ForcedGapWithSupport_StillNeedsARequirement")]
    [TestCase(true, false, false, false, TestName = "CanSatisfy_Gaps_RequiredButUnsupported_IsNotSatisfiable")]
    [TestCase(true, true, false, true, TestName = "CanSatisfy_Gaps_RequiredAndSupported_IsSatisfiable")]
    [TestCase(true, false, true, true, TestName = "CanSatisfy_Gaps_RequiredAndAlreadyForced_IsSatisfiable")]
    [TestCase(true, true, true, true, TestName = "CanSatisfy_Gaps_RequiredSupportedAndForced_IsSatisfiable")]
    public void CanSatisfyRequirements_GroundedSmallGaps(bool requirementRequires, bool limitationSupports,
        bool limitationRequires, bool expected)
    {
        var limitations = new TraversalLimitations
        {
            supportsGroundedSmallGaps = limitationSupports,
            requiresGroundedSmallGaps = limitationRequires,
        };
        var requirements = new TraversalRequirements { requiresGroundedSmallGaps = requirementRequires };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.EqualTo(expected));
    }

    #endregion

    #region Phase through walls - bidirectional match

    // requirementRequires, limitationSupports, limitationRequires, expected
    [TestCase(false, false, false, true, TestName = "CanSatisfy_Phasing_NeitherSideInvolved_IsSatisfiable")]
    [TestCase(false, true, false, true, TestName = "CanSatisfy_Phasing_UnwantedSupportIsHarmless")]
    [TestCase(false, false, true, false, TestName = "CanSatisfy_Phasing_ForcedPhasingWithoutRequirement_IsNotSatisfiable")]
    [TestCase(false, true, true, false, TestName = "CanSatisfy_Phasing_ForcedPhasingWithSupport_StillNeedsARequirement")]
    [TestCase(true, false, false, false, TestName = "CanSatisfy_Phasing_RequiredButUnsupported_IsNotSatisfiable")]
    [TestCase(true, true, false, true, TestName = "CanSatisfy_Phasing_RequiredAndSupported_IsSatisfiable")]
    [TestCase(true, false, true, true, TestName = "CanSatisfy_Phasing_RequiredAndAlreadyForced_IsSatisfiable")]
    [TestCase(true, true, true, true, TestName = "CanSatisfy_Phasing_RequiredSupportedAndForced_IsSatisfiable")]
    public void CanSatisfyRequirements_PhaseThroughWalls(bool requirementRequires, bool limitationSupports,
        bool limitationRequires, bool expected)
    {
        var limitations = new TraversalLimitations
        {
            supportsPhaseThroughWalls = limitationSupports,
            requiresPhaseThroughWalls = limitationRequires,
        };
        var requirements = new TraversalRequirements { requiresPhaseThroughWalls = requirementRequires };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.EqualTo(expected));
    }

    #endregion

    #region Shot ignores terrain - the reverse direction reads the requirements' SUPPORTS flag

    // requirementRequires, requirementSupports, limitationSupports, limitationRequires, expected
    [TestCase(false, false, false, false, true, TestName = "CanSatisfy_IgnoreTerrain_NeitherSideInvolved_IsSatisfiable")]
    [TestCase(false, false, true, false, true, TestName = "CanSatisfy_IgnoreTerrain_UnwantedSupportIsHarmless")]
    [TestCase(false, false, false, true, false, TestName = "CanSatisfy_IgnoreTerrain_ForcedWithoutSupportingRequirements_IsNotSatisfiable")]
    [TestCase(false, false, true, true, false, TestName = "CanSatisfy_IgnoreTerrain_ForcedAndSupported_StillNeedsSupportingRequirements")]
    [TestCase(false, true, false, true, true, TestName = "CanSatisfy_IgnoreTerrain_ForcedAgainstSupportingRequirements_IsSatisfiable")]
    [TestCase(false, true, true, true, true, TestName = "CanSatisfy_IgnoreTerrain_ForcedAndSupportedAgainstSupportingRequirements_IsSatisfiable")]
    [TestCase(false, true, false, false, true, TestName = "CanSatisfy_IgnoreTerrain_SupportingRequirementsNeedNothing")]
    [TestCase(false, true, true, false, true, TestName = "CanSatisfy_IgnoreTerrain_SupportingRequirementsAcceptSupport")]
    [TestCase(true, false, false, false, false, TestName = "CanSatisfy_IgnoreTerrain_RequiredButUnsupported_IsNotSatisfiable")]
    [TestCase(true, false, false, true, false, TestName = "CanSatisfy_IgnoreTerrain_RequiredAndForcedButRequirementsDoNotSupport_IsNotSatisfiable")]
    [TestCase(true, false, true, false, true, TestName = "CanSatisfy_IgnoreTerrain_RequiredAndSupported_IsSatisfiable")]
    [TestCase(true, false, true, true, false, TestName = "CanSatisfy_IgnoreTerrain_RequiredForcedAndSupportedButRequirementsDoNotSupport_IsNotSatisfiable")]
    [TestCase(true, true, false, false, false, TestName = "CanSatisfy_IgnoreTerrain_RequiredAndSupportedByRequirementsOnly_IsNotSatisfiable")]
    [TestCase(true, true, false, true, true, TestName = "CanSatisfy_IgnoreTerrain_RequiredAndForced_IsSatisfiable")]
    [TestCase(true, true, true, false, true, TestName = "CanSatisfy_IgnoreTerrain_RequiredAndSupportedBothSides_IsSatisfiable")]
    [TestCase(true, true, true, true, true, TestName = "CanSatisfy_IgnoreTerrain_RequiredForcedAndSupportedEverywhere_IsSatisfiable")]
    public void CanSatisfyRequirements_ShotIgnoresTerrain(bool requirementRequires, bool requirementSupports,
        bool limitationSupports, bool limitationRequires, bool expected)
    {
        var limitations = new TraversalLimitations
        {
            supportsShotIgnoresTerrain = limitationSupports,
            requiresShotIgnoresTerrain = limitationRequires,
        };
        var requirements = new TraversalRequirements
        {
            requiresShotIgnoresTerrain = requirementRequires,
            supportsShotIgnoresTerrain = requirementSupports,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.EqualTo(expected));
    }

    [Test]
    public void CanSatisfyRequirements_ShotIgnoresTerrain_ReverseDirectionIgnoresTheRequirementsRequiresFlag()
    {
        // The asymmetry against grounded small gaps, stated directly: limitations that force
        // shot-ignores-terrain are accepted by requirements that only SUPPORT it, and rejected by
        // requirements that neither support nor require it. The requires flag alone does not unlock them.
        var limitations = new TraversalLimitations { requiresShotIgnoresTerrain = true };

        var supportsOnly = new TraversalRequirements { supportsShotIgnoresTerrain = true };
        var requiresOnly = new TraversalRequirements { requiresShotIgnoresTerrain = true };

        Assert.That(limitations.CanSatisfyRequirements(supportsOnly), Is.True, "supports should be enough");
        Assert.That(limitations.CanSatisfyRequirements(requiresOnly), Is.False, "requires alone should not be");
    }

    #endregion

    #region Phase proof

    [Test]
    public void CanSatisfyRequirements_PhaseProofRequiredWithGroundedSmallGaps_NeedsPhaseProofLimitations()
    {
        // supportsGroundedSmallGaps is set on both sides of the comparison so the gap check passes and the
        // phaseProof flag is the only thing left to decide the result.
        var notProof = new TraversalLimitations { supportsGroundedSmallGaps = true };
        var proof = new TraversalLimitations { supportsGroundedSmallGaps = true, phaseProof = true };
        var requirements = new TraversalRequirements
        {
            requiresPhaseProof = true,
            requiresGroundedSmallGaps = true,
        };

        Assert.That(notProof.CanSatisfyRequirements(requirements), Is.False);
        Assert.That(proof.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_PhaseProofRequiredWithShotIgnoresTerrain_NeedsPhaseProofLimitations()
    {
        var notProof = new TraversalLimitations { supportsShotIgnoresTerrain = true };
        var proof = new TraversalLimitations { supportsShotIgnoresTerrain = true, phaseProof = true };
        var requirements = new TraversalRequirements
        {
            requiresPhaseProof = true,
            requiresShotIgnoresTerrain = true,
        };

        Assert.That(notProof.CanSatisfyRequirements(requirements), Is.False);
        Assert.That(proof.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_PhaseProofRequiredAlone_IsANoOp()
    {
        // Without grounded small gaps or shot-ignores-terrain in the requirements there is nothing for the
        // phase proofing to protect, so non-proof limitations pass.
        var notProof = new TraversalLimitations();
        var requirements = new TraversalRequirements { requiresPhaseProof = true };

        Assert.That(notProof.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_PhaseProofRequiredWithPhasingOnly_IsANoOp()
    {
        // requiresPhaseThroughWalls is NOT one of the two triggers, so it does not pull phase proofing in.
        var notProof = new TraversalLimitations { supportsPhaseThroughWalls = true };
        var requirements = new TraversalRequirements
        {
            requiresPhaseProof = true,
            requiresPhaseThroughWalls = true,
        };

        Assert.That(notProof.CanSatisfyRequirements(requirements), Is.True);
    }

    #endregion

    #region Damage type

    [Test]
    public void CanSatisfyRequirements_NoRequiredDamageType_MatchesAnything()
    {
        // requiredDamageType 0 short-circuits the flag test, so even limitations that support no damage type
        // at all get through.
        var supportsNothing = new TraversalLimitations { supportedDamageTypes = 0 };
        var requirements = new TraversalRequirements { requiredDamageType = 0 };

        Assert.That(supportsNothing.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_RequiredDamageTypeAmongSupported_IsSatisfiable()
    {
        var limitations = new TraversalLimitations
        {
            supportedDamageTypes = DamageType.Generic | DamageType.Explosive,
        };
        var requirements = new TraversalRequirements { requiredDamageType = DamageType.Explosive };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_RequiredDamageTypeNotSupported_IsNotSatisfiable()
    {
        var limitations = new TraversalLimitations { supportedDamageTypes = DamageType.Generic };
        var requirements = new TraversalRequirements { requiredDamageType = DamageType.Explosive };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    [Test]
    public void CanSatisfyRequirements_RequiredDamageTypeSupportingNothing_IsNotSatisfiable()
    {
        var limitations = new TraversalLimitations { supportedDamageTypes = 0 };
        var requirements = new TraversalRequirements { requiredDamageType = DamageType.Generic };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    [Test]
    public void CanSatisfyRequirements_MultipleRequiredDamageTypes_NeedEveryFlagSupported()
    {
        // HasFlag on a combined value demands all the bits, so partial overlap is not enough.
        var requirements = new TraversalRequirements
        {
            requiredDamageType = DamageType.Explosive | DamageType.Fire,
        };

        var partial = new TraversalLimitations { supportedDamageTypes = DamageType.Explosive };
        var full = new TraversalLimitations
        {
            supportedDamageTypes = DamageType.Explosive | DamageType.Fire,
        };

        Assert.That(partial.CanSatisfyRequirements(requirements), Is.False, "only Explosive is supported");
        Assert.That(full.CanSatisfyRequirements(requirements), Is.True, "both flags are supported");
    }

    [Test]
    public void CanSatisfyRequirements_ShotIgnoresTerrainStandsInForAMissingDamageType()
    {
        // The one escape hatch on the damage check: limitations that force shot-ignores-terrain against
        // requirements that support it are satisfiable even though the damage type does not match.
        var limitations = new TraversalLimitations
        {
            supportedDamageTypes = DamageType.Generic,
            requiresShotIgnoresTerrain = true,
        };
        var requirements = new TraversalRequirements
        {
            requiredDamageType = DamageType.Fire,
            supportsShotIgnoresTerrain = true,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.True);
    }

    [Test]
    public void CanSatisfyRequirements_MerelySupportingShotIgnoresTerrain_DoesNotExcuseAMissingDamageType()
    {
        // The escape hatch needs the limitations to REQUIRE shot-ignores-terrain; supporting it is not enough.
        var limitations = new TraversalLimitations
        {
            supportedDamageTypes = DamageType.Generic,
            supportsShotIgnoresTerrain = true,
        };
        var requirements = new TraversalRequirements
        {
            requiredDamageType = DamageType.Fire,
            supportsShotIgnoresTerrain = true,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    [Test]
    public void CanSatisfyRequirements_ShotIgnoresTerrainEscapeHatch_DoesNotExcuseAJumpHeightMismatch()
    {
        // The escape hatch is on the damage check only - it is the last expression in the method, and every
        // earlier check has already returned.
        var limitations = new TraversalLimitations
        {
            requiredJumpHeight = 10f,
            requiresShotIgnoresTerrain = true,
        };
        var requirements = new TraversalRequirements
        {
            maxEffectiveJumpHeight = 4f,
            supportsShotIgnoresTerrain = true,
        };

        Assert.That(limitations.CanSatisfyRequirements(requirements), Is.False);
    }

    #endregion

    #region Whole-contract sweep

    [Test]
    public void CanSatisfyRequirements_MatchesReferenceImplementation()
    {
        // Cross every boolean field on both sides with a few jump heights and damage combinations, and check
        // the result against the contract restated in ExpectedCanSatisfy. Catches interactions the
        // field-by-field cases above hold constant - e.g. phase proofing colliding with the damage escape
        // hatch, or one affordance's check masking another's.
        var failures = new List<string>();

        foreach (var limitations in SweepLimitations())
        {
            foreach (var requirements in SweepRequirements())
            {
                var actual = limitations.CanSatisfyRequirements(requirements);
                var expected = ExpectedCanSatisfy(limitations, requirements);

                if (actual != expected)
                {
                    failures.Add("expected " + expected + " but got " + actual +
                                 "\n  limitations:  " + Describe(limitations) +
                                 "\n  requirements: " + Describe(requirements));
                }
            }
        }

        Assert.That(failures, Is.Empty, string.Join("\n", failures.Take(20).ToArray()));
    }

    /// <summary>
    /// Independent restatement of the contract in the class doc comment, used by the sweep.
    /// </summary>
    private static bool ExpectedCanSatisfy(TraversalLimitations limitations, TraversalRequirements requirements)
    {
        if (requirements == null) return true;

        var underwater = requirements.requiredEnvironmentalResistance == EnvironmentalEffect.Underwater;
        var minJump = underwater ? requirements.minWaterJumpHeight : requirements.minEffectiveJumpHeight;
        var maxJump = underwater ? requirements.maxWaterJumpHeight : requirements.maxEffectiveJumpHeight;
        if (limitations.requiredJumpHeight < minJump || limitations.requiredJumpHeight > maxJump) return false;

        if (!AffordanceMatches(requirements.requiresGroundedSmallGaps, limitations.supportsGroundedSmallGaps,
                limitations.requiresGroundedSmallGaps)) return false;

        //shot ignores terrain, where the reverse direction reads the requirements' supports flag
        if (requirements.requiresShotIgnoresTerrain &&
            !(limitations.supportsShotIgnoresTerrain || limitations.requiresShotIgnoresTerrain)) return false;
        if (!requirements.supportsShotIgnoresTerrain && limitations.requiresShotIgnoresTerrain) return false;

        if (!AffordanceMatches(requirements.requiresPhaseThroughWalls, limitations.supportsPhaseThroughWalls,
                limitations.requiresPhaseThroughWalls)) return false;

        if (requirements.requiresPhaseProof && !limitations.phaseProof &&
            (requirements.requiresGroundedSmallGaps || requirements.requiresShotIgnoresTerrain)) return false;

        var damageMatch = requirements.requiredDamageType == 0 ||
                          limitations.supportedDamageTypes.HasFlag(requirements.requiredDamageType);

        return damageMatch || (limitations.requiresShotIgnoresTerrain && requirements.supportsShotIgnoresTerrain);
    }

    /// <summary>
    /// The bidirectional match used by grounded small gaps and phase through walls: an asked-for affordance
    /// must be supported or already required, and an unasked-for one must not be required.
    /// </summary>
    private static bool AffordanceMatches(bool requirementRequires, bool limitationSupports, bool limitationRequires)
    {
        return requirementRequires ? limitationSupports || limitationRequires : !limitationRequires;
    }

    private static IEnumerable<TraversalLimitations> SweepLimitations()
    {
        // 0 exercises the "supports no damage type" path, Generic the default, and the pair a partial overlap
        // against the multi-flag requirement below.
        var damageSets = new[]
        {
            (DamageType)0,
            DamageType.Generic,
            DamageType.Generic | DamageType.Explosive,
        };

        foreach (var damageTypes in damageSets)
        foreach (var jumpHeight in new[] { 0f, 2f, 5f })
        foreach (var supportsGaps in Booleans)
        foreach (var requiresGaps in Booleans)
        foreach (var supportsIgnoresTerrain in Booleans)
        foreach (var requiresIgnoresTerrain in Booleans)
        foreach (var supportsPhasing in Booleans)
        foreach (var requiresPhasing in Booleans)
        foreach (var phaseProof in Booleans)
        {
            yield return new TraversalLimitations
            {
                supportedDamageTypes = damageTypes,
                requiredJumpHeight = jumpHeight,
                supportsGroundedSmallGaps = supportsGaps,
                requiresGroundedSmallGaps = requiresGaps,
                supportsShotIgnoresTerrain = supportsIgnoresTerrain,
                requiresShotIgnoresTerrain = requiresIgnoresTerrain,
                supportsPhaseThroughWalls = supportsPhasing,
                requiresPhaseThroughWalls = requiresPhasing,
                phaseProof = phaseProof,
            };
        }
    }

    private static IEnumerable<TraversalRequirements> SweepRequirements()
    {
        var damageSets = new[]
        {
            (DamageType)0,
            DamageType.Generic,
            DamageType.Explosive,
            DamageType.Explosive | DamageType.Fire,
        };

        // None and Heat both take the land band; Underwater is the only value that takes the water one.
        var resistances = new[]
        {
            EnvironmentalEffect.None,
            EnvironmentalEffect.Heat,
            EnvironmentalEffect.Underwater,
        };

        foreach (var damageType in damageSets)
        foreach (var resistance in resistances)
        foreach (var requiresGaps in Booleans)
        foreach (var requiresIgnoresTerrain in Booleans)
        foreach (var supportsIgnoresTerrain in Booleans)
        foreach (var requiresPhasing in Booleans)
        foreach (var requiresPhaseProof in Booleans)
        {
            yield return new TraversalRequirements
            {
                requiredDamageType = damageType,
                requiredEnvironmentalResistance = resistance,
                // bands wide enough to admit the swept jump heights on land, and narrow enough underwater
                // that the 5f case falls out
                minEffectiveJumpHeight = 0f,
                maxEffectiveJumpHeight = 6f,
                minWaterJumpHeight = 0f,
                maxWaterJumpHeight = 3f,
                requiresGroundedSmallGaps = requiresGaps,
                requiresShotIgnoresTerrain = requiresIgnoresTerrain,
                supportsShotIgnoresTerrain = supportsIgnoresTerrain,
                requiresPhaseThroughWalls = requiresPhasing,
                requiresPhaseProof = requiresPhaseProof,
            };
        }
    }

    private static readonly bool[] Booleans = { false, true };

    private static string Describe(TraversalLimitations limitations)
    {
        return "dmg=" + limitations.supportedDamageTypes +
               " jump=" + limitations.requiredJumpHeight +
               " gaps=" + Flag(limitations.supportsGroundedSmallGaps, limitations.requiresGroundedSmallGaps) +
               " ignT=" + Flag(limitations.supportsShotIgnoresTerrain, limitations.requiresShotIgnoresTerrain) +
               " phsW=" + Flag(limitations.supportsPhaseThroughWalls, limitations.requiresPhaseThroughWalls) +
               " phaseProof=" + limitations.phaseProof;
    }

    private static string Describe(TraversalRequirements requirements)
    {
        return "dmg=" + requirements.requiredDamageType +
               " env=" + requirements.requiredEnvironmentalResistance +
               " jump=[" + requirements.minEffectiveJumpHeight + "," + requirements.maxEffectiveJumpHeight + "]" +
               " water=[" + requirements.minWaterJumpHeight + "," + requirements.maxWaterJumpHeight + "]" +
               " gaps=" + Flag(false, requirements.requiresGroundedSmallGaps) +
               " ignT=" + Flag(requirements.supportsShotIgnoresTerrain, requirements.requiresShotIgnoresTerrain) +
               " phsW=" + Flag(false, requirements.requiresPhaseThroughWalls) +
               " phaseProof=" + requirements.requiresPhaseProof;
    }

    private static string Flag(bool supports, bool requires)
    {
        return (supports ? "s" : "-") + (requires ? "r" : "-");
    }

    #endregion
}
