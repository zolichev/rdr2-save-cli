using System.Text.Json.Nodes;
using Rdr2Save.Core;

namespace Rdr2Save.Core
{
    public static partial class MissionCatalog
    {
        public static IEnumerable<string> Codes => Entries.Select(e => e.Code).Distinct();
    }
}

sealed class State(SaveFile save)
{
    public SaveFile Save => save;
    public readonly GameFields Fields = new(save);
    public readonly IReadOnlyList<MissionEntry> Rows = Missions.Read(save);
    public readonly IReadOnlyList<InventoryItem> Items = Inventory.Stacks(save);
    public readonly long? Cash = Inventory.Read(save).Count(i => i.Hash==Inventory.CashItem && i.Slot==Inventory.Currency)==1
        ? Money.GetCents(save) : null;
    public readonly IReadOnlyList<EncounterEntry>? Beats = Encounters.Read(save);

    public static object Describe(string code)
    {
        var info = MissionCatalog.Find(Hashing.Joaat(code));
        return new { code, info?.Title, info?.Kind, info?.Chapter };
    }

    public IEnumerable<string> Completed => Rows.Where(r => (int)r.Medal >= 2).Select(r => r.Code).Distinct();
    bool Editable(MissionEntry row) => row.HasMedal && row.Objectives.Count != 0 && Rows.Count(r => r.Code == row.Code) == 1;
    bool Editable(InventoryItem item) => item.CountEditable && item.Quantity is >= 1 and <= Inventory.MaxCount
        && Items.Count(i => i.Id == item.Id) == 1;
    static string[] Goals(MissionEntry r) => r.Objectives.Where(g => g.Completed).Select(g => g.Id.ToString("X8")).ToArray();

    public IEnumerable<object> MissionsView(string? filter = null) =>
        Rows.Where(r => filter == null || string.Equals(r.Info?.Kind.ToString() ?? "Unknown", filter, StringComparison.OrdinalIgnoreCase)
            || r.Code.Equals(filter, StringComparison.OrdinalIgnoreCase))
        .Select(r => new {
            r.Index, r.Code, hash = r.Hash.ToString("X8"), r.Title, r.Info?.Kind, r.Info?.Chapter,
            r.Timestamp, result = (int)r.Medal, medal = r.HasMedal ? r.Medal.ToString() : null,
            editable = Editable(r), objectives = r.Objectives.Select(g => new { id = g.Id.ToString("X8"), g.Label, g.Completed })
        });

    public object Summary() => new {
        save.Title, save.Timestamp, cashCents = Cash, honor = Honor.Get(save), honorLimit = Honor.Limit(save),
        records = Rows.Count, completed = Completed.Count(), gold = Rows.Count(r => r.HasMedal && r.Medal == Medal.Gold),
        byKind = Rows.GroupBy(r => r.Info?.Kind.ToString() ?? "Unknown").ToDictionary(g => g.Key, g => g.Count()),
        encounterTypesDone = Beats?.Count(e => e.Done), stacks = Items.Count
    };

    public object Snapshot() => new {
        summary = Summary(), completedMissions = Completed, missions = MissionsView(), encounters = Beats,
        fieldInfo = Fields.Details, bounties = Fields.Bounties,
        inventory = Items.Select(i => new { id = i.Id.ToString("X16"), i.Name, i.Title, i.Kind,
            slot = i.Slot.ToString("X8"), i.Quantity, editable = Editable(i) })
    };

    public JsonObject Values()
    {
        var result = Json.Node(new {
            title = save.Title,
            fields = Fields.Values,
            missions = Rows.Where(Editable).ToDictionary(r => r.Code, Goals),
            stacks = Items.Where(Editable).ToDictionary(i => i.Id.ToString("X16"), i => i.Quantity)
        });
        if (Honor.Get(save) is int honor) result["honor"] = honor;
        if (Cash is long cash) result["cashCents"] = cash;
        return result;
    }

