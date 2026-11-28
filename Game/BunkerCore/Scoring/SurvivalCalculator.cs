using System;
using System.Collections.Generic;
using System.Linq;
using Bunker.Data;
using Bunker.Gameplay;

namespace Bunker.Scoring
{
    public enum FactKind { NeedMet, NeedPartial, NeedFailed, Threat }

    /// <summary>Один факт эпилога: «нет инженера — фильтры отказали». Вход для рассказчика.</summary>
    public class EpilogueFact
    {
        public FactKind kind;
        public string sourceId;        // id потребности/угрозы
        public string tag;
        public LocText text;
        /// <summary>Для потребности: доля закрытия 0..1. Для угрозы: 0.</summary>
        public float coverage;
        /// <summary>Влияние на итог в процентных пунктах (+ для потребностей, − для угроз).</summary>
        public float impact;
        /// <summary>Индексы игроков, давших этот тег, по убыванию вклада (для «хирург Игрок 2 спас…»).</summary>
        public List<int> contributors = new List<int>();
        /// <summary>Через какой тег главный участник закрыл потребность (engineering, water…). Для выбора фразы.</summary>
        public string mainTag;
    }

    public class ExileFate
    {
        public int playerIndex;
        public int chance;      // %
        public bool survived;
    }

    public class EpilogueResult
    {
        public int survival;            // 0..100
        public bool groupSurvived;
        public float needsScore;        // 0..100 до штрафов
        public float threatPenalty;
        public TagSet groupTags;
        public List<EpilogueFact> facts = new List<EpilogueFact>();
        public List<ExileFate> exiled = new List<ExileFate>();
    }

