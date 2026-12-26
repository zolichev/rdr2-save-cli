using B = System.Buffers.Binary.BinaryPrimitives;
using System.Text;
namespace Slot;

static class Hashing
{
    public static uint Joaat(string name) => Joaat(Encoding.ASCII.GetBytes(name.ToLowerInvariant()));
    public static uint Joaat(ReadOnlySpan<byte> bytes,uint seed=0,bool signed=false)
    {
        unchecked {
            foreach(var x in bytes) {
                seed += signed ? (uint)(sbyte)x : x;
                seed *= 1025;
                seed ^= seed>>6;
            }
            seed *= 9;
            seed ^= seed>>11;
            return seed*32769;
        }
    }
}

sealed class SaveFile(byte[] header,byte[] body)
{
    public const int HeaderSize=272;
    public byte[] Header => header;
    public byte[] Body {get;private set;}=body;
    public string Title {
        get=>Encoding.Unicode.GetString(header,4,256).Split('\0')[0];
        set {header.AsSpan(4,256).Clear();Encoding.Unicode.GetBytes(value,header.AsSpan(4,254));}
    }
    public DateTimeOffset Timestamp=>DateTimeOffset.FromUnixTimeSeconds(B.ReadUInt32BigEndian(header.AsSpan(260)));
    public int Int(int at)=>B.ReadInt32BigEndian(Body.AsSpan(at));
    public uint Id(int at)=>(uint)Int(at);
    public void Put(int at,int v)=>B.WriteInt32BigEndian(Body.AsSpan(at),v);
    int Little(int at)=>B.ReadInt32LittleEndian(Body.AsSpan(at));
    public record Section(string Name,int PsoOffset,int PsoSize,int ChksOffset);
    public Section[] Sections {
        get {
            int n=Little(16);
            if(n is <0 or >128) throw new InvalidDataException("Invalid section count");
            var list=new List<Section>();
            for(int i=0;i<=n;i++){
                int entry=i==0?8:12+16*i;
                int start=Little(entry),size=Little(entry+4);
                if(start<20 || size<36 || start>Body.Length-32-size) throw new InvalidDataException("Invalid section bounds");
                string tag=Encoding.ASCII.GetString(Body,start,4);
                var payload=Body.AsSpan(start+16,size);
                int tail=payload.LastIndexOf("CHKS\0\0\0\x14"u8);
                if(tail<8 || tail>size-20 || !payload.StartsWith("PSIN"u8)) throw new InvalidDataException("Bad PSO "+tag);
                list.Add(new(tag,start+16,size,start+16+tail));
            }
            if(list[0].Name!="CODE") throw new InvalidDataException("Missing CODE");
            return list.ToArray();
        }
    }
    uint HeaderSum(){
        var h=header.ToArray();
        foreach(int i in new[]{0,260,264}) Array.Reverse(h,i,4);
        return Hashing.Joaat(h.AsSpan(260,8),Hashing.Joaat(h.AsSpan(0,4),0,true),true);
    }
    public void UpdateChecksums(){
        B.WriteUInt32BigEndian(header.AsSpan(268),HeaderSum());
        foreach(var s in Sections){
            var range=Body.AsSpan(s.PsoOffset,s.ChksOffset+20-s.PsoOffset);
            range.Slice(range.Length-12,8).Clear();
            uint sum=Hashing.Joaat(range,0x3fac7125,true);
            Put(s.ChksOffset+8,range.Length);
            Put(s.ChksOffset+12,(int)sum);
        }
    }
    public List<string> BadChecksums(){
        var check=new SaveFile(header.ToArray(),Body.ToArray());
        check.UpdateChecksums();
        var bad=new List<string>();
        if(!Header.SequenceEqual(check.Header)) bad.Add("header");
        foreach(var s in Sections)
            if(!Body.AsSpan(s.ChksOffset,20).SequenceEqual(check.Body.AsSpan(s.ChksOffset,20))) bad.Add(s.Name);
        return bad;
    }

