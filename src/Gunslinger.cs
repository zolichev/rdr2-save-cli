namespace Slot;

// Observations from two separate RCAL11 conversations and a photograph inspection.
// Resolve via schema paths because absolute section positions vary between saves.
sealed class Gunslinger
{
    internal static readonly uint Hash=Hashing.Joaat("RCAL11");
    internal record Values(int Conversation,int Photo,int EventStamp,int EventFlags);
    readonly SaveFile save;
    readonly int conversation,photo,stamp,flags;
    internal Values Read()=>new(save.Int(conversation),save.Int(photo),save.Int(stamp),save.Int(flags));

    Gunslinger(SaveFile s,int a,int b,int c,int d)
    {
        save=s;
        (conversation,photo,stamp,flags)=(a,b,c,d);
    }

    static int? Field(Pso p,uint root,uint list,uint key)
    {
        if (p.LocateStruct(root,list) is not { } target ||
            p.FindField(target.Struct.Hash,key) is not { Type:5 } field ||
            field.Offset>target.Struct.Length-4) return null;
        return target.Offset+field.Offset;
    }

    internal static Gunslinger? Find(SaveFile s)
    {
        var sections=s.Sections;
        if (sections.SingleOrDefault(x=>x.Name=="S000") is not { } world ||
            sections.SingleOrDefault(x=>x.Name=="S003") is not { } events) return null;
        var p=new Pso(s.Body,world);
        var q=new Pso(s.Body,events);
        if (Field(p,0xdd88a93b,0x5aefaf50,0xf36be506) is not int a ||
            Field(p,0xdd88a93b,0x5aefaf50,0x889c8875) is not int b ||
            Field(q,0x9691b074,0xb65c4a36,0x34cb0c8a) is not int c ||
            Field(q,0x9691b074,0xd657ee23,0x2cfb72ee) is not int d) return null;
        return new(s,a,b,c,d);
    }

    internal void Transfer(Values donor,bool photoOnly,List<object> changes)
    {
        var before=Read();
        if (donor is not {Conversation:5, Photo:0 or 2, EventStamp:>0, EventFlags:8} ||
            (photoOnly ? donor.Photo!=2 || before!=(donor with {Photo=0}) : before!=new Values(0,0,0,0)))
            throw new InvalidDataException("Unsupported RCAL11 conversation or photograph fields.");
        void Set(int at,string field,int value)
        {
            int from=save.Int(at);
            if (from==value) return;
            save.Put(at,value);
            changes.Add(new {path="quests.RCAL11.observed."+field,from,to=value});
        }
        Set(conversation,"conversation",donor.Conversation);
        Set(photo,"photo",donor.Photo);
        Set(stamp,"eventStamp",donor.EventStamp);
        Set(flags,"eventFlags",donor.EventFlags);
        if (Read()!=donor) throw new InvalidDataException("Unexpected RCAL11 fields.");
    }
}
