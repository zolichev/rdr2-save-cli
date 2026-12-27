using B = System.Buffers.Binary.BinaryPrimitives;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
namespace Slot;

// Read the actual inventory pointer arrays. Physical block order alone does not determine ownership.
sealed class Loadout
{
    const uint Root=0x9c3d1239, Bag=0x8d7888c0, Generic=0x8ce2cf3f, Weapon=0xf18a4f50;
    const uint Satchel=0x409f50cb, Primary=0x670506dd;
    readonly SaveFile save;
    readonly Entry[] main, alternate;
    readonly Link first, second;
    readonly ulong character, carried;
    readonly HashSet<ulong> ids=[];

    sealed record Entry(uint Type,byte[] Data)
    {
        public ulong Id => B.ReadUInt64BigEndian(Data.AsSpan(8));
        public ulong Parent => B.ReadUInt64BigEndian(Data.AsSpan(16));
        public uint Hash => B.ReadUInt32BigEndian(Data.AsSpan(24));
        public uint Slot => B.ReadUInt32BigEndian(Data.AsSpan(28));
        public ulong Quantity => B.ReadUInt64BigEndian(Data.AsSpan(40));
        public string Name => Tables.Items.GetValueOrDefault(Hash,Hash.ToString("X8"));
    }

    static int Descriptor(Pso p)
    {
        if (p.FindField(Root,0x174faa10) is not { Offset:8, Ref:Bag } ||
            p.FindField(Root,0xf131af23) is not { Offset:56, Ref:Bag } ||
            p.FindField(Bag,0xc53812ff) is not { Offset:8, Type:13 } ||
            p.Structs[Root].Length!=112 || p.Structs[Bag].Length!=48)
            throw new InvalidDataException("Unsupported inventory layout.");
        return p.Instances(Root).Single()+16;
    }

    public Loadout(SaveFile s)
    {
        save=s;
        var p=s.Code();
        int d=Descriptor(p);
        first=Link.Read(s,d);
        second=Link.Read(s,d+48);
        Entry[] Read(Link list,int at)
        {
            int n=B.ReadUInt16BigEndian(s.Body.AsSpan(at+8));
            var pool=list.Resolve(p,n*8);
            if (n==0 || n!=B.ReadUInt16BigEndian(s.Body.AsSpan(at+10)) ||
                pool.StructHash!=12 || list.Offset%8!=0)
                throw new InvalidDataException("Unsupported inventory array.");
            var rows=new Entry[n];
            for (int i=0;i<n;i++)
            {
                var ptr=Link.Read(s,pool.Offset+list.Offset+i*8);
                var b=ptr.Resolve(p,48);
                int size=p.Structs[b.StructHash].Length;
                if (size<48 || ptr.Offset%size!=0 || b.Length%size!=0 ||
                    p.FieldOffset(b.StructHash,0xd8cbe729)!=8 || p.FieldOffset(b.StructHash,0x53385a19)!=16)
                    throw new InvalidDataException("Unexpected inventory record.");
                var row=new Entry(b.StructHash,s.Body.AsSpan(b.Offset+ptr.Offset,size).ToArray());
                if (row.Id==0 || !ids.Add(row.Id)) throw new InvalidDataException("Invalid or repeated inventory ID.");
                rows[i]=row;
            }
            return rows;
        }
        main=Read(first,d);
        alternate=Read(second,d+48);
        if (first.Block!=second.Block || first.Offset+main.Length*8!=second.Offset ||
            second.Offset+alternate.Length*8!=second.Resolve(p,0).Length)
            throw new InvalidDataException("Unsupported inventory pointer order.");
        var player=main.Single(r=>r.Hash==0xde5ec5da && r.Parent==0);
        character=main.Single(r=>r.Hash==0x4f31c2d3 && r.Slot==0xdea71bfa && r.Parent==player.Id).Id;
        carried=main.Single(r=>r.Hash==0x3711a8a8 && r.Slot==0xd3e21b7e && r.Parent==character).Id;
    }

