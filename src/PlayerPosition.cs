using System.Buffers.Binary;
using System.Text.Json.Nodes;

namespace Slot;

// Two contiguous CODE vectors and a third copy in separate S000 script fields.
sealed class PlayerPosition
{
    internal record Point(float X,float Y,float Z);
    readonly SaveFile save;
    readonly record struct Location(int X,int Y,int Z);
    readonly Location[] locations;

    internal PlayerPosition(SaveFile s)
    {
        save=s;
        var code=s.Code();
        Location Vector(uint type,uint key)
        {
            if (code.Instances(type).ToArray() is not [var offset] ||
                code.FindField(type,key) is not { Type:9 } field ||
                field.Offset>code.Structs[type].Length-12)
                throw new InvalidDataException($"Unsupported CODE position {type:X8}.");
            int at=offset+field.Offset;
            return new(at,at+4,at+8);
        }

        var section=s.Sections.SingleOrDefault(x=>x.Name=="S000") ??
            throw new InvalidDataException("Missing S000 position data.");
        var script=new Pso(s.Body,section);
        if (script.LocateStruct(0x33e224a6) is not { } player)
            throw new InvalidDataException("Missing S000 player structure.");
        int Axis(uint key)
        {
            if (script.FindField(player.Struct.Hash,key) is not {Type:7} field ||
                field.Offset>player.Struct.Length-4)
                throw new InvalidDataException($"Unsupported S000 position field {key:X8}.");
            return player.Offset+field.Offset;
        }
        locations=[Vector(0x660fb7c3,0x3bfbbda9),Vector(0x8e1147ae,0x0c928991),
            new(Axis(0xaea2df41),Axis(0xf4ceeb98),Axis(0x0121043c))];
        var offsets=locations.SelectMany(p=>new[]{p.X,p.Y,p.Z}).Order().ToArray();
        for (int i=1;i<offsets.Length;i++)
            if (offsets[i]-offsets[i-1]<4) throw new InvalidDataException("Overlapping position fields.");
    }

    float Get(int at)=>BinaryPrimitives.ReadSingleBigEndian(save.Body.AsSpan(at));
    void Put(int at,float value)=>BinaryPrimitives.WriteSingleBigEndian(save.Body.AsSpan(at),value);
    Point Read(Location p)
    {
        var point=new Point(Get(p.X),Get(p.Y),Get(p.Z));
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
            throw new InvalidDataException("Non-finite player position.");
        return point;
    }

    internal object View(string sha256)
    {
        var copies=locations.Select(Read).ToArray();
        bool consistent=copies.All(p=>p==copies[0]);
        return new {sha256,consistent,position=consistent?copies[0]:null,
            copies=new {code1=copies[0],code2=copies[1],s000=copies[2]}};
    }

    internal void Move(JsonObject input,List<object> changes)
    {
        float Number(string key,double low,double high)
        {
            if (input[key] is not JsonValue v || !v.TryGetValue<double>(out var n) ||
                !double.IsFinite(n) || n<low || n>high)
                throw new InvalidDataException($"Expected position.{key} between {low} and {high}.");
            return (float)n;
        }
        if (input.Count!=3) throw new InvalidDataException("position requires exactly x, y and z.");
        var to=new Point(Number("x",-10000,10000),Number("y",-10000,10000),Number("z",-500,3000));
        var from=Read(locations[0]);
        if (locations.Any(p=>Read(p)!=from))
            throw new InvalidDataException("Position copies disagree. Use a different manual save.");
        if (from==to) return;
        foreach (var p in locations)
        {
            Put(p.X,to.X);
            Put(p.Y,to.Y);
            Put(p.Z,to.Z);
        }
        if (locations.Any(p=>Read(p)!=to)) throw new InvalidDataException("Position verification failed.");
        changes.Add(new {path="position",from,to,experimental=true,
            warning="Terrain, mission triggers and actual spawn location are not checked. Horse position is unchanged."});
    }
}
