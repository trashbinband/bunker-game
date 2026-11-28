using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Bunker.Data
{
    /// <summary>
    /// Загружает контент из папки (в Unity — StreamingAssets/Content).
    /// Структура: tags.json, rules.json, catastrophes.json, bunkers.json, features.json,
    /// events.json, actions.json, Cards/*.json (массивы карт любых категорий).
    /// </summary>
    public static class ContentLoader
    {
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() },
            Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
            MissingMemberHandling = MissingMemberHandling.Error,   // опечатка в поле — ошибка, а не тишина
        };

        public static ContentDb LoadFromDirectory(string dir)
        {
            var files = new Dictionary<string, string>();
            foreach (var path in Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories))
                files[Path.GetRelativePath(dir, path).Replace('\\', '/')] = File.ReadAllText(path);
            return LoadFromFiles(files);
        }

        /// <summary>Загрузка из набора «путь → текст» (удобно для тестов и модов).</summary>
        public static ContentDb LoadFromFiles(IDictionary<string, string> files)
        {
            var db = new ContentDb();
            foreach (var kv in files.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var name = kv.Key; var json = kv.Value;
                try
                {
                    switch (name)
                    {
                        case "tags.json": AddAll(db.tags, Parse<List<TagDef>>(json), t => t.id, name); break;
                        case "rules.json": db.rules = Parse<RulesDef>(json); break;
                        case "narration.json": db.narration = Parse<Bunker.Narration.NarrationDef>(json); break;
                        case "catastrophes.json": AddAll(db.catastrophes, Parse<List<CatastropheDef>>(json), c => c.id, name); break;
                        case "bunkers.json": AddAll(db.bunkers, Parse<List<BunkerDef>>(json), b => b.id, name); break;
                        case "features.json": AddAll(db.features, Parse<List<BunkerFeatureDef>>(json), f => f.id, name); break;
                        case "events.json": AddAll(db.events, Parse<List<RoundEventDef>>(json), e => e.id, name); break;
                        case "actions.json": AddAll(db.actions, Parse<List<ActionCardDef>>(json), a => a.id, name); break;
                        default:
                            if (name.StartsWith("Cards/", StringComparison.Ordinal))
                                AddAll(db.cards, Parse<List<CardDef>>(json), c => c.id, name);
                            break; // прочие файлы (например, локализация) игнорируем
                    }
                }
                catch (JsonException e)
                {
                    throw new ContentException($"{name}: {e.Message}", e);
                }
            }
            return db;
        }

        static T Parse<T>(string json) => JsonConvert.DeserializeObject<T>(json, Settings);

        static void AddAll<T>(Dictionary<string, T> dict, List<T> items, Func<T, string> id, string file)
        {
            foreach (var item in items)
            {
                var key = id(item);
                if (string.IsNullOrEmpty(key)) throw new ContentException($"{file}: запись без id");
                if (dict.ContainsKey(key)) throw new ContentException($"{file}: повторяется id '{key}'");
                dict[key] = item;
            }
        }
    }

    public class ContentException : Exception
    {
        public ContentException(string msg, Exception inner = null) : base(msg, inner) { }
    }
}
