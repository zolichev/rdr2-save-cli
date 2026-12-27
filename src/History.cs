using B=System.Buffers.Binary.BinaryPrimitives;
namespace Slot;

enum Medal { Empty, Pending, Ungraded, Bronze, Silver, Gold }
enum MissionKind { Story, Side, Bounty, Stranger, CampRequest, Other }
record MissionInfo(string Code,MissionKind Kind,int? Chapter,uint[] Goals)
{
    public string Title=>Code switch {
        "WNT1"=>"Outlaws from the West","WNT2"=>"Enter, Pursued by a Memory","IND1"=>"The Gilded Cage",
        "MOB1"=>"The Joys of Civilization","MOB2"=>"Angelo Bronte, a Man of Honor",
        "ODR4"=>"Horsemen, Apocalypses","IND3"=>"A Fine Night of Debauchery",
        "MOB3"=>"Urban Pleasures","MOB4"=>"Country Pursuits","MOB5"=>"Revenge Is a Dish Best Eaten",
        "RNATV1"=>"American Fathers I","RNATV2"=>"American Fathers II",
        "NBD1"=>"Banking, the Old American Art","SUS1"=>"No, No and Thrice, No",_=>Code
    };
}
static class MissionCatalog
{
    static MissionInfo Parse(string line){
        string[] t=line.Split(' ');
        return new(t[0],Enum.Parse<MissionKind>(t[1]),t[2]=="0"?null:int.Parse(t[2]),
            t.Skip(3).Select(x=>Convert.ToUInt32(x,16)).ToArray());
    }
    static readonly Dictionary<uint,MissionInfo> Index=Tables.Lines("Missions").Select(Parse).ToDictionary(x=>Hashing.Joaat(x.Code));
    public static MissionInfo? Find(uint hash)=>Index.GetValueOrDefault(hash);
    public static IEnumerable<string> Codes=>Index.Values.Select(x=>x.Code);
}
record Goal(uint Id,bool Completed){
    public string Label=>Id switch{
        0xd60a88c3=>"Complete the party interactions and rescue a guest",
        0xba4ae420=>"Follow the servant unseen",0xd7dba6b3=>"Avoid damage",0xb7357fb7=>"Loot six items",
        0x56f5a00e=>"Reach 80% accuracy",_=>Id.ToString("X8")};
}
record MissionEntry(int Index,uint Hash,Medal Medal,uint Timestamp,Goal[] Objectives)
{
    public MissionInfo? Info=>MissionCatalog.Find(Hash);
    public string Code=>Info?.Code??Hash.ToString("X8");
    public string Title=>Info?.Title??Code;
    public bool HasMedal=>Info?.Goals.Length>0 && Medal is >=Medal.Bronze and <=Medal.Gold;
}
static class Missions
{
    const uint Result=0x03a83d72, Checklist=0x20f87b1f, Identifier=0xe6e17f14, Grade=0xe4bb5967;
    static Dictionary<uint,int> Descriptors(SaveFile s,Pso p){
        if(p.FindField(Checklist,0x027d3989) is not { Type:13 } f)return new();
        int id=p.FieldOffset(Checklist,Identifier);
        return p.Instances(Checklist).GroupBy(x=>s.Id(x+id)).Where(g=>g.Count()==1)
            .ToDictionary(g=>g.Key,g=>g.Single()+f.Offset);
    }
    static Goal[] List(SaveFile s,Pso p,int d,uint[] goals){
        int n=B.ReadUInt16BigEndian(s.Body.AsSpan(d+8));
        var done=new HashSet<uint>();
        if(n>0){
            uint ptr=s.Id(d);
            int i=(int)(ptr&0xfffff)-1;
            long rel=4096L*B.ReadUInt32LittleEndian(s.Body.AsSpan(d+4))+(ptr>>20);
            if(i<0||i>=p.Blocks.Count||n>goals.Length||n>B.ReadUInt16BigEndian(s.Body.AsSpan(d+10)))return [];
            var b=p.Blocks[i];
            if(b.StructHash!=6||rel+n*4>b.Length||rel%4!=0)return [];
            for(int j=0;j<n;j++){
                uint key=s.Id(b.Offset+(int)rel+4*j);
                if(!goals.Contains(key)||!done.Add(key))return [];
            }
        }
        return goals.Select(g=>new Goal(g,done.Contains(g))).ToArray();
    }
    public static MissionEntry[] Read(SaveFile s){
        var p=s.Code();
        var arrays=Descriptors(s,p);
        var rows=new List<MissionEntry>();
        foreach(int r in p.Instances(Result)){
            uint id=s.Id(r+p.FieldOffset(Result,Identifier));
            var goals=MissionCatalog.Find(id)?.Goals;
            rows.Add(new(rows.Count,id,(Medal)s.Int(r+p.FieldOffset(Result,Grade)),s.Id(r+p.FieldOffset(Result,0x4ca303aa)),
                goals?.Length>0 && arrays.TryGetValue(id,out int d)?List(s,p,d,goals):[]));
        }
        return rows.ToArray();
    }
    public static Medal GradeObjectives(int count,int all)=>count==all?Medal.Gold:count*2<all?Medal.Bronze:Medal.Silver;
    public static void AppendResult(SaveFile s,MissionEntry entry)
    {
        const uint owner=0x8abd2499, array=0xdcf649e3;
        static int Descriptor(Pso p)
        {
            if (p.FindField(owner,array) is not { Type:13, Offset:16 } || p.Structs[owner].Length!=32)
                throw new InvalidDataException("Unsupported history descriptor.");
            return p.Instances(owner).Single()+16;
        }
        var p=s.Code();
        int d=Descriptor(p);
        var ptr=Link.Read(s,d);
        var pool=ptr.Resolve(p,12);
        int n=entry.Index;
        if (n is <1 or >=65535 || ptr.Offset!=0 || pool.StructHash!=Result || pool.Length!=n*12 ||
            s.Int(d+8)!=((n<<16)|n) || p.Structs[Result].Length!=12 ||
            p.FieldOffset(Result,Identifier)!=0 || p.FieldOffset(Result,Grade)!=4 || p.FieldOffset(Result,0x4ca303aa)!=8)
            throw new InvalidDataException("Unsupported history array.");
        int at=s.Append(p,pool,12);
        s.Put(at,(int)entry.Hash);
        s.Put(at+4,(int)entry.Medal);
        s.Put(at+8,(int)entry.Timestamp);
        n++;
        s.Put(Descriptor(s.Code())+8,(n<<16)|n);
    }
    public static void SetObjectives(SaveFile s,MissionEntry row,uint[] chosen){
        var p=s.Code();
        if(!row.HasMedal||row.Objectives.Length==0)throw new InvalidDataException("Mission cannot be graded");
        int d=Descriptors(s,p)[row.Hash];
        int n=chosen.Length;
        var grade=GradeObjectives(n,row.Objectives.Length);
        int at=p.Instances(Result).ElementAt(row.Index)+p.FieldOffset(Result,Grade);
        s.Put(at,(int)grade);
        if(grade==Medal.Gold && row.Medal!=grade && row.Info?.Kind is MissionKind.Story or MissionKind.Side){
            const uint achievement=0x2439ca20;
            foreach(int a in p.Instances(achievement)){
                if(s.Id(a+p.FieldOffset(achievement,0x371c022c))!=Hashing.Joaat("ACH_GOLDRUSH"))continue;
                int score=a+p.FieldOffset(achievement,Hashing.Joaat("score"));
                if(s.Int(score)<Math.Min(70,Read(s).Count(x=>x.HasMedal&&x.Medal==Medal.Gold)))s.Put(score,s.Int(score)+1);
            }
        }
        s.Body.AsSpan(d,12).Clear();
        if(n==0)return;
        // Append rather than overwriting a potentially shared list.
        var pool=p.Blocks.Single(b=>b.StructHash==6);
        int slot=p.Blocks.IndexOf(pool)+1,oldSize=s.Body.Length;
        int pos=s.Append(p,pool,n*4);
        if(d>=pos)d+=s.Body.Length-oldSize;
        for(int i=0;i<n;i++)s.Put(pos+4*i,(int)chosen[i]);
        s.Put(d,slot|(pool.Length<<20));
        B.WriteInt32LittleEndian(s.Body.AsSpan(d+4),pool.Length>>12);
        s.Put(d+8,n*65537);
    }
}
