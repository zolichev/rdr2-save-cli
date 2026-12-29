namespace Slot;

// S001 is a separate script table. Neither a script value nor a history row
// by itself proves that a whole quest line was completed.
sealed class Quests
{
    const uint LastResult=0x2e1bcb86;
    const uint TableField=0xb52d01ed, StateField=0xf2a1772c, Counter=0x1c22a8fb, Stamp=0x781e9284;
    static readonly uint[] Layout=[0x4c681cc6,StateField,Counter,0x850bd60d,0x99d8ffa7,0xc7c2fc2f,Stamp];
    record Script(int Flags,int State,int Count,int Aux1,int Aux2,uint Hash,int Stamp);
    record Result(int ResultCode,uint Timestamp);
    readonly SaveFile save;
    readonly Gunslinger? gunslinger;
    readonly MissionEntry[] history;
    readonly Dictionary<uint,(int at,Script script)> rows=[];
    readonly HashSet<uint> ambiguous=[];
    readonly int slots;

    public Quests(SaveFile s)
    {
        save=s;
        gunslinger=Gunslinger.Find(s);
        history=Missions.Read(s);
        var section=s.Sections.SingleOrDefault(x=>x.Name=="S001") ??
            throw new InvalidDataException("Missing S001 quest data.");
        var p=new Pso(s.Body,section);
        var block=p.Blocks.Single(b=>p.FindField(b.StructHash,TableField) is {Type:12});
        var field=p.FindField(block.StructHash,TableField)!;
        var table=p.Structs[field.Ref];
        if (field.Offset!=0 || table.Length!=block.Length)
            throw new InvalidDataException("Unsupported S001 table.");
        var offsets=new HashSet<int>();
        foreach (var member in table.Fields)
        {
            if (member.Type!=12 || !p.Structs.TryGetValue(member.Ref,out var schema) || schema.Length!=56 ||
                member.Offset<8 || member.Offset>block.Length-56 || (member.Offset-8)%56!=0 ||
                !offsets.Add(member.Offset) || Layout.Where((key,i)=>
                    p.FindField(member.Ref,key) is not {Type:5} f || f.Offset!=i*8).Any())
                throw new InvalidDataException("Unsupported S001 script layout.");
            slots++;
            int at=block.Offset+member.Offset;
            var row=new Script(s.Int(at),s.Int(at+8),s.Int(at+16),s.Int(at+24),s.Int(at+32),s.Id(at+40),s.Int(at+48));
            if (row.Hash==0 || ambiguous.Contains(row.Hash)) continue;
            if (!rows.TryAdd(row.Hash,(at,row)))
            {
                rows.Remove(row.Hash);
                ambiguous.Add(row.Hash);
            }
        }
        if (slots==0 || rows.Count==0) throw new InvalidDataException("Empty S001 table.");
    }

    static string Code(uint hash)=>MissionCatalog.Find(hash)?.Code ?? hash.ToString("X8");
    static string Kind(uint hash)=>MissionCatalog.Find(hash)?.Kind.ToString() ?? "Unknown";
    Result[] Results(uint hash)=>history.Where(r=>r.Hash==hash).Select(r=>new Result((int)r.Medal,r.Timestamp)).ToArray();
    object Data(uint hash)
    {
        var r=rows[hash].script;
        var data=new { code=Code(hash),kind=Kind(hash),hash=hash.ToString("X8"),
            script=new { r.Flags,r.State,r.Count,r.Aux1,r.Aux2,r.Stamp },history=Results(hash) };
        if (hash!=Gunslinger.Hash) return data;
        return new {data.code,data.kind,data.hash,data.script,data.history,observed=gunslinger?.Read()};
    }
    public object View(string sha256,string? filter)
    {
        var quests=rows.Keys.Where(h=>filter==null || string.Equals(filter,Code(h),StringComparison.OrdinalIgnoreCase) ||
            string.Equals(filter,Kind(h),StringComparison.OrdinalIgnoreCase) ||
            string.Equals(filter,h.ToString("X8"),StringComparison.OrdinalIgnoreCase)).Select(Data);
        return new {sha256,slots,unique=rows.Count,ambiguous=ambiguous.Select(h=>h.ToString("X8")),quests};
    }
    public object Diff(Quests other,string sourceSha256,string targetSha256)
    {
        var changed=rows.Keys.Intersect(other.rows.Keys).Where(h=>rows[h].script!=other.rows[h].script ||
            !Results(h).SequenceEqual(other.Results(h)) ||
            h==Gunslinger.Hash && gunslinger?.Read()!=other.gunslinger?.Read())
            .Select(h=>new {code=Code(h),from=Data(h),to=other.Data(h)});
        return new {sourceSha256,targetSha256,changed,
            onlySource=rows.Keys.Except(other.rows.Keys).Select(Code),
            onlyTarget=other.rows.Keys.Except(rows.Keys).Select(Code)};
    }

