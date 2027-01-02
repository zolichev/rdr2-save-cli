using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Slot;

static class Json
{
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };
    public static string Text(object o) => JsonSerializer.Serialize(o, Options);
    public static JsonObject Node(object o) => JsonSerializer.SerializeToNode(o, Options)!.AsObject();
    public static JsonArray Array(object o) => JsonSerializer.SerializeToNode(o, Options)!.AsArray();
    public static JsonObject Read(string path)
    {
        if (new FileInfo(path).Length > 32*1024*1024) throw new InvalidDataException("JSON too large.");
        var doc = JsonNode.Parse(File.ReadAllText(path, new UTF8Encoding(false, true)),
            documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
        return doc?.AsObject() ?? throw new InvalidDataException("Expected a JSON object.");
    }
}

static class Program
{
    const string Full = "rdr2-save/v1", Patch = "rdr2-patch/v1";
    const string Usage = """
        rdr2-save 1.4.0 | PC Story Mode | all successful commands return JSON
        quests SAVE [CODE|KIND] | quest-diff SAVE OTHER
        quest-plan SAVE DONOR CODE | quest-import SAVE DONOR CODE NEW_SAVE (experimental, RCAL11 or RRTL1)
        info SAVE | verify SAVE | missions SAVE [CODE|KIND] | encounters SAVE | catalog
        compare SAVE TARGET.json | rank DIRECTORY TARGET.json [story]
        fields SAVE [PREFIX] | stats SAVE | inventory SAVE | sections SAVE [NAME]
        supplies SAVE | weapons SAVE | map SAVE | position SAVE | patch keys: addItems, revealMap, revealEmmet, position (experimental)
        weapon-plan SAVE DONOR CODE | weapon-import SAVE DONOR CODE NEW_SAVE (experimental)
        review SAVE ROCKSTAR.json [NEW_PATCH.json]
        section-export SAVE NAME NEW.json | section-plan SAVE SECTION.json | section-import SAVE SECTION.json NEW_SAVE
        export SAVE OUTPUT.json | validate EXPORT.json | import EXPORT.json NEW_SAVE
        plan SAVE PATCH.json | apply SAVE PATCH.json NEW_SAVE
        Outputs must be new paths. See README.md and README.ru.md.
        """;
    static byte[] Load(string path)
    {
        if (new FileInfo(path).Length > 16777216) throw new InvalidDataException("Save too large.");
        return File.ReadAllBytes(path);
    }

