using System.Collections.Generic;
using System.Linq;
using MegaBeast.Editor.SpawnCorpus;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Tests for the measures the spawn checks decide against.
///
/// Contact is measured from the faces of a monster's collider rather than from its spawn pivot, which
/// can sit anywhere inside it - a Chomper's collider hangs 1.5 units below its pivot.
/// </summary>
[TestFixture]
public class SpawnPlacementTests
{
    private static SurfaceGaps Gaps(float down = -1f, float up = -1f, float left = -1f, float right = -1f,
        bool overlapping = false)
    {
        return new SurfaceGaps { down = down, up = up, left = left, right = right, overlapping = overlapping };
    }

    [Test]
    public void NothingWithinReachIsOpenAir()
    {
        var contact = SpawnPlacement.FromGaps(Gaps());

        Assert.AreEqual(SurfaceContact.None, contact);
        Assert.AreEqual("open", SpawnPlacement.Describe(contact));
    }

    [Test]
    public void AColliderRestingOnGeometryTouchesIt()
    {
        Assert.AreEqual(SurfaceContact.Floor, SpawnPlacement.FromGaps(Gaps(down: 0f)));
        Assert.AreEqual(SurfaceContact.Ceiling, SpawnPlacement.FromGaps(Gaps(up: 0f)));
        Assert.AreEqual(SurfaceContact.WallLeft, SpawnPlacement.FromGaps(Gaps(left: 0f)));
        Assert.AreEqual(SurfaceContact.WallRight, SpawnPlacement.FromGaps(Gaps(right: 0f)));
    }

    [Test]
    public void PivotHeightNoLongerDecidesContact()
    {
        // A Chomper's collider bottom is 1.5 units below its pivot. Measured from the face, the same
        // placement reads as floor whatever the pivot offset is.
        Assert.AreEqual(SurfaceContact.Floor, SpawnPlacement.FromGaps(Gaps(down: 0f)),
            "gap is measured from the collider face, so a tall monster reads the same as a short one");
    }

    [Test]
    public void ASmallGapStillCountsAsTouching()
    {
        // Placements are not pixel exact and a collider face rarely lands on a tile boundary.
        Assert.AreEqual(SurfaceContact.Floor,
            SpawnPlacement.FromGaps(Gaps(down: SpawnPlacement.k_SurfaceTolerance - 0.01f)));
    }

    [Test]
    public void AFloaterNearAWallIsNotTouchingIt()
    {
        // A floater that drifts near a wall is not mounted on it: collider faces are flush by default.
        Assert.AreEqual(SurfaceContact.None, SpawnPlacement.FromGaps(Gaps(left: 0.4f)));
    }

    [Test]
    public void AnAuthoredSurfaceGapIsWhereTouchingIsMeasuredFrom()
    {
        // ChompFrog's collider circle sits 0.2 above the floor its sprite stands on.
        Assert.AreEqual(SurfaceContact.Floor, SpawnPlacement.FromGaps(Gaps(down: 0.2f), SpawnPlacement.k_SurfaceTolerance, 0.2f));
        Assert.AreEqual(SurfaceContact.None, SpawnPlacement.FromGaps(Gaps(down: 0.5f), SpawnPlacement.k_SurfaceTolerance, 0.2f));
    }

    [Test]
    public void GeometryBeyondReachIsNotContact()
    {
        Assert.AreEqual(SurfaceContact.None,
            SpawnPlacement.FromGaps(Gaps(down: SpawnPlacement.k_SurfaceTolerance + 0.01f)));
    }

    [Test]
    public void ACorridorReportsEverySurfaceItTouches()
    {
        var contact = SpawnPlacement.FromGaps(Gaps(down: 0f, left: 0f, right: 0f));

        Assert.AreEqual(SurfaceContact.Floor | SurfaceContact.WallLeft | SurfaceContact.WallRight, contact);
        Assert.AreEqual("floor+wallL+wallR", SpawnPlacement.Describe(contact));
    }

