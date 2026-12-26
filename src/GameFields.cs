using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rdr2Save.Core;

// The schema names are case-sensitive. Item, mission and stat names use lowercase hashes.
sealed class GameFields
{
    static uint Schema(string name) => Hashing.Joaat(Encoding.ASCII.GetBytes(name));
    static string ReadResource(string resource)
    {
        using var r = new StreamReader(typeof(GameFields).Assembly.GetManifestResourceStream(resource)!);
        return r.ReadToEnd();
    }
    static readonly string[] Challenges = ["BAND","EXPL","GAMB","HERB","HORSE","HUNT","SHOT","SURV","WEAP"];
    static readonly string[] Counters = [
        "KILLS","HEADSHOTS","DEATHS","HORSES_BROKEN","FISH_ESCAPED","STOLEN_HORSES_SOLD","STOLEN_WAGONS_SOLD",
        "HORSE_STABLE_VISITS","BATHS_TAKEN","BAR_DRINKS_CONSUMED","BAR_MEALS_CONSUMED","THEATRE_VISITS",
        "SHOWS_SEEN","MEDICINE_ITEMS_USED","DEADEYE_ITEMS_USED","PROVISION_ITEMS_USED","NUM_PEDS_ANTAGONIZED"
    ];
    static readonly string[] AnimalStats = ["KILLED","SKINNED","TRACKED","PLUCKED","COOKED","COLLECTED"];
    static readonly Dictionary<uint,string> Codes = ReadResource("Codes").Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries)
        .Concat(Counters).Concat(AnimalStats).Concat(["GANG_SAVINGS_CASH","HONOR_CURRENT","CAREER_CASH","UNIQUE_BEATS_COMPLETED",
        "COMPLETED","MISSIONS","MISSIONS_CHP1","MISSIONS_CHP2","MISSIONS_CHP3","MISSIONS_CHP4","MISSIONS_CHP5","MISSIONS_CHP6"])
        .Distinct().ToDictionary(n => Hashing.Joaat(n));
    static readonly Dictionary<uint,string> Labels = LoadLabels();
    static Dictionary<uint,string> LoadLabels()
    {
        var labels = new Dictionary<uint,string>();
        string text = ReadResource("Labels");
        foreach (Match m in Regex.Matches(text, "0x([0-9A-Fa-f]{8}), \"([^\"]+)\""))
            labels.TryAdd(Convert.ToUInt32(m.Groups[1].Value,16),m.Groups[2].Value);
        foreach (Match m in Regex.Matches(text, "\"(WEAPON_[A-Z0-9_]+)\""))
            labels[Hashing.Joaat(m.Groups[1].Value)] = m.Groups[1].Value;
        return labels;
    }

    readonly SaveFile save;
    readonly Pso code;
    readonly Dictionary<string,Action<JsonNode>> setters = new();
    public readonly Dictionary<string,object> Values = new();
    public readonly Dictionary<string,object> Details = new();
    public readonly List<object> StatsView = new();
    public readonly Dictionary<string,int> Bounties = new();
    uint Word(int pos) => BinaryPrimitives.ReadUInt32BigEndian(save.Body.AsSpan(pos));
    void Put(int pos, int v) => BinaryPrimitives.WriteInt32BigEndian(save.Body.AsSpan(pos),v);
    static string Label(uint hash) => Labels.GetValueOrDefault(hash) ?? ItemCatalog.Find(hash)?.Text
        ?? ItemCatalog.Find(hash)?.Name ?? hash.ToString("X8");
    public void Set(string key, JsonNode value) => setters[key](value);
    public GameFields(SaveFile s)
    {
        save = s;
        code = new Pso(save.Body, save.Sections[0]);
        AddBook();
        AddItems();
        AddStats();
        AddPlayer();
    }

    void Add(string path, object value, string label, string type, int min, int max, Action<JsonNode> set)
    {
        Values.Add(path, value);
        Details.Add(path, new { label, type, min, max });
        setters.Add(path,set);
    }
    void Number(string path, int pos, string label, int max, int? mirror = null)
    {
        if (Word(pos) > max) return;
        Add(path, (int)Word(pos), label, "integer", 0, max, node => {
            int v = node.GetValue<int>();
            if (v < 0 || v > max) throw new InvalidDataException($"{path}: expected 0..{max}");
            Put(pos,v);
            if (mirror is int other) Put(other,v);
        });
    }
    void Real(string path, int pos, string label, int min, int max)
    {
        float current = BinaryPrimitives.ReadSingleBigEndian(save.Body.AsSpan(pos));
        if (!float.IsFinite(current) || current < min || (current > max && !path.EndsWith("Xp",StringComparison.Ordinal))) return;
        Add(path, current, label, "float32", min, max, node => {
            float v = node.GetValue<float>();
            if (!float.IsFinite(v) || v < min || v > max) throw new InvalidDataException($"{path}: expected {min}..{max}");
            BinaryPrimitives.WriteSingleBigEndian(save.Body.AsSpan(pos),v);
        });
    }
    int? Member(uint st, string name, byte type) =>
        code.FindField(st,Schema(name)) is { } f && f.Type == type ? f.Offset : null;

    void AddBook()
    {
        uint linear = Schema("CSaveChallengeLinear");
        if (Member(linear,"name",11) is int name && Member(linear,"rank",6) is int rank)
        {
            foreach (var category in Challenges)
            {
                string key = $"SP_CHAL_{category}_ROOT";
                var rows = code.Instances(linear).Where(o => Word(o+name) == Hashing.Joaat(key)).ToArray();
                if (rows.Length == 1) Number("challenges."+key,rows[0]+rank,key,10);
            }
        }
        foreach (string kind in new[]{"Animal","Herb","Fish","Horse","Weapon","Equipment"})
        {
            uint st = Schema("CSaveCompendium__Item"+kind);
            if (Member(st,"name",11) is not int id) continue;
            foreach (var group in code.Instances(st).GroupBy(o => Word(o+id)).Where(g => g.Count()==1 && g.Key!=0))
            {
                foreach (string flag in new[]{"wasObserved","wasDiscovered","hasOwned","owned"})
                {
                    if (Member(st,flag,0) is not int offset) continue;
                    int pos = group.Single()+offset;
                    if (save.Body[pos] > 1) continue;
                    Add($"book.{kind}.{group.Key:X8}.{flag}",save.Body[pos]!=0,Label(group.Key),"boolean",0,1,
                        n => save.Body[pos] = n.GetValue<bool>() ? (byte)1 : (byte)0);
                }
            }
        }
        const uint card = 0x029A4C1D;
        uint gang = Schema("CSaveCompendium__ItemGang");
        if (Member(gang,"name",11) is int gangId && Member(gang,"gangMembersKilled",6) is int kills)
            foreach (var group in code.Instances(gang).GroupBy(o=>Word(o+gangId)).Where(g=>g.Count()==1 && g.Key!=0))
                Number($"book.Gang.{group.Key:X8}.gangMembersKilled",group.Single()+kills,Label(group.Key),99999999);
        if (code.FindField(card,0xE9806307) is { Type:11 } keyField && code.FindField(card,0x77A848C7) is { Type:14 } state)
            foreach (var group in code.Instances(card).GroupBy(o => Word(o+keyField.Offset)).Where(g => g.Count()==1))
                if (Codes.TryGetValue(group.Key,out var key) && key.StartsWith("CMPNDM_",StringComparison.Ordinal))
                    Number("cards."+key,group.Single()+state.Offset,key,1);
    }

    // The stable script and inventory keep independent fixed-size copies of the given name.
    // Only expose renames for a one-to-one match between the two stores.
    Dictionary<string,List<int>> StableNames()
    {
        var matches = new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in save.Sections.Where(s=>s.Name=="S000"))
        {
            var pso = new Pso(save.Body,section);
            if (pso.LocateStruct(0x454E4C92,0xC6BF8E88) is not { } stable ||
                pso.FindField(0x41D6F8A4,0x15B19250) is not { Type:11,Offset:0,Ref:0x00400000 }) continue;
            foreach (var entry in stable.Struct.Fields.Where(f=>f.Type==12 && f.Ref==0x41D6F8A4))
            {
                if (entry.Offset+64 > stable.Struct.Length) continue;
                int pos = stable.Offset+entry.Offset;
                var span = save.Body.AsSpan(pos,64);
                int end = span.IndexOf((byte)0);
                if (end<=0) continue;
                string text = Encoding.UTF8.GetString(span[..end]);
                if (!matches.TryGetValue(text,out var list)) matches.Add(text,list=[]);
                list.Add(pos);
            }
        }
        return matches;
    }

    void AddItems()
    {
        var stable = StableNames();
        foreach (string type in new[]{"Horse","Weapon"})
        {
            uint st = Schema($"CPedInventorySaveStructure__{type}Item");
            if (code.FindField(st,0xD8CBE729) is not { Type:31 } uid ||
                code.FindField(st,0xF50C1B43) is not { Type:11 } item) continue;
            foreach (var group in code.Instances(st).GroupBy(o => BinaryPrimitives.ReadUInt64BigEndian(save.Body.AsSpan(o+uid.Offset)))
                         .Where(g => g.Count()==1 && g.Key!=0))
            {
                int row = group.Single();
                uint hash = Word(row+item.Offset);
                string label = Label(hash);
                if (type == "Weapon")
                {
                    if (!Labels.TryGetValue(hash,out var gun) || !gun.StartsWith("WEAPON_",StringComparison.Ordinal)) continue;
                    foreach (var field in new[]{"Degradation","Rust","Soot","Dirt"})
                        if (Member(st,field,7) is int delta) Real($"weapons.{group.Key:X16}.{field}",row+delta,label,0,1);
                    continue;
                }
                string prefix = $"horses.{group.Key:X16}.";
                if (code.FindField(st,Schema("Name")) is { Type:11 } f && (f.Ref >> 16) is > 1 and <= 256)
                {
                    int size = (int)(f.Ref >> 16), pos = row+f.Offset;
                    var span = save.Body.AsSpan(pos,size);
                    int end = span.IndexOf((byte)0);
                    if (end >= 0)
                    {
                        string current = Encoding.UTF8.GetString(span[..end]);
                        if (current.Length > 0) label = current;
                        if (size==64 && stable.TryGetValue(current,out var locations) && locations.Count==1 &&
                            code.Instances(st).Count(o=>save.Body.AsSpan(o+f.Offset,end+1)
                                .SequenceEqual(save.Body.AsSpan(pos,end+1)))==1)
                        Add(prefix+"Name",current,hash.ToString("X8"),"utf8",1,size-1,n => {
                            string value = n.GetValue<string>();
                            byte[] bytes = Encoding.UTF8.GetBytes(value);
                            if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl) || bytes.Length >= size)
                                throw new InvalidDataException($"Invalid horse name. Maximum {size-1} UTF-8 bytes.");
                            if (stable.ContainsKey(value) && !current.Equals(value,StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("This horse name is already in use.");
                            foreach (int at in new[]{pos,locations[0]})
                            {
                                save.Body.AsSpan(at,size).Clear();
                                bytes.CopyTo(save.Body,at);
                            }
                        });
                    }
                }
                foreach (var field in new[]{"BondingXp","Dirty","Hungry"})
                    if (Member(st,field,5) is int delta)
                        Number(prefix+field,row+delta,label,field=="BondingXp" ? 9999 : 100);
            }
        }
    }

    void AddStats()
    {
        const uint map = 0x83125968;
        int key = code.FieldOffset(map,0xD8D74974), val = code.FieldOffset(map,0xB411FA7E);
        foreach (var group in code.Instances(map).GroupBy(row => (Word(row+key),Word(row+key+4))))
        {
            var (h, sub) = group.Key;
            string? name = Codes.GetValueOrDefault(h), part = Codes.GetValueOrDefault(sub);
            foreach (int row in group)
            {
                int pos = row+val;
                StatsView.Add(new { hash=h.ToString("X8"), subHash=sub.ToString("X8"), name, subName=part, value=(int)Word(pos) });
                if (group.Count()!=1 || name==null) continue;
                if (sub==0 && Counters.Contains(name)) Number("stats."+name,pos,name,99999999);
                if (AnimalStats.Contains(name) && part?.StartsWith("AT_",StringComparison.Ordinal)==true)
                    Number($"animals.{part}.{name}",pos,part,99999999);
            }
        }
    }

    void AddPlayer()
    {
        uint clock = Schema("CSimpleVariablesSaveStructure"), player = Schema("CPlayerPedSaveStructure");
        if (code.Instances(clock).ToArray() is [var time])
            foreach (string field in new[]{"Hour","Minute","Second"})
                if (Member(clock,"GameClock"+field,6) is int offset)
                    Number("world."+field,time+offset,field,field=="Hour" ? 23 : 59);
        if (code.Instances(player).ToArray() is [var ped] && Member(player,"fHealth",7) is int health)
            Real("player.savedHealth",ped+health,"Saved health",0,1000);
        foreach (var section in save.Sections.Skip(1))
        {
            var pso = new Pso(save.Body,section);
            if (pso.LocateStruct(0xB5D75947) == null) continue;
            if (pso.LocateStruct(0x7A51A424) is { } activities && activities.Struct.Hash==0x41D6F900)
            {
                int index=0;
                foreach (var row in activities.Struct.Fields.Where(f=>f.Type==12 && f.Ref==0x41D6F901).OrderBy(f=>f.Offset))
                {
                    index++;
                    if (row.Offset+16>activities.Struct.Length) continue;
                    int at=activities.Offset+row.Offset;
                    if (pso.FindField(row.Ref,0x96ABA927) is {Type:5,Offset:0} &&
                        pso.FindField(row.Ref,0x42E9EFB0) is {Type:5,Offset:8})
                    {
                        Number($"activities.{index:D2}.offered",at,"Has been offered",1);
                        Number($"activities.{index:D2}.performed",at+8,"Has been performed",1);
                    }
                }
            }
            void Attribute(uint member, uint expected, int count, int i, string key, int low, int high)
            {
                if (pso.LocateStruct(0xB5D75947,member) is not { } a || a.Struct.Hash!=expected ||
                    a.Struct.Length!=8+count*8 || save.Body[a.Offset]!=count ||
                    a.Struct.Fields.Count(f=>f.Offset==8+i*8 && (f.Type==7 ||
                        f.Type==12 && pso.Structs.TryGetValue(f.Ref,out var child) && child.Length==8 &&
                        child.Fields.Count(x=>x.Type==7 && x.Offset==0)==1))!=1) return;
                Real("player."+key,a.Offset+8+i*8,key,low,high);
            }
            string[] attributes = ["health","stamina","deadEye"];
            for(int i=0;i<attributes.Length;i++)
            {
                Attribute(0xC3364EDC,0x41D6F934,3,i,attributes[i]+"Core",0,100);
                Attribute(0x18D8E817,0x41D6F938,23,i,attributes[i]+"Xp",0,1100);
            }
            Attribute(0x18D8E817,0x41D6F938,23,13,"weight",-100,100);
            const uint root = 0x41D6F894;
            if (pso.Instances(root).ToArray() is not [var start]) continue;
            bool IsInt(uint st, int delta, int depth=0)
            {
                if (depth>16 || !pso.Structs.TryGetValue(st,out var shape) || delta<0 || delta+4>shape.Length) return false;
                return shape.Fields.Count(f=>f.Type==5 && f.Offset==delta ||
                    f.Type==12 && f.Offset<=delta && IsInt(f.Ref,delta-f.Offset,depth+1))==1;
            }
            const int camp = 4608*8;
            if (IsInt(root,camp) && Stats.Offset(save,Hashing.Joaat("GANG_SAVINGS_CASH")) is int mirror &&
                Word(start+camp)==Word(mirror)) Number("camp.cashCents",start+camp,"Camp funds",999999999,mirror);
            string[] regions = ["Ambarino","New Hanover","Lemoyne","West Elizabeth","New Austin","Guarma"];
            if (pso.Structs[root].Length>358*8 && save.Body[start+358*8]==6)
                for(int i=0;i<regions.Length;i++)
                {
                    int delta=(359+i*12)*8;
                    if (IsInt(root,delta)) Bounties.Add(regions[i],(int)Word(start+delta));
                }
            break;
        }
    }
}