    static readonly Dictionary<string,int> Supplies=Tables.Items.Values.Where(name=>
        name.StartsWith("AMMO_",StringComparison.Ordinal) && name!="AMMO_LASSO" ||
        name.StartsWith("CONSUMABLE_",StringComparison.Ordinal) && name!="CONSUMABLE_LOCK_BREAKER" ||
        name is "PROVISION_GOLDBAR_LARGE" or "PROVISION_GOLDBAR_SMALL" or "PROVISION_GOLD_NUGGET"
            or "PROVISION_ANIMAL_FAT" or "PROVISION_BIG_GAME_MEAT" or "PROVISION_BIRD_FEATHER_FLIGHT"
            or "PROVISION_MATURE_VENISON" or "PROVISION_GAMEY_BIRD_MEAT" or "PROVISION_STRINGY_MEAT")
        .ToDictionary(n=>n,n=>n.StartsWith("AMMO_",StringComparison.Ordinal)?999:99);

    Entry[] Existing(string name)=>main.Where(r=>r.Parent==character && r.Slot==Satchel && r.Name==name).ToArray();

    public object SupplyList()=>Supplies.Select(pair=>{
        var found=Existing(pair.Key);
        return new { name=pair.Key, max=pair.Value, canAdd=found.Length==0,
            existing=found.Select(r=>new { id=r.Id.ToString("X16"),r.Quantity }) };
    });