    [Test]
    public void APivotInRockWithNothingInReachIsBuried()
    {
        Assert.AreEqual(SurfaceContact.InSolid, SpawnPlacement.FromGaps(Gaps(overlapping: true)));
    }

    [Test]
    public void AFlushWallMountIsTouchingTheWallRatherThanBuriedInIt()
    {
        // A wall shooter carries no solid collider, so its face collapses onto its pivot - and a flush
        // mount puts that pivot a hair inside the wall it is bolted to.
        Assert.AreEqual(SurfaceContact.WallLeft,
            SpawnPlacement.FromGaps(Gaps(left: 0f, overlapping: true)));
    }

    [Test]
    public void APenetratingFaceStillReadsAsContact()
    {
        // Ceiling mounts are routinely sunk a little way into the ceiling. The probe itself reads a sunk face
        // as its first step, so this guards the rule rather than a reading the probe produces.
        Assert.AreEqual(SurfaceContact.Ceiling, SpawnPlacement.FromGaps(Gaps(up: -SpawnPlacement.k_SurfaceTolerance + 0.01f)));
    }

    [Test]
    public void DescribeAndParseRoundTrip()
    {
        // The corpus stores contact as text, so the digest can only be as good as this pairing.
        foreach (var contact in new[]
                 {
                     SurfaceContact.None,
                     SurfaceContact.InSolid,
                     SurfaceContact.Floor,
                     SurfaceContact.Ceiling | SurfaceContact.WallRight,
                     SurfaceContact.Floor | SurfaceContact.Ceiling | SurfaceContact.WallLeft | SurfaceContact.WallRight,
                 })
        {
            Assert.AreEqual(contact, SpawnPlacement.Parse(SpawnPlacement.Describe(contact)),
                "round trip failed for " + contact);
        }
    }

    [Test]
    public void AnEmptyContactStringReadsAsOpenRatherThanSolid()
    {
        Assert.AreEqual(SurfaceContact.None, SpawnPlacement.Parse(null));
        Assert.AreEqual(SurfaceContact.None, SpawnPlacement.Parse(""));
    }

    // ---- terrain behaviour --------------------------------------------------------------------

    [Test]
    public void OneCollidingVariantMakesTheWholeSpawnPointCollide()
    {
        // A spawn point rolls one of its variants, so the placement has to suit the fussiest thing it can
        // produce. Anything else would let a mixed point skip the in-solid check on behalf of a monster
        // that really would be stuck in a wall.
        Assert.AreEqual(TerrainBehaviour.Collides, SpawnCorpusDigest.Combine(new[]
        {
            TerrainBehaviour.PassesThrough, TerrainBehaviour.Collides, TerrainBehaviour.Stationary,
        }));
    }

    [Test]
    public void PassesThroughWinsOverStationaryButNotOverCollides()
    {
        Assert.AreEqual(TerrainBehaviour.PassesThrough, SpawnCorpusDigest.Combine(new[]
        {
            TerrainBehaviour.Stationary, TerrainBehaviour.PassesThrough,
        }));

        Assert.AreEqual(TerrainBehaviour.Stationary, SpawnCorpusDigest.Combine(new[]
        {
            TerrainBehaviour.Stationary,
        }));
    }

    [Test]
    public void ASpawnPointWithNoResolvableVariantsStaysColliding()
    {
        // Failing closed matters here: an unresolvable variant must not quietly opt a placement out of
        // the checks.
        Assert.AreEqual(TerrainBehaviour.Collides, SpawnCorpusDigest.Combine(new TerrainBehaviour[0]));
    }

    private static DigestPrefab Prefab(string name, TerrainBehaviour combined, float inSolidShare,
        params KeyValuePair<string, TerrainBehaviour>[] variants)
    {
        var prefab = new DigestPrefab
        {
            name = name,
            terrainBehaviour = combined,
            inSolidShare = inSolidShare,
        };

        foreach (var variant in variants)
        {
            prefab.variantBehaviours[variant.Key] = variant.Value.ToString();
        }

        return prefab;
    }

