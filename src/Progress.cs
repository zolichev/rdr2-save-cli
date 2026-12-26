using System.Text.Json.Nodes;

static class Progress
{
    // Match explicit identifiers only. Account statistics can describe a different time or platform.
    public static object Review(State state, string sha256, string file, string? output)
    {
        var root = Json.Read(file);
        var target = root["result"]?.AsObject() ?? root;
        var available = state.Fields.Values;
        var additions = new Dictionary<string,int>();
        var conflicts = new List<object>();
        var unmatched = new List<string>();
        var counts = new Dictionary<string,int>();
        void Consider(string key, int wanted, int max)
        {
            if (wanted < 0 || wanted > max) throw new InvalidDataException($"Invalid target for {key}");
            if (!available.TryGetValue(key,out var found) || found is not int current)
            {
                unmatched.Add(key);
                return;
            }
            if (current < wanted) additions.Add(key,wanted);
            else if (current > wanted) conflicts.Add(new { key, current, wanted });
        }
        if (target["challengeRanks"] is JsonObject ranks)
            foreach (var (name,n) in ranks)
                Consider("challenges."+name.ToUpperInvariant(),n!.GetValue<int>(),10);
        if (target["cigCards"] is JsonArray cards)
            foreach (string key in cards.Select(n=>n!.GetValue<string>()).Distinct())
                Consider("cards."+key,1,1);
        if (target["challengeRanks"]==null && target["cigCards"]==null && target["animals"]==null)
            throw new InvalidDataException("Expected challengeRanks, cigCards or animals from a Rockstar progression document.");
        var differences = new List<object>();
        if (target["animals"] is JsonArray animals)
            foreach (var animal in animals)
            {
                string name = animal!["name"]!.GetValue<string>();
                foreach (string metric in new[]{"killed","cooked","skinned","plucked","collected","tracked"})
                {
                    if (animal[metric]==null) continue;
                    string path = $"animals.{name}.{metric.ToUpperInvariant()}";
                    if (!available.TryGetValue(path,out var v)) continue;
                    int wanted=animal[metric]!.GetValue<int>();
                    if ((int)v!=wanted) differences.Add(new { path,current=v,wanted });
                }
            }
        foreach (var (id,value) in available)
        {
            if (value is not true && !(id.StartsWith("cards.") && value is 1)) continue;
            var parts=id.Split('.');
            string group=parts[0]=="book" ? parts[1]+"."+parts[^1] : parts[0];
            counts[group]=counts.GetValueOrDefault(group)+1;
        }
        if (output!=null)
        {
            var patch = new {format="rdr2-patch/v1",sourceSha256=sha256,values=new {fields=additions}};
            Program.WriteNew(output,System.Text.Encoding.UTF8.GetBytes(Json.Text(patch)));
        }
        return new { sha256,output,counts,additions,conflicts,unmatched,
            animalCounterDifferences=differences, partialChallenges=target["challengeProgress"]?.AsArray()
                .Where(n=>n?["goalProgress"]?.GetValue<int>() is >0 and <100) };
    }
}
