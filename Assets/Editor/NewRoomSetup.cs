using UnityEditor;
using UnityEngine;

/// <summary>What a newly made room needs to match its environment and the current build.</summary>
public static class NewRoomSetup
{
    /// <summary>Stamps the game version and gives every door, and any extension under it, its environment's sprite.</summary>
    public static void Apply(Room room)
    {
        room.roomInfo.versionCreated = Application.version;
        EditorUtility.SetDirty(room);

        foreach (var door in room.GetComponentsInChildren<Door>(true))
        {
            door.SetupDoor();
            Record(door);
            if (door.animator) { Record(door.animator); }

            foreach (var renderer in door.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderer.sprite && renderer.sprite.name.EndsWith("DoorExtender"))
                {
                    var extender = Resources.Load<Sprite>("Sprites/Doors/" + door.external.sprite.name + "Extender");
                    if (extender) { renderer.sprite = extender; }
                }

                Record(renderer);
            }
        }
    }

    private static void Record(Object target)
    {
        EditorUtility.SetDirty(target);
        if (PrefabUtility.IsPartOfPrefabInstance(target)) { PrefabUtility.RecordPrefabInstancePropertyModifications(target); }
    }
}