    private static KeyValuePair<string, TerrainBehaviour> V(string enemy, TerrainBehaviour behaviour)
    {
        return new KeyValuePair<string, TerrainBehaviour>(enemy, behaviour);
    }

    [Test]
    public void AnEnemyOverrideReachesEverySpawnPointThatCanRollIt()
    {
        // TubeSpawn reads as Collides only because PipeSpitter does. Correcting the enemy once has to fix
        // the spawn point, otherwise a rule would be needed for each point that can roll it.
        var tube = Prefab("TubeSpawn", TerrainBehaviour.Collides, 1f,
            V("RiserSpawner", TerrainBehaviour.Stationary), V("PipeSpitter", TerrainBehaviour.Collides));

        Assert.AreEqual(TerrainBehaviour.Collides, SpawnRules.Resolve(tube, null));

        var overrides = new Dictionary<string, TerrainBehaviour>
        {
            { "PipeSpitter", TerrainBehaviour.Stationary },
        };

        Assert.AreEqual(TerrainBehaviour.Stationary, SpawnRules.Resolve(tube, overrides));
    }

    [Test]
    public void ResolvingFallsBackToTheStoredValueWhenThereAreNoVariants()
    {
        var entry = Prefab("Mystery", TerrainBehaviour.PassesThrough, 0f);

        Assert.AreEqual(TerrainBehaviour.PassesThrough, SpawnRules.Resolve(entry, null));
    }

    // ---- in-solid policy ----------------------------------------------------------------------

    [Test]
    public void InSolidIsAllowedForAnythingTerrainDoesNotStop()
    {
        Assert.IsTrue(SpawnRules.AllowsInsideSolid(TerrainBehaviour.PassesThrough, 0.1f, InSolidPolicy.Auto));
        Assert.IsTrue(SpawnRules.AllowsInsideSolid(TerrainBehaviour.Stationary, 0f, InSolidPolicy.Auto));
        Assert.IsFalse(SpawnRules.AllowsInsideSolid(TerrainBehaviour.Collides, 0.04f, InSolidPolicy.Auto));
    }

    [Test]
    public void AUnanimousCorpusAllowsInSolidEvenForAMonsterTerrainStops()
    {
        Assert.IsTrue(SpawnRules.AllowsInsideSolid(TerrainBehaviour.Collides, 1f, InSolidPolicy.Auto));
    }

    [Test]
    public void AnAuthoredPolicyBeatsBothTheEnemyAndTheCorpus()
    {
        Assert.IsTrue(SpawnRules.AllowsInsideSolid(TerrainBehaviour.Collides, 0f, InSolidPolicy.Allowed));
        Assert.IsFalse(SpawnRules.AllowsInsideSolid(TerrainBehaviour.PassesThrough, 1f, InSolidPolicy.Flagged));
    }

    [Test]
    public void WallRotationMatchesTheCorpusConvention()
    {
        // Wall mounts in the rooms follow this almost without exception; an exception is an authoring
        // slip the Room Report is meant to catch.
        Assert.AreEqual(0f, SpawnPlacement.WallRotationY(true));
        Assert.AreEqual(180f, SpawnPlacement.WallRotationY(false));
    }

    // ---- surface sets -------------------------------------------------------------------------

    private static Dictionary<SurfaceAffinity, int> Classes(params KeyValuePair<SurfaceAffinity, int>[] rows)
    {
        var map = new Dictionary<SurfaceAffinity, int>();
        foreach (var row in rows) { map[row.Key] = row.Value; }
        return map;
    }

    private static KeyValuePair<SurfaceAffinity, int> C(SurfaceAffinity affinity, int count)
    {
        return new KeyValuePair<SurfaceAffinity, int>(affinity, count);
    }

