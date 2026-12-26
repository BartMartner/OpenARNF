using System.Collections.Generic;
using UnityEngine;

public readonly struct SeparationResult
{
    /// <summary>False when no overlap-free position was reached inside the attempt budget.</summary>
    public readonly bool success;

    /// <summary>The moved rect when successful, otherwise the rect that was passed in.</summary>
    public readonly Rect rect;

    /// <summary>Moves made. Zero means the rect was already valid where it stood.</summary>
    public readonly int attempts;

    public SeparationResult(bool success, Rect rect, int attempts)
    {
        this.success = success;
        this.rect = rect;
        this.attempts = attempts;
    }
}

/// <summary>
/// Slides a rectangle off the rooms it overlaps. These only ever read the layout - nothing is mutated and
/// nothing is logged, so a given layout and arguments always produce the same result.
/// <see cref="RoomLayout.MovePositionAwayFromRooms(ref Rect, Buffer2D, Vector2, Rect?)"/> wraps them with the
/// ref parameter and the failure warning.
/// </summary>
public static class LayoutSeparationExtensions
{
    public const int defaultMaxAttempts = 20;

    /// <summary>
    /// Collects the rooms <paramref name="rect"/> overlaps, plus a stand-in rect for each side of
    /// <paramref name="limit"/> it pokes past. Returns true when there is nothing in the way.
    /// </summary>
    /// <remarks>
    /// Insertion order is load-bearing: the separation loop resolves these in order, and the result depends
    /// on it. Out-of-limit sides come first, then rooms in scan order (bottom-to-top, left-to-right).
    /// </remarks>
    public static bool FindOverlaps(this RoomGrid grid, Rect rect, Rect limit,
        out HashSet<Rect> invalidRects)
    {
        invalidRects = new HashSet<Rect>();
        var roomsAdded = new HashSet<RoomAbstract>();

        var xNegBuffer = new Rect() { xMin = -10, xMax = limit.xMin, yMin = 0, yMax = grid.height };
        var xPosBuffer = new Rect() { xMin = limit.xMax, xMax = grid.width + 10, yMin = 0, yMax = grid.height };
        var yNegBuffer = new Rect() { xMin = 0, xMax = grid.width, yMin = -10, yMax = limit.yMin };
        var yPosBuffer = new Rect() { xMin = 0, xMax = grid.width, yMin = limit.yMax, yMax = grid.height + 10 };

        if (rect.xMax > limit.max.x) { invalidRects.Add(xPosBuffer); }
        if (rect.xMin < limit.min.x) { invalidRects.Add(xNegBuffer); }
        if (rect.yMax > limit.max.y) { invalidRects.Add(yPosBuffer); }
        if (rect.yMin < limit.min.y) { invalidRects.Add(yNegBuffer); }

        for (var y = (int)rect.yMin; y < rect.yMax; y++)
        {
            for (var x = (int)rect.xMin; x < rect.xMax; x++)
            {
                //if this point is outside the limits don't concern ourselves with it
                if (x < limit.xMin || x > limit.xMax || y < limit.yMin || y > limit.yMax) { continue; }

                var roomAtPos = grid.RoomAt(new Int2D(x, y));
                if (roomAtPos != null && !roomsAdded.Contains(roomAtPos))
                {
                    invalidRects.Add(roomAtPos.gridBounds);
                    roomsAdded.Add(roomAtPos);
                }
            }
        }

        return invalidRects.Count <= 0;
    }

    public static Rect Expand(Rect rect, Buffer2D buffer)
    {
        return new Rect
        {
            xMin = rect.xMin - buffer.left, xMax = rect.xMax + buffer.right,
            yMin = rect.yMin - buffer.bottom, yMax = rect.yMax + buffer.top
        };
    }

    public static bool RectContainRect(Rect rect1, Rect rect2)
    {
        if (rect2.xMax > rect1.xMax) return false;
        if (rect2.xMin < rect1.xMin) return false;
        if (rect2.yMax > rect1.yMax) return false;
        if (rect2.yMin < rect1.yMin) return false;
        return true;
    }

