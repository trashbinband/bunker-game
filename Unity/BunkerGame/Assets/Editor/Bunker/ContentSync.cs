using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Bunker.EditorTools
{
    /// <summary>
    /// Зеркалит Game/Content (источник правды) в Assets/StreamingAssets/Content.
    /// Срабатывает перед входом в Play, перед сборкой и по меню Bunker → Content.
    /// Копия в git не хранится (см. .gitignore) — правьте только Game/Content.
    /// </summary>
    [InitializeOnLoad]
    public class ContentSync : IPreprocessBuildWithReport
    {
        const string DestRelative = "Assets/StreamingAssets/Content";

        public int callbackOrder => 0;

        static ContentSync()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) Sync(false);
            };
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (!Sync(false))
                throw new BuildFailedException("ContentSync: не найдена папка Game/Content");
        }

        /// <summary>Корень репозитория: Unity/BunkerGame/Assets → ../../..</summary>
        public static string RepoRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));

        public static string SourceDir => Path.Combine(RepoRoot, "Game", "Content");
        public static string DestDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", DestRelative));

        [MenuItem("Bunker/Content/Sync to StreamingAssets")]
        static void SyncMenu() => Sync(true);

        public static bool Sync(bool verbose)
        {
            string src = SourceDir, dst = DestDir;
            if (!Directory.Exists(src))
            {
                Debug.LogError($"[ContentSync] Нет папки контента: {src}");
                return false;
            }

            int written = 0, deleted = 0;
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.GetFiles(src, "*.json", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(src, file);
                wanted.Add(rel);
                string target = Path.Combine(dst, rel);
                byte[] bytes = File.ReadAllBytes(file);
                if (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(bytes)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, bytes);
                written++;
            }

            if (Directory.Exists(dst))
            {
                foreach (var file in Directory.GetFiles(dst, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    if (wanted.Contains(Path.GetRelativePath(dst, file))) continue;
                    File.Delete(file);
                    if (File.Exists(file + ".meta")) File.Delete(file + ".meta");
                    deleted++;
                }
                // осиротевшие .meta и пустые папки
                foreach (var meta in Directory.GetFiles(dst, "*.meta", SearchOption.AllDirectories))
                {
                    string owner = meta.Substring(0, meta.Length - 5);
                    if (!File.Exists(owner) && !Directory.Exists(owner)) File.Delete(meta);
                }
                foreach (var d in Directory.GetDirectories(dst, "*", SearchOption.AllDirectories)
                             .OrderByDescending(p => p.Length))
                {
                    if (Directory.EnumerateFileSystemEntries(d).Any()) continue;
                    Directory.Delete(d);
                    if (File.Exists(d + ".meta")) File.Delete(d + ".meta");
                }
            }

            if (written > 0 || deleted > 0) AssetDatabase.Refresh();
            if (verbose || written > 0 || deleted > 0)
                Debug.Log($"[ContentSync] {src} → {DestRelative}: обновлено {written}, удалено {deleted}, всего {wanted.Count} файлов.");
            return true;
        }
    }
}