    // Grow the CODE hash pool in complete 16-byte units. Block-relative links stay valid.
    public int Append(Pso p,Pso.Block pool,int bytes){
        int end=pool.Offset+pool.Length;
        int pad=(-end)&15;
        int shift=(Math.Max(0,bytes-pad)+15)&~15;
        int basePos=Sections[0].PsoOffset;
        if(end+pad>basePos+Int(basePos+4) || p.Blocks.Any(b=>b!=pool && b.Offset>=end && b.Offset<end+pad))
            throw new InvalidDataException("Unsupported pool alignment");
        Put(pool.Map+12,pool.Length+bytes);
        if(shift==0)return end;
        foreach(var b in p.Blocks.Where(b=>b.Offset>=end+pad)) Put(b.Map+4,b.Offset-basePos+shift);
        Put(basePos+4,Int(basePos+4)+shift);
        for(int i=0;i<=Little(16);i++){
            int off=i==0?12:12+16*i;
            B.WriteInt32LittleEndian(Body.AsSpan(off),Little(off)+shift);
        }
        var expanded=new byte[Body.Length+shift];
        int cut=end+pad;
        Body.AsSpan(0,cut).CopyTo(expanded);
        expanded.AsSpan(cut,shift).Fill(0x70);
        Body.AsSpan(cut).CopyTo(expanded.AsSpan(cut+shift));
        Body=expanded;
        return end;
    }
}

sealed class Pso
{
    public const byte TypeStruct=12;
    public record Field(uint Hash,byte Type,int Offset,uint Ref);
    public record Struct(uint Hash,int Length,List<Field> Fields);
    public record Block(uint StructHash,int Offset,int Length,int Map);
    public List<Block> Blocks {get;}=[];
    public Dictionary<uint,Struct> Structs {get;}=[];
    public Pso(byte[] body,SaveFile.Section section){
        int Read(int pos)=>B.ReadInt32BigEndian(body.AsSpan(pos));
        int origin=section.PsoOffset,limit=origin+Read(origin+4);
        if(limit>section.ChksOffset || limit<=origin) throw new InvalidDataException("Invalid PSIN");
        for(int pos=limit;pos<=section.ChksOffset-8;){
            int len=Read(pos+4);
            if(len<8 || len>section.ChksOffset-pos)throw new InvalidDataException("Invalid chunk");
            int stop=pos+len;
            switch(Encoding.ASCII.GetString(body,pos,4)){
                case "PMAP":
                    int count=B.ReadUInt16BigEndian(body.AsSpan(pos+16));
                    if(count*16+24>len)throw new InvalidDataException("Invalid PMAP");
                    for(int j=pos+24;count-->0;j+=16){
                        int offset=checked(origin+Read(j+4)),size=Read(j+12);
                        if(offset<origin || size<0 || size>limit-offset)throw new InvalidDataException("Invalid block");
                        Blocks.Add(new((uint)Read(j),offset,size,j));
                    }
                    break;
                case "PSCH":
                    int total=Read(pos+8);
                    if(total<0 || total>(len-12)/8)throw new InvalidDataException("Invalid schema");
                    for(int j=pos+12;total-->0;j+=8){
                        int d=checked(pos+Read(j+4));
                        if(d<pos || d>stop-4)throw new InvalidDataException("Invalid definition");
                        if(body[d]!=0)continue;
                        int fields=Read(d)&65535;
                        if(d+12+fields*12>stop)throw new InvalidDataException("Invalid members");
                        uint id=(uint)Read(j);
                        var model=new Struct(id,Read(d+4),[]);
                        Structs.Add(id,model);
                        for(int k=d+12;fields-->0;k+=12){
                            int flags=Read(k+4);
                            int delta=(flags&65535)|((flags>>6)&0x30000);
                            model.Fields.Add(new((uint)Read(k),body[k+4],delta,(uint)Read(k+8)));
                        }
                    }
                    break;
            }
            pos=stop;
        }
    }
    public IEnumerable<int> Instances(uint id){
        if(!Structs.TryGetValue(id,out var model)||model.Length<=0)yield break;
        foreach(var block in Blocks.Where(b=>b.StructHash==id))
            for(int i=0;i<=block.Length-model.Length;i+=model.Length)yield return block.Offset+i;
    }
    public Field? FindField(uint id,uint key)=>Structs.GetValueOrDefault(id)?.Fields.Find(f=>f.Hash==key);
    public int FieldOffset(uint id,uint key)=>FindField(id,key)?.Offset??throw new InvalidDataException($"Missing {id:X8}/{key:X8}");
    public (int Offset,Struct Struct)? LocateStruct(params uint[] path){
        var roots=Structs.Values.Where(s=>FindField(s.Hash,path[0])?.Type==12).ToArray();
        if(roots.Length!=1 || Instances(roots[0].Hash).ToArray() is not [var offset])return null;
        var current=roots[0];
        foreach(uint id in path){
            var f=FindField(current.Hash,id);
            if(f?.Type!=12 || !Structs.TryGetValue(f.Ref,out var next)||next.Length>current.Length-f.Offset)return null;
            offset+=f.Offset;
            current=next;
        }
        return (offset,current);
    }
}
