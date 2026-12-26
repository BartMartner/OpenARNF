using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A behaviour that describes what it does in its first moments, as lines a monster spawned at a given
/// origin would trigger on or travel along. Implementations may be called on prefab assets and must not
/// write fields.
/// </summary>
public interface IEntryThreat
{
    void DescribeEntryThreats(in EntryThreatContext context, List<EntryThreat> threats);
}

public readonly struct EntryThreatContext
{
    public readonly Vector2 origin;
    public readonly Quaternion rotation;

    /// <summary>The spawn point's starting direction for this variant. Zero when none is set.</summary>
    public readonly Vector3 startingDirection;

    public EntryThreatContext(Vector2 origin, Quaternion rotation, Vector3 startingDirection)
    {
        this.origin = origin;
        this.rotation = rotation;
        this.startingDirection = startingDirection;
    }
}

public enum EntryThreatKind
{
    /// <summary>The monster acts if the player is anywhere along this line, like a Dropper's ray.</summary>
    Trigger,

    /// <summary>The monster starts out moving along this line.</summary>
    Heading,
}

public struct EntryThreat
{
    public EntryThreatKind kind;
    public Vector2 origin;
    public Vector2 direction;

    /// <summary>World units. Infinity when nothing but geometry limits it.</summary>
    public float reach;

    /// <summary>Layers that stop the line. Zero when nothing does.</summary>
    public int blockingMask;

    public static EntryThreat Line(EntryThreatKind kind, Vector2 origin, Vector2 direction, float reach, int blockingMask)
    {
        return new EntryThreat
        {
            kind = kind,
            origin = origin,
            direction = direction.normalized,
            reach = reach,
            blockingMask = blockingMask,
        };
    }

    /// <summary>The layers the mover's BoundsCheck collides with, or zero when it has none.</summary>
    public static int TerrainMask(Component mover)
    {
        var bounds = mover.GetComponent<BoundsCheck>();
        return bounds ? bounds.collisionMask.value : 0;
    }

    public static EntryThreat Heading(Component mover, Vector2 origin, Vector2 direction)
    {
        return Line(EntryThreatKind.Heading, origin, direction, float.PositiveInfinity, TerrainMask(mover));
    }

    /// <summary>The rays of a sensing fan of <paramref name="rays"/> spread across <paramref name="arc"/> degrees.</summary>
    public static void Fan(List<EntryThreat> threats, Vector2 origin, Vector2 centre, int rays, float arc, float reach)
    {
        for (var i = 0; i < rays; i++)
        {
            var angleMod = ((i / (rays - 1f)) * 2f) - 1f;
            var direction = Quaternion.AngleAxis(angleMod * arc / 2, Vector3.forward) * centre;
            threats.Add(Line(EntryThreatKind.Trigger, origin, direction, reach, 0));
        }
    }

    /// <summary>
    /// A ponger's opening headings along rotation * direction: the spawn point's override when set, otherwise
    /// the prefab's start, or all four diagonals for a random start.
    /// </summary>
    public static void Pong(List<EntryThreat> threats, Component mover, in EntryThreatContext context,
        bool randomStart, Vector3 prefabStart)
    {
        if (context.startingDirection != Vector3.zero)
        {
            threats.Add(Heading(mover, context.origin, context.rotation * context.startingDirection));
            return;
        }

        if (!randomStart)
        {
            threats.Add(Heading(mover, context.origin, context.rotation * prefabStart));
            return;
        }

        foreach (var start in RandomDiagonals)
        {
            threats.Add(Heading(mover, context.origin, context.rotation * start));
        }
    }

    /// <summary>Every start a random ponger can pick.</summary>
    public static readonly Vector3[] RandomDiagonals =
    {
        new Vector3(1, 1, 0), new Vector3(-1, 1, 0), new Vector3(1, -1, 0), new Vector3(-1, -1, 0),
    };
}
