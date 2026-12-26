using System;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Unit tests for <see cref="LayoutExtensions.GetSuitableRequirements"/>: the function that turns "what
/// this doorway supports" plus "what the player can do" into "what this door will demand".
///
/// It is pure, but it reports its refusals through Debug.LogError, which the Unity Test Runner treats as a
/// test failure. The refusal paths therefore run inside <see cref="SuppressedLogs"/> - see the note there.
/// </summary>
[TestFixture]
public class GetSuitableRequirementsTests
{
    /// <summary>
    /// Silences logging for a block. GetSuitableRequirements logs an error on every path where the
    /// capabilities cannot traverse, and several of those log a whole block of lines, so LogAssert.Expect
    /// is impractical. Disabling the logger stops the messages reaching the framework at all.
    /// </summary>
    private sealed class SuppressedLogs : IDisposable
    {
        private readonly bool _previous = Debug.unityLogger.logEnabled;

        public SuppressedLogs() => Debug.unityLogger.logEnabled = false;
        public void Dispose() => Debug.unityLogger.logEnabled = _previous;
    }

    /// <summary>Capabilities with a plain single jump and nothing else, as a run starts.</summary>
    private static TraversalCapabilities Caps(float baseJump = 10f, DamageType damage = DamageType.Generic,
        bool groundedGaps = false, bool ignoreTerrain = false, bool phase = false, float waterMod = 0.5f)
    {
        return new TraversalCapabilities
        {
            damageTypes = damage,
            baseJumpHeight = baseJump,
            jumps = 1,
            waterJumpMod = waterMod,
            canTraverseGroundedSmallGaps = groundedGaps,
            shotIgnoresTerrain = ignoreTerrain,
            canPhaseThroughWalls = phase,
            lastGainedAffordance = new TraversalRequirements(),
        };
    }

    private static TraversalLimitations Limits(float jump = 0f, DamageType supported = DamageType.Generic)
    {
        return new TraversalLimitations { requiredJumpHeight = jump, supportedDamageTypes = supported };
    }

    private static TraversalRequirements Run(TraversalCapabilities caps, TraversalLimitations limits,
        out GatedAbility optional,
        EnvironmentalEffect effect = EnvironmentalEffect.None)
    {
        using (new SuppressedLogs())
        {
            return LayoutExtensions.GetSuitableRequirements(caps, limits, effect, out optional);
        }
    }

    // ---- refusals ---------------------------------------------------------------------------------

    [Test]
    public void JumpHeightBeyondReach_IsRefused()
    {
        //effectiveJumpHeight is baseJumpHeight * jumps + hover, so 10 here
        Assert.IsNull(Run(Caps(baseJump: 10f), Limits(jump: 11f), out _));
        Assert.IsNotNull(Run(Caps(baseJump: 10f), Limits(jump: 10f), out _), "exactly reachable is allowed");
    }

    /// <summary>
    /// Underwater the jump to beat is waterJumpHeight, not effectiveJumpHeight - a jump that is fine on
    /// land can be out of reach in water, and that check comes first.
    /// </summary>
    [Test]
    public void Underwater_MeasuresAgainstTheWaterJumpHeight()
    {
        //waterJumpHeight is effectiveJumpHeight * waterJumpMod, so 10 * 0.5 = 5
        var caps = Caps(baseJump: 10f, waterMod: 0.5f);

        Assert.IsNotNull(Run(caps, Limits(jump: 8f), out _), "8 is fine on land");
        Assert.IsNull(Run(caps, Limits(jump: 8f), out _, EnvironmentalEffect.Underwater),
            "but out of reach underwater");
    }

    [Test]
    public void ReverseGravity_ClearsAnyJumpRequirement()
    {
        var caps = Caps(baseJump: 1f);
        caps.canReverseGravity = true;

        Assert.IsNotNull(Run(caps, Limits(jump: 1000f), out _),
            "effectiveJumpHeight is float.MaxValue with gravity reversal");
    }

    [Test]
    public void NoSharedDamageType_IsRefused()
    {
        var caps = Caps(damage: DamageType.Generic);

        Assert.IsNull(Run(caps, Limits(supported: DamageType.Fire), out _));
        Assert.IsNotNull(Run(Caps(damage: DamageType.Generic | DamageType.Fire),
            Limits(supported: DamageType.Fire), out _));
    }

    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    [TestCase(false, false, true)]
    public void RequiredAbilityTheCapabilitiesLack_IsRefused(bool gaps, bool ignoreTerrain, bool phase)
    {
        var limits = Limits();
        limits.requiresGroundedSmallGaps = gaps;
        limits.requiresShotIgnoresTerrain = ignoreTerrain;
        limits.requiresPhaseThroughWalls = phase;

        Assert.IsNull(Run(Caps(), limits, out _), "capabilities have none of these");
        Assert.IsNotNull(Run(Caps(groundedGaps: true, ignoreTerrain: true, phase: true), limits, out _));
    }

