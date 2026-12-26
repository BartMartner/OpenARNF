using System.Linq;
using CreativeSpore.SuperTilemapEditor;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Reimporting a tileset's image clears it from the property blocks of tilemaps already drawn. The chunks
/// still think it is applied, so they stay blank until the scene is reloaded.
/// </summary>
public class TilesetReimportFix : AssetPostprocessor
{
    private static readonly int mainTex = Shader.PropertyToID("_MainTex");

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (!imported.Any(path => AssetImporter.GetAtPath(path) is TextureImporter)) { return; }

        EditorApplication.delayCall -= Reapply;
        EditorApplication.delayCall += Reapply;
    }

    private static void Reapply()
    {
        var block = new MaterialPropertyBlock();
        foreach (var chunk in Resources.FindObjectsOfTypeAll<TilemapChunk>())
        {
            var renderer = chunk.GetComponent<MeshRenderer>();
            var tileset = chunk.ParentTilemap ? chunk.ParentTilemap.Tileset : null;

            // A chunk that has never drawn has no block, and sets the texture itself when it does.
            if (!renderer || !renderer.HasPropertyBlock() || !tileset || !tileset.AtlasTexture) { continue; }

            renderer.GetPropertyBlock(block);
            if (block.GetTexture(mainTex)) { continue; }

            block.SetTexture(mainTex, tileset.AtlasTexture);
            renderer.SetPropertyBlock(block);
        }

        SceneView.RepaintAll();
    }
}
