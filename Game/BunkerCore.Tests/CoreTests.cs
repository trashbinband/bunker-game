using Bunker.Data;
using Bunker.Gameplay;
using Bunker.Scoring;
using Bunker.Narration;
using Xunit;

public class CoreTests
{
    static readonly string ContentDir = FindContent();
    static ContentDb Db() => ContentLoader.LoadFromDirectory(ContentDir);
    static readonly List<string> Names = Enumerable.Range(1, 10).Select(i => $"P{i}").ToList();

    static string FindContent()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Content"))) d = d.Parent;
        return Path.Combine(d!.FullName, "Content");
    }

    [Fact]
    public void Content_IsValid()
    {
        var errors = ContentValidator.Validate(Db());
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void Validator_CatchesUnknownTag()
    {
        var db = Db();
        db.cards["prof_surgeon"].tags["medicne"] = 1; // опечатка
        Assert.Contains(ContentValidator.Validate(db), e => e.Contains("medicne"));
    }

    [Fact]
    public void Loader_RejectsUnknownField()
    {
        var files = Directory.GetFiles(ContentDir, "*.json", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(ContentDir, p).Replace('\\', '/'), File.ReadAllText);
        files["Cards/extra.json"] = "[{\"id\":\"x\",\"category\":\"hobby\",\"name\":{\"ru\":\"X\"},\"tgas\":{}}]";
        Assert.Throws<ContentException>(() => ContentLoader.LoadFromFiles(files));
    }

    [Fact]
    public void SameSeed_GivesSameMatch()
    {
        var db = Db();
        var a = MatchSetup.Create(db, 12345, Names);
        var b = MatchSetup.Create(db, 12345, Names);
        Assert.Equal(a.catastrophe.id, b.catastrophe.id);
        Assert.Equal(a.durationMonths, b.durationMonths);
        Assert.Equal(a.players.Select(p => p.ToString()), b.players.Select(p => p.ToString()));
        Assert.Equal(a.roundEvents.Select(e => e.id), b.roundEvents.Select(e => e.id));
    }

    [Fact]
    public void Match_HasOneEventPerRound_AndFirstIsAllowed()
    {
        var db = Db();
        for (ulong s = 0; s < 200; s++)
        {
            var m = MatchSetup.Create(db, s, Names);
            Assert.Equal(Names.Count - m.seats, m.roundEvents.Count);
            Assert.False(m.roundEvents[0].notFirstRound);
            Assert.Equal(m.roundEvents.Count, m.roundEvents.Select(e => e.id).Distinct().Count());
            Assert.Equal(m.players.Count, m.players.Select(p => p.Card(CardCategory.Profession).def.id).Distinct().Count());
        }
    }

    [Fact]
    public void SexRestrictedCards_GoOnlyToThatSex()
    {
        var db = Db();
        for (ulong s = 0; s < 500; s++)
            foreach (var p in MatchSetup.Create(db, s, Names).players)
                foreach (var c in p.cards.Values)
                    Assert.True(c.def.sex == null || c.def.sex == p.SexId, $"{c.def.id} выпала персонажу пола {p.SexId}");
    }

    // ---------- расчёт выживания на ручных персонажах ----------

    static Character Person(ContentDb db, int idx, Sex sex, int age, params string[] cardIds)
    {
        var ch = new Character { playerIndex = idx, playerName = $"P{idx + 1}", sex = sex, age = age };
        foreach (var id in cardIds)
        {
            var def = db.cards[id];
            ch.cards[def.category] = new DealtCard { def = def, level = def.levels?.FirstOrDefault() };
        }
        return ch;
    }

    static Match FixedMatch(ContentDb db, int months)
    {
        var m = MatchSetup.Create(db, 1, Names, "cat_nuclear", "bunker_7");
        m.durationMonths = months;
        m.features.Clear();
        return m;
    }

    static EpilogueFact Fertility(EpilogueResult r) => r.facts.Single(f => f.sourceId == "fertility");

    [Fact]
    public void Fertility_NeedsManAndWoman()
    {
        var db = Db(); var m = FixedMatch(db, 36);
        var twoWomen = new[] { Person(db, 0, Sex.Female, 25), Person(db, 1, Sex.Female, 30) };
        var couple = new[] { Person(db, 0, Sex.Female, 25), Person(db, 1, Sex.Male, 30) };
        Assert.Equal(FactKind.NeedFailed, Fertility(SurvivalCalculator.Calculate(db, m, twoWomen, new Character[0], 0)).kind);
        Assert.Equal(FactKind.NeedMet, Fertility(SurvivalCalculator.Calculate(db, m, couple, new Character[0], 0)).kind);
    }

    [Fact]
    public void Infertility_CancelsFertility()
    {
        var db = Db(); var m = FixedMatch(db, 36);
        var couple = new[] { Person(db, 0, Sex.Female, 25, "health_infertile"), Person(db, 1, Sex.Male, 30) };
        Assert.Equal(FactKind.NeedFailed, Fertility(SurvivalCalculator.Calculate(db, m, couple, new Character[0], 0)).kind);
    }

    [Fact]
    public void Pregnancy_SatisfiesFertility()
    {
        var db = Db(); var m = FixedMatch(db, 36);
        var group = new[] { Person(db, 0, Sex.Female, 30, "secret_pregnant"), Person(db, 1, Sex.Female, 60) };
        Assert.Equal(FactKind.NeedMet, Fertility(SurvivalCalculator.Calculate(db, m, group, new Character[0], 0)).kind);
    }

    [Fact]
    public void ShortCatastrophe_IgnoresLongTermNeeds()
    {
        var db = Db(); var m = FixedMatch(db, 6);
        var r = SurvivalCalculator.Calculate(db, m, new[] { Person(db, 0, Sex.Male, 30) }, new Character[0], 0);
        Assert.DoesNotContain(r.facts, f => f.sourceId == "fertility" || f.sourceId == "psychology");
    }

    [Fact]
    public void Surgeon_RaisesSurvival_AndIsCredited()
    {
        var db = Db(); var m = FixedMatch(db, 24);
        var without = new[] { Person(db, 0, Sex.Male, 30, "prof_unemployed"), Person(db, 1, Sex.Female, 30, "prof_lawyer") };
        var with = new[] { Person(db, 0, Sex.Male, 30, "prof_surgeon"), Person(db, 1, Sex.Female, 30, "prof_lawyer") };
        var a = SurvivalCalculator.Calculate(db, m, without, new Character[0], 0);
        var b = SurvivalCalculator.Calculate(db, m, with, new Character[0], 0);
        Assert.True(b.survival > a.survival);
        var med = b.facts.Single(f => f.sourceId == "medicine");
        Assert.Equal(FactKind.NeedMet, med.kind);
        Assert.Contains(0, med.contributors);
    }

    [Fact]
    public void Claustrophobia_HurtsOnlyInCrampedBunker()
    {
        var db = Db();
        var group = new[] { Person(db, 0, Sex.Male, 30, "phobia_claustro") };
        var school = MatchSetup.Create(db, 1, Names, "cat_nuclear", "bunker_school"); school.features.Clear();
        var bunker7 = FixedMatch(db, 24);
        Assert.Contains(SurvivalCalculator.Calculate(db, school, group, new Character[0], 0).facts, f => f.sourceId == "claustrophobia");
        Assert.DoesNotContain(SurvivalCalculator.Calculate(db, bunker7, group, new Character[0], 0).facts, f => f.sourceId == "claustrophobia");
    }

    [Fact]
    public void Survival_IsAlwaysInRange_AndExileFatesAreDeterministic()
    {
        var db = Db();
        for (ulong s = 0; s < 300; s++)
        {
            var m = MatchSetup.Create(db, s, Names);
            var surv = m.players.Take(m.seats).ToList(); var ex = m.players.Skip(m.seats).ToList();
            var r1 = SurvivalCalculator.Calculate(db, m, surv, ex, m.roundEvents.Count);
            var r2 = SurvivalCalculator.Calculate(db, m, surv, ex, m.roundEvents.Count);
            Assert.InRange(r1.survival, 0, 100);
            Assert.Equal(r1.exiled.Select(e => e.survived), r2.exiled.Select(e => e.survived));
        }
    }

    // ---------- рассказчик на шаблонах ----------

    static (Match, List<Character>, EpilogueResult) Played(ContentDb db, ulong seed)
    {
        var m = MatchSetup.Create(db, seed, Names);
        var surv = m.players.Take(m.seats).ToList();
        var r = SurvivalCalculator.Calculate(db, m, surv, m.players.Skip(m.seats).ToList(), m.roundEvents.Count);
        return (m, surv, r);
    }

    [Fact]
    public void Story_IsDeterministic_AndHasNoUnfilledPlaceholders()
    {
        var db = Db();
        for (ulong s = 0; s < 300; s++)
        {
            var (m, surv, r) = Played(db, s);
            var a = new TemplateNarrator().Tell(db, m, surv, r, "ru");
            var b = new TemplateNarrator().Tell(db, m, surv, r, "ru");
            var all = string.Join("\n", a.paragraphs.Select(p => p.label + " " + p.text).Append(a.verdict).Concat(a.exiles));
            Assert.Equal(all, string.Join("\n", b.paragraphs.Select(p => p.label + " " + p.text).Append(b.verdict).Concat(b.exiles)));
            Assert.DoesNotContain("{", all);
            Assert.DoesNotContain("}", all);
            Assert.Equal(r.exiled.Count, a.exiles.Count);
            Assert.False(string.IsNullOrWhiteSpace(a.verdict));
        }
    }

    [Fact]
    public void Story_MentionsAllSurvivorsInIntro_AndCreditsSurgeon()
    {
        var db = Db(); var m = FixedMatch(db, 24);
        var surgeon = Person(db, 0, Sex.Female, 40, "prof_surgeon");
        var group = new List<Character> { surgeon, Person(db, 1, Sex.Male, 30, "prof_lawyer") };
        var r = SurvivalCalculator.Calculate(db, m, group, new Character[0], 0);
        var story = new TemplateNarrator { cardLineChance = 0 }.Tell(db, m, group, r, "ru");
        Assert.Contains("P1 (хирург)", story.paragraphs[0].text);
        Assert.Contains("P2 (юрист)", story.paragraphs[0].text);
        // фраза про медицину должна быть в женском роде, если упоминает хирурга
        var all = string.Join(" ", story.paragraphs.Select(p => p.text));
        if (all.Contains("P1 (хирург) лечил")) Assert.Contains("P1 (хирург) лечила", all);
    }

    [Fact]
    public void CardNames_FollowOwnerSex()
    {
        var db = Db();
        var man = Person(db, 0, Sex.Male, 30, "prof_nurse", "secret_convict");
        var woman = Person(db, 1, Sex.Female, 30, "prof_nurse", "secret_convict");
        Assert.StartsWith("Медбрат", man.Card(CardCategory.Profession).Title("ru", man.sex));
        Assert.StartsWith("Медсестра", woman.Card(CardCategory.Profession).Title("ru", woman.sex));
        Assert.Equal("Отсидела срок", woman.Card(CardCategory.Secret).Title("ru", woman.sex));
        Assert.Contains("Медбрат", man.ToString());
    }

    [Fact]
    public void Story_NeverSaysSomeoneFromGroup_AndUsesFemaleProfession()
    {
        var db = Db();
        for (ulong s = 0; s < 300; s++)
        {
            var (m, surv, r) = Played(db, s);
            var story = new TemplateNarrator().Tell(db, m, surv, r, "ru");
            var all = string.Join(" ", story.paragraphs.Select(p => p.text).Append(story.verdict).Concat(story.exiles));
            Assert.DoesNotContain("кто-то из группы", all);
            foreach (var p in m.players.Where(p => p.sex == Sex.Female && p.Card(CardCategory.Profession).def.id == "prof_nurse"))
                Assert.DoesNotContain($"{p.playerName} (медбрат)", all);
        }
    }

    [Fact]
    public void WaterFromCanister_DoesNotTalkAboutFilters()
    {
        var db = Db();
        var m = MatchSetup.Create(db, 1, Names, "cat_pandemic", "bunker_7"); // в пандемии фильтры не упоминаются сами по себе
        m.durationMonths = 24; m.features.Clear();
        m.bunker = new BunkerDef { id = "test", name = new LocText { ["ru"] = "Тест" }, tags = new TagSet { ["food"] = 5 } };
        var keeper = Person(db, 0, Sex.Female, 30, "prof_lawyer", "bag_water");
        var r = SurvivalCalculator.Calculate(db, m, new[] { keeper }, new Character[0], 0);
        var water = r.facts.Single(f => f.sourceId == "water");
        Assert.Equal("water", water.mainTag);
        for (ulong seed = 0; seed < 30; seed++)
        {
            m.seed = seed;
            var story = new TemplateNarrator { cardLineChance = 0 }.Tell(db, m, new[] { keeper }, r, "ru");
            var text = string.Join(" ", story.paragraphs.Skip(1).Select(p => p.text)).ToLowerInvariant();
            Assert.DoesNotContain("фильтр", text);
            Assert.DoesNotContain("насос", text);
        }
    }
}
