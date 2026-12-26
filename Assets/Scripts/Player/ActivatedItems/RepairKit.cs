using System.Collections;
using UnityEngine;

[CreateAssetMenu(fileName = "RepairKit", menuName = "Player Activated Items/Repair Kit", order = 1)]
public class RepairKit : PlayerActivatedItem
{
    private Room _room;
    private IRepairable _repairable;

    private IRepairable PresentRepairable()
    {
        var room = LayoutManager.instance ? LayoutManager.instance.RoomFor(_player) : null;
        if (!room) return null;
        if (room != _room)
        {
            _room = room;
            _repairable = room.GetComponentInChildren<IRepairable>();
        }

        return _repairable;
    }

    public override void ButtonDown()
    {
        var repairable = PresentRepairable();
        if (_player && repairable != null && repairable.CanRepair())
        {
            repairable.Repair();
            _player.StartCoroutine(DestroyEndOfFrame());
        }
    }

    private IEnumerator DestroyEndOfFrame()
    {
        yield return new WaitForEndOfFrame();
        if (_player && _items.activatedItem == this) { _items.activatedItem = null; }
        Destroy(this);

        if (SaveGameManager.activeGame != null) { SaveGameManager.activeGame.currentActivatedItem = MajorItem.None; }
        SaveGameManager.instance.Save();
    }

    public override bool Usable()
    {
        var repairable = PresentRepairable();
        return repairable != null && repairable.CanRepair();
    }
}