    // ---- what it demands --------------------------------------------------------------------------

    [Test]
    public void JumpHeight_IsPinnedToExactlyWhatIsRequired()
    {
        var requirements = Run(Caps(baseJump: 20f), Limits(jump: 7f), out _);

        Assert.AreEqual(7f, requirements.minEffectiveJumpHeight);
        Assert.AreEqual(7f, requirements.maxEffectiveJumpHeight,
            "pinned top and bottom, so a later, higher jump does not also satisfy this door");
    }

    /// <summary>
    /// On land the water band is open at the bottom; underwater it is pinned like the land jump. That
    /// asymmetry is easy to invert by accident.
    /// </summary>
    [Test]
    public void WaterJumpBand_IsOpenOnLandAndPinnedUnderwater()
    {
        var onLand = Run(Caps(baseJump: 20f), Limits(jump: 4f), out _);
        Assert.AreEqual(0f, onLand.minWaterJumpHeight);
        Assert.AreEqual(4f, onLand.maxWaterJumpHeight);

        var underwater = Run(Caps(baseJump: 20f, waterMod: 1f), Limits(jump: 4f), out _,
            EnvironmentalEffect.Underwater);
        Assert.AreEqual(4f, underwater.minWaterJumpHeight);
        Assert.AreEqual(4f, underwater.maxWaterJumpHeight);
    }

    [Test]
    public void UnsupportedDamageTypes_DemandNoDamageTypeAtAll()
    {
        //a doorway from a traversal path carries no supported types
        var requirements = Run(Caps(), new TraversalLimitations { supportedDamageTypes = 0 }, out _);

        Assert.AreEqual((DamageType)0, requirements.requiredDamageType);
    }

    /// <summary>
    /// Where several damage types would do, the first in enum order is taken. Deterministic rather than
    /// arbitrary, which matters because layouts must reproduce from a seed.
    /// </summary>
    [Test]
    public void SeveralUsableDamageTypes_TakesTheFirstInEnumOrder()
    {
        var caps = Caps(damage: DamageType.Fire | DamageType.Generic | DamageType.Cold);
        var limits = Limits(supported: DamageType.Fire | DamageType.Generic | DamageType.Cold);

        var requirements = Run(caps, limits, out _);

        Assert.AreEqual(DamageType.Generic, requirements.requiredDamageType, "Generic is 1, so it comes first");
    }

    [Test]
    public void SupportsShotIgnoresTerrain_IsCarriedThroughRegardless()
    {
        var limits = Limits();
        limits.supportsShotIgnoresTerrain = true;

        //carried even though the capabilities cannot use it, so it is not the same as requiring it
        var requirements = Run(Caps(ignoreTerrain: false), limits, out _);

        Assert.IsTrue(requirements.supportsShotIgnoresTerrain);
        Assert.IsFalse(requirements.requiresShotIgnoresTerrain);
    }

    // ---- what it leaves optional ------------------------------------------------------------------

    /// <summary>
    /// The optional flags are the whole point of the out parameter: they mark what a caller with a seeded
    /// random may switch on. Something is optional only when the doorway *supports* it and the player can
    /// actually do it.
    /// </summary>
    [Test]
    public void SupportedAndCapable_IsReportedAsOptional()
    {
        var limits = Limits();
        limits.supportsGroundedSmallGaps = true;
        limits.supportsShotIgnoresTerrain = true;
        limits.supportsPhaseThroughWalls = true;

        var requirements = Run(Caps(groundedGaps: true, ignoreTerrain: true, phase: true), limits,
            out var optional);

        Assert.AreEqual(
            GatedAbility.GroundedSmallGaps |
            GatedAbility.ShotIgnoresTerrain |
            GatedAbility.PhaseThroughWalls, optional);

        Assert.IsFalse(requirements.requiresGroundedSmallGaps, "left off for the caller to roll");
        Assert.IsFalse(requirements.requiresShotIgnoresTerrain);
        Assert.IsFalse(requirements.requiresPhaseThroughWalls);
    }

    [Test]
    public void SupportedButNotCapable_IsNotOptional()
    {
        var limits = Limits();
        limits.supportsGroundedSmallGaps = true;
        limits.supportsShotIgnoresTerrain = true;
        limits.supportsPhaseThroughWalls = true;

        Run(Caps(), limits, out var optional);

        Assert.AreEqual(GatedAbility.None, optional,
            "a door cannot demand what the player cannot do");
    }

