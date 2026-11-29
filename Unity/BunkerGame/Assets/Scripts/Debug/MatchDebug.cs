using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Bunker.Data;
using Bunker.Gameplay;
using Bunker.Narration;
using Bunker.Scoring;
using UnityEngine;

namespace Bunker.DebugTools
{
    /// <summary>
    /// Проверка ядра в Unity: загружает контент из StreamingAssets, генерирует партию по seed,
    /// считает итог для первых match.seats игроков и печатает в консоль персонажей и эпилог.
    /// Повесьте на любой объект сцены; запускается при старте или через контекстное меню компонента.
    /// На Android (Quest) StreamingAssets лежат внутри APK, и Directory.GetFiles там не работает —
    /// для боевой загрузки понадобится UnityWebRequest или распаковка контента.
    /// </summary>
    public class MatchDebug : MonoBehaviour
    {
        [Tooltip("Seed партии (одинаковый seed — одинаковая партия на всех клиентах).")]
        public long seed = 42;
        [Tooltip("Брать случайный seed при каждом запуске.")]
        public bool randomSeed;
        public bool runOnStart = true;
        public string lang = "ru";
        public string[] playerNames =
        {
            "Игрок 1", "Игрок 2", "Игрок 3", "Игрок 4", "Игрок 5", "Игрок 6", "Игрок 7", "Игрок 8", "Игрок 9", "Игрок 10",
        };

        void Start()
        {
            if (runOnStart) Run();
        }

        [ContextMenu("Сыграть партию")]
        public void Run()
        {
            string dir = Path.Combine(Application.streamingAssetsPath, "Content");
            ulong s = randomSeed ? (ulong)DateTime.Now.Ticks : unchecked((ulong)seed);
            try
            {
                foreach (var msg in BuildReport(dir, s, playerNames, lang))
                    Debug.Log(msg);
            }
            catch (Exception e)
            {
                Debug.LogError($"[MatchDebug] {e.GetType().Name}: {e.Message}\n{e}");
            }
        }

        /// <summary>Возвращает отчёт по партии несколькими сообщениями (так их удобнее читать в консоли).</summary>
        public static List<string> BuildReport(string contentDir, ulong seed, IReadOnlyList<string> names, string lang)
        {
            if (!Directory.Exists(contentDir))
                throw new DirectoryNotFoundException(
                    $"Нет папки контента {contentDir}. Выполните Bunker → Content → Sync to StreamingAssets.");

            var db = ContentLoader.LoadFromDirectory(contentDir);
            var errors = ContentValidator.Validate(db);
            if (errors.Count > 0)
                throw new InvalidOperationException(
                    $"Контент с ошибками ({errors.Count}):\n  - " + string.Join("\n  - ", errors));

            var match = MatchSetup.Create(db, seed, names);
            var survivors = match.players.Take(match.seats).ToList();
            var exiled = match.players.Skip(match.seats).ToList();
            var result = SurvivalCalculator.Calculate(db, match, survivors, exiled, match.roundEvents.Count);
            var story = new TemplateNarrator().Tell(db, match, survivors, result, lang);

            var report = new List<string>();
            var sb = new StringBuilder();

            sb.AppendLine($"[MatchDebug] Контент: {db.cards.Count} карт, {db.catastrophes.Count} катастроф, " +
                          $"{db.bunkers.Count} бункеров, {db.events.Count} событий — ошибок нет.");
            sb.AppendLine($"Seed {seed}. {match.catastrophe.name.Get(lang)}: {match.catastrophe.intro.Get(lang)}");
            sb.AppendLine($"Срок: {match.durationMonths} мес. Бункер: {match.bunker.name.Get(lang)}" +
                          (match.features.Count > 0 ? $"; особенности: {string.Join(", ", match.features.Select(f => f.name.Get(lang)))}" : ""));
            sb.Append($"Мест: {match.seats} из {match.players.Count}");
            report.Add(sb.ToString()); sb.Clear();

            sb.AppendLine("[MatchDebug] Персонажи:");
            foreach (var c in match.players) sb.AppendLine("  " + c);
            report.Add(sb.ToString().TrimEnd()); sb.Clear();

            sb.AppendLine($"[MatchDebug] Остались: {string.Join(", ", survivors.Select(c => c.playerName))}");
            sb.AppendLine($"Выживание: {result.survival}% (потребности {result.needsScore:F0}, штрафы −{result.threatPenalty:F0}) → " +
                          (result.groupSurvived ? "ГРУППА ВЫЖИЛА" : "ГРУППА ПОГИБЛА"));
            foreach (var f in result.facts)
                sb.AppendLine($"  {f.kind,-12} {f.impact,6:F1}  {f.text.Get(lang)}");
            report.Add(sb.ToString().TrimEnd()); sb.Clear();

            sb.AppendLine("[MatchDebug] ЭПИЛОГ");
            foreach (var p in story.paragraphs) sb.AppendLine($"\n— {p.label} —\n{p.text}");
            sb.AppendLine($"\n{story.verdict}");
            if (story.exiles.Count > 0)
            {
                sb.AppendLine("\nТе, кого выставили за дверь:");
                foreach (var e in story.exiles) sb.AppendLine("  • " + e);
            }
            report.Add(sb.ToString().TrimEnd());
            return report;
        }
    }
}
