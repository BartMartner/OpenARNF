using System;
using UnityEngine;

public enum TerrainBehaviourOverride { Auto, Collides, PassesThrough, Stationary }

/// <summary>
/// A monster spawn points can spawn: its base prefab, the champion variants that can replace it, and the
/// corrections placement tools apply to it.
/// </summary>
[CreateAssetMenu(fileName = "MonsterDefinition", menuName = "MegaBeast/Monster Definition")]
public class MonsterDefinition : ScriptableObject
{
    public Enemy prefab;
    public ChampionSpawnInfo[] championVariants = Array.Empty<ChampionSpawnInfo>();

    [Header("Placement")]
    [Tooltip("Collides means terrain stops it - it says nothing about which surface it lives on. " +
             "Monsters that pass through terrain may legitimately start inside walls. Auto follows the corpus.")]
    public TerrainBehaviourOverride terrainBehaviour = TerrainBehaviourOverride.Auto;

    [Tooltip("How far its collider deliberately stops short of the surface it sits on. 0 for nearly everything.")]
    [Min(0f)]
    public float surfaceGap;

    [TextArea]
    public string placementNotes;
}