    /// <summary>
    /// Repeatedly pushes <paramref name="rect"/> off whatever it overlaps, along the cheapest axis, until it
    /// sits clear of every room with <paramref name="buffer"/> to spare and still inside
    /// <paramref name="limit"/>. <paramref name="direction"/> only breaks ties between equally cheap moves.
    /// </summary>
    public static SeparationResult MoveAwayFromRooms(this RoomGrid grid, Rect rect, Buffer2D buffer,
        Vector2 direction, Rect limit, int maxAttempts = defaultMaxAttempts)
    {
        var validPosition = false;
        var originalRect = rect;
        var attempts = 0;
        var verticalD = Mathf.Abs(direction.y) > Mathf.Abs(direction.x);

        /* Separating from one room can push the rect back into a room we already escaped, so the search can
         * cycle. Overlap is a pure function of the position, so any position we have already stood on is
         * known-invalid - refusing to return to one makes every attempt a genuinely new state. */
        var visited = new HashSet<Vector2> { rect.position };

        while (true)
        {
            var bufferedRect = Expand(rect, buffer);
            validPosition = grid.FindOverlaps(bufferedRect, limit, out var invalidBounds);

            //checked before the attempt cap so a position found on the final attempt is not thrown away
            if (validPosition) break;
            if (attempts >= maxAttempts) break;

            attempts++;
            var lastMoveX = false;

            foreach (var problemRect in invalidBounds)
            {
                /* invalidBounds is a snapshot from the top of this pass. An earlier move may already have
                 * cleared this rect, and separating from a rect we are only touching yields a zero-length
                 * vector that beats every real candidate on distance - so the overlapping room we still need
                 * to escape gets resolved by not moving at all. */
                if (bufferedRect.xMin >= problemRect.xMax || bufferedRect.xMax <= problemRect.xMin ||
                    bufferedRect.yMin >= problemRect.yMax || bufferedRect.yMax <= problemRect.yMin)
                {
                    continue;
                }

                var minXY = problemRect.min - bufferedRect.max;
                //can be compared with origin to find separation axis
                var size = problemRect.size + bufferedRect.size;
                var minkowskiDiff = new Bounds(minXY + size * 0.5f, size);
                var separationVector = Vector2.zero;
                float minDist = 1000;

                var d = Mathf.Abs(minkowskiDiff.min.x);
                if (d < minDist)
                {
                    var testSep = new Vector2(minkowskiDiff.min.x, 0);
                    if (!visited.Contains(rect.position + testSep) &&
                        RectContainRect(limit, Shift(bufferedRect, testSep)))
                    {
                        separationVector = testSep;
                        minDist = d;
                    }
                }

                d = Mathf.Abs(minkowskiDiff.max.x);
                if (d < minDist || (Mathf.Approximately(d, minDist) && direction.x > 0))
                {
                    var testSep = new Vector2(minkowskiDiff.max.x, 0);
                    if (!visited.Contains(rect.position + testSep) &&
                        RectContainRect(limit, Shift(bufferedRect, testSep)))
                    {
                        separationVector = testSep;
                        minDist = d;
                    }
                }

                d = Mathf.Abs(minkowskiDiff.min.y);
                if (d < minDist || (Mathf.Approximately(d, minDist) &&
                                    ((direction.y < 0 && verticalD) || (direction.y <= 0 && lastMoveX))))
                {
                    var testSep = new Vector2(0, minkowskiDiff.min.y);
                    if (!visited.Contains(rect.position + testSep) &&
                        RectContainRect(limit, Shift(bufferedRect, testSep)))
                    {
                        separationVector = testSep;
                        minDist = d;
                    }
                }

                d = Mathf.Abs(minkowskiDiff.max.y);
                if (d < minDist || (Mathf.Approximately(d, minDist) &&
                                    ((direction.y > 0 && verticalD) || (direction.y >= 0 && lastMoveX))))
                {
                    var testSep = new Vector2(0, minkowskiDiff.max.y);
                    if (!visited.Contains(rect.position + testSep) &&
                        RectContainRect(limit, Shift(bufferedRect, testSep)))
                    {
                        separationVector = testSep;
                        minDist = d;
                    }
                }

                lastMoveX = separationVector.x != 0;

                //every candidate was vetoed - leave the rect where it is rather than recording a non-move
                if (separationVector == Vector2.zero) continue;

                rect.position += separationVector;
                visited.Add(rect.position);
                bufferedRect = Expand(rect, buffer);
            }
        }

        return validPosition
            ? new SeparationResult(true, rect, attempts)
            : new SeparationResult(false, originalRect, attempts);
    }

    private static Rect Shift(Rect rect, Vector2 offset)
    {
        rect.center += offset;
        return rect;
    }
}
