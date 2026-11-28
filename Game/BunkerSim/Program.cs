// Симулятор баланса: тысячи случайных партий по каждой паре «катастрофа × бункер».
// Сравнивает случайный выбор выживших с «умным» (жадным) — разрыв показывает, важны ли решения игроков.
//
// Запуск:  dotnet run --project Game/BunkerSim -- [папка_контента] [партий] [игроков]
//          dotnet run --project Game/BunkerSim -- Game/Content 1000 10 --sample   (+ пример одной партии)
using Bunker.Data;
using Bunker.Gameplay;
using Bunker.Scoring;
using Bunker.Narration;

var dir = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : FindContent();
int games = args.Length > 1 && int.TryParse(args[1], out var g) ? g : 1000;
int playersN = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 10;
bool sample = args.Contains("--sample");

var db = ContentLoader.LoadFromDirectory(dir);
var errors = ContentValidator.Validate(db);
if (errors.Count > 0)
{
    Console.WriteLine($"Контент с ошибками ({errors.Count}):");
    foreach (var e in errors) Console.WriteLine("  - " + e);
    return 1;
}
Console.WriteLine($"Контент: {db.cards.Count} карт, {db.catastrophes.Count} катастроф, {db.bunkers.Count} бункера, {db.events.Count} событий");
Console.WriteLine($"Партий на пару: {games}, игроков: {playersN}, мест: {db.rules.seats[playersN.ToString()]}\n");

var names = Enumerable.Range(1, playersN).Select(i => $"Игрок {i}").ToList();
Console.WriteLine($"{"Катастрофа",-30} {"Бункер",-34} │ {"случайно: ср / побед",-22} │ {"лучший: ср / побед",-20} │ разрыв");
Console.WriteLine(new string('─', 126));

var tagImpact = new Dictionary<string, (double sum, int n)>();
foreach (var cat in db.catastrophes.Values.OrderBy(c => c.id))
foreach (var bunker in db.bunkers.Values.OrderBy(b => b.id))
{
    var rnd = new List<int>(); var best = new List<int>();
    for (int i = 0; i < games; i++)
    {
        ulong seed = (ulong)(i * 7919 + 17);
        var m = MatchSetup.Create(db, seed, names, cat.id, bunker.id);
        int rounds = m.roundEvents.Count;

        // случайный выбор
        var shuffled = m.players.ToList();
        new Rng(seed * 31).Shuffle(shuffled);
        var surv = shuffled.Take(m.seats).ToList();
        rnd.Add(SurvivalCalculator.Calculate(db, m, surv, shuffled.Skip(m.seats).ToList(), rounds).survival);

        // жадный выбор: по одному добавляем того, кто сильнее всего поднимает итог
        var chosen = new List<Character>(); var pool = m.players.ToList();
        while (chosen.Count < m.seats)
        {
            Character pick = null; int bestScore = -1;
            foreach (var c in pool)
            {
                var trial = chosen.Append(c).ToList();
                int s = SurvivalCalculator.Calculate(db, m, trial, Array.Empty<Character>(), rounds).survival;
                if (s > bestScore) { bestScore = s; pick = c; }
            }
            chosen.Add(pick); pool.Remove(pick);
        }
        var bestRes = SurvivalCalculator.Calculate(db, m, chosen, pool, rounds);
        best.Add(bestRes.survival);

        foreach (var f in bestRes.facts.Where(f => f.kind == FactKind.Threat))
        {
            tagImpact.TryGetValue(f.sourceId, out var v);
            tagImpact[f.sourceId] = (v.sum + f.impact, v.n + 1);
        }
    }
    int th = db.rules.winThreshold;
    string Fmt(List<int> xs) => $"{xs.Average(),5:F1}% / {100.0 * xs.Count(x => x >= th) / xs.Count,5:F1}%";
    Console.WriteLine($"{cat.name.Get("ru"),-30} {bunker.name.Get("ru"),-34} │ {Fmt(rnd),-22} │ {Fmt(best),-20} │ {best.Average() - rnd.Average(),5:F1}");
}

