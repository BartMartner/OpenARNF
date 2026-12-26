using System;
using System.Linq;
using UnityEngine;

[CreateAssetMenu(fileName = "ModuleTransmogrifier", menuName = "Player Activated Items/Module Transmogrifier", order = 1)]
public class ModuleTransmogrifier : PlayerActivatedItem
{
    public override void ButtonDown()
    {
        base.ButtonDown();

        if (Usable())
        {
            _player.energy -= energyCost;

            var currentRoom = (LayoutManager.instance ? LayoutManager.instance.RoomFor(_player) : null) ?? FindObjectOfType<Room>();

            if (currentRoom != null)
            {
                var items = currentRoom.GetComponentsInChildren<MinorItemPickUp>();
                MainCamera.For(_player).Shake(0.1f);

                foreach (var item in items)
                {
                    var types = Enum.GetValues(typeof(MinorItemType)).Cast<MinorItemType>().ToList();
                    types.Remove(MinorItemType.None);
                    types.Remove(item.data.type);

                    var type = types[UnityEngine.Random.Range(0, types.Count)];

                    if (FXManager.instance)
                    {
                        FXManager.instance.SpawnFX(FXType.AnimeSplode, item.transform.position);
                    }

                    item.data.type = type;
                    var explodeChance = Mathf.Clamp(item.data.rerolls * 0.2f, 0, 0.8f);

                    if (UnityEngine.Random.value < explodeChance)
                    {
                        if (FXManager.instance)
                        {
                            FXManager.instance.SpawnFX(FXType.ExplosionMedium, item.transform.position);
                        }

                        if (SaveGameManager.activeGame != null)
                        {
                            if (item.data.globalID != -99)
                            {
                                SaveGameManager.activeGame.minorItemIdsCollected.Add(item.data.globalID);
                            }
                            Automap.RefreshAllItems();
                        }

                        Destroy(item.gameObject);
                    }
                    else
                    {
                        if (FXManager.instance)
                        {
                            FXManager.instance.SpawnFX(FXType.AnimeSplode, item.transform.position);
                        }

                        var prefab = ResourcePrefabManager.instance.LoadGameObject("PickUps/" + item.data.type).GetComponent<MinorItemPickUp>();
                        var newItem = Instantiate(prefab, item.transform.position, Quaternion.identity, item.transform.parent) as MinorItemPickUp;
                        newItem.data = item.data;
                        newItem.data.rerolls++;
                        Destroy(item.gameObject);
                    }

                    SaveGameManager.instance.Save();
                }
            }
        }
    }
}
