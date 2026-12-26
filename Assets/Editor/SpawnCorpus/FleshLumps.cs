using System.IO;
using UnityEditor;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Identifies flesh lump spawn points: those whose prefab is in SpawnPoints/FleshLumps. Lumps are placed
    /// and budgeted separately from other monsters.
    /// </summary>
    public static class FleshLumps
    {
        public const string Folder = "FleshLumps";

        public static bool IsLump(CorpusSpawn spawn) => spawn.prefabFolder == Folder;

        public static bool IsLump(DigestPrefab entry) => entry.folder == Folder;

        public static bool IsLump(MonsterSpawnPoint spawn)
        {
            var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(spawn.gameObject);
            return !string.IsNullOrEmpty(path) && Path.GetFileName(Path.GetDirectoryName(path)) == Folder;
        }
    }
}
