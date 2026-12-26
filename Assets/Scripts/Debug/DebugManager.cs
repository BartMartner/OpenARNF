using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Random = UnityEngine.Random;
using UnityEngine.Networking;

[DisallowMultipleComponent]
public class DebugManager : MonoBehaviour
{
    public bool _active;

#if DEBUG || ALPHA
    private Player _itemsOwner;
    private PlayerItems _items;

    private static void CaptureScreenshot()
    {
        var path = Application.isEditor ? Application.dataPath + "/../Screenshots/" : Application.dataPath + "/Screenshots/";
        if (!Directory.Exists(path)) { Directory.CreateDirectory(path); }

        var name = "Screenshot" + Directory.GetFiles(path).Length + ".png";
        ScreenCapture.CaptureScreenshot(path + name);
        Debug.Log("Screenshot Taken! " + path + name);
    }

    // Update is called once per frame
    void Update ()
    {
        var keyboard = GameInput.keyboard;

        if (GameInput.GetKeyDown(KeyCode.F12)) { CaptureScreenshot(); }

        if (keyboard != null && keyboard.GetKey(KeyCode.LeftShift))
        {
            if(keyboard.GetKeyDown(KeyCode.D))
            {
                _active = !_active;
                UISounds.instance.Confirm();
            }

            if (_active)
            {
                var player = PlayerManager.instance.player1;
                if (player != _itemsOwner) { _itemsOwner = player; _items = player ? player.GetComponent<PlayerItems>() : null; }
                var items = _items;
                RoomAbstract room = null;
                RoomLayout layout = null;
                if (LayoutManager.instance)
                {
                    layout = LayoutManager.instance.layout;
                }

                if (keyboard.GetKeyDown(KeyCode.O))
                {
                    EnemyManager.instance.DestroyAllEnemies();
                }

                if (keyboard.GetKeyDown(KeyCode.K))
                {
                    player.Hurt(10000);
                }

                if (keyboard.GetKey(KeyCode.Q))
                {
                    var item = 0;
                    if (keyboard.GetKeyDown(KeyCode.Alpha1)) { item = 1; }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha2)) { item = 2; }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha3)) { item = 3; }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha4)) { item = 4; }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha5)) { item = 5; }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha6)) { item = 6; }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha7)) { item = 7; }

                    if (item > 0)
                    {
                        if (layout != null)
                        {
                            var minorItems = Mathf.Lerp(0, layout.minorItemsAdded.Count, item / 7f);
                            for (var i = 0; i < minorItems; i++)
                            {
                                var minorItem = layout.minorItemsAdded[i];
                                SaveGameManager.activeGame.minorItemIdsCollected.Add(i);
                                items.CollectMinorItem(minorItem);
                            }

                            for (var i = 0; i < item; i++)
                            {
                                if (i < layout.itemOrder.Count)
                                    items.CollectMajorItem(layout.itemOrder[i]);
                            }

                            var bonusItems = Mathf.Lerp(0, layout.bonusItemsAdded.Count, item / 7f);
                            for (var i = 0; i < bonusItems; i++)
                            {
                                items.CollectMajorItem(layout.bonusItemsAdded[i]);
                            }
                        }
                        else
                        {
                            var minorItems = (int)Mathf.Lerp(0, RoomLayout.standardMinorItemCount, item / 7f);
                            var bonusItems = (int)Mathf.Lerp(0, 4, item / 7f);

                            var evenSplit = Constants.EvenSplit(minorItems, 9);
                            //standardMinorItemCount = 35
                            var wallet = player.GetComponent<PlayerWallet>();
                            var stats = player.GetComponent<PlayerStats>();
                            wallet.redScrap = evenSplit[0];
                            wallet.blueScrap = evenSplit[1];
                            wallet.greenScrap = evenSplit[2];
                            stats.healthUps = evenSplit[3];
                            stats.speedUps = evenSplit[4];
                            stats.energyUps = evenSplit[5];
                            stats.damageUps = evenSplit[6];
                            stats.attackUps = evenSplit[7];
                            stats.shotSpeedUps = evenSplit[8];

                            if (item > 0) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.Slide : MajorItem.Arachnomorph);
                            if (item > 1) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.DoubleJump : MajorItem.PowerJump);
                            if (item > 2) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.ElectroCharge : MajorItem.LightningGun);
                            if (item > 3) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.Flamethrower : MajorItem.FireBolt);
                            if (item > 4) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.JetPack : MajorItem.ViridianShell);
                            if (item > 5) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.RocketLauncher : MajorItem.ExplosiveBolt);
                            if (item > 6) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.Dash : MajorItem.PhaseShot);

                            if (bonusItems > 0) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.CelestialCharge : MajorItem.ETHChip);
                            if (bonusItems > 1) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.RegenerationHelm : MajorItem.HunterKiller);
                            if (bonusItems > 2) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.TripleShot : MajorItem.MegaDamage);
                            if (bonusItems > 3) items.CollectMajorItem(Random.value > 0.5f ? MajorItem.AuraBolt : MajorItem.BigBolt);
                        }
                        return;
                    }
                }

                if(keyboard.GetKey(KeyCode.C))
                {
                    if (keyboard.GetKeyDown(KeyCode.Backspace))
                    {
                        items.CollectMajorItem(MajorItem.TheRedKey);
                        items.CollectMajorItem(MajorItem.TheGreenKey);
                        items.CollectMajorItem(MajorItem.TheBlueKey);
                        items.CollectMajorItem(MajorItem.TheBlackKey);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha1))
                    {
                        items.CollectMajorItem(MajorItem.BuzzsawShell);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                    {
                        items.CollectMajorItem(MajorItem.Phaserang);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                    {
                        items.CollectMajorItem(MajorItem.PowerShield);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha4))
                    {
                        items.CollectMajorItem(MajorItem.HiveHelm);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha5))
                    {
                        items.CollectMajorItem(MajorItem.RepairKit);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha6))
                    {
                        items.CollectMajorItem(MajorItem.NecroluminantSpray);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha7))
                    {
                        items.CollectMajorItem(MajorItem.PrismaticOrb);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha8))
                    {
                        items.CollectMajorItem(MajorItem.LilTyr);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha9))
                    {
                        items.CollectMajorItem(MajorItem.LilOrphy);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Alpha0))
                    {
                        items.CollectMajorItem(MajorItem.HoverBoots);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Minus))
                    {
                        items.CollectMajorItem(MajorItem.ArtificeHelm);
                    }
                    else if (keyboard.GetKeyDown(KeyCode.Plus))
                    {
                        items.CollectMajorItem(MajorItem.Arachnomorph);
                    }
                    return;
                }

                if(keyboard.GetKeyDown(KeyCode.A))
                {
                    if (layout != null)
                    {
                        if (SaveGameManager.activeGame.collectRate != 1)
                        {
                            for (var i = 0; i < layout.minorItemsAdded.Count; i++)
                            {
                                var item = layout.minorItemsAdded[i];
                                SaveGameManager.activeGame.minorItemIdsCollected.Add(i);
                                items.CollectMinorItem(item);
                            }

                            foreach (var item in layout.itemOrder)
                            {
                                items.CollectMajorItem(item);
                            }

                            foreach (var item in layout.bonusItemsAdded)
                            {
                                items.CollectMajorItem(item);
                            }
                        }
                        else
                        {
                            Debug.Log("Collection Rate is already 100%");
                        }
                    }
                    else
                    {
                        //standardMinorItemCount = 35
                        var wallet = player.GetComponent<PlayerWallet>();
                        var stats = player.GetComponent<PlayerStats>();
                        wallet.redScrap = 4;
                        wallet.blueScrap = 4;
                        wallet.greenScrap = 4;
                        stats.healthUps = 3;
                        stats.speedUps = 3;
                        stats.energyUps = 3;
                        stats.damageUps = 4;
                        stats.attackUps = 3;
                        stats.shotSpeedUps = 3;

                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.Slide : MajorItem.Arachnomorph);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.DoubleJump : MajorItem.PowerJump);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.ElectroCharge : MajorItem.LightningGun);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.Flamethrower : MajorItem.FireBolt);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.JetPack : MajorItem.ViridianShell);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.RocketLauncher : MajorItem.ExplosiveBolt);

                        var roll = Random.Range(0, 3);
                        switch(roll)
                        {
                            case 0:
                                items.CollectMajorItem(MajorItem.Dash);
                                break;
                            case 1:
                                items.CollectMajorItem(MajorItem.PhaseShot);
                                break;
                            case 2:
                                items.CollectMajorItem(MajorItem.PhaseShell);
                                break;
                        }
                        

                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.CelestialCharge : MajorItem.ETHChip);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.RegenerationHelm : MajorItem.HunterKiller);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.TripleShot : MajorItem.MegaDamage);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.AuraBolt : MajorItem.BigBolt);
                        items.CollectMajorItem(Random.value > 0.5f ? MajorItem.BuzzOrb : MajorItem.ShieldOrb);
                    }
                }

                if(keyboard.GetKeyDown(KeyCode.S))
                {
                    var wallet = player.GetComponent<PlayerWallet>();
                    wallet.redScrap = 99;
                    wallet.blueScrap = 99;
                    wallet.greenScrap = 99;
                    wallet.grayScrap = 99;
                }

                if (keyboard.GetKeyDown(KeyCode.H))
                {
                    if (keyboard.GetKey(KeyCode.LeftControl))
                    {
                        player.Hurt(1f);
                    }
                    else
                    {
                        player.health = player.maxHealth;
                    }
                }

                if (keyboard.GetKeyDown(KeyCode.E))
                {
                    player.energy = player.maxEnergy;
                }

                if(keyboard.GetKeyDown(KeyCode.M))
                {
                    player.GetComponent<PlayerMapTracker>().RevealEnvironments(new List<EnvironmentType>
                    {
                        EnvironmentType.BeastGuts,
                        EnvironmentType.BuriedCity,
                        EnvironmentType.Cave,
                        EnvironmentType.Factory,
                        EnvironmentType.Surface,
                        EnvironmentType.Glitch,
                        EnvironmentType.ForestSlums,
                        EnvironmentType.CoolantSewers,
                        EnvironmentType.CrystalMines,
                    });
                }

                if (layout != null)
                {
                    if(keyboard.GetKey(KeyCode.V))
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha1))
                        {
                            room = layout.GetSaveRoom(layout.environmentOrder[1]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                        {
                            room = layout.GetSaveRoom(layout.environmentOrder[2]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetSaveRoom(layout.environmentOrder[3]);
                        }
                    }
                    else if (keyboard.GetKey(KeyCode.T))
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha1))
                        {
                            room = layout.GetTeleporterRoom(layout.environmentOrder[1]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                        {
                            room = layout.GetTeleporterRoom(layout.environmentOrder[2]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetTeleporterRoom(layout.environmentOrder[3]);
                        }
                    }
                    else if (keyboard.GetKey(KeyCode.I))
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha1))
                        {
                            room = layout.GetItemRoom(0);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                        {
                            room = layout.GetItemRoom(1);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetItemRoom(2);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha4))
                        {
                            room = layout.GetItemRoom(3);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha5))
                        {
                            room = layout.GetItemRoom(4);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha6))
                        {
                            room = layout.GetItemRoom(5);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha7))
                        {
                            room = layout.GetItemRoom(6);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha8))
                        {
                            room = layout.GetItemRoom(7);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha9))
                        {
                            room = layout.GetItemRoom(8);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha0))
                        {
                            room = layout.GetItemRoom(9);
                        }
                    }
                    else if (keyboard.GetKey(KeyCode.B))
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha1))
                        {
                            room = layout.GetBossRoom(0);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                        {
                            room = layout.GetBossRoom(1);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetBossRoom(2);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha4))
                        {
                            room = layout.GetBossRoom(3);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha5))
                        {
                            room = layout.roomAbstracts.Find((r) => r.assignedRoomInfo.roomType == RoomType.MegaBeast);
                            if(room == null)
                            {
                                room = layout.roomAbstracts.Find((r) => r.assignedRoomInfo.boss == BossName.BeastRemnants);
                            }
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha6))
                        {
                            room = layout.roomAbstracts.Find((r) => r.assignedRoomInfo.boss == BossName.MegaBeastCore);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha7))
                        {
                            room = layout.roomAbstracts.Find((r) => r.assignedRoomInfo.boss == BossName.GlitchBoss);
                        }
                    }
                    else if (keyboard.GetKey(KeyCode.W))
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha1))
                        {
                            room = layout.GetShopRoom(ShopType.Artificer);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                        {
                            room = layout.GetShopRoom(ShopType.GunSmith);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetShopRoom(ShopType.OrbSmith);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha4))
                        {
                            room = layout.GetShopRoom(ShopType.TheTraitor);
                        }
                    }
                    else if (keyboard.GetKey(KeyCode.U))
                    {
                        if(keyboard.GetKeyDown(KeyCode.Alpha6))
                        {
                            MusicController.instance.PlaySecretBossMusic();
                        }
                    }
                    else if (keyboard.GetKey(KeyCode.N))
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetShrineRoom(ShrineType.Tyr);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha5))
                        {
                            room = layout.GetShrineRoom(ShrineType.Zurvan);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha6))
                        {
                            room = layout.GetShrineRoom(ShrineType.Hephaestus);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha7))
                        {
                            room = layout.GetShrineRoom(ShrineType.WadjetMikail);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha8))
                        {
                            room = layout.GetShrineRoom(ShrineType.BulucChabtan);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha9))
                        {
                            room = layout.GetShrineRoom(ShrineType.Orphiel);
                        }
                    }
                    else
                    {
                        if (keyboard.GetKeyDown(KeyCode.Alpha1))
                        {
                            room = layout.GetRoomAtPositon(layout.startingPosition);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha2))
                        {
                            room = layout.GetEnvironmentStart(layout.environmentOrder[1]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha3))
                        {
                            room = layout.GetEnvironmentStart(layout.environmentOrder[2]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha4))
                        {
                            room = layout.GetEnvironmentStart(layout.environmentOrder[3]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha5))
                        {
                            room = layout.GetEnvironmentStart(layout.environmentOrder[4]);
                        }
                        else if (keyboard.GetKeyDown(KeyCode.Alpha6))
                        {
                            room = layout.GetEnvironmentStart(layout.environmentOrder[5]);
                        }
                    }

                    if (room != null)
                    {
                        LayoutManager.instance.TeleportToPosition(room.gridPosition);
                    }
                }
            }
        }
    }

    public string EscapeCharacters(string text)
    {
        return UnityWebRequest.EscapeURL(text).Replace("+", "%20");
    }
#endif
}