    static int LastOffset(SaveFile s)=>Stats.Offset(s,LastResult) ??
        throw new InvalidDataException("Missing last-result stat.");

    public void RevealEmmet(List<object> changes)
    {
        uint id=Gunslinger.Hash;
        if (gunslinger==null || !rows.TryGetValue(id,out var row) ||
            row.script is not {Flags:688968,State:5,Count:1,Stamp:>0,Aux1:0,Aux2:0} ||
            history.Length==0 || history[^1].Hash!=id || Results(id) is not [{ResultCode:3}] ||
            !new Loadout(save).HasPhotographs())
            throw new InvalidDataException("Expected a save just after RCAL11 with all four photographs.");
        gunslinger.RevealEmmet(changes);
    }

    // A donor must capture the next single result on the same recorded timeline.
    // Never transplant the entire script section, world state or donor clock.
    public List<object> Import(Quests other,string code,string sha)
    {
        if (code is not ("RCAL11" or "RRTL1"))
            throw new InvalidDataException("Experimental transfer supports RCAL11 or RRTL1 only.");
        uint hash=Hashing.Joaat(code);
        if (!rows.TryGetValue(hash,out var old) || !other.rows.TryGetValue(hash,out var next))
            throw new InvalidDataException("Missing or ambiguous quest.");
        var a=old.script;
        var b=next.script;
        var changes=new List<object>();
        if (hash==Gunslinger.Hash)
        {
            if (gunslinger==null || other.gunslinger==null || a.Flags!=688968)
                throw new InvalidDataException("Unsupported RCAL11 data.");
            // Reading the back of a photograph can leave S001 and history unchanged.
            if (a==b && a is {State:5,Count:1,Stamp:>0})
            {
                if (history.Length!=other.history.Length || history.Length==0 || history[^1].Hash!=hash ||
                    history.Where((r,i)=>r.Hash!=other.history[i].Hash || r.Timestamp!=other.history[i].Timestamp ||
                        r.Medal!=other.history[i].Medal).Any() ||
                    !new Loadout(save).HasPhotographs() || !new Loadout(other.save).HasPhotographs())
                    throw new InvalidDataException("Expected matching RCAL11 histories and all four photographs.");
                gunslinger.Transfer(other.gunslinger.Read(),true,changes);
                return changes;
            }
        }
        if ((a.State!=1 && !(hash==Gunslinger.Hash && a.State==0)) ||
            a is not { Count:0, Stamp:-15, Aux1:0, Aux2:0 } ||
            b is not { State:5, Count:1, Stamp:>0 } || b!=(a with { State=5, Count=1, Stamp=b.Stamp }))
            throw new InvalidDataException("Unsupported S001 transition or mismatched flags.");
        if (history.Length==0 || history.Any(r=>r.Hash==hash) || other.history.Length!=history.Length+1 ||
            history.Where((r,i)=>r.Hash!=other.history[i].Hash || r.Timestamp!=other.history[i].Timestamp).Any() ||
            other.history[^1].Hash!=hash || other.history[^1].Medal!=Medal.Bronze ||
            other.history[^1].Timestamp<history[^1].Timestamp ||
            save.Id(LastOffset(save))!=history[^1].Hash || other.save.Id(LastOffset(other.save))!=hash)
            throw new InvalidDataException("Expected donor with identical prior mission IDs and timestamps plus one matching result.");

        if (hash==Gunslinger.Hash) gunslinger!.Transfer(other.gunslinger!.Read(),false,changes);
        save.Put(old.at+8,b.State);
        save.Put(old.at+16,b.Count);
        save.Put(old.at+48,b.Stamp);
        changes.Add(new {path="quests."+code+".script",from=new {a.State,a.Count,a.Stamp},to=new {b.State,b.Count,b.Stamp}});
        save.Put(LastOffset(save),(int)hash);
        changes.Add(new {path="stats.2E1BCB86",from=history[^1].Hash.ToString("X8"),to=hash.ToString("X8")});
        Missions.AppendResult(save,other.history[^1]);
        changes.Add(new {path="history."+code,from=(object?)null,to=other.Results(hash).Single()});
        if (code=="RCAL11")
            new Loadout(save).AddPhotographs(new Loadout(other.save),sha,changes);

        var check=new Quests(save);
        if (hash==Gunslinger.Hash && check.gunslinger?.Read()!=other.gunslinger?.Read() ||
            check.rows.Count!=rows.Count || rows.Any(kv=>check.rows[kv.Key].script!=(kv.Key==hash?b:kv.Value.script)) ||
            check.history.Length!=other.history.Length || check.history.Where((r,i)=>
                r.Hash!=other.history[i].Hash || r.Timestamp!=other.history[i].Timestamp ||
                r.Medal!=(i<history.Length?history[i].Medal:other.history[i].Medal)).Any() ||
            save.Id(LastOffset(save))!=hash)
            throw new InvalidDataException("Unexpected script or history changes.");
        return changes;
    }
}
