using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Automap bookkeeping: tracks which layout space the player occupies and marks spaces and rooms
/// discovered as they move. Driven explicitly from <see cref="Player.UpdateAlive"/> rather than its
/// own Update, so it stays behind the same gates (paused, fatigued, dialogue, morphing) it always was.
/// </summary>
public class PlayerMapTracker : MonoBehaviour
{
    private Vector2 _gridPosition;
    public Vector2 gridPosition => _gridPosition;

    private Vector2 _lastGridPosition;

    private float _mapCompletion;
    public float mapCompletion => _mapCompletion;

    private bool _allRevealed;
    public bool allRevealed { get => _allRevealed; set => _allRevealed = value; }

    public Action onGridPositionChanged;

    public void Tick()
    {
        var activeSlot = SaveGameManager.activeSlot;

        _gridPosition = Constants.WorldToLayoutPosition(transform.position);

        if (_gridPosition != _lastGridPosition)
        {
            _lastGridPosition = _gridPosition;

            if (LayoutManager.instance && SaveGameManager.activeGame != null)
            {
                var minY = (int)Mathf.Clamp((_gridPosition.y - 1), 0, LayoutManager.instance.layout.height);
                var maxY = (int)Mathf.Clamp((_gridPosition.y + 1), 0, LayoutManager.instance.layout.height);
                var minX = (int)Mathf.Clamp((_gridPosition.x - 1), 0, LayoutManager.instance.layout.width);
                var maxX = (int)Mathf.Clamp((_gridPosition.x + 1), 0, LayoutManager.instance.layout.width);

                var currentRoom = SaveGameManager.activeGame.layout.GetRoomAtPositon(_gridPosition);

                var automapSegmentStates = SaveGameManager.activeGame.automapSegmentStates;

                if (currentRoom != null)
                {
                    for (var y = minY; y <= maxY; y++)
                    {
                        for (var x = minX; x <= maxX; x++)
                        {
                            var position = new Vector2(x, y);
                            var pos = position.ToString();

                            var room = SaveGameManager.activeGame.layout.GetRoomAtPositon(position);
                            var addRoom = room == currentRoom;

                            if (!addRoom && room != null && (Mathf.Approximately(x, _gridPosition.x) || Mathf.Approximately(y, _gridPosition.y)))
                            {
                                addRoom = currentRoom.HasExistingExitToGridPosition(position.Int2D());
                            }

                            if (addRoom)
                            {
                                if (room != null)
                                {
                                    SaveGameManager.activeGame.roomsDiscovered.Add(room.roomID);
                                }

                                if (position == _gridPosition)
                                {
                                    if (!automapSegmentStates.ContainsKey(pos) || automapSegmentStates[pos] != AutomapSegmentState.Visited)
                                    {
                                        automapSegmentStates[pos] = AutomapSegmentState.Visited;

                                        if (activeSlot.mapSpacesUncovered < long.MaxValue)
                                        {
                                            activeSlot.mapSpacesUncovered++;
                                        }
                                    }
                                }
                                else if (!automapSegmentStates.ContainsKey(pos)) // Hidden spaces won't be shown by this
                                {
                                    automapSegmentStates[pos] = AutomapSegmentState.Discovered;
                                }
                            }
                        }
                    }
                }
            }

            MapChanged();
        }
    }

    public void RevealBosses()
    {
        if (SaveGameManager.activeGame == null) return;

        var activeGame = SaveGameManager.activeGame;
        var layout = activeGame.layout;
        var automapSegmentStates = SaveGameManager.activeGame.automapSegmentStates;
        foreach (var roomAbstract in layout.roomAbstracts)
        {
            if (roomAbstract.assignedRoomInfo.roomType == RoomType.BossRoom || roomAbstract.assignedRoomInfo.roomType == RoomType.MegaBeast)
            {
                if(roomAbstract.assignedRoomInfo.environmentType == EnvironmentType.Glitch || (roomAbstract.assignedRoomInfo.boss == BossName.MegaBeastCore && !SaveGameManager.beastGutsUnlocked))
                {
                    continue;
                }

                activeGame.roomsDiscovered.Add(roomAbstract.roomID);

                MarkRoomDiscovered(roomAbstract, automapSegmentStates);
            }
        }

        MapChanged();
    }

    public void RevealArtifacts()
    {
        if (SaveGameManager.activeGame == null) return;
        var layout = SaveGameManager.activeGame.layout;
        var automapSegmentStates = SaveGameManager.activeGame.automapSegmentStates;
        foreach (var roomAbstract in layout.roomAbstracts)
        {
            if (roomAbstract.majorItem != MajorItem.None && roomAbstract.assignedRoomInfo.environmentType != EnvironmentType.Glitch)
            {
                SaveGameManager.activeGame.roomsDiscovered.Add(roomAbstract.roomID);

                MarkRoomDiscovered(roomAbstract, automapSegmentStates);
            }
        }

        MapChanged();
    }

    public void RevealEnvironments(ICollection<EnvironmentType> envTypes)
    {
        if (SaveGameManager.activeGame == null) return;
        var layout = SaveGameManager.activeGame.layout;
        var automapSegmentStates = SaveGameManager.activeGame.automapSegmentStates;
        foreach (var roomAbstract in layout.roomAbstracts)
        {
            if (envTypes.Contains(roomAbstract.assignedRoomInfo.environmentType))
            {
                SaveGameManager.activeGame.roomsDiscovered.Add(roomAbstract.roomID);

                MarkRoomDiscovered(roomAbstract, automapSegmentStates);
            }
        }

        MapChanged();
    }

    private static void MarkRoomDiscovered(RoomAbstract roomAbstract, Dictionary<string, AutomapSegmentState> automapSegmentStates)
    {
        for (var x = 0; x < roomAbstract.width; x++)
        {
            for (var y = 0; y < roomAbstract.height; y++)
            {
                var position = new Vector2(roomAbstract.gridPosition.x + x, roomAbstract.gridPosition.y - y);
                var name = position.ToString();
                if (!automapSegmentStates.ContainsKey(name)) // Hidden spaces won't be shown by this
                {
                    automapSegmentStates[name] = AutomapSegmentState.Discovered;
                }
            }
        }
    }

    /// <summary>
    /// Completion is refreshed before anyone hears about the change, so listeners that read
    /// <see cref="mapCompletion"/> never see the old value.
    /// </summary>
    private void MapChanged()
    {
        RefreshMapCompletion();
        onGridPositionChanged?.Invoke();
    }

    private void RefreshMapCompletion()
    {
        var segmentCount = Automap.builtSegmentCount;
        if (segmentCount == 0 || SaveGameManager.activeGame == null) return;
        var count = (float)SaveGameManager.activeGame.automapSegmentStates.Values.Count(a => a != AutomapSegmentState.Hidden);
        _mapCompletion =  count / segmentCount;
    }
}
