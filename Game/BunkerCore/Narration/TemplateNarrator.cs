using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Bunker.Data;
using Bunker.Gameplay;
using Bunker.Scoring;

namespace Bunker.Narration
{
    /// <summary>
    /// Рассказчик на шаблонах (без ИИ, бесплатно, офлайн). Детерминирован: один seed — одна история.
    ///
    /// Подстановки в шаблонах:
    ///   {who}     — кто дал тег: «Игрок 3 (хирург)» или «Игрок 3 (хирург) и Игрок 5 (медсестра)»
    ///   {player}  — один персонаж (фразы карт, судьбы изгнанных)
    ///   {a}       — окончание глагола: "" (он) / "а" (она) / "и" (они): «зашивал{a}»
    ///   {he}      — он / она / они
    ///   {survivors}, {catastrophe}, {bunker}, {months}, {survival}
    /// </summary>
    public class TemplateNarrator : IEpilogueNarrator
    {
        /// <summary>Факты с влиянием меньше этого (в п.п.) не рассказываем, кроме провалов.</summary>
        public float minImpact = 3f;
        /// <summary>Сколько фактов максимум в одном абзаце (по фазам: начало, середина, конец).</summary>
        public int[] maxFactsPerPhase = { 3, 3, 2 };
        /// <summary>Сколько человек называть в заслугах/виновниках одного факта.</summary>
        public int maxWho = 1;
        /// <summary>Сколько раз один человек может быть назван в абзаце, если больше некому отдать заслугу.</summary>
        public int maxMentionsPerParagraph = 1;
        /// <summary>Шанс поставить связку («А потом…») перед следующей фразой абзаца.</summary>
        public double connectorChance = 0.6;
        /// <summary>Шанс добавить фразу с карты персонажа («{player} оперировал{a} при свете керосинки»).</summary>
        public double cardLineChance = 0.5;

