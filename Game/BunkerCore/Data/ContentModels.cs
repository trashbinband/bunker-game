// Модели игрового контента. Загружаются из JSON (Game/Content), без зависимостей от Unity.
// Совместимо с Unity (C# 9, .NET Standard 2.1): только классы с публичными полями.
using System.Collections.Generic;

namespace Bunker.Data
{
    /// <summary>Локализованная строка: {"ru": "...", "en": "..."}.</summary>
    public class LocText : Dictionary<string, string>
    {
        public string Get(string lang) =>
            TryGetValue(lang, out var s) ? s : (TryGetValue("ru", out var ru) ? ru : "");
    }

    /// <summary>Набор вариантов строки на каждый язык (для рассказчика эпилога).</summary>
    public class LocLines : Dictionary<string, List<string>> { }

    /// <summary>Набор тегов с силой: {"medicine": 3, "labor": 1}.</summary>
    public class TagSet : Dictionary<string, int>
    {
        public int Of(string tag) => TryGetValue(tag, out var v) ? v : 0;

        public void AddAll(TagSet other, int sign = 1)
        {
            if (other == null) return;
            foreach (var kv in other) this[kv.Key] = Of(kv.Key) + kv.Value * sign;
        }
    }

    public enum TagKind { Skill, Resource, Risk, Social, Environment }

    /// <summary>Словарь всех тегов. Любой тег в контенте обязан быть здесь (проверяет валидатор).</summary>
    public class TagDef
    {
        public string id;
        public TagKind kind;
        public LocText name;
    }

    public enum CardCategory { Profession, Health, Hobby, Phobia, Baggage, Secret }

    /// <summary>Уровень карты (например, тяжесть болезни). Переопределяет теги карты.</summary>
    public class CardLevel
    {
        public string id;
        public LocText name;      // добавляется к названию: «Астма (тяжёлая)»
        public TagSet tags;       // заменяет теги карты целиком
        public float weight = 1f; // частота выпадения уровня
    }

    /// <summary>Карта характеристики персонажа.</summary>
    public class CardDef
    {
        public string id;
        public CardCategory category;
        /// <summary>Название (мужской род / нейтральное).</summary>
        public LocText name;
        /// <summary>Название для женщины, если отличается: «Медсестра», «Учительница», «Отсидела срок».</summary>
        public LocText nameFemale;
        /// <summary>Уточнение с параметрами: «стаж {years} лет».</summary>
        public LocText detail;
        /// <summary>Диапазоны параметров для detail: {"years": [1, 35]}.</summary>
        public Dictionary<string, int[]> @params;
        public TagSet tags = new TagSet();
        public List<CardLevel> levels;
        /// <summary>Только для этого пола: "male" / "female". null — для всех.</summary>
        public string sex;
        /// <summary>Частота выпадения карты (1 — обычная, 0.3 — редкая).</summary>
        public float weight = 1f;
        /// <summary>Фразы для эпилога: «{player} зашивал{a} раны при свете керосинки».</summary>
        public LocLines lines;

        public string NameFor(string lang, bool female) =>
            female && nameFemale != null && nameFemale.ContainsKey(lang) ? nameFemale.Get(lang)
          : female && nameFemale != null && lang == "ru" ? nameFemale.Get("ru")
          : name.Get(lang);
    }

    /// <summary>Потребность группы: сколько нужно тега, чтобы выжить.</summary>
    public class NeedDef
    {
        public string id;
        public string tag;
        public int amount;
        /// <summary>true — amount умножается на число выживших (еда, вода).</summary>
        public bool perPerson;
        /// <summary>Вклад в итоговый процент выживания относительно других потребностей.</summary>
        public int weight;
        /// <summary>Другие теги, которые тоже закрывают потребность: farming x2 закрывает food.</summary>
        public List<Substitute> substitutes;
        /// <summary>Потребность учитывается, только если катастрофа длится не меньше N месяцев.</summary>
        public int minMonths;
        /// <summary>Каждый из этих тегов должен быть ≥ 1, иначе потребность не закрыта (нужны и мужчина, и женщина).</summary>
        public List<string> requiresEach;
        /// <summary>Если в группе есть этот тег — потребность закрыта полностью (беременность).</summary>
        public string satisfiedBy;
        public LocText ok;
        public LocText fail;
    }

    public class Substitute
    {
        public string tag;
        public float factor = 1f;
    }

    /// <summary>Угроза: штраф к выживанию за риск в группе.</summary>
    public class ThreatDef
    {
        public string id;
        public string tag;
        /// <summary>Если задан — штраф только в сочетании (теснота × клаустрофобия).</summary>
        public string with;
        /// <summary>Штраф в процентах за единицу тега (или за единицу tag × with).</summary>
        public int weight;
        /// <summary>Максимальный штраф от этой угрозы.</summary>
        public int max = 100;
        /// <summary>Сколько единиц тега группа переносит без штрафа.</summary>
        public int tolerance;
        public LocText text;
    }