    // Expand a sparse patch against the actual save. A full export must retain all keys.
    public JsonObject Merge(JsonObject changes, bool full)
    {
        var result = Values();
        static void ValidateKeys(JsonObject expected, JsonObject supplied, bool full, string parent)
        {
            foreach (var (key, value) in supplied)
                if (value == null || !expected.ContainsKey(key))
                    throw new InvalidDataException($"Unknown, null or read-only: {parent}{key}");
            if (full && expected.Count != supplied.Count)
                throw new InvalidDataException($"Missing fields in {parent}values.");
        }
        ValidateKeys(result, changes, full, "");
        foreach (var (key, value) in changes)
        {
            if (key is "missions" or "stacks" or "fields")
            {
                var group = result[key]!.AsObject();
                var patch = value!.AsObject();
                ValidateKeys(group, patch, full, key + ".");
                foreach (var (id, change) in patch)
                {
                    group[id] = change!.DeepClone();
                }
            }
            else result[key] = value!.DeepClone();
        }
        return result;
    }

    public List<object> Apply(JsonObject target)
    {
        var original = Values();
        var report = new List<object>();
        bool Changed(string path, JsonNode from, JsonNode to)
        {
            if (JsonNode.DeepEquals(from, to)) return false;
            report.Add(new { path, from, to });
            return true;
        }

        if (Changed("title", original["title"]!, target["title"]!))
        {
            string title = target["title"]!.GetValue<string>();
            if (string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl) || title.Length > 127)
                throw new InvalidDataException("Title must have 1..127 UTF-16 units without controls.");
            save.Title = title;
        }
        if (target["cashCents"] is JsonNode money && Changed("cashCents", original["cashCents"]!, money))
            Money.SetCents(save, money.GetValue<long>());
        if (target["honor"] is JsonNode h && Changed("honor", original["honor"]!, h))
            Honor.Set(save, h.GetValue<int>());

        // Mission checklists may move other records, so consume fixed offsets first.
        foreach (var (key, value) in target["fields"]!.AsObject())
            if (Changed("fields." + key, original["fields"]![key]!, value!))
                Fields.Set(key,value!);

        foreach (var (id, quantity) in target["stacks"]!.AsObject())
            if (Changed("stacks." + id, original["stacks"]![id]!, quantity!))
                Inventory.SetQuantity(save, Items.Single(i => i.Id.ToString("X16") == id), quantity!.GetValue<long>());

        var grades = new Dictionary<string, Medal>();
        foreach (var (code, selection) in target["missions"]!.AsObject().ToList())
        {
            var row = Rows.Single(r => r.Code == code);
            bool gold = selection is JsonValue scalar && scalar.GetValue<string>() == "gold";
            var ids = gold ? row.Objectives.Select(g => g.Id.ToString("X8")).ToArray()
                : selection!.AsArray().Select(n => n?.GetValue<string>() ?? "").ToArray();
            var chosen = row.Objectives.Where(g => ids.Contains(g.Id.ToString("X8"))).Select(g => g.Id).ToArray();
            if (ids.Length != chosen.Length) throw new InvalidDataException($"Unknown or repeated objective in {code}.");
            var normalized = Json.Array(chosen.Select(id => id.ToString("X8")));
            var before = original["missions"]![code]!;
            target["missions"]![code] = normalized;
            if (Changed("missions." + code, before, normalized) || gold && row.Medal != Medal.Gold)
            {
                Missions.SetObjectives(save, row, chosen);
                var grade = Missions.GradeObjectives(chosen.Length, row.Objectives.Count);
                grades.Add(code, grade);
                if (row.Medal != grade)
                    report.Add(new { path = $"medal.{code}", from = row.Medal.ToString(), to = grade.ToString() });
            }
        }

        var after = new State(save);
        var actual = after.Values();
        if (!JsonNode.DeepEquals(target, actual) || Rows.Count != after.Rows.Count ||
            Rows.Any(r => after.Rows[r.Index].Hash != r.Hash || after.Rows[r.Index].Timestamp != r.Timestamp ||
                after.Rows[r.Index].Medal != grades.GetValueOrDefault(r.Code, r.Medal)))
            throw new InvalidDataException("Unexpected change to editable values or mission history.");
        return report;
    }
}