    private static DigestPrefab Derive(TerrainBehaviour behaviour, int total,
        params KeyValuePair<SurfaceAffinity, int>[] rows)
    {
        var prefab = new DigestPrefab { terrainBehaviour = behaviour };
        SpawnCorpusDigest.DeriveSurfaces(prefab, Classes(rows), total);
        return prefab;
    }

    [Test]
    public void ACreeperIsAllowedOnEverySurfaceItActuallyUses()
    {
        // No single surface explains a creeper, so every surface it uses has to be allowed.
        var creeper = Derive(TerrainBehaviour.Collides, 100,
            C(SurfaceAffinity.Floor, 48), C(SurfaceAffinity.Ceiling, 33),
            C(SurfaceAffinity.Floor | SurfaceAffinity.Ceiling, 6), C(SurfaceAffinity.Wall, 10));

        Assert.AreEqual(SurfaceAffinity.Floor | SurfaceAffinity.Ceiling | SurfaceAffinity.Wall,
            creeper.allowedSurfaces);
        Assert.IsTrue(creeper.requiresSurface, "the set explains 97% of its placements");
        Assert.IsTrue(SpawnPlacement.Satisfies(creeper.allowedSurfaces, SurfaceContact.Ceiling));
        Assert.IsFalse(SpawnPlacement.Satisfies(creeper.allowedSurfaces, SurfaceContact.None),
            "open air is not one of the surfaces it uses");
    }

    [Test]
    public void ACeilingAndWallMonsterKeepsBothSurfaces()
    {
        // CSBuzzer uses ceilings and walls; labelled with only one, its placements on the other would read
        // as mistakes.
        var buzzer = Derive(TerrainBehaviour.Collides, 100,
            C(SurfaceAffinity.Ceiling | SurfaceAffinity.Wall, 39), C(SurfaceAffinity.Ceiling, 43),
            C(SurfaceAffinity.Wall, 8), C(SurfaceAffinity.Background, 10));

        Assert.AreEqual(SurfaceAffinity.Ceiling | SurfaceAffinity.Wall, buzzer.allowedSurfaces);
        Assert.IsTrue(SpawnPlacement.Satisfies(buzzer.allowedSurfaces, SurfaceContact.WallRight),
            "a buzzer on a wall is not a mistake");
    }

    [Test]
    public void AMonsterThatPassesThroughTerrainIsNeverConstrained()
    {
        var tadpole = Derive(TerrainBehaviour.PassesThrough, 100, C(SurfaceAffinity.Background, 100));

        Assert.AreEqual(SurfaceAffinity.None, tadpole.allowedSurfaces);
        Assert.IsFalse(tadpole.requiresSurface);
    }

    [Test]
    public void OpenAirIsNeverRequiredOfAMonsterTerrainStops()
    {
        // A Chomper is mostly dropped into open air and simply falls until it lands, so "background" must
        // not become a requirement that flags every Chomper placed on a floor.
        var chomper = Derive(TerrainBehaviour.Collides, 100,
            C(SurfaceAffinity.Background, 95), C(SurfaceAffinity.Floor, 5));

        Assert.IsFalse(chomper.requiresSurface);
        Assert.AreEqual(SurfaceAffinity.None, chomper.allowedSurfaces & SurfaceAffinity.Background);
    }

    [Test]
    public void AStationaryMonsterCanBeRestrictedToTheBackground()
    {
        // Some stationary enemies are fixed to a wall, a floor, or the background. A fixed monster that
        // never moves really is restricted, so putting it on a floor is wrong.
        var backdrop = Derive(TerrainBehaviour.Stationary, 100, C(SurfaceAffinity.Background, 100));

        Assert.AreEqual(SurfaceAffinity.Background, backdrop.allowedSurfaces);
        Assert.IsTrue(backdrop.requiresSurface);
        Assert.IsFalse(SpawnPlacement.Satisfies(backdrop.allowedSurfaces, SurfaceContact.Floor));
        Assert.IsTrue(SpawnPlacement.Satisfies(backdrop.allowedSurfaces, SurfaceContact.None));
    }