Console.WriteLine("\nУгрозы, которые остаются даже при лучшем выборе (средний штраф, как часто):");
foreach (var kv in tagImpact.OrderBy(k => k.Value.sum / Math.Max(1, k.Value.n)))
    Console.WriteLine($"  {kv.Key,-16} {kv.Value.sum / kv.Value.n,6:F1}   в {kv.Value.n} партиях");

if (sample) PrintSample(db, names);
foreach (var a in args.Where(a => a.StartsWith("--story=")))
    PrintStory(db, names, ulong.Parse(a.Substring(8)));
return 0;

static void PrintSample(ContentDb db, List<string> names)
{
    var m = MatchSetup.Create(db, 42, names);
    Console.WriteLine($"\n═══ Пример партии (seed 42) ═══\n{m.catastrophe.name.Get("ru")}: {m.catastrophe.intro.Get("ru")}");
    Console.WriteLine($"Срок: {m.durationMonths} мес. Бункер: {m.bunker.name.Get("ru")}; особенности: {string.Join(", ", m.features.Select(f => f.name.Get("ru")))}");
    Console.WriteLine($"Мест: {m.seats}\n");
    foreach (var c in m.players) Console.WriteLine("  " + c);
    Console.WriteLine("\nСобытия раундов:");
    for (int i = 0; i < m.roundEvents.Count; i++) Console.WriteLine($"  {i + 1}. {m.roundEvents[i].text.Get("ru")}");

    var surv = m.players.Take(m.seats).ToList(); var ex = m.players.Skip(m.seats).ToList();
    var r = SurvivalCalculator.Calculate(db, m, surv, ex, m.roundEvents.Count);
    Console.WriteLine($"\nОстались: {string.Join(", ", surv.Select(s => s.playerName))}");
    Console.WriteLine($"Выживание: {r.survival}% (потребности {r.needsScore:F0}, штрафы −{r.threatPenalty:F0}) → {(r.groupSurvived ? "ГРУППА ВЫЖИЛА" : "ГРУППА ПОГИБЛА")}");
    foreach (var f in r.facts)
    {
        var who = f.contributors.Count > 0 ? $"  [{string.Join(", ", f.contributors.Select(i => m.players[i].playerName))}]" : "";
        Console.WriteLine($"  {f.kind,-12} {f.impact,6:F1}  {f.text.Get("ru")}{who}");
    }
    Console.WriteLine("Изгнанные:");
    foreach (var e in r.exiled) Console.WriteLine($"  {m.players[e.playerIndex].playerName}: шанс {e.chance}% → {(e.survived ? "выжил" : "погиб")}");
}

static void PrintStory(ContentDb db, List<string> names, ulong seed)
{
    var m = MatchSetup.Create(db, seed, names);
    // случайная группа выживших (как будто игроки голосовали наугад)
    var chosen = new List<Character>(); var pool = m.players.ToList();
    var rng = new Rng(seed * 13);
    while (chosen.Count < m.seats) { var c = rng.Pick(pool); chosen.Add(c); pool.Remove(c); }
    var r = SurvivalCalculator.Calculate(db, m, chosen, pool, m.roundEvents.Count);
    var story = new TemplateNarrator().Tell(db, m, chosen, r, "ru");
    Console.WriteLine($"\n═══ ЭПИЛОГ (seed {seed}, {m.catastrophe.name.Get("ru")}, {r.survival}%) ═══");
    foreach (var p in story.paragraphs) Console.WriteLine($"\n— {p.label} —\n{p.text}");
    Console.WriteLine($"\n{story.verdict}\n\nТе, кого выставили за дверь:");
    foreach (var e in story.exiles) Console.WriteLine("  • " + e);
}

static string FindContent()
{
    var d = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (d != null)
    {
        var c = Path.Combine(d.FullName, "Game", "Content");
        if (Directory.Exists(c)) return c;
        if (Directory.Exists(Path.Combine(d.FullName, "Content"))) return Path.Combine(d.FullName, "Content");
        d = d.Parent;
    }
    throw new DirectoryNotFoundException("Не найдена папка Game/Content");
}
