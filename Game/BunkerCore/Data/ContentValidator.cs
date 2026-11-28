using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bunker.Data
{
    /// <summary>
    /// Проверка целостности контента: неизвестные теги, битые ссылки, пустые тексты, кривые диапазоны.
    /// Запускается в тестах, в симуляторе и при загрузке модов.
    /// </summary>
    public static class ContentValidator
    {
        public static List<string> Validate(ContentDb db)
        {
            var errors = new List<string>();
            void Err(string where, string msg) => errors.Add($"{where}: {msg}");

            void CheckTags(string where, TagSet tags)
            {
                if (tags == null) return;
                foreach (var t in tags.Keys)
                    if (!db.tags.ContainsKey(t)) Err(where, $"неизвестный тег '{t}'");
            }
            void CheckTag(string where, string tag)
            {
                if (tag != null && !db.tags.ContainsKey(tag)) Err(where, $"неизвестный тег '{tag}'");
            }
            void CheckText(string where, LocText text, string field)
            {
                if (text == null || string.IsNullOrWhiteSpace(text.Get("ru"))) Err(where, $"нет текста '{field}' (ru)");
            }
            void CheckRange(string where, int[] r, string field)
            {
                if (r == null || r.Length != 2 || r[0] > r[1]) Err(where, $"'{field}' должен быть [min, max]");
            }
            void CheckNeeds(string where, List<NeedDef> needs)
            {
                foreach (var n in needs ?? new List<NeedDef>())
                {
                    var w = $"{where}/need:{n.id ?? n.tag}";
                    CheckTag(w, n.tag);
                    foreach (var s in n.substitutes ?? new List<Substitute>()) CheckTag(w, s.tag);
                    foreach (var t in n.requiresEach ?? new List<string>()) CheckTag(w, t);
                    CheckTag(w, n.satisfiedBy);
                    if (n.amount <= 0) Err(w, "amount должен быть > 0");
                    if (n.weight <= 0) Err(w, "weight должен быть > 0");
                    CheckText(w, n.ok, "ok"); CheckText(w, n.fail, "fail");
                }
            }
            void CheckThreats(string where, List<ThreatDef> threats)
            {
                foreach (var t in threats ?? new List<ThreatDef>())
                {
                    var w = $"{where}/threat:{t.id ?? t.tag}";
                    CheckTag(w, t.tag); CheckTag(w, t.with);
                    if (t.weight <= 0) Err(w, "weight должен быть > 0");
                    CheckText(w, t.text, "text");
                }
            }

            foreach (var card in db.cards.Values)
            {
                var w = $"card:{card.id}";
                CheckText(w, card.name, "name");
                if (card.nameFemale != null) CheckText(w, card.nameFemale, "nameFemale");
                CheckTags(w, card.tags);
                if (card.weight <= 0) Err(w, "weight должен быть > 0");
                if (card.sex != null && card.sex != "male" && card.sex != "female") Err(w, "sex должен быть male/female");
                foreach (var lvl in card.levels ?? new List<CardLevel>())
                {
                    CheckTags($"{w}/level:{lvl.id}", lvl.tags);
                    CheckText($"{w}/level:{lvl.id}", lvl.name, "name");
                }
                // все {параметры} в detail должны быть заданы в params
                if (card.detail != null)
                    foreach (var text in card.detail.Values)
                        foreach (Match m in Regex.Matches(text, @"\{(\w+)\}"))
                            if (card.@params == null || !card.@params.ContainsKey(m.Groups[1].Value))
                                Err(w, $"в detail есть {{{m.Groups[1].Value}}}, но нет такого params");
                if (card.@params != null)
                    foreach (var p in card.@params) CheckRange(w, p.Value, $"params.{p.Key}");
            }

            foreach (CardCategory cat in System.Enum.GetValues(typeof(CardCategory)))
                if (!db.CardsOf(cat).Any()) Err("cards", $"нет ни одной карты категории {cat}");

            foreach (var c in db.catastrophes.Values)
            {
                var w = $"catastrophe:{c.id}";
                CheckText(w, c.name, "name"); CheckText(w, c.intro, "intro");
                CheckRange(w, c.durationMonths, "durationMonths");
                CheckTags(w, c.tags);
                CheckNeeds(w, c.needs); CheckThreats(w, c.threats);
                CheckTags($"{w}/outside", c.outside?.tagBonus);
                foreach (var e in c.events)
                    if (!db.events.ContainsKey(e)) Err(w, $"ссылка на несуществующее событие '{e}'");
                if (c.events.Count(e => db.events.TryGetValue(e, out var ev) && !ev.notFirstRound) == 0)
                    Err(w, "нет ни одного события, допустимого в первом раунде");
            }

            foreach (var b in db.bunkers.Values)
            {
                CheckText($"bunker:{b.id}", b.name, "name");
                CheckTags($"bunker:{b.id}", b.tags);
                CheckRange($"bunker:{b.id}", b.featureCount, "featureCount");
            }
            foreach (var f in db.features.Values) { CheckText($"feature:{f.id}", f.name, "name"); CheckTags($"feature:{f.id}", f.tags); }
            foreach (var e in db.events.Values)
            {
                CheckText($"event:{e.id}", e.text, "text"); CheckTags($"event:{e.id}", e.tags);
                CheckNeeds($"event:{e.id}", e.needs); CheckThreats($"event:{e.id}", e.threats);
            }
            foreach (var a in db.actions.Values)
            {
                CheckText($"action:{a.id}", a.name, "name"); CheckText($"action:{a.id}", a.text, "text");
                if (string.IsNullOrEmpty(a.effect)) Err($"action:{a.id}", "нет effect");
            }

            var r = db.rules;
            CheckRange("rules/biology", r.biology.age, "age");
            foreach (var rule in r.biology.rules)
            {
                CheckRange("rules/biology", rule.age, "age"); CheckTags("rules/biology", rule.tags); CheckTag("rules/biology", rule.unless);
                if (rule.sex != null && rule.sex != "male" && rule.sex != "female") Err("rules/biology", "sex должен быть male/female");
            }
            CheckNeeds("rules", r.baseNeeds); CheckThreats("rules", r.baseThreats);
            for (int n = 6; n <= 12; n++)
                if (!r.seats.TryGetValue(n.ToString(), out var s) || s < 1 || s >= n)
                    Err("rules/seats", $"для {n} игроков число мест должно быть от 1 до {n - 1}");

            // --- шаблоны эпилога ---
            var nar = db.narration;
            var knownFacts = new HashSet<string>(
                r.baseNeeds.Select(x => x.id ?? x.tag).Concat(r.baseThreats.Select(x => x.id ?? x.tag))
                 .Concat(db.catastrophes.Values.SelectMany(c => c.needs.Select(x => x.id ?? x.tag).Concat(c.threats.Select(x => x.id ?? x.tag))))
                 .Concat(db.events.Values.SelectMany(e => e.needs.Select(x => x.id ?? x.tag).Concat(e.threats.Select(x => x.id ?? x.tag)))));
            var allowed = new HashSet<string> { "who", "player", "a", "he", "survivors", "catastrophe", "bunker", "months", "survival", "m", "name", "profession" };
            void CheckLines(string where, LocLines lines)
            {
                if (lines == null) return;
                foreach (var l in lines.Values.SelectMany(x => x))
                    foreach (Match m in Regex.Matches(l, @"\{(\w+)\}"))
                        if (!allowed.Contains(m.Groups[1].Value)) Err(where, $"неизвестная подстановка {{{m.Groups[1].Value}}} в «{l}»");
            }
            if (nar.monthLabel == null) Err("narration", "нет monthLabel");
            if (nar.intro == null || !nar.intro.ContainsKey("ru")) Err("narration", "нет intro (ru)");
            if (nar.verdicts.Count == 0) Err("narration", "нет verdicts");
            CheckLines("narration/intro", nar.intro);
            foreach (var kv in nar.introByCatastrophe)
            {
                if (!db.catastrophes.ContainsKey(kv.Key)) Err("narration/introByCatastrophe", $"нет катастрофы '{kv.Key}'");
                CheckLines($"narration/intro:{kv.Key}", kv.Value);
            }
            foreach (var kv in nar.facts)
            {
                if (!knownFacts.Contains(kv.Key)) Err("narration/facts", $"нет потребности или угрозы с id '{kv.Key}'");
                CheckLines($"narration/facts:{kv.Key}", kv.Value.met); CheckLines($"narration/facts:{kv.Key}", kv.Value.partial);
                foreach (var by in kv.Value.metBy ?? new Dictionary<string, LocLines>())
                {
                    CheckTag($"narration/facts:{kv.Key}/metBy", by.Key);
                    CheckLines($"narration/facts:{kv.Key}/metBy:{by.Key}", by.Value);
                }
                CheckLines($"narration/facts:{kv.Key}", kv.Value.failed); CheckLines($"narration/facts:{kv.Key}", kv.Value.threat);
            }
            foreach (var kv in nar.connectors) CheckLines($"narration/connectors:{kv.Key}", kv.Value);
            foreach (var v in nar.verdicts) CheckLines("narration/verdicts", v.text);
            CheckLines("rules/outsideSurvived", r.outsideSurvived); CheckLines("rules/outsideDied", r.outsideDied);
            foreach (var c in db.cards.Values) CheckLines($"card:{c.id}/lines", c.lines);

            if (db.catastrophes.Count == 0) Err("content", "нет катастроф");
            if (db.bunkers.Count == 0) Err("content", "нет бункеров");
            return errors;
        }
    }
}