    [Test]
    public void AStationaryWallTurretStaysOnWalls()
    {
        var turret = Derive(TerrainBehaviour.Stationary, 100,
            C(SurfaceAffinity.Wall, 95), C(SurfaceAffinity.Ceiling | SurfaceAffinity.Wall, 2));

        Assert.AreEqual(SurfaceAffinity.Wall, turret.allowedSurfaces);
        Assert.IsTrue(turret.requiresSurface);
    }

    [Test]
    public void APrefabUsuallyBuriedInGeometryIsLeftUnchecked()
    {
        // In-solid placements are absent from the histogram but still count in the total, so coverage
        // cannot reach the bar and TubeSpawn is never corrected for being where it belongs.
        var tube = Derive(TerrainBehaviour.Collides, 100, C(SurfaceAffinity.Wall, 4));

        Assert.IsFalse(tube.requiresSurface);
    }

    [Test]
    public void AnEmptyAllowedSetAcceptsAnything()
    {
        Assert.IsTrue(SpawnPlacement.Satisfies(SurfaceAffinity.None, SurfaceContact.Floor));
        Assert.IsTrue(SpawnPlacement.Satisfies(SurfaceAffinity.None, SurfaceContact.None));
    }

    [Test]
    public void AnAuthoredSurfaceSetOutranksTheTerrainReading()
    {
        // WallLauncherSpawn rolls a monster that passes through terrain, so the derivation leaves it
        // unconstrained - but an authored "this belongs on walls" must still apply. An assertion beats a
        // measurement.
        var free = new DigestPrefab
        {
            name = "Authored",
            terrainBehaviour = TerrainBehaviour.PassesThrough,
            allowedSurfaces = SurfaceAffinity.None,
            requiresSurface = false,
        };

        Assert.IsFalse(SpawnRules.RequiresSurfaceGiven(free, false, SurfaceAffinity.None),
            "with nothing authored, a monster that passes through terrain is unconstrained");
        Assert.IsTrue(SpawnRules.RequiresSurfaceGiven(free, true, SurfaceAffinity.Wall),
            "an authored set holds even for a monster terrain does not stop");
        Assert.IsFalse(SpawnRules.RequiresSurfaceGiven(free, true, SurfaceAffinity.None),
            "authoring an empty set is an explicit \"anywhere\"");
    }

    // ---- environments -------------------------------------------------------------------------

    [Test]
    public void EveryEnvironmentTypeHasAMaskBit()
    {
        // Guards the one way this can rot: a new EnvironmentType with no matching bit would map to
        // nothing, and every prefab would silently read as "not allowed there".
        foreach (EnvironmentType type in System.Enum.GetValues(typeof(EnvironmentType)))
        {
            var mask = Environments.ToMask(type);

            Assert.AreNotEqual(EnvironmentMask.None, mask, "no mask bit for EnvironmentType." + type);
            Assert.IsTrue(System.Enum.IsDefined(typeof(EnvironmentMask), mask),
                "EnvironmentMask has no member named after EnvironmentType." + type);
            Assert.AreEqual(type.ToString(), mask.ToString(),
                "EnvironmentMask bit order must match EnvironmentType");
        }
    }

    [Test]
    public void AnUnknownEnvironmentNameContributesNothing()
    {
        Assert.AreEqual(EnvironmentMask.None, Environments.ToMask("NotAnEnvironment"));
        Assert.AreEqual(EnvironmentMask.Cave, Environments.ToMask("Cave"));
    }