    ulong NewId(string seed)
    {
        ulong id=B.ReadUInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));
        if (id==0 || !ids.Add(id)) throw new InvalidDataException("Inventory ID collision.");
        return id;
    }

    // Use this save's class prefix even when importing scalar fields from a donor.
    Entry Create(uint type,ulong id,ulong parent)
    {
        var template=main.First(r=>r.Type==type);
        var data=new byte[template.Data.Length];
        template.Data.AsSpan(0,8).CopyTo(data);
        B.WriteUInt64BigEndian(data.AsSpan(8),id);
        B.WriteUInt64BigEndian(data.AsSpan(16),parent);
        return new(type,data);
    }

    public void AddItems(JsonObject items,string sha,List<object> changes)
    {
        if (items.Count==0) throw new InvalidDataException("addItems must contain at least one item.");
        var additions=new List<Entry>();
        foreach (var (name,value) in items.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            if (!Supplies.TryGetValue(name,out int max) || value is not JsonValue v ||
                !v.TryGetValue<int>(out int count) || count<1 || count>max)
                throw new InvalidDataException($"Unsupported item or quantity for {name}. See supplies SAVE.");
            if (Existing(name).Length!=0)
                throw new InvalidDataException($"{name} already present. Edit stacks instead.");
            var row=Create(Generic,NewId($"{sha}/{name}"),character);
            B.WriteUInt32BigEndian(row.Data.AsSpan(24),Hashing.Joaat(name));
            B.WriteUInt32BigEndian(row.Data.AsSpan(28),Satchel);
            B.WriteInt64BigEndian(row.Data.AsSpan(40),count);
            additions.Add(row);
            changes.Add(new { path="addItems."+name,from=0,to=count,id=row.Id.ToString("X16") });
        }
        Insert(additions);
    }

    static readonly string[] Photos=new[]{1,2,3,5}.Select(i=>$"DOCUMENT_GUNSLINGER_{i}_NOTE").ToArray();
    public bool HasPhotographs()=>Photos.All(name=>Existing(name) is [{Type:Generic,Quantity:1}]);

    public void AddPhotographs(Loadout donor,string sha,List<object> changes)
    {
        var additions=new List<Entry>();
        foreach (string name in Photos)
        {
            var matches=donor.Existing(name);
            if (Existing(name).Length!=0 || matches.Length!=1 ||
                matches[0] is not { Type:Generic, Quantity:1 } || matches[0].Data[32]!=0)
                throw new InvalidDataException($"Expected one new unmodified donor photograph: {name}.");
            var row=Create(Generic,NewId($"{sha}/{name}"),character);
            matches[0].Data.AsSpan(24).CopyTo(row.Data.AsSpan(24));
            additions.Add(row);
            changes.Add(new {path="documents."+name,from=0,to=1,id=row.Id.ToString("X16")});
        }
        Insert(additions);
    }

    IEnumerable<Entry> Weapons => main.Where(r=>r.Type==Weapon && r.Parent==carried);
    IEnumerable<Entry> Tree(Entry root)
    {
        var children=main.ToLookup(r=>r.Parent);
        var queue=new Queue<Entry>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var row))
        {
            yield return row;
            foreach (var child in children[row.Id]) queue.Enqueue(child);
        }
    }

    static bool Supported(Entry r)=>r.Name.StartsWith("WEAPON_",StringComparison.Ordinal) &&
        r.Slot==Primary && r.Quantity==1 && r.Data[32]==0;

    public object WeaponList()=>Weapons.Select(r=>new { id=r.Id.ToString("X16"),r.Name,
        hash=r.Hash.ToString("X8"),slot=r.Slot.ToString("X8"),components=Tree(r).Count()-1,
        donorCandidate=Supported(r) });

    public object ImportWeapon(Loadout donor,string name,string sha,string donorSha)
    {
        var matches=donor.Weapons.Where(r=>Supported(r) && r.Name==name).ToArray();
        if (matches.Length!=1) throw new InvalidDataException("Expected one supported primary weapon in donor. See weapons SAVE.");
        var root=matches[0];
        if (main.Any(r=>r.Hash==root.Hash)) throw new InvalidDataException($"{name} already present.");
        var tree=donor.Tree(root).ToArray();
        if (tree.Length>128 || tree.Skip(1).Any(r=>r.Type!=Generic || r.Quantity!=1) ||
            tree.Length==1 && name!="WEAPON_BOW")
            throw new InvalidDataException("Unsupported weapon component tree.");
        var src=donor.save.Code();
        var dst=save.Code();
        foreach (var type in tree.Select(r=>r.Type).Distinct())
            if (!src.Structs[type].Fields.SequenceEqual(dst.Structs[type].Fields))
                throw new InvalidDataException("Incompatible donor schema.");
        var mapping=new Dictionary<ulong,ulong> { [root.Parent]=carried };
        var additions=new List<Entry>();
        foreach (var old in tree)
        {
            ulong id=NewId($"{sha}/{donorSha}/{old.Id:X16}");
            mapping.Add(old.Id,id);
            var row=Create(old.Type,id,mapping[old.Parent]);
            if (row.Data.Length!=old.Data.Length) throw new InvalidDataException("Incompatible record sizes.");
            old.Data.AsSpan(24).CopyTo(row.Data.AsSpan(24));
            additions.Add(row);
        }
        Insert(additions);
        return new { path="weapons."+name,from=0,to=1,id=mapping[root.Id].ToString("X16"),components=tree.Length-1 };
    }

    void Insert(List<Entry> additions)
    {
        int count=checked((ushort)(main.Length+additions.Count));
        var refs=new Dictionary<ulong,Link>();
        // Grow each backing block once. Re-read all absolute offsets after every resize.
        foreach (var group in additions.GroupBy(r=>r.Type))
        {
            var p=save.Code();
            var block=p.Blocks.Single(b=>b.StructHash==group.Key);
            var schema=p.Structs[group.Key];
            if (schema.Length!=(group.Key==Generic?48:88) || schema.Fields.Any(f=>f.Type is not (0 or 5 or 6 or 7 or 11 or 31)) ||
                p.FieldOffset(group.Key,0xf50c1b43)!=24 || p.FieldOffset(group.Key,0x72f3252e)!=28 ||
                p.FieldOffset(group.Key,0x02b6478e)!=40)
                throw new InvalidDataException("Unsupported item schema.");
            int at=save.Append(p,block,group.Count()*schema.Length);
            foreach (var row in group)
            {
                refs.Add(row.Id,new(p.Blocks.IndexOf(block)+1,at-block.Offset));
                row.Data.CopyTo(save.Body,at);
                at+=schema.Length;
            }
        }

        // Make room at the end of the player list, moving the intact second list.
        int bytes=additions.Count*8;
        var before=save.Code();
        save.Append(before,second.Resolve(before,0),bytes);
        var after=save.Code();
        int d=Descriptor(after);
        int start=second.Resolve(after,bytes).Offset+second.Offset;
        save.Body.AsSpan(start,alternate.Length*8).CopyTo(save.Body.AsSpan(start+bytes));
        for (int i=0;i<additions.Count;i++) refs[additions[i].Id].Write(save,start+i*8);
        save.Put(d+8,(count<<16)|count);
        new Link(second.Block,second.Offset+bytes).Write(save,d+48);

        var check=new Loadout(save);
        static bool Equal(Entry a,Entry b)=>a.Type==b.Type && a.Data.AsSpan().SequenceEqual(b.Data);
        if (check.main.Length!=count || check.alternate.Length!=alternate.Length ||
            !main.Concat(additions).Zip(check.main,Equal).All(x=>x) ||
            !alternate.Zip(check.alternate,Equal).All(x=>x))
            throw new InvalidDataException("Inventory verification failed.");
    }
}
