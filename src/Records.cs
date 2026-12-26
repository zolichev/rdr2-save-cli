using B=System.Buffers.Binary.BinaryPrimitives;
namespace Slot;

static class Tables
{
    internal static IEnumerable<string> Lines(string name){
        using var r=new StreamReader(typeof(Tables).Assembly.GetManifestResourceStream(name)!);
        while(r.ReadLine() is string line)if(line.Length>0)yield return line;
    }
    internal static Pso Code(this SaveFile s)=>new(s.Body,s.Sections[0]);
    internal static string Pretty(string id)=>id.Replace('_',' ');
    internal static Dictionary<uint,string> Items=Lines("Items").ToDictionary(n=>Hashing.Joaat(n));
}

record InventoryItem(int At,ulong Id,ulong Parent,uint Hash,uint Slot,long Quantity)
{
    public string Name=>Tables.Items.GetValueOrDefault(Hash,Hash.ToString("X8"));
    public string Title=>Tables.Pretty(Name);
    public string Kind=>Name.Split('_')[0] switch{
        "AMMO"=>"Ammo","CONSUMABLE"=>"Consumable","PROVISION"=>"Provision","DOCUMENT"=>"Document",
        "KIT" or "UPGRADE"=>"Tool","CURRENCY"=>"Cash",_=>"Other"};
    public bool CountEditable=>Kind is "Ammo" or "Consumable" or "Provision";
}
static class Inventory
{
    public const int MaxCount=9999;
    public static readonly uint Currency=Hashing.Joaat("SLOTID_CURRENCY"),CashItem=Hashing.Joaat("CURRENCY_CASH");
    static readonly uint[] Containers=new[]{"SATCHEL","TRAPPER_BANK","PEARSON_BANK"}.Select(n=>Hashing.Joaat("SLOTID_"+n)).ToArray();
    public static InventoryItem[] Read(SaveFile s){
        const uint type=0x8ce2cf3f;
        var p=s.Code();
        int F(uint key)=>p.FieldOffset(type,key);
        ulong Wide(int i)=>B.ReadUInt64BigEndian(s.Body.AsSpan(i));
        var entries=new List<InventoryItem>();
        foreach(int r in p.Instances(type)){
            int q=r+F(0x02b6478e);
            entries.Add(new(q,Wide(r+F(0xd8cbe729)),Wide(r+F(0x53385a19)),s.Id(r+F(0xf50c1b43)),s.Id(r+F(0x72f3252e)),(long)Wide(q)));
        }
        return entries.ToArray();
    }
    public static InventoryItem[] Stacks(SaveFile s)=>Read(s).Where(x=>Containers.Contains(x.Slot)&&x.Hash!=CashItem).ToArray();
    public static void SetQuantity(SaveFile s,InventoryItem item,long value){
        if(!item.CountEditable||value is <1 or >MaxCount)throw new InvalidDataException("Invalid stack count");
        B.WriteInt64BigEndian(s.Body.AsSpan(item.At),value);
    }
}
static class Stats
{
    public static int? Offset(SaveFile s,uint key){
        const uint type=0x83125968;
        var p=s.Code();
        int id=p.FieldOffset(type,0xd8d74974);
        return p.Instances(type).Where(r=>s.Id(r+id)==key && s.Int(r+id+4)==0)
            .Select(r=>(int?)(r+p.FieldOffset(type,0xb411fa7e))).SingleOrDefault();
    }
    public static void Mirror(SaveFile s,string name,int n){
        if(Offset(s,Hashing.Joaat(name)) is int at)s.Put(at,n);
    }
}
static class Money
{
    static InventoryItem Wallet(SaveFile s)=>Inventory.Read(s).Single(i=>i.Slot==Inventory.Currency&&i.Hash==Inventory.CashItem);
    public static long GetCents(SaveFile s)=>Wallet(s).Quantity;
    public static void SetCents(SaveFile s,long n){
        if(n<0||n>=100000000000L)throw new InvalidDataException("Invalid cash amount");
        B.WriteInt64BigEndian(s.Body.AsSpan(Wallet(s).At),n);
        Stats.Mirror(s,"CAREER_CASH",(int)Math.Min(int.MaxValue,n));
    }
}
static class Honor
{
    static int? Position(SaveFile s,uint parent,uint field){
        foreach(var section in s.Sections.Skip(1)){
            var p=new Pso(s.Body,section);
            if(p.LocateStruct(parent) is {} root && p.FindField(root.Struct.Hash,field) is {Type:5} f)
                return root.Offset+f.Offset;
        }
        return null;
    }
    const uint Player=0xb5d75947;
    public static int? Get(SaveFile s)=>Position(s,Player,0xa53cde40) is int at?s.Int(at):null;
    public static int Limit(SaveFile s)=>Position(s,0x1806e28a,0x5bfe3278) is int at&&(s.Int(at)&64)!=0?320:240;
    public static void Set(SaveFile s,int n){
        if(Math.Abs((long)n)>Limit(s)||Position(s,Player,0xa53cde40) is not int at)
            throw new InvalidDataException("Honor outside slot limits");
        s.Put(at,n);
        Stats.Mirror(s,"HONOR_CURRENT",n);
        int level=Math.Abs(n)/40;
        if(Position(s,Player,n<0?0xabb82924u:0x901d4657u) is int best && s.Int(best)<level)s.Put(best,level);
    }
}
record EncounterEntry(int Index,string Code,int TimesCompleted)
{
    public bool Done=>TimesCompleted>0;
    public string Title=>Tables.Pretty(Code);
}
static class Encounters
{
    static readonly Dictionary<int,string> Names=Tables.Lines("Beats").Select(x=>x.Split(' ')).ToDictionary(x=>int.Parse(x[0]),x=>x[1]);
    public static EncounterEntry[]? Read(SaveFile s){
        foreach(var section in s.Sections.Skip(1)){
            var p=new Pso(s.Body,section);
            if(p.LocateStruct(0xf1158799,0x78c73c0a) is not {} a)continue;
            return a.Struct.Fields.Where(f=>f.Type==12).OrderBy(f=>f.Offset)
                .Select((f,i)=>new EncounterEntry(i,Names.GetValueOrDefault(i,"#"+i),s.Int(a.Offset+f.Offset+p.FieldOffset(f.Ref,0xbefafa9b))))
                .Where(e=>Names.ContainsKey(e.Index)||e.TimesCompleted!=0).ToArray();
        }
        return null;
    }
}