    [Test]
    public void EnvironmentsAreEveryPlaceAPrefabHasBeenUsed()
    {
        var prefab = new DigestPrefab { uses = 40 };
        prefab.environments["Factory"] = 36;
        prefab.environments["Surface"] = 4;

        SpawnCorpusDigest.DeriveEnvironments(prefab);

        Assert.AreEqual(EnvironmentMask.Factory | EnvironmentMask.Surface, prefab.allowedEnvironments);
        Assert.IsTrue(prefab.requiresEnvironment);
        Assert.AreEqual("Surface/Factory", Environments.Describe(prefab.allowedEnvironments));
    }

    [Test]
    public void ARarelyUsedPrefabIsNotJudgedOnEnvironment()
    {
        // Three placements say more about how new a prefab is than about where it belongs.
        var prefab = new DigestPrefab { uses = 3 };
        prefab.environments["Cave"] = 3;

        SpawnCorpusDigest.DeriveEnvironments(prefab);

        Assert.AreEqual(EnvironmentMask.Cave, prefab.allowedEnvironments);
        Assert.IsFalse(prefab.requiresEnvironment, "too few placements to call a new pairing wrong");
    }

    // ---- new content ---------------------------------------------------------------------------

    [Test]
    public void AnAuthoredRuleLiftsThePlacementCountGate()
    {
        // A brand new spawn prefab has no placements by definition. Without this, writing rules for it
        // would do nothing at all - the count gate would discard it before any rule was consulted.
        Assert.IsFalse(SpawnRules.ShouldInspect(0, false), "nothing measured and nothing authored");
        Assert.IsTrue(SpawnRules.ShouldInspect(0, true), "authored rules apply from the first placement");
        Assert.IsFalse(SpawnRules.ShouldInspect(SpawnPlacement.k_MinimumPlacementsToJudge - 1, false));
        Assert.IsTrue(SpawnRules.ShouldInspect(SpawnPlacement.k_MinimumPlacementsToJudge, false));
    }

    // ---- rotation ------------------------------------------------------------------------------

    [Test]
    public void TurningAColliderUpsideDownSwapsItsVerticalFaces()
    {
        // A ceiling slimer is the same body rotated 180, so the face nearest the ceiling is the one the
        // prefab calls its bottom. Measuring without this read every such mount as open air.
        var local = new ColliderExtents { bottom = -0.94f, top = 0.31f, left = -0.5f, right = 0.5f, valid = true };

        var flipped = SpawnProbe.Rotate(local, Quaternion.Euler(0f, 0f, 180f));

        Assert.AreEqual(-0.31f, flipped.bottom, 0.001f);
        Assert.AreEqual(0.94f, flipped.top, 0.001f);
    }

    [Test]
    public void FacingLeftMirrorsTheHorizontalFaces()
    {
        // The Y flip the project uses for facing. It matters whenever a collider is not symmetric.
        var local = new ColliderExtents { bottom = -0.4f, top = 0.41f, left = -0.32f, right = 1f, valid = true };

        var flipped = SpawnProbe.Rotate(local, Quaternion.Euler(0f, 180f, 0f));

        Assert.AreEqual(-1f, flipped.left, 0.001f);
        Assert.AreEqual(0.32f, flipped.right, 0.001f);
        Assert.AreEqual(local.bottom, flipped.bottom, 0.001f, "a facing flip must not move anything vertically");
        Assert.AreEqual(local.top, flipped.top, 0.001f);
    }

    [Test]
    public void AnUnrotatedColliderIsUnchanged()
    {
        var local = new ColliderExtents { bottom = -1f, top = 2f, left = -3f, right = 4f, valid = true };

        var same = SpawnProbe.Rotate(local, Quaternion.identity);

        Assert.AreEqual(local.bottom, same.bottom, 0.001f);
        Assert.AreEqual(local.top, same.top, 0.001f);
        Assert.AreEqual(local.left, same.left, 0.001f);
        Assert.AreEqual(local.right, same.right, 0.001f);
    }

    // ---- what the palette offers, as opposed to what the audit judges ---------------------------