    /// <summary>Шанс выжить для изгнанного (снаружи).</summary>
    public class OutsideDef
    {
        public int baseChance;
        /// <summary>Бонус к шансу за единицу тега у изгнанного.</summary>
        public TagSet tagBonus = new TagSet();
    }

    public class CatastropheDef
    {
        public string id;
        public LocText name;
        public LocText intro;
        public int[] durationMonths;   // [min, max]
        /// <summary>Окружение, которое создаёт катастрофа: {"dark": 1} при вечной ночи.</summary>
        public TagSet tags = new TagSet();
        public List<NeedDef> needs = new List<NeedDef>();
        public List<ThreatDef> threats = new List<ThreatDef>();
        public List<string> events = new List<string>();
        public OutsideDef outside = new OutsideDef();
    }

    public enum BunkerSize { Small, Medium, Large }

    public class BunkerFeatureDef
    {
        public string id;
        public LocText name;
        public TagSet tags = new TagSet();
        public float weight = 1f;
    }

    public class BunkerDef
    {
        public string id;
        public LocText name;
        public BunkerSize size;
        /// <summary>Базовые запасы и свойства: {"food": 4, "water": 5, "cramped": 1}.</summary>
        public TagSet tags = new TagSet();
        /// <summary>Сколько случайных особенностей добавить (медпункт, мастерская...).</summary>
        public int[] featureCount = { 1, 3 };
    }

    /// <summary>Событие раунда (радио). Меняет потребности, угрозы и запасы.</summary>
    public class RoundEventDef
    {
        public string id;
        public LocText text;
        public TagSet tags = new TagSet();
        public List<NeedDef> needs = new List<NeedDef>();
        public List<ThreatDef> threats = new List<ThreatDef>();
        /// <summary>false — может выпасть в первом раунде (мягкие события).</summary>
        public bool notFirstRound;
    }

    public enum ActionPhase { Discussion, Vote }

    public class ActionCardDef
    {
        public string id;
        public LocText name;
        public LocText text;
        /// <summary>Код эффекта, реализуется в игровой логике: immunity, double_vote...</summary>
        public string effect;
        public ActionPhase phase;
        public float weight = 1f;
    }

    /// <summary>Правило биологии: теги по возрасту.</summary>
    public class BiologyRule
    {
        public int[] age;   // [min, max] включительно
        /// <summary>Только для пола "male"/"female"; null — для всех.</summary>
        public string sex;
        /// <summary>Правило не действует, если у персонажа есть этот тег (бесплодие отменяет фертильность).</summary>
        public string unless;
        public TagSet tags = new TagSet();
    }

    public class BiologyDef
    {
        /// <summary>Возраст: среднее двух бросков в диапазоне (больше людей среднего возраста).</summary>
        public int[] age = { 16, 80 };
        public List<BiologyRule> rules = new List<BiologyRule>();
    }

    /// <summary>Общие правила, действующие в любой катастрофе.</summary>
    public class RulesDef
    {
        public BiologyDef biology = new BiologyDef();
        public List<NeedDef> baseNeeds = new List<NeedDef>();
        public List<ThreatDef> baseThreats = new List<ThreatDef>();
        /// <summary>Число мест в бункере по числу игроков: {"6": 3, ...}.</summary>
        public Dictionary<string, int> seats = new Dictionary<string, int>();
        /// <summary>Порог «группа выжила».</summary>
        public int winThreshold = 50;
        public LocLines outsideSurvived;
        public LocLines outsideDied;
    }

    /// <summary>Весь контент игры.</summary>
    public class ContentDb
    {
        public Dictionary<string, TagDef> tags = new Dictionary<string, TagDef>();
        public Dictionary<string, CardDef> cards = new Dictionary<string, CardDef>();
        public Dictionary<string, CatastropheDef> catastrophes = new Dictionary<string, CatastropheDef>();
        public Dictionary<string, BunkerDef> bunkers = new Dictionary<string, BunkerDef>();
        public Dictionary<string, BunkerFeatureDef> features = new Dictionary<string, BunkerFeatureDef>();
        public Dictionary<string, RoundEventDef> events = new Dictionary<string, RoundEventDef>();
        public Dictionary<string, ActionCardDef> actions = new Dictionary<string, ActionCardDef>();
        public RulesDef rules = new RulesDef();
        public Bunker.Narration.NarrationDef narration = new Bunker.Narration.NarrationDef();

        public IEnumerable<CardDef> CardsOf(CardCategory c)
        {
            foreach (var card in cards.Values) if (card.category == c) yield return card;
        }
    }
}
