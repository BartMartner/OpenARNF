using CreativeSpore.SuperTilemapEditor;
using UnityEngine;

public class ReplaceTilesIfEnvEffect : MonoBehaviour, IAbstractDependantObject
{
    public STETilemap tilemap;
    public RandomBrush toReplace;
    public RandomBrush replaceWith;
    public EnvironmentalEffect envEffect;

    private void Awake()
    {
        if (!tilemap)
        {
            tilemap = GetComponent<STETilemap>();
        }
    }

    public int priority;
    public int m_priority
    {
        get => priority;
        set => priority = value;
    }

    public void CompareWithAbstract(RoomAbstract roomAbstract)
    {
        if(roomAbstract.environmentalEffect.HasFlag(envEffect))
        {
            ReplaceTiles();
        }
    }

    public void ReplaceTiles()
    {
        for (var x = tilemap.MinGridX; x <= tilemap.MaxGridX; x++)
        {
            for (var y = tilemap.MinGridY; y <= tilemap.MaxGridY; y++)
            {
                var tileData = tilemap.GetTileData(x, y);
                if (tileData == Tileset.k_TileData_Empty) continue;
                for (var i = 0; i < toReplace.RandomTileList.Count; i++)
                {
                    var t = toReplace.RandomTileList[i];
                    var tileId = (int)(tileData & Tileset.k_TileDataMask_TileId);
                    if (t.tileData == tileId)
                    {
                        var replacement = replaceWith.RandomTileList[i].tileData;
                        if ((tileData & Tileset.k_TileFlag_FlipH) != 0) { replacement |= Tileset.k_TileFlag_FlipH; }
                        if ((tileData & Tileset.k_TileFlag_FlipV) != 0) { replacement |= Tileset.k_TileFlag_FlipV; }
                        if ((tileData & Tileset.k_TileFlag_Rot90) != 0) { replacement |= Tileset.k_TileFlag_Rot90; }
                        tilemap.SetTileData(new Vector2(x, y), replacement);
                    }
                }
            }
        }

        tilemap.UpdateMesh();
    }
}