    [Test]
    public void AThinlyUsedPrefabIsStillOnlyOfferedWhereItHasBeenUsed()
    {
        // The palette's bar is lower than the audit's confidence gate, so a thinly used prefab is offered
        // only where it has been used, not in every environment.
        var prefab = new DigestPrefab { uses = 5 };
        prefab.environments["Glitch"] = 5;
        SpawnCorpusDigest.DeriveEnvironments(prefab);

        Assert.IsFalse(prefab.requiresEnvironment, "five placements is still too few to judge");
        Assert.IsTrue(SpawnRules.OfferedInEnvironment(prefab, EnvironmentMask.Glitch));
        Assert.IsFalse(SpawnRules.OfferedInEnvironment(prefab, EnvironmentMask.Surface),
            "placed only in Glitch, so it has no business in the Surface list");
    }

    [Test]
    public void APrefabWithNoHistoryIsOfferedEverywhere()
    {
        // New content has to be placeable before it has been placed.
        var prefab = new DigestPrefab { uses = 0 };

        Assert.IsTrue(SpawnRules.OfferedInEnvironment(prefab, EnvironmentMask.Surface));
        Assert.IsTrue(SpawnRules.OfferedInEnvironment(prefab, EnvironmentMask.Glitch));
    }

    [Test]
    public void SurfacesAreOfferedOnEvidenceRatherThanOnTheAuditGate()
    {
        var prefab = new DigestPrefab { uses = 5, allowedSurfaces = SurfaceAffinity.Floor };

        Assert.IsTrue(SpawnRules.OfferedOnSurface(prefab, SurfaceAffinity.Floor));
        Assert.IsFalse(SpawnRules.OfferedOnSurface(prefab, SurfaceAffinity.Ceiling));
        Assert.IsFalse(SpawnRules.OfferedOnSurface(prefab, SurfaceAffinity.None),
            "it is a floor monster, so it does not belong under Anywhere");
    }

    [Test]
    public void AMonsterTiedToNoSurfaceIsOfferedUnderAnywhere()
    {
        var prefab = new DigestPrefab { uses = 40, allowedSurfaces = SurfaceAffinity.None };

        Assert.IsTrue(SpawnRules.OfferedOnSurface(prefab, SurfaceAffinity.None));
        Assert.IsTrue(SpawnRules.OfferedOnSurface(prefab, SurfaceAffinity.Floor),
            "nothing is known against it, so it is still offered when browsing floors");
    }

    [Test]
    public void AStickyWalkersBottomIsWhatAnchorsIt()
    {
        // A creeper at Z = 90 on a right wall is correct, whatever its Y.
        Assert.AreEqual(SurfaceContact.WallRight, SpawnPlacement.SurfaceBelow(Quaternion.Euler(0, 0, 90)));
        Assert.AreEqual(SurfaceContact.Ceiling, SpawnPlacement.SurfaceBelow(Quaternion.Euler(0, 0, 180)));
        Assert.AreEqual(SurfaceContact.Floor, SpawnPlacement.SurfaceBelow(Quaternion.identity));
    }

    [Test]
    public void AnchoringKeepsTheWalkingFlip()
    {
        // A Y flip mirrors which way Z turns the bottom, so the right wall needs a different Z under it.
        foreach (var y in new[] { 0f, 180f })
        {
            var z = SpawnPlacement.AnchorRotationZ(new Vector3(0, y, 0), SurfaceContact.WallRight);
            Assert.IsTrue(z.HasValue);
            Assert.AreEqual(SurfaceContact.WallRight, SpawnPlacement.SurfaceBelow(Quaternion.Euler(0, y, z.Value)));
        }
    }

    private static CorpusSpawn Spawn(float probability, string phase = null, string configuration = SpawnBudget.AllExitsPresent)
    {
        return new CorpusSpawn { effectiveProbability = probability, corruptionPhase = phase, probeConfiguration = configuration };
    }

