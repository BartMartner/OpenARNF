using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MegaBeast.Editor.SpawnCorpus
{
    /// <summary>
    /// Runs the Room Report's checks over every room scene and writes the results to placement-audit.txt.
    /// -spawnCorpusFilter limits it to scene paths containing the given text.
    /// </summary>
    public static class SpawnPlacementAudit
    {
        private const string RoomScenesRoot = "Assets/Scenes/Rooms";

        [MenuItem("MegaBeast/Monster Placement/Audit All Rooms")]
        public static void AuditFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) { return; }

            var restore = SceneManager.GetActiveScene().path;
            try { Audit(); }
            finally
            {
                if (!string.IsNullOrEmpty(restore)) { EditorSceneManager.OpenScene(restore, OpenSceneMode.Single); }
            }
        }

        private static void Audit()
        {
            if (!DigestCache.Available)
            {
                Debug.LogError($"Spawn corpus: {DigestCache.MissingMessage}");
                return;
            }

            var filter = CommandLineArg("-spawnCorpusFilter");
            var digest = DigestCache.Current;

            var scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { RoomScenesRoot })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
                .Where(p => string.IsNullOrEmpty(filter) || p.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(p => p)
                .ToList();

            var entryHazards = new StringBuilder();
            var placementIssues = new StringBuilder();
            var notesOnly = new StringBuilder();
            var totals = new Dictionary<IssueKind, int>();
            var roomsWithIssues = 0;
            var under = 0;
            var over = 0;
            var unsplit = 0;
            var analyzed = 0;

            var previousTriggers = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = false;

            try
            {
                for (var i = 0; i < scenePaths.Count; i++)
                {
                    var path = scenePaths[i];
                    if (EditorUtility.DisplayCancelableProgressBar("Auditing spawn placements",
                            Path.GetFileNameWithoutExtension(path), (float)i / scenePaths.Count))
                    {
                        break;
                    }

                    EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

                    var room = SpawnSceneContext.CurrentRoom();
                    if (room == null) { continue; }

                    SpawnCorpusExporter.ApplyToggles(room, null);
                    Physics2D.SyncTransforms();

                    var analysis = RoomAnalysis.Build(room, setGeometry: true);
                    analyzed++;

                    var budgetFlag = false;
                    if (analysis.budgetBaseline != null && analysis.spawnCount > 0)
                    {
                        if (analysis.budgetExpected < analysis.budgetLow) { under++; budgetFlag = true; }
                        else if (analysis.budgetExpected > analysis.budgetHigh) { over++; budgetFlag = true; }
                    }

                    var noSplit = analysis.spawnCount > 0 && digest.UsesCorruption(analysis.environmentType) &&
                                  !room.GetComponentsInChildren<ToggleBasedOnCorruption>(true)
                                      .Any(t => t.GetComponentInChildren<MonsterSpawnPoint>(true));
                    if (noSplit) { unsplit++; }

                    if (analysis.issues.Count == 0 && !budgetFlag && !noSplit) { continue; }
                    if (analysis.issues.Count > 0) { roomsWithIssues++; }

                    var heading =
                        $"{room.sceneName}  [{analysis.environmentType}]  {analysis.spawnCount} spawns, {analysis.budgetExpected:0.0} of {analysis.budget:0.0} expected ({analysis.BudgetVerdict}){(noSplit ? ", no early/late split" : "")}";

                    foreach (var issue in analysis.issues)
                    {
                        totals.TryGetValue(issue.kind, out var count);
                        totals[issue.kind] = count + 1;
                    }

                    if (analysis.issues.Count == 0)
                    {
                        notesOnly.AppendLine(heading);
                        continue;
                    }

                    AppendRoom(entryHazards, heading, analysis.issues.Where(IsEntryHazard));
                    AppendRoom(placementIssues, heading, analysis.issues.Where(issue => !IsEntryHazard(issue)));
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Physics2D.queriesHitTriggers = previousTriggers;
            }

            var header = new StringBuilder();
            header.AppendLine($"Spawn placement audit - {DateTime.UtcNow:u}");
            header.AppendLine(
                $"Rooms analyzed: {analyzed}{(string.IsNullOrEmpty(filter) ? "" : $"  filter: {filter}")}");
            header.AppendLine($"Rooms with placement issues: {roomsWithIssues}");
            foreach (var pair in totals.OrderByDescending(p => p.Value))
            {
                header.AppendLine($"  {pair.Key}: {pair.Value}");
            }

            header.AppendLine($"Budget - under the environment's range: {under}   over it: {over}");
            header.AppendLine($"Populated rooms with no early/late split in an environment that corrupts: {unsplit}");
            header.AppendLine();
            header.AppendLine("Everything below is measured against the corpus, not against a hand-written rule.");
            header.AppendLine("A flagged placement is one the rest of the project disagrees with, which is a");
            header.AppendLine("prompt to look, not proof of a mistake.");
            header.AppendLine(new string('-', 78));
            header.AppendLine();

            Directory.CreateDirectory(SpawnCorpusPaths.Directory);
            var outputPath = Path.Combine(SpawnCorpusPaths.Directory,
                string.IsNullOrEmpty(filter) ? "placement-audit.txt" : $"placement-audit.{filter}.txt");

            var report = new StringBuilder();
            AppendSection(report, "ENTRY HAZARDS - what can hit a player coming through a door", entryHazards);
            AppendSection(report, "PLACEMENT ISSUES - surfaces, rotation and environment", placementIssues);
            AppendSection(report, "BUDGET AND SPLIT ONLY - nothing wrong with where anything is placed", notesOnly);

            File.WriteAllText(outputPath, header + report.ToString());
            Debug.Log($"Spawn corpus: audited {analyzed} rooms, {roomsWithIssues} with issues -> {outputPath}");
        }

        private static bool IsEntryHazard(SpawnIssue issue)
        {
            return issue.kind == IssueKind.EntryTrigger || issue.kind == IssueKind.EntryHeading ||
                   issue.kind == IssueKind.EntryOccupied;
        }

        private static void AppendRoom(StringBuilder section, string heading, IEnumerable<SpawnIssue> issues)
        {
            var lines = issues.ToList();
            if (lines.Count == 0) { return; }

            section.AppendLine(heading);
            foreach (var issue in lines)
            {
                section.AppendLine($"    {issue.kind}: {(issue.target ? issue.target.name : "?")} - {issue.message}");
            }

            section.AppendLine();
        }

        private static void AppendSection(StringBuilder report, string title, StringBuilder body)
        {
            report.AppendLine(title);
            report.AppendLine(new string('=', title.Length));
            report.AppendLine();
            report.Append(body.Length > 0 ? body.ToString() : "(none)\n");
            report.AppendLine();
        }

        private static string CommandLineArg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) { return args[i + 1]; }
            }

            return null;
        }
    }
}
