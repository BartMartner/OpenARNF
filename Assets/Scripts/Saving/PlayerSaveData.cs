using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What each true co-op player saves for themselves. See <see cref="SaveGameData.PlayerData"/>.</summary>
[Serializable]
public class PlayerSaveData
{
    [JsonProperty(PropertyName = "nrg")] public float energy = Constants.startingEnergy;
    [JsonProperty(PropertyName = "eCol")] public int energyUps;
    [JsonProperty(PropertyName = "dCol")] public int damageUps;
    [JsonProperty(PropertyName = "aCol")] public int attackUps;
    [JsonProperty(PropertyName = "sCol")] public int speedUps;
    [JsonProperty(PropertyName = "ssCol")] public int shotSpeedUps;
    [JsonProperty(PropertyName = "bots")] public int nanobots;
    [JsonProperty(PropertyName = "gray")] public int grayScrap;
    [JsonProperty(PropertyName = "red")] public int redScrap;
    [JsonProperty(PropertyName = "green")] public int greenScrap;
    [JsonProperty(PropertyName = "blue")] public int blueScrap;
    [JsonProperty(PropertyName = "curItem")] public MajorItem activatedItem;
    [JsonProperty(PropertyName = "itPos")] public List<MajorItem> itemsPossessed = new();
    [JsonProperty(PropertyName = "itApl")] public HashSet<MajorItem> itemsApplied = new();
    [JsonProperty(PropertyName = "lstRm")] public Int2D lastRoom;
    [JsonProperty(PropertyName = "strt")] public Vector3 playerStart;
}