    public static void WriteNew(string path, byte[] bytes)
    {
        string dest = Path.GetFullPath(path);
        string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(tmp, dest, false);
        }
        finally { File.Delete(tmp); }
    }

    static HashSet<string> Target(string file)
    {
        var obj = Json.Read(file);
        var list = (obj["completedMissions"] ?? obj["result"]?["completedMissions"] ?? obj["snapshot"]?["completedMissions"])
            ?.AsArray() ?? throw new InvalidDataException("Target needs completedMissions.");
        var set = new HashSet<string>();
        foreach (var node in list)
        {
            var code = node?.GetValue<string>()?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code) || !set.Add(code)) throw new InvalidDataException("Empty or duplicate mission code.");
        }
        return set;
    }

    static bool Story(string code) => MissionCatalog.Find(Hashing.Joaat(code))?.Kind == MissionKind.Story;

    static object Rank(Codec codec, string dir, HashSet<string> target, bool prioritizeStory)
    {
        var rows = new List<(int over, int under, int score, object data)>();
        var errors = new List<object>();
        var seen = new Dictionary<string, List<string>>();
        foreach (var path in Directory.EnumerateFiles(dir, "SRDR3*", new EnumerationOptions {
            RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false
        }).Order(StringComparer.Ordinal))
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path), @"^SRDR3[0-9]{4}(\.bak)?$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
            try
            {
                var bytes = Load(path);
                string sha256 = Codec.Digest(bytes);
                if (seen.TryGetValue(sha256, out var aliases)) { aliases.Add(path); continue; }
                var save = codec.Read(bytes);
                var codes = Missions.Read(save).Where(m => (int)m.Medal >= 2).Select(m => m.Code).ToHashSet();
                var missingStory = target.Except(codes).Where(Story).Order().ToArray();
                var extraStory = codes.Except(target).Where(Story).Order().ToArray();
                int missing = target.Except(codes).Count(), extra = codes.Except(target).Count();
                var files = new List<string> { path };
                seen.Add(sha256, files);
                rows.Add((extraStory.Length, missingStory.Length, missing + extra,
                    new { files, sha256, save.Title, score = missing + extra, missing, extra, missingStory, extraStory }));
            }
            catch (Exception ex) { errors.Add(new { path, error = ex.Message }); }
        }
        var ordered = prioritizeStory ? rows.OrderBy(r => r.over).ThenBy(r => r.under).ThenBy(r => r.score)
            : rows.OrderBy(r => r.score);
        return new { targetCount = target.Count, prioritizeStory, matches = ordered.Select(r => r.data), errors };
    }

    static object Run(string[] args)
    {
        if (args is [] or ["--help"] or ["help"] or ["-h"]) return new { usage = Usage };
        if (args is ["--version"]) return new { version = "1.4.0" };
        if (args is ["catalog"]) return MissionCatalog.Codes.Select(State.Describe);
        using var codec = new Codec();
        if (args is ["quests",_] or ["quests",_,_] or ["quest-diff",_,_] or
            ["quest-plan",_,_,_] or ["quest-import",_,_,_,_])
        {
            var source=Load(args[1]);
            var sourceSha256=Codec.Digest(source);
            var save=codec.Read(source);
            var quests=new Quests(save);
            if (args[0]=="quests") return quests.View(sourceSha256,args.ElementAtOrDefault(2));
            var donor=Load(args[2]);
            var donorSha256=Codec.Digest(donor);
            var other=new Quests(codec.Read(donor));
            if (args[0]=="quest-diff") return quests.Diff(other,sourceSha256,donorSha256);
            var changes=quests.Import(other,args[3],sourceSha256);
            var result=codec.Encode(source,save);
            var output=args.ElementAtOrDefault(4);
            if (output!=null) WriteNew(output,result);
            return new { output,sourceSha256,donorSha256,sha256=Codec.Digest(result),bytes=result.Length,changes,
                experimental=true,warning="Partial stage transfer only. Check the log, markers and next interaction in game." };
        }
        if (args is ["weapon-plan",_,_,_] or ["weapon-import",_,_,_,_])
        {
            var source=Load(args[1]);
            var donor=Load(args[2]);
            var sourceSha256=Codec.Digest(source);
            var donorSha256=Codec.Digest(donor);
            var save=codec.Read(source);
            var change=new Loadout(save).ImportWeapon(new Loadout(codec.Read(donor)),args[3],sourceSha256,donorSha256);
            var result=codec.Encode(source,save);
            var output=args.ElementAtOrDefault(4);
            if (output!=null) WriteNew(output,result);
            return new { output,sourceSha256,donorSha256,sha256=Codec.Digest(result),bytes=result.Length,changes=new[]{ change } };
        }
        if (args is ["section-export",_,_,_] or ["section-import",_,_,_] or ["section-plan",_,_])
        {
            var bytes=Load(args[1]);
            var parsed=codec.Read(bytes);
            var hash=Codec.Digest(bytes);
            if (args[0]=="section-export") return new SectionDocument(parsed,hash,args[2]).Export(args[3]);
            var document=Json.Read(args[2]);
            var name=document["section"]?.GetValue<string>() ?? throw new InvalidDataException("Missing section.");
            return new SectionDocument(parsed,hash,name).Import(document,bytes,codec,args.ElementAtOrDefault(3));
        }
        if (args is ["rank", _, _] or ["rank", _, _, "story"])
            return Rank(codec, args[1], Target(args[2]), args.Length == 4);
        if (args is ["import", _, _] or ["validate", _] or ["plan", _, _] or ["apply", _, _, _])
        {
            bool full = args[0] is "import" or "validate";
            var doc = Json.Read(args[full ? 1 : 2]);
            string[] keys = full ? ["format","sourceSha256","originalBase64","snapshot","values"] :
                ["format","sourceSha256","values"];
            if (doc.Count != keys.Length || keys.Any(k => doc[k] == null) ||
                doc["format"]!.GetValue<string>() != (full ? Full : Patch))
                throw new InvalidDataException("Invalid document. Expected " + (full ? Full : Patch) + " with " + string.Join(", ", keys));
            var source = full ? Convert.FromBase64String(doc["originalBase64"]!.GetValue<string>()) : Load(args[1]);
            var sourceSha256 = Codec.Digest(source);
            if (doc["sourceSha256"]!.GetValue<string>() != sourceSha256)
                throw new InvalidDataException("Source SHA-256 mismatch.");
            var model = new State(codec.Read(source));
            if (full && !JsonNode.DeepEquals(doc["snapshot"], Json.Node(model.Snapshot())))
                throw new InvalidDataException("snapshot is read-only. Edit values instead.");
            var values=doc["values"]!.AsObject();
            JsonObject? additions=null;
            bool reveal=false;
            if (!full && values.Remove("addItems",out var items))
                additions=items as JsonObject ?? throw new InvalidDataException("Expected addItems object.");
            if (!full && values.Remove("revealMap",out var flag))
            {
                if (flag?.GetValue<bool>()!=true) throw new InvalidDataException("Expected revealMap: true.");
                reveal=true;
            }
            bool emmet=false;
            if (!full && values.Remove("revealEmmet",out var marker))
            {
                if (marker?.GetValue<bool>()!=true) throw new InvalidDataException("Expected revealEmmet: true.");
                emmet=true;
            }
            JsonObject? position=null;
            if (!full && values.Remove("position",out var coordinates))
                position=coordinates as JsonObject ?? throw new InvalidDataException("Expected position object.");
            var changes = model.Apply(model.Merge(values, full));
            if (emmet) new Quests(model.Save).RevealEmmet(changes);
            if (additions!=null) new Loadout(model.Save).AddItems(additions,sourceSha256,changes);
            if (reveal) Fog.Reveal(model.Save,changes);
            if (position!=null) new PlayerPosition(model.Save).Move(position,changes);
            var result = changes.Count == 0 ? source : codec.Encode(source, model.Save);
            string? output = args[0] is "apply" or "import" ? args[^1] : null;
            if (output != null) WriteNew(output, result);
            return new { output, sourceSha256, sha256 = Codec.Digest(result), bytes = result.Length, changes };
        }
        if (args is not (["info" or "verify" or "missions" or "encounters" or "fields" or "stats" or "inventory" or "sections" or "supplies" or "weapons" or "map" or "position", _]
            or ["missions" or "compare" or "export" or "fields" or "sections" or "review", _, _]
            or ["review", _, _, _]))
            throw new ArgumentException(Usage);

        var input = Load(args[1]);
        var sha256 = Codec.Digest(input);
        var state = new State(codec.Read(input));
        switch (args[0])
        {
            case "review": return Progress.Review(state,sha256,args[2],args.ElementAtOrDefault(3));
            case "fields":
                string prefix = args.ElementAtOrDefault(2) ?? "";
                var fields = state.Fields.Values.Where(kv => kv.Key.StartsWith(prefix,StringComparison.Ordinal))
                    .ToDictionary(kv => kv.Key,kv => new { value=kv.Value, info=state.Fields.Details[kv.Key] });
                return new { sha256,fields,bounties=state.Fields.Bounties };
            case "stats": return new { sha256, stats=state.Fields.StatsView };
            case "supplies": return new { sha256, supplies=new Loadout(state.Save).SupplyList() };
            case "weapons": return new { sha256, weapons=new Loadout(state.Save).WeaponList() };
            case "position": return new PlayerPosition(state.Save).View(sha256);
            case "map": return new { sha256, layers=Fog.View(state.Save) };
            case "inventory": return new { sha256, items=Inventory.Read(state.Save).Select(i => new {
                id=i.Id.ToString("X16"), parent=i.Parent.ToString("X16"), hash=i.Hash.ToString("X8"),
                slot=i.Slot.ToString("X8"), i.Name,i.Title,i.Quantity,i.Kind }) };
            case "sections":
                if (args.Length==2) return new { sha256, sections=state.Save.Sections.Select(s=>new {s.Name,s.PsoSize}) };
                var section = state.Save.Sections.SingleOrDefault(s=>s.Name==args[2]) ?? throw new InvalidDataException("Unknown section");
                var pso = new Pso(state.Save.Body,section);
                return new { sha256,section.Name, blocks=pso.Blocks.Select((b,i)=>new { index=i+1,
                    type=b.StructHash.ToString("X8"), b.Length,
                    dataBase64=Convert.ToBase64String(state.Save.Body,b.Offset,b.Length) }),
                    structs=pso.Structs.Values.ToDictionary(s=>s.Hash.ToString("X8"),s=>new { s.Length,
                        fields=s.Fields.Select(f=>new { hash=f.Hash.ToString("X8"),f.Type,f.Offset,reference=f.Ref.ToString("X8") }) }) };
            case "verify":
                var rebuilt = codec.Encode(input, state.Save);
                if (!rebuilt.AsSpan().SequenceEqual(input))
                    throw new InvalidDataException("Re-encoded save differs from the original.");
                return new { sha256, byteIdentical = true, summary = state.Summary() };
            case "info": return new { sha256, summary = state.Summary() };
            case "missions": return new { sha256, missions = state.MissionsView(args.ElementAtOrDefault(2)) };
            case "encounters": return new { sha256, encounters = state.Beats };
            case "compare":
                var target = Target(args[2]);
                var missing = target.Except(state.Completed).Order().ToArray();
                var extra = state.Completed.Except(target).Order().ToArray();
                return new { sha256, targetCount = target.Count, shared = target.Count - missing.Length,
                    score = missing.Length + extra.Length, missing = missing.Select(State.Describe), extra = extra.Select(State.Describe) };
            default:
                var export = new { format = Full, sourceSha256 = sha256, originalBase64 = input,
                    snapshot = state.Snapshot(), values = state.Values() };
                WriteNew(args[2], Encoding.UTF8.GetBytes(Json.Text(export)));
                return new { output = args[2], sourceSha256 = sha256, summary = state.Summary() };
        }
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try { Console.WriteLine(Json.Text(Run(args))); return 0; }
        catch (Exception ex)
        {
            Console.Error.WriteLine(Json.Text(new { error = ex.Message, type = ex.GetType().Name }));
            return 1;
        }
    }
}