    /// <summary>
    /// A required ability is mandatory, not optional - it is already switched on, so there is nothing for
    /// the caller to roll. Reporting it as optional would let a caller roll it back off.
    /// </summary>
    [Test]
    public void RequiredAbility_IsNotAlsoReportedAsOptional()
    {
        var limits = Limits();
        limits.requiresGroundedSmallGaps = true;
        limits.supportsGroundedSmallGaps = true;

        var requirements = Run(Caps(groundedGaps: true), limits, out var optional);

        Assert.IsTrue(requirements.requiresGroundedSmallGaps);
        Assert.AreEqual(GatedAbility.None, optional);
    }

    [Test]
    public void NothingSupported_LeavesNothingOptional()
    {
        Run(Caps(groundedGaps: true, ignoreTerrain: true, phase: true), Limits(), out var optional);

        Assert.AreEqual(GatedAbility.None, optional);
    }

    // ---- the random wrapper -----------------------------------------------------------------------

    /// <summary>
    /// GetRandomSuitableRequirements may only switch on what was reported optional. Rolling something the
    /// player cannot do would produce a door nothing can open - the shape behind permanently gated doors.
    /// </summary>
    [Test]
    public void RandomWrapper_NeverDemandsAnAbilityTheCapabilitiesLack()
    {
        var limits = Limits();
        limits.supportsGroundedSmallGaps = true;
        limits.supportsShotIgnoresTerrain = true;
        limits.supportsPhaseThroughWalls = true;

        var caps = Caps();

        for (var seed = 0; seed < 50; seed++)
        {
            TraversalRequirements requirements;
            using (new SuppressedLogs())
            {
                requirements = LayoutExtensions.GetRandomSuitableRequirements(new MicrosoftRandom(seed),
                    caps, limits, EnvironmentalEffect.None);
            }

            Assert.IsNotNull(requirements, $"seed {seed}");
            Assert.IsFalse(requirements.requiresGroundedSmallGaps, $"seed {seed}");
            Assert.IsFalse(requirements.requiresShotIgnoresTerrain, $"seed {seed}");
            Assert.IsFalse(requirements.requiresPhaseThroughWalls, $"seed {seed}");
            Assert.IsTrue(requirements.CapabilitiesSufficient(caps),
                $"seed {seed}: whatever it demands, these capabilities must satisfy it");
        }
    }

    /// <summary>
    /// The same guarantee where the abilities *are* held: the roll may switch them on, but the result must
    /// still be satisfiable by the capabilities it was built from.
    /// </summary>
    [Test]
    public void RandomWrapper_AlwaysProducesSomethingTheCapabilitiesSatisfy()
    {
        var limits = Limits(jump: 5f);
        limits.supportsGroundedSmallGaps = true;
        limits.supportsShotIgnoresTerrain = true;
        limits.supportsPhaseThroughWalls = true;

        var caps = Caps(baseJump: 10f, groundedGaps: true, ignoreTerrain: true, phase: true);
        var rolledOnAtLeastOnce = false;

        for (var seed = 0; seed < 50; seed++)
        {
            TraversalRequirements requirements;
            using (new SuppressedLogs())
            {
                requirements = LayoutExtensions.GetRandomSuitableRequirements(new MicrosoftRandom(seed),
                    caps, limits, EnvironmentalEffect.None);
            }

            Assert.IsTrue(requirements.CapabilitiesSufficient(caps), $"seed {seed}");
            rolledOnAtLeastOnce |= requirements.requiresGroundedSmallGaps ||
                                   requirements.requiresShotIgnoresTerrain ||
                                   requirements.requiresPhaseThroughWalls;
        }

        Assert.IsTrue(rolledOnAtLeastOnce, "across 50 seeds the roll should switch something on sometimes");
    }

    [Test]
    public void RandomWrapper_IsDeterministicForASeed()
    {
        var limits = Limits();
        limits.supportsGroundedSmallGaps = true;
        limits.supportsShotIgnoresTerrain = true;
        limits.supportsPhaseThroughWalls = true;

        var caps = Caps(groundedGaps: true, ignoreTerrain: true, phase: true);

        var first = LayoutExtensions.GetRandomSuitableRequirements(new MicrosoftRandom(7), caps, limits,
            EnvironmentalEffect.None);
        var second = LayoutExtensions.GetRandomSuitableRequirements(new MicrosoftRandom(7), caps, limits,
            EnvironmentalEffect.None);

        Assert.AreEqual(first.requiresGroundedSmallGaps, second.requiresGroundedSmallGaps);
        Assert.AreEqual(first.requiresShotIgnoresTerrain, second.requiresShotIgnoresTerrain);
        Assert.AreEqual(first.requiresPhaseThroughWalls, second.requiresPhaseThroughWalls);
    }
}
