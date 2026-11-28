using System.Collections.Generic;
using Bunker.Data;
using Bunker.Gameplay;
using Bunker.Scoring;

namespace Bunker.Narration
{
    /// <summary>Готовый эпилог: то, что зачитывает радио и показывает экран итогов.</summary>
    public class EpilogueStory
    {
        public List<StoryParagraph> paragraphs = new List<StoryParagraph>();
        public List<string> exiles = new List<string>();
        public string verdict;
    }

    public class StoryParagraph
    {
        public int month;          // 0 — момент закрытия двери
        public string label;       // «Месяц 6»
        public string text;
    }

    /// <summary>
    /// Рассказчик эпилога. Получает уже посчитанный исход и только рассказывает его.
    /// Реализации: TemplateNarrator (шаблоны, офлайн) и, позже, ClaudeNarrator (Claude API, на сервере).
    /// </summary>
    public interface IEpilogueNarrator
    {
        EpilogueStory Tell(ContentDb db, Match match, IReadOnlyList<Character> survivors, EpilogueResult result, string lang);
    }

    // ---------- данные шаблонов (Content/narration.json) ----------

    public enum StoryPhase { Early, Middle, Late }

    /// <summary>Варианты фраз для одного факта (по id потребности/угрозы).</summary>
    public class FactTemplates
    {
        public StoryPhase? phase;     // когда в истории это случилось; по умолчанию — по типу факта
        public LocLines met;          // потребность закрыта
        /// <summary>Варианты «закрыта» в зависимости от того, чем помог главный участник: {"engineering": …, "water": …}.</summary>
        public Dictionary<string, LocLines> metBy;
        public LocLines partial;      // закрыта наполовину
        public LocLines failed;       // не закрыта
        public LocLines threat;       // угроза сработала
    }

    public class VerdictTemplates
    {
        public int min;               // от какого процента выживания
        public LocLines text;
    }

    public class NarrationDef
    {
        /// <summary>«Месяц {m}».</summary>
        public LocText monthLabel;
        /// <summary>Подпись первого абзаца: «День первый».</summary>
        public LocText startLabel;
        /// <summary>Вступление: {survivors}, {catastrophe}, {bunker}, {months}.</summary>
        public LocLines intro;
        /// <summary>Вступление под конкретную катастрофу (id → варианты), имеет приоритет.</summary>
        public Dictionary<string, LocLines> introByCatastrophe = new Dictionary<string, LocLines>();
        /// <summary>Шаблоны фактов по id потребности/угрозы. Если нет — берётся ok/fail/text из таблицы весов.</summary>
        public Dictionary<string, FactTemplates> facts = new Dictionary<string, FactTemplates>();
        /// <summary>Связки между фразами абзаца: «А потом…», «Хуже всего было то, что…».</summary>
        public Dictionary<string, LocLines> connectors = new Dictionary<string, LocLines>();
        /// <summary>Финал по проценту выживания (по убыванию min): {survival}, {months}.</summary>
        public List<VerdictTemplates> verdicts = new List<VerdictTemplates>();
        /// <summary>Как называть игрока с профессией: «{name} ({profession})».</summary>
        public LocText personFormat;
        /// <summary>Соединение имён: «и».</summary>
        public LocText and;
    }
}
