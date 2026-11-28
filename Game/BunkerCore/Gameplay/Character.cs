using System.Collections.Generic;
using System.Linq;
using Bunker.Data;

namespace Bunker.Gameplay
{
    public enum Sex { Male, Female }

    /// <summary>Конкретная выпавшая карта: карта + уровень + значения параметров.</summary>
    public class DealtCard
    {
        public CardDef def;
        public CardLevel level;                  // может быть null
        public Dictionary<string, int> values = new Dictionary<string, int>();
        public bool revealed;

        public TagSet Tags => level?.tags ?? def.tags;

        /// <summary>«Хирург, стаж 12 лет» / «Астма (тяжёлая)». Название — в роде владельца карты.</summary>
        public string Title(string lang, Sex owner = Sex.Male)
        {
            var s = def.NameFor(lang, owner == Sex.Female);
            if (level?.name != null) s += $" ({level.name.Get(lang)})";
            if (def.detail != null)
            {
                var d = def.detail.Get(lang);
                foreach (var v in values) d = d.Replace("{" + v.Key + "}", v.Value.ToString());
                s += ", " + d;
            }
            return s;
        }
    }

    /// <summary>Персонаж игрока: биология + по одной карте каждой категории + карты действия.</summary>
    public class Character
    {
        public int playerIndex;
        public string playerName;
        public Sex sex;
        public int age;
        public bool biologyRevealed;
        public Dictionary<CardCategory, DealtCard> cards = new Dictionary<CardCategory, DealtCard>();
        public List<ActionCardDef> actions = new List<ActionCardDef>();

        public DealtCard Card(CardCategory c) => cards[c];

        public string SexId => sex == Sex.Male ? "male" : "female";

        /// <summary>Все теги персонажа: карты (открытые и закрытые) + правила биологии.</summary>
        public TagSet Tags(RulesDef rules)
        {
            var t = new TagSet();
            foreach (var c in cards.Values) t.AddAll(c.Tags);
            var cardTags = new TagSet();
            foreach (var c in cards.Values) cardTags.AddAll(c.Tags);
            foreach (var r in rules.biology.rules)
            {
                if (age < r.age[0] || age > r.age[1]) continue;
                if (r.sex != null && r.sex != SexId) continue;
                if (r.unless != null && cardTags.Of(r.unless) > 0) continue;
                t.AddAll(r.tags);
            }
            return t;
        }

        public string BiologyTitle(string lang) =>
            lang == "ru" ? $"{(sex == Sex.Male ? "Мужчина" : "Женщина")}, {age} {Years(age)}"
                         : $"{(sex == Sex.Male ? "Male" : "Female")}, {age}";

        static string Years(int n)
        {
            int m10 = n % 10, m100 = n % 100;
            if (m10 == 1 && m100 != 11) return "год";
            if (m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14)) return "года";
            return "лет";
        }

        public override string ToString() =>
            $"{playerName}: {BiologyTitle("ru")}; " + string.Join("; ", cards.Values.Select(c => c.Title("ru", sex)));
    }
}