        public EpilogueStory Tell(ContentDb db, Match match, IReadOnlyList<Character> survivors, EpilogueResult result, string lang)
        {
            var n = db.narration;
            var rng = new Rng(match.seed ^ 0x57A7E11UL);
            _used = new HashSet<string>();
            var story = new EpilogueStory();
            var byIndex = match.players.ToDictionary(p => p.playerIndex);
            int months = match.durationMonths;

            // --- вступление ---
            var introLines = n.introByCatastrophe.TryGetValue(match.catastrophe.id, out var ic) ? ic : n.intro;
            var intro = Fill(Pick(rng, introLines, lang), lang, n, new Dictionary<string, string>
            {
                ["survivors"] = JoinNames(survivors.Select(s => Person(s, lang, n)).ToList(), lang, n),
                ["catastrophe"] = match.catastrophe.name.Get(lang),
                ["bunker"] = match.bunker.name.Get(lang),
                ["months"] = months.ToString(),
            }, null);
            story.paragraphs.Add(new StoryParagraph { month = 0, label = n.startLabel?.Get(lang) ?? "", text = intro });

            // --- факты по фазам ---
            var facts = result.facts
                .Where(f => f.kind == FactKind.NeedFailed || Math.Abs(f.impact) >= minImpact).ToList();
            var phases = new[] { StoryPhase.Early, StoryPhase.Middle, StoryPhase.Late };
            var phaseMonth = new Dictionary<StoryPhase, int>
            {
                [StoryPhase.Early] = Math.Max(1, (int)Math.Round(months * 0.08)),
                [StoryPhase.Middle] = Math.Max(2, (int)Math.Round(months * 0.45)),
                [StoryPhase.Late] = Math.Max(3, (int)Math.Round(months * 0.8)),
            };
            foreach (var phase in phases)
            {
                // факты уже отсортированы по важности — берём главные
                var inPhase = facts.Where(f => PhaseOf(f, n) == phase).Take(maxFactsPerPhase[(int)phase]).ToList();
                if (inPhase.Count == 0) continue;
                var sb = new StringBuilder();
                bool? prevGood = null;
                var mentioned = new Dictionary<int, int>();   // сколько раз человек назван в этом абзаце
                bool cardLineUsed = false;
                foreach (var f in inPhase)
                {
                    bool good = f.kind == FactKind.NeedMet;
                    // заслугу отдаём тому, кого ещё не называли в абзаце; если все названы — фраза без имени
                    var cands = f.contributors.Where(byIndex.ContainsKey).Select(i => byIndex[i]).ToList();
                    var fresh = cands.Where(c => !mentioned.ContainsKey(c.playerIndex)).ToList();
                    var who = (fresh.Count > 0 ? fresh : cands.Where(c => mentioned[c.playerIndex] < maxMentionsPerParagraph))
                              .Take(maxWho).ToList();
                    foreach (var w in who) mentioned[w.playerIndex] = mentioned.TryGetValue(w.playerIndex, out var k) ? k + 1 : 1;
                    var template = FactTemplate(f, n, rng, lang, who.Count > 0);
                    string connector = null;
                    if (prevGood != null && rng.NextDouble() < connectorChance)
                    {
                        var key = prevGood == good ? (good ? "and" : "worse") : (good ? "but_good" : "but");
                        if (n.connectors.TryGetValue(key, out var cl)) connector = Pick(rng, cl, lang);
                    }
                    var sentence = Fill(template, lang, n, new Dictionary<string, string>
                    {
                        ["who"] = who.Count > 0 ? JoinNames(who.Select(w => Person(w, lang, n)).ToList(), lang, n) : null,
                    }, who);
                    if (connector != null) sentence = connector + " " + LowerFirst(sentence, template);
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(sentence);

                    // фраза с карты персонажа, который закрыл потребность
                    if (good && who.Count > 0 && !cardLineUsed && rng.NextDouble() < cardLineChance)
                    {
                        var line = CardLine(who[0], f.tag, rng, lang);
                        if (line != null) cardLineUsed = true;
                        if (line != null)
                            sb.Append(' ').Append(Fill(line, lang, n, new Dictionary<string, string> { ["player"] = Person(who[0], lang, n) }, new List<Character> { who[0] }));
                    }
                    prevGood = good;
                }
                story.paragraphs.Add(new StoryParagraph
                {
                    month = phaseMonth[phase],
                    label = n.monthLabel.Get(lang).Replace("{m}", phaseMonth[phase].ToString()),
                    text = sb.ToString(),
                });
            }

            // --- финал ---
            var verdict = n.verdicts.OrderByDescending(v => v.min).FirstOrDefault(v => result.survival >= v.min)
                          ?? n.verdicts.OrderBy(v => v.min).First();
            story.verdict = Fill(Pick(rng, verdict.text, lang), lang, n, new Dictionary<string, string>
            {
                ["survival"] = result.survival.ToString(), ["months"] = months.ToString(),
            }, survivors.ToList());

            // --- изгнанные ---
            foreach (var e in result.exiled)
            {
                var ch = byIndex[e.playerIndex];
                var lines = e.survived ? db.rules.outsideSurvived : db.rules.outsideDied;
                story.exiles.Add(Fill(Pick(rng, lines, lang), lang, n,
                    new Dictionary<string, string> { ["player"] = Person(ch, lang, n) }, new List<Character> { ch }));
            }
            return story;
        }

        // ---------- помощники ----------

        static StoryPhase PhaseOf(EpilogueFact f, NarrationDef n)
        {
            if (n.facts.TryGetValue(f.sourceId, out var t) && t.phase.HasValue) return t.phase.Value;
            switch (f.kind)
            {
                case FactKind.NeedMet: return StoryPhase.Early;
                case FactKind.NeedFailed: return StoryPhase.Late;
                default: return StoryPhase.Middle;
            }
        }

        HashSet<string> _used = new HashSet<string>();

        /// <summary>Выбирает вариант, который ещё не звучал в этой истории (если все звучали — любой).</summary>
        string PickFresh(Rng rng, List<string> lines)
        {
            var fresh = lines.Where(l => !_used.Contains(l)).ToList();
            var pick = rng.Pick(fresh.Count > 0 ? fresh : lines);
            _used.Add(pick);
            return pick;
        }

