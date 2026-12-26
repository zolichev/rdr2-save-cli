using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Rdr2Save.Core;

// Low-level, explicitly selected editor. Never accept user-supplied byte offsets.
// Only expose non-overlapping scalar leaves described by the section's own PSCH.
sealed class SectionDocument
{
    const string Format = "rdr2-section/v1";
    readonly Dictionary<string,(int pos, byte kind)> leaves = new();
    readonly Dictionary<int,string> owners = new();
    readonly Dictionary<string,object> values = new();
    readonly Pso pso;
    readonly SaveFile save;
    readonly SaveFile.Section section;
    readonly string sha;
    int visited;
    static readonly Dictionary<uint,string> Names = new()
    {
        [0x7A51A424]="activities",[0x6C4D285C]="flags",
        [0x454E4C92]="stable",[0x3DA2FC57]="bankRobberyData",[0xBF3654E2]="coachRobbery",
        [0xD1A4877F]="homeRobberyData",[0xA248BA6B]="trainData",[0x7EFC20A7]="trainFlags",
        [0xD37D7FDD]="collectiblesData",[0x64A07BA5]="legendaryFish",[0xB5D75947]="playerRPGData",
        [0x776AAB47]="hideouts",[0xFD1D9D4F]="campfires",[0x1806E28A]="featureUnlocked",
        [0xE118B47E]="rank",[0x5EA4FBD2]="gangMembersKilled",[0x1C495A94]="wasObserved",
        [0x3D86277B]="wasDiscovered",[0xD46AA2A6]="hasOwned",[0x4B93008B]="owned"
    };

    public SectionDocument(SaveFile source, string hash, string name)
    {
        save = source;
        sha = hash;
        section = source.Sections.SingleOrDefault(s=>s.Name==name) ?? throw new InvalidDataException("Unknown section");
        pso = new Pso(save.Body,section);
        for (int i=0;i<pso.Blocks.Count;i++)
        {
            var block = pso.Blocks[i];
            if (!pso.Structs.TryGetValue(block.StructHash,out var schema) || schema.Length<=0 ||
                block.Length<=0 || block.Length%schema.Length!=0) continue;
            if (block.Offset<section.PsoOffset+8 || (long)block.Offset+block.Length>section.ChksOffset)
                throw new InvalidDataException("Block outside section.");
            for (int j=0;j<block.Length/schema.Length;j++)
                Walk(schema,block.Offset+j*schema.Length,$"{i+1}/{schema.Hash:X8}/{j}",0);
        }
    }

    void Walk(Pso.Struct schema,int start,string prefix,int depth)
    {
        if (depth>24 || ++visited>250000) throw new InvalidDataException("Excessive schema nesting.");
        foreach (var f in schema.Fields)
        {
            if (f.Hash==0x100 || f.Offset>=schema.Length) continue; // array metadata
            int at = start+f.Offset;
            string path = prefix+"/"+f.Hash.ToString("X8");
            if (f.Type==Pso.TypeStruct && pso.Structs.TryGetValue(f.Ref,out var child) &&
                child.Length>0 && child.Length<=schema.Length-f.Offset)
            {
                Walk(child,at,path,depth+1);
                continue;
            }
            if (f.Type is not (0 or 5 or 6 or 7)) continue;
            int width = f.Type==0 ? 1 : 4;
            if (width>schema.Length-f.Offset) continue;
            var span = save.Body.AsSpan(at,width);
            if (f.Type==0 && span[0]>1 || f.Type==7 && !float.IsFinite(BinaryPrimitives.ReadSingleBigEndian(span))) continue;
            string type = f.Type switch {0=>"bool",5=>"i32",6=>"u32",_=>"f32"};
            path += "/"+type;
            bool ambiguous = leaves.ContainsKey(path);
            for (int i=at;i<at+width;i++)
            {
                if (owners.TryGetValue(i,out string? old))
                {
                    ambiguous=true;
                    leaves.Remove(old);
                    values.Remove(old);
                }
                else owners.Add(i,path);
            }
            if (ambiguous) continue;
            leaves.Add(path,(at,f.Type));
            values.Add(path,f.Type switch {
                0=>span[0]!=0, 5=>BinaryPrimitives.ReadInt32BigEndian(span),
                6=>BinaryPrimitives.ReadUInt32BigEndian(span), _=>BinaryPrimitives.ReadSingleBigEndian(span)
            });
        }
    }

    public object Export(string output)
    {
        var labels = Names.ToDictionary(p=>p.Key.ToString("X8"),p=>p.Value);
        var doc = new {format=Format,sourceSha256=sha,section=section.Name,labels,values};
        Program.WriteNew(output,System.Text.Encoding.UTF8.GetBytes(Json.Text(doc)));
        return new {output,sourceSha256=sha,section=section.Name,count=values.Count};
    }

    public object Import(JsonObject doc, byte[] input, Codec codec, string? output)
    {
        var expected = Json.Node(new {format=Format,sourceSha256=sha,section=section.Name,
            labels=Names.ToDictionary(p=>p.Key.ToString("X8"),p=>p.Value)});
        var target = doc["values"]?.AsObject() ?? throw new InvalidDataException("Missing section values");
        doc.Remove("values");
        if (!JsonNode.DeepEquals(doc,expected) || target.Count!=values.Count)
            throw new InvalidDataException("Wrong section format, source SHA-256, labels or field count.");
        var changes = new List<object>();
        var before = Json.Node(values);
        foreach (var (path,value) in target)
        {
            if (value==null || !leaves.TryGetValue(path,out var leaf))
                throw new InvalidDataException("Unknown or null field: "+path);
            if (JsonNode.DeepEquals(before[path],value)) continue;
            var span=save.Body.AsSpan(leaf.pos);
            switch (leaf.kind)
            {
                case 0: span[0]=value.GetValue<bool>() ? (byte)1 : (byte)0; break;
                case 5: BinaryPrimitives.WriteInt32BigEndian(span,value.GetValue<int>()); break;
                case 6: BinaryPrimitives.WriteUInt32BigEndian(span,value.GetValue<uint>()); break;
                case 7:
                    float v=value.GetValue<float>();
                    if (!float.IsFinite(v)) throw new InvalidDataException("Expected a finite float.");
                    BinaryPrimitives.WriteSingleBigEndian(span,v);
                    break;
            }
            changes.Add(new {path,from=before[path],to=value});
        }
        byte[] result=input;
        if (changes.Count>0)
        {
            var check = new SectionDocument(save,sha,section.Name);
            if (!JsonNode.DeepEquals(Json.Node(check.values),target))
                throw new InvalidDataException("Section read-back failed. Check float32 precision.");
            _ = new State(save).Values();
            result = codec.Encode(input,save);
        }
        if (output!=null) Program.WriteNew(output,result);
        return new { output,section=section.Name,sourceSha256=sha,sha256=Codec.Digest(result),changes,
            warning="Experimental scalar edits. Game-specific dependencies are not validated." };
    }
}