    [Test]
    public void CorruptionHalvesAreAlternativesNotAdditions()
    {
        var room = new CorpusRoom { sizeX = 1, sizeY = 1 };
        room.spawns.Add(Spawn(1f));
        room.spawns.Add(Spawn(1f, "Both"));
        room.spawns.Add(Spawn(2f, "Early"));
        room.spawns.Add(Spawn(3f, "Late"));

        Assert.AreEqual(5f, SpawnBudget.ExpectedMonsters(room), 1e-4f, "ungated and Both, plus the heavier half only");
    }

    [Test]
    public void AnExitAbsentBranchDoesNotCountAgainstTheAllExitsRoom()
    {
        var room = new CorpusRoom { sizeX = 2, sizeY = 1 };
        room.spawns.Add(Spawn(1f));
        room.spawns.Add(Spawn(1f, configuration: "WithoutLeft"));

        Assert.AreEqual(1f, SpawnBudget.ExpectedMonsters(room), 1e-4f);
        Assert.AreEqual(2, SpawnBudget.Cells(room));
    }

    [Test]
    public void TheSizeFalloffIsFittedAcrossEnvironmentsRunningAtDifferentRates()
    {
        // Two environments on the same curve at different N. A single pooled intercept would read the
        // gap between them as part of the slope; per-environment intercepts must not.
        var rooms = new List<(string, int, float)>();
        foreach (var cells in new[] { 1, 2, 4, 6 })
        {
            rooms.Add(("Cave", cells, SpawnBudget.Budget(2f, cells, 0.7f)));
            rooms.Add(("Surface", cells, SpawnBudget.Budget(0.5f, cells, 0.7f)));
        }

        Assert.AreEqual(0.7f, SpawnBudget.FitExponent(rooms), 1e-3f);
    }

    [Test]
    public void TheDigestBudgetIsTheEnvironmentsMedianPerOneByOneEquivalent()
    {
        var corpus = new CorpusFile { rooms = new List<CorpusRoom>() };
        foreach (var (cells, expected) in new[] { (1, 1f), (1, 2f), (1, 3f), (2, 0f) })
        {
            var room = new CorpusRoom { environmentType = "Cave", sizeX = cells, sizeY = 1 };
            if (expected > 0f) { room.spawns.Add(Spawn(expected)); }
            corpus.rooms.Add(room);
        }

        var budget = SpawnBudget.Baselines(corpus, out var exponent).Single();

        Assert.AreEqual(1f, exponent, "one room size only, so the falloff cannot be fitted");
        Assert.AreEqual(3, budget.rooms, "the empty room is a deliberate choice, not a data point");
        Assert.AreEqual(2f, budget.n, 1e-4f);
    }

    [Test]
    public void EachHalfOfASplitGetsItsOwnBudgetWithTheSharedSpawnsCounted()
    {
        var corpus = new CorpusFile { rooms = new List<CorpusRoom>() };
        foreach (var (early, late) in new[] { (2f, 1f), (3f, 1f), (4f, 2f) })
        {
            var room = new CorpusRoom { environmentType = "Surface", sizeX = 1, sizeY = 1 };
            room.spawns.Add(Spawn(1f));
            room.spawns.Add(Spawn(early, "Early"));
            room.spawns.Add(Spawn(late, "Late"));
            corpus.rooms.Add(room);
        }

        var budget = SpawnBudget.Baselines(corpus, out _).Single();

        Assert.AreEqual(4f, budget.nEarly, 1e-4f, "median of 3, 4, 5");
        Assert.AreEqual(2f, budget.nLate, 1e-4f, "median of 2, 2, 3");
    }

    [Test]
    public void RoomsOfOneSizeFallBackToLinear()
    {
        var rooms = new List<(string, int, float)> { ("Cave", 2, 1f), ("Cave", 2, 3f) };

        Assert.AreEqual(1f, SpawnBudget.FitExponent(rooms));
    }
}
