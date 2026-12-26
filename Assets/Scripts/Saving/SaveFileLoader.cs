using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>What loading a save last written by another version has to clean up.</summary>
public class SaveVersionCleanups
{
    public bool version25;
    public bool version31;

    /// <summary>Runs this old cannot be continued. Only the run goes; the slot's stats and unlocks stay.</summary>
    public bool clearActiveGames;

    public static SaveVersionCleanups For(string lastVersion)
    {
        var cleanups = new SaveVersionCleanups();
        if (lastVersion != SaveGameManager.version.ToString())
        {
            Debug.Log("Save File Version Mismatch");
            var last = new Version(lastVersion);

            if (last.MinorRevision < 31) { cleanups.version31 = true; }
            if (last.MinorRevision < 25) { cleanups.version25 = true; }
            if (last.MinorRevision < 22) { cleanups.clearActiveGames = true; }
        }
        return cleanups;
    }
}

/// <summary>Turns the text of the save files into save data. Touches no file, scene or live instance.</summary>
public static class SaveFileLoader
{
    public const int slotCount = 3;

    public static SaveFileData ReadSaveFile(string json)
    {
        return JsonConvert.DeserializeObject<SaveFileData>(json, JsonSettings.read);
    }

    public static SaveSlotData ReadSlot(string slotJson)
    {
        return JsonConvert.DeserializeObject<SaveSlotData>(slotJson, JsonSettings.read);
    }

    /// <summary>Attaches the slot's layout, without which it has no active game, and applies the cleanups.</summary>
    public static void FinishSlot(SaveSlotData slot, string layoutJson, SaveVersionCleanups cleanups)
    {
        if (!string.IsNullOrEmpty(layoutJson) && slot.activeGameData != null && !cleanups.clearActiveGames)
        {
            slot.activeGameData.layout = JsonConvert.DeserializeObject<RoomLayout>(layoutJson, JsonSettings.read);
        }
        else
        {
            slot.activeGameData = null;
        }

        if (cleanups.version25)
        {
            slot.secretSeeds.Remove("JAMESBONDGOLDENEYE111111");
            if (slot.lowestCompletionRate == 0 && slot.victories == 0 && slot.highestCompletionRate == 0)
            {
                slot.lowestCompletionRate = -1;
            }
        }

        if (cleanups.version31)
        {
            slot.secretSeeds.Remove("MAPSONMAPSONMAPSONMAPSYO");
            slot.secretSeeds.Remove("MISSINGBOYISAACFOUNDDEAD");
            slot.pastSeeds.Clear();
        }

        //Will need code later to add new Deathmatch Maps
        if (slot.deathmatchSettings.mapRotation == null || slot.deathmatchSettings.mapRotation.Count == 0)
        {
            slot.deathmatchSettings.mapRotation = new List<string>(DeathmatchManager.allMaps);
        }

        slot.needAchievementUpdate = true;
    }

    /// <summary>
    /// Loads every slot that has a file. A slot that fails is logged and the rest still load.
    /// Returns the slots that had a run wiped for being too old, which must be written back or the run returns.
    /// </summary>
    public static List<int> LoadSlots(SaveFileData saveFile, Func<int, string> readSlot, Func<int, string> readLayout)
    {
        var cleanups = SaveVersionCleanups.For(saveFile.lastVersion);
        var wiped = new List<int>();

        for (var i = 0; i < slotCount; i++)
        {
            var slotJson = readSlot(i);
            if (!string.IsNullOrEmpty(slotJson))
            {
                try
                {
                    var slot = ReadSlot(slotJson);
                    saveFile.saveSlots[i] = slot;
                    if (cleanups.clearActiveGames && slot.activeGameData != null) { wiped.Add(i); }
                    FinishSlot(slot, readLayout(i), cleanups);
                }
                catch (Exception exc)
                {
                    Debug.LogError(exc);
                }
            }
        }

        return wiped;
    }
}
