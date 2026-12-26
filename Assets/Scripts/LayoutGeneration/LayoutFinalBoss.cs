using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

/// <summary>
/// Places the final boss room - the MegaBeast or the Beast Remnants - and paths to it from the starting
/// environment.
/// </summary>
public static class LayoutFinalBoss
{
    public static IEnumerable<bool> AddMegaBeast(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer, Rect megaBeastZone)
    {
        var startingEnvironment = layout.environmentOrder[0];
        var finalCapabilities = layout.traversalCapabilities[^1];
        var megaBeastRooms = roomInfos[startingEnvironment].megaBeastRoomInfos;
        var megaBeastRoomInfo = random.Pick(megaBeastRooms);
        var megaBeastPos = new Int2D((int)random.Range(megaBeastZone.xMin, megaBeastZone.xMax),
            (int)random.Range(megaBeastZone.yMin, megaBeastZone.yMax));

        RoomAbstract megaBeastRoom = null;
        var rect = megaBeastRoomInfo.GetRectAtGridPosition(megaBeastPos);

        if (layout.MovePositionAwayFromRooms(ref rect, new Buffer2D(0, 2, 1, 1), Vector2.up,
                layout.environmentLimits[startingEnvironment]))
        {
            megaBeastPos = Int2D.GetRoomPosFromRect(rect);
            if (layout.ValidRoomPlacement(megaBeastPos, megaBeastRoomInfo.size))
            {
                megaBeastRoom = layout.Add(new RoomAbstract(megaBeastRoomInfo, megaBeastPos), random.ZeroToMaxInt());
                megaBeastRoom.expectedCapabilitiesIndex = layout.traversalCapabilities.Count - 1;
            }
        }

        if (megaBeastRoom == null)
        {
            Debug.LogError(
                "Layout could not be completed because mega beast room could not be placed. Making another attempt.");
            yield return false;
            yield break;
        }

        RoomAbstract megaBeastPathStart = null;
        var center = layout.environmentLimits[startingEnvironment].center.x;
        var mBRoomCenter = megaBeastRoom.nonDiscreteCenter;
        var left = megaBeastRoom.gridCenter.x < center;
        var pastCenter = false;
        float distance = layout.width * layout.height;
        //find the branch room furthest to the right or left
        foreach (var room in layout.roomAbstracts)
        {
            if (room.assignedRoomInfo.environmentType != startingEnvironment ||
                !room.assignedRoomInfo.HasAllPossibleExitsForSize()) continue;
            var rCenter = room.nonDiscreteCenter;
            var rDistance = Vector2.Distance(rCenter, mBRoomCenter);
            var pCent = left ? room.nonDiscreteCenter.x < center : room.nonDiscreteCenter.x > center;
            if (pastCenter && !pCent) continue;
            if (!(rDistance < distance)) continue;
            distance = rDistance;
            megaBeastPathStart = room;
            if (pCent)
            {
                pastCenter = true;
            }
        }

        if (megaBeastPathStart == null)
        {
            Debug.LogError(
                "Layout could not be completed because megaBeastPathStart could not be found. Making another attempt.");
            yield return false;
            yield break;
        }

        yield return true;

        var pathFinder = new PathFinder();
        var e = megaBeastRoom.GetClosestGlobalPositionWithExit(megaBeastPathStart.gridCenter);
        var s = megaBeastPathStart.GetClosestGlobalPositionWithExit(e, 2);

        var path = pathFinder.GetPath(layout, s, e,
            (r, p) => r.PathValidate(p, layout.grid, megaBeastPathStart, megaBeastRoom));
        observer.OnPathComputed(path);

        if (path == null || path.Count == 0)
        {
            Debug.LogError("Pathfinder could not find path to Megabeast Room");
        }

        yield return true;

        var megaBeastPathSuccess = path is { Count: > 0 };
        if (megaBeastPathSuccess)
        {
            foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, startingEnvironment, finalCapabilities, true))
            {
                if (step != PathStep.Continue)
                {
                    Debug.LogError("Couldn't path from " + megaBeastPathStart.gridPosition + " to MegaBeast at " + e +
                                   LayoutPathFilling.Explain(step));
                    megaBeastPathSuccess = false;
                    break;
                }

                yield return true;
            }
        }

        if (!megaBeastPathSuccess)
        {
            Debug.LogError(
                "Layout could not be completed because surface couldn't link to MegaBeast Room. Making another attempt.");
            yield return false;
        }

        //Make Megabeast Door Hard to Enter
        var megaExit = megaBeastRoom.exits.FirstOrDefault();
        var megaConnect = layout.GetConnectedExit(megaExit);
        var connectRoom = layout.GetRoomAtPositon(megaConnect.globalGridPosition);
        var megaConInfo = connectRoom.assignedRoomInfo.possibleExits.Find(exit =>
            exit.direction == megaConnect.direction && exit.localGridPosition == megaConnect.localGridPosition);
        
        if (megaConInfo == null) yield break;
        
        var dTypes = megaConInfo.toExit.supportedDamageTypes;
        var lastCap = layout.traversalCapabilities.LastOrDefault(c =>
        {
            if (c.lastGainedAffordance == null) return false;
            var d = c.lastGainedAffordance.requiredDamageType;
            return d != 0 && d != DamageType.Generic && dTypes.HasFlag(d);
        });

        if (lastCap == null) yield break;
            
        var dType = lastCap.lastGainedAffordance.requiredDamageType;
        megaConnect.toExit.requiredDamageType = dType;
    }

    public static IEnumerable<bool> AddBeastRemnants(RoomLayout layout, MicrosoftRandom random,
        Dictionary<EnvironmentType, RoomLists> roomInfos, ILayoutObserver observer)
    {
        const EnvironmentType env = EnvironmentType.BuriedCity;
        var roomInfo = roomInfos[env].otherSpecialRoomsInfos.First(r => r.boss == BossName.BeastRemnants);
        var zone = layout.pattern.finalBossZone;
        var position = new Int2D((int)random.Range(zone.xMin, zone.xMax), (int)random.Range(zone.yMin, zone.yMax));
        var finalCapabilities = layout.traversalCapabilities[^1];

        RoomAbstract beastRoom = null;
        var rect = roomInfo.GetRectAtGridPosition(position);

        if (layout.MovePositionAwayFromRooms(ref rect, new Buffer2D(0, 2, 1, 1), Vector2.up,
                layout.environmentLimits[env]))
        {
            position = Int2D.GetRoomPosFromRect(rect);
            if (layout.ValidRoomPlacement(position, roomInfo.size))
            {
                beastRoom = layout.Add(new RoomAbstract(roomInfo, position), random.ZeroToMaxInt());
                beastRoom.expectedCapabilitiesIndex = layout.traversalCapabilities.Count - 1;
            }
        }

        if (beastRoom == null)
        {
            Debug.LogError(
                "Layout could not be completed because mega beast room could not be placed. Making another attempt.");
            yield return false;
            yield break;
        }

        RoomAbstract beastPathStart = null;
        var roomCenter = beastRoom.nonDiscreteCenter;
        float bestDistance = layout.width * layout.height;

        //find the branch room closest to position
        foreach (var room in layout.roomAbstracts)
        {
            if (room.assignedRoomInfo.environmentType != env ||
                !room.assignedRoomInfo.HasAllPossibleExitsForSize()) continue;
            var rCenter = room.nonDiscreteCenter;
            var distance = Vector2.Distance(rCenter, roomCenter);
            if (!(distance < bestDistance)) continue;
            bestDistance = distance;
            beastPathStart = room;
        }

        if (beastPathStart == null)
        {
            Debug.LogError(
                "Layout could not be completed because beastPathStart could not be placed. Making another attempt.");
            yield return false;
            yield break;
        }

        yield return true;

        var pathFinder = new PathFinder();
        var e = beastRoom.GetClosestGlobalPositionWithExit(beastPathStart.gridCenter);
        var s = beastPathStart.GetClosestGlobalPositionWithExit(e, 2);

        var path = pathFinder.GetPath(layout, s, e,
            (r, p) => r.PathValidate(p, layout.grid, beastPathStart, beastRoom));
        observer.OnPathComputed(path);

        if (path == null || path.Count == 0)
        {
            Debug.LogError("Pathfinder could not find path to Megabeast Room");
        }

        yield return true;

        var pathSuccess = path is { Count: > 0 };
        if (pathSuccess)
        {
            foreach (var step in LayoutPathFilling.AddRoomsToPath(layout, random, roomInfos, observer, path, layout.environmentOrder[0], finalCapabilities, true))
            {
                if (step != PathStep.Continue)
                {
                    Debug.LogError("Couldn't path from " + beastPathStart.gridPosition + " to MegaBeast at " + e +
                                   LayoutPathFilling.Explain(step));
                    pathSuccess = false;
                    break;
                }

                yield return true;
            }
        }

        if (pathSuccess) yield break;
        
        Debug.LogError("Layout could not be completed because " + env +
                       " couldn't link to Final Boss Room. Making another attempt.");
        yield return false;
    }
}