        string FactTemplate(EpilogueFact f, NarrationDef n, Rng rng, string lang, bool hasWho)
        {
            if (n.facts.TryGetValue(f.sourceId, out var t))
            {
                var candidates = new List<LocLines>();
                switch (f.kind)
                {
                    case FactKind.NeedMet:
                        if (hasWho && f.mainTag != null && t.metBy != null && t.metBy.TryGetValue(f.mainTag, out var by)) candidates.Add(by);
                        candidates.Add(t.met); break;
                    case FactKind.NeedPartial: candidates.Add(t.partial ?? t.failed); break;
                    case FactKind.NeedFailed: candidates.Add(t.failed); break;
                    default: candidates.Add(t.threat); break;
                }
                foreach (var lines in candidates)
                {
                    if (lines == null || !lines.TryGetValue(lang, out var l)) continue;
                    // без участника — только фразы без {who}, чтобы не было «кто-то из группы»
                    var usable = hasWho ? l : l.Where(x => !x.Contains("{who}")).ToList();
                    if (usable.Count > 0) return PickFresh(rng, usable);
                }
            }
            return f.text?.Get(lang) ?? "";   // запасной вариант — текст из таблицы весов
        }

        string CardLine(Character ch, string tag, Rng rng, string lang)
        {
            foreach (var c in ch.cards.Values)
                if (c.def.lines != null && c.Tags.Of(tag) > 0 && c.def.lines.TryGetValue(lang, out var l) && l.Count > 0)
                {
                    var fresh = l.Where(x => !_used.Contains(x)).ToList();
                    if (fresh.Count == 0) return null;   // фраза карты звучит один раз за историю
                    return PickFresh(rng, fresh);
                }
            return null;
        }

        string Pick(Rng rng, LocLines lines, string lang)
        {
            if (lines == null) return "";
            if (lines.TryGetValue(lang, out var l) && l.Count > 0) return PickFresh(rng, l);
            if (lines.TryGetValue("ru", out var ru) && ru.Count > 0) return PickFresh(rng, ru);
            return "";
        }

        static string Person(Character ch, string lang, NarrationDef n)
        {
            var prof = ch.cards.TryGetValue(CardCategory.Profession, out var p)
                ? LowerFirst(p.def.NameFor(lang, ch.sex == Sex.Female), "x") : "";
            var fmt = n.personFormat?.Get(lang) ?? "{name} ({profession})";
            return fmt.Replace("{name}", ch.playerName).Replace("{profession}", prof);
        }

        static string JoinNames(List<string> names, string lang, NarrationDef n)
        {
            if (names.Count <= 1) return names.FirstOrDefault() ?? "";
            var and = n.and?.Get(lang) ?? "и";
            return string.Join(", ", names.Take(names.Count - 1)) + $" {and} " + names.Last();
        }

        /// <summary>Подставляет значения и грамматические метки по полу/числу.</summary>
        static string Fill(string template, string lang, NarrationDef n, Dictionary<string, string> values, List<Character> subjects)
        {
            var s = template;
            foreach (var kv in values)
                s = s.Replace("{" + kv.Key + "}", kv.Value ?? (lang == "ru" ? "кто-то из группы" : "someone"));
            // нет субъектов («кто-то из группы») — единственное число, мужской род
            bool plural = subjects != null && subjects.Count > 1;
            bool female = subjects != null && subjects.Count == 1 && subjects[0].sex == Sex.Female;
            if (lang == "ru")
            {
                s = s.Replace("{a}", plural ? "и" : female ? "а" : "");
                s = s.Replace("{he}", plural ? "они" : female ? "она" : "он");
            }
            else
            {
                s = s.Replace("{a}", "").Replace("{he}", plural ? "they" : female ? "she" : "he");
            }
            return s;
        }

        /// <summary>Делает первую букву строчной, если шаблон не начинается с имени ({who}/{player}).</summary>
        static string LowerFirst(string s, string template)
        {
            if (string.IsNullOrEmpty(s) || template.StartsWith("{")) return s;
            return char.ToLowerInvariant(s[0]) + s.Substring(1);
        }
    }
}