    /// <summary>
    /// Детерминированный расчёт исхода партии.
    ///
    /// 1. Теги группы = теги всех выживших (все карты, в т.ч. закрытые, + биология)
    ///    + базовые запасы бункера + его особенности + окружение катастрофы + теги сыгранных событий.
    /// 2. Потребности (общие + катастрофы + событий): нужно amount (× число выживших, если perPerson).
    ///    Есть = тег + Σ заменители × factor. Покрытие = min(1, есть/нужно).
    ///    needsScore = 100 × Σ(weight × покрытие) / Σ weight.
    /// 3. Угрозы: штраф = weight × max(0, тег − tolerance) [× тег with], не больше max.
    /// 4. Выживание = clamp(needsScore − Σ штрафов, 0, 100).
    /// 5. Изгнанные: шанс = outside.baseChance + Σ tagBonus × тег; бросок по seed партии.
    /// </summary>
    public static class SurvivalCalculator
    {
        public static EpilogueResult Calculate(ContentDb db, Match match, IReadOnlyList<Character> survivors,
                                               IReadOnlyList<Character> exiled, int roundsPlayed)
        {
            var rules = db.rules;
            var res = new EpilogueResult();
            var events = match.roundEvents.Take(roundsPlayed).ToList();

            // --- 1. теги группы и кто их дал ---
            var tags = new TagSet();
            var personTags = new Dictionary<int, TagSet>();
            foreach (var ch in survivors)
            {
                var t = ch.Tags(rules);
                tags.AddAll(t);
                personTags[ch.playerIndex] = t;
            }
            // кто дал тег: по убыванию вклада (главный — первым)
            List<int> Contributors(params (string tag, float factor)[] parts) =>
                personTags.Select(kv => (idx: kv.Key, v: parts.Sum(p => Math.Max(0, kv.Value.Of(p.tag)) * p.factor)))
                          .Where(x => x.v > 0).OrderByDescending(x => x.v).ThenBy(x => x.idx).Select(x => x.idx).ToList();
            tags.AddAll(match.bunker.tags);
            tags.AddAll(match.catastrophe.tags);
            foreach (var f in match.features) tags.AddAll(f.tags);
            foreach (var e in events) tags.AddAll(e.tags);
            res.groupTags = tags;

            // --- 2. потребности ---
            var needs = rules.baseNeeds.Concat(match.catastrophe.needs).Concat(events.SelectMany(e => e.needs))
                                       .Where(n => match.durationMonths >= n.minMonths).ToList();
            double wSum = 0, wGot = 0;
            foreach (var n in needs)
            {
                double required = n.amount * (n.perPerson ? Math.Max(1, survivors.Count) : 1);
                double have = Math.Max(0, tags.Of(n.tag));
                foreach (var s in n.substitutes ?? new List<Substitute>()) have += Math.Max(0, tags.Of(s.tag)) * s.factor;
                double cov = Math.Min(1.0, have / required);
                if (n.requiresEach != null && n.requiresEach.Any(t => tags.Of(t) < 1)) cov = 0;
                if (n.satisfiedBy != null && tags.Of(n.satisfiedBy) > 0) cov = 1;
                wSum += n.weight; wGot += n.weight * cov;

                var kind = cov >= 1 ? FactKind.NeedMet : cov >= 0.5 ? FactKind.NeedPartial : FactKind.NeedFailed;
                var fact = new EpilogueFact
                {
                    kind = kind, sourceId = n.id ?? n.tag, tag = n.tag, coverage = (float)cov,
                    text = kind == FactKind.NeedMet ? n.ok : n.fail,
                    impact = (float)(n.weight * cov),
                };
                var parts = new List<(string, float)> { (n.tag, 1f) };
                foreach (var s in n.substitutes ?? new List<Substitute>()) parts.Add((s.tag, s.factor));
                if (n.satisfiedBy != null) parts.Add((n.satisfiedBy, 100f));
                fact.contributors = Contributors(parts.ToArray());
                if (fact.contributors.Count > 0)
                {
                    var top = personTags[fact.contributors[0]];
                    fact.mainTag = parts.OrderByDescending(pt => Math.Max(0, top.Of(pt.Item1)) * pt.Item2).First().Item1;
                }
                res.facts.Add(fact);
            }
            res.needsScore = wSum > 0 ? (float)(100.0 * wGot / wSum) : 100f;
            // impact потребностей переводим в процентные пункты итога
            foreach (var f in res.facts) f.impact = wSum > 0 ? (float)(100.0 * f.impact / wSum) : 0;

            // --- 3. угрозы ---
            var threats = rules.baseThreats.Concat(match.catastrophe.threats).Concat(events.SelectMany(e => e.threats));
            float penalty = 0;
            foreach (var t in threats)
            {
                int amount = Math.Max(0, tags.Of(t.tag) - t.tolerance);
                if (t.with != null) amount *= Math.Max(0, tags.Of(t.with));
                if (amount <= 0) continue;
                float p = Math.Min(t.max, t.weight * amount);
                penalty += p;
                var fact = new EpilogueFact { kind = FactKind.Threat, sourceId = t.id ?? t.tag, tag = t.tag, text = t.text, impact = -p };
                fact.contributors = Contributors((t.tag, 1f));
                res.facts.Add(fact);
            }
            res.threatPenalty = penalty;
            res.survival = (int)Math.Round(Math.Max(0, Math.Min(100, res.needsScore - penalty)));
            res.groupSurvived = res.survival >= rules.winThreshold;

            // --- 5. изгнанные ---
            var rng = new Rng(match.seed ^ 0xE91E06EUL);
            foreach (var ch in exiled)
            {
                var t = ch.Tags(rules);
                int chance = match.catastrophe.outside.baseChance;
                foreach (var kv in match.catastrophe.outside.tagBonus) chance += kv.Value * Math.Max(0, t.Of(kv.Key));
                chance = Math.Max(0, Math.Min(95, chance));
                res.exiled.Add(new ExileFate { playerIndex = ch.playerIndex, chance = chance, survived = rng.Range(1, 100) <= chance });
            }

            // самые значимые факты — первыми (рассказчику проще выбрать главное)
            res.facts = res.facts.OrderByDescending(f => f.kind == FactKind.Threat || f.kind == FactKind.NeedFailed)
                                 .ThenByDescending(f => Math.Abs(f.impact)).ToList();
            return res;
        }
    }
}
