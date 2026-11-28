using System;
using System.Collections.Generic;
using System.Linq;
using Bunker.Data;

namespace Bunker.Gameplay
{
    /// <summary>Всё, что определяется в начале партии: катастрофа, бункер, персонажи, порядок событий.</summary>
    public class Match
    {
        public ulong seed;
        public CatastropheDef catastrophe;
        public int durationMonths;
        public BunkerDef bunker;
        public List<BunkerFeatureDef> features = new List<BunkerFeatureDef>();
        public List<Character> players = new List<Character>();
        public int seats;
        /// <summary>События по раундам: [0] — первый раунд.</summary>
        public List<RoundEventDef> roundEvents = new List<RoundEventDef>();
    }

    public static class MatchSetup
    {
        public const int ActionCardsPerPlayer = 2;

        public static Match Create(ContentDb db, ulong seed, IReadOnlyList<string> playerNames,
                                   string catastropheId = null, string bunkerId = null)
        {
            int n = playerNames.Count;
            if (!db.rules.seats.TryGetValue(n.ToString(), out var seats))
                throw new ArgumentException($"Нет правила мест для {n} игроков");

            var rng = new Rng(seed);
            var m = new Match { seed = seed, seats = seats };

            m.catastrophe = catastropheId != null ? db.catastrophes[catastropheId]
                                                  : rng.Pick(db.catastrophes.Values.OrderBy(c => c.id).ToList());
            m.durationMonths = rng.Range(m.catastrophe.durationMonths);
            m.bunker = bunkerId != null ? db.bunkers[bunkerId] : rng.Pick(db.bunkers.Values.OrderBy(b => b.id).ToList());

            var featurePool = db.features.Values.OrderBy(f => f.id).ToList();
            int fc = Math.Min(rng.Range(m.bunker.featureCount), featurePool.Count);
            for (int i = 0; i < fc; i++)
            {
                var f = rng.PickWeighted(featurePool, x => x.weight);
                featurePool.Remove(f); m.features.Add(f);
            }

            // персонажи: профессии не повторяются, остальное может совпадать
            var usedProfessions = new HashSet<string>();
            var actionPool = db.actions.Values.OrderBy(a => a.id).ToList();
            for (int i = 0; i < n; i++)
            {
                var ch = new Character
                {
                    playerIndex = i, playerName = playerNames[i],
                    sex = rng.Range(0, 1) == 0 ? Sex.Male : Sex.Female,
                };
                ch.age = (rng.Range(db.rules.biology.age) + rng.Range(db.rules.biology.age)) / 2;
                foreach (CardCategory cat in Enum.GetValues(typeof(CardCategory)))
                {
                    var pool = db.CardsOf(cat).Where(c => c.sex == null || c.sex == ch.SexId).OrderBy(c => c.id).ToList();
                    if (cat == CardCategory.Profession)
                    {
                        var free = pool.Where(c => !usedProfessions.Contains(c.id)).ToList();
                        if (free.Count > 0) pool = free;
                    }
                    var def = rng.PickWeighted(pool, c => c.weight);
                    if (cat == CardCategory.Profession) usedProfessions.Add(def.id);
                    ch.cards[cat] = Deal(def, rng);
                }
                for (int a = 0; a < ActionCardsPerPlayer && actionPool.Count > 0; a++)
                    ch.actions.Add(rng.PickWeighted(actionPool, x => x.weight));
                m.players.Add(ch);
            }

            // события: по одному на раунд с изгнанием, без повторов
            int rounds = n - seats;
            var events = m.catastrophe.events.Select(id => db.events[id]).ToList();
            var firstOk = events.Where(e => !e.notFirstRound).ToList();
            var first = rng.Pick(firstOk);
            m.roundEvents.Add(first);
            var rest = events.Where(e => e != first).ToList();
            rng.Shuffle(rest);
            for (int r = 1; r < rounds && rest.Count > 0; r++) { m.roundEvents.Add(rest[0]); rest.RemoveAt(0); }
            return m;
        }

        static DealtCard Deal(CardDef def, Rng rng)
        {
            var d = new DealtCard { def = def };
            if (def.levels != null && def.levels.Count > 0) d.level = rng.PickWeighted(def.levels, l => l.weight);
            if (def.@params != null)
                foreach (var p in def.@params.OrderBy(k => k.Key, StringComparer.Ordinal)) d.values[p.Key] = rng.Range(p.Value);
            return d;
        }
    }
}
