namespace Slot;

// Observations from two separate RCAL11 conversations and a photograph inspection.
// Resolve via schema paths because absolute section positions vary between saves.
sealed class Gunslinger
{
    internal static readonly uint Hash=Hashing.Joaat("RCAL11");
    const int Levin=26, Emmet=84, Capacity=39;
    internal record Values(int Conversation,int Photo,int EventStamp,int EventFlags,
        bool ConversationListed,bool EmmetListed);
    readonly SaveFile save;
    readonly int conversation,photo,stamp,flags,list,count;
    int Slot(int i)=>list+8+i*8;
    int[] Entries()=>Enumerable.Range(0,Capacity).Select(i=>save.Int(Slot(i))).ToArray();
    internal Values Read()
    {
        var entries=Entries();
        return new(save.Int(conversation),save.Int(photo),save.Int(stamp),save.Int(flags),
            entries.Contains(Levin),entries.Contains(Emmet));
    }

    Gunslinger(SaveFile s,int a,int b,int c,int d,int entries,int size)
    {
        save=s;
        (conversation,photo,stamp,flags)=(a,b,c,d);
        (list,count)=(entries,size);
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
        // The list and count are siblings in S000. Each i32 occupies an eight-byte slot.
        if (p.LocateStruct(0x3f8b6779) is not { } target ||
            target.Struct.Length!=8*(Capacity+1) || target.Struct.Fields.Count!=Capacity ||
            target.Struct.Fields.OrderBy(f=>f.Offset).Where((f,i)=>f.Type!=5 || f.Offset!=8*(i+1)).Any())
            return null;
        var root=p.Structs.Values.Single(v=>p.FindField(v.Hash,0x3f8b6779)?.Type==12);
        if (p.FindField(root.Hash,0x63ca166c) is not {Type:5} size || size.Offset>root.Length-4)
            return null;
        int at=p.Instances(root.Hash).Single()+size.Offset;
        var result=new Gunslinger(s,a,b,c,d,target.Offset,at);
        var entries=result.Entries();
        int n=s.Int(at);
        if (n is <0 or >Capacity || entries.Take(n).Any(id=>id is <0 or >=200) ||
            entries.Take(n).Distinct().Count()!=n || entries.Skip(n).Any(id=>id!=-1)) return null;
        return result;
    }

    internal void RevealEmmet(List<object> changes)
    {
        var current=Read();
        if (current is not {Conversation:5,ConversationListed:false,EventStamp:>0,EventFlags:8,Photo:0 or 2})
            throw new InvalidDataException("Unsupported gunslinger stage.");
        if (current is {Photo:2,EmmetListed:true}) return;
        Transfer(current with {Photo=2,EmmetListed=true},true,changes);
    }

    internal void Transfer(Values donor,bool photoOnly,List<object> changes)
    {
        var before=Read();
        if (donor is not {Conversation:5, Photo:0 or 2, EventStamp:>0, EventFlags:8, ConversationListed:false} ||
            donor.EmmetListed!=(donor.Photo==2) ||
            (photoOnly ? !donor.EmmetListed || before.Photo is not (0 or 2) ||
                before!=(donor with {Photo=before.Photo,EmmetListed=false})
                : before!=new Values(0,0,0,0,true,false)))
            throw new InvalidDataException("Unsupported RCAL11 conversation or photograph fields.");
        void Set(int at,string field,int value)
        {
            int from=save.Int(at);
            if (from==value) return;
            save.Put(at,value);
            changes.Add(new {path="quests.RCAL11.observed."+field,from,to=value});
        }
        // Mirror the game's swap-with-last removal, then append to the recipient's
        // own list. Never import unrelated entries from the donor.
        var original=Entries();
        int n=save.Int(count);
        var expected=original.Take(n).ToList();
        if (!photoOnly)
        {
            int i=expected.IndexOf(Levin);
            expected[i]=expected[^1];
            expected.RemoveAt(n-1);
        }
        if (donor.EmmetListed)
        {
            if (expected.Count>=Capacity) throw new InvalidDataException("S000 event list is full.");
            expected.Add(Emmet);
        }
        Set(conversation,"conversation",donor.Conversation);
        Set(photo,"photo",donor.Photo);
        Set(stamp,"eventStamp",donor.EventStamp);
        Set(flags,"eventFlags",donor.EventFlags);
        for (int i=0;i<Math.Max(n,expected.Count);i++)
            Set(Slot(i),$"eventSlots.{i}",i<expected.Count?expected[i]:-1);
        Set(count,"eventCount",expected.Count);
        if (Read()!=donor || save.Int(count)!=expected.Count ||
            !Entries().SequenceEqual(expected.Concat(Enumerable.Repeat(-1,Capacity-expected.Count))))
            throw new InvalidDataException("Unexpected RCAL11 fields.");
    }
}
