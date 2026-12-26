using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ShopItem : ShopOption
{
    public Image itemIcon;
    public Sprite graySprite;
    public Sprite redSprite;
    public Sprite greenSprite;
    public Sprite blueSprite;
    public Sprite questionMark;

    public List<CurrenyBlock> currencyBlocks;

    private MajorItemInfo _item;
    public MajorItemInfo item => _item;

    public void AssignItem(MajorItemInfo info, ShopInfo shopInfo, Player player)
    {
        _item = info;

        itemIcon.sprite = shopInfo.hideItemIcons ? questionMark : _item.icon;
        var halfOff = player.GetComponent<PlayerItems>().itemsPossessed.Contains(MajorItem.ChromeDome);
        var costs = (new ItemPrice(info, shopInfo, halfOff)).GetCost();

        //TODO: set costs on currency blocks
        for (var i = 0; i < currencyBlocks.Count; i++)
        {
            var block = currencyBlocks[i];
            if(i < costs.Count)
            {
                var cost = costs[i];
                block.icon.gameObject.SetActive(true);
                block.text.gameObject.SetActive(true);

                block.icon.sprite = GetIcon(cost.type);
                block.text.text = cost.amount.ToString();
                block.text.color = cost.CanAfford(player) ? Color.white : new Color(0.4f,0.4f,0.4f,1);       
            }
            else
            {
                block.icon.gameObject.SetActive(false);
                block.text.gameObject.SetActive(false);
            }
        }
    }

    public Sprite GetIcon(CurrencyType currencyType)
    {
        switch(currencyType)
        {
            case CurrencyType.Gray:
                return graySprite;
            case CurrencyType.Blue:
                return blueSprite;
            case CurrencyType.Green:
                return greenSprite;
            case CurrencyType.Red:
                return redSprite;
        }
        return null;
    }
}

[Serializable]
public class CurrenyBlock
{
    public Image icon;
    public Text text;
}

public struct ItemCost
{
    public CurrencyType type;
    public int amount;

    public bool CanAfford(Player player)
    {
        if (!player) return false;

        var wallet = player.GetComponent<PlayerWallet>();
        switch (type)
        {
            case CurrencyType.Gray:
                return wallet.grayScrap >= amount;
            case CurrencyType.Red:
                return wallet.redScrap >= amount;
            case CurrencyType.Green:
                return wallet.greenScrap >= amount;
            case CurrencyType.Blue:
                return wallet.blueScrap >= amount;
        }

        return false;
    }
}
