using B = System.Buffers.Binary.BinaryPrimitives;
namespace Slot;

// CODE stores a one-based block number and a split, block-relative byte offset.
readonly record struct Link(int Block, int Offset)
{
    public static Link Read(SaveFile s, int at)
    {
        uint first = s.Id(at);
        uint high = B.ReadUInt32LittleEndian(s.Body.AsSpan(at+4));
        if (high > int.MaxValue >> 12) throw new InvalidDataException("Invalid CODE offset.");
        return new((int)(first & 0xfffff), (int)((high << 12) | (first >> 20)));
    }

    public Pso.Block Resolve(Pso p, int size)
    {
        if (Block < 1 || Block > p.Blocks.Count || Offset < 0 || Offset > p.Blocks[Block-1].Length-size)
            throw new InvalidDataException("CODE reference outside its block.");
        return p.Blocks[Block-1];
    }

    public void Write(SaveFile s, int at)
    {
        s.Put(at, (Offset << 20) | Block);
        B.WriteInt32LittleEndian(s.Body.AsSpan(at+4), Offset >> 12);
    }
}

static class Fog
{
    const uint Mask = 0xfeae3bc0;
    const int Bytes = 256 * 128;
    static int[] Offsets(SaveFile s)
    {
        var p = s.Code();
        var rows = p.Instances(Mask).ToArray();
        if (rows.Length != 2 || p.Structs[Mask].Length != 56 ||
            p.FindField(Mask,0x76ba7267) is not { Type:13, Offset:24 })
            throw new InvalidDataException("Unsupported fog schema.");
        int Start(int r)
        {
            if (s.Int(r+8)!=5 || s.Int(r+12)!=256 || s.Int(r+16)!=256 ||
                s.Int(r+32)!=Bytes || s.Int(r+36)!=Bytes || s.Int(r+40)!=128 || s.Int(r+44)!=256)
                throw new InvalidDataException("Unsupported fog dimensions.");
            var link = Link.Read(s,r+24);
            var pool = link.Resolve(p,Bytes);
            if (pool.StructHash!=2 || link.Offset!=0 && link.Offset!=Bytes)
                throw new InvalidDataException("Unsupported fog data.");
            return pool.Offset+link.Offset;
        }
        int a=Start(rows[0]), b=Start(rows[1]);
        if (b-a!=Bytes) throw new InvalidDataException("Unexpected fog layout.");
        return [a,b];
    }

    static int ClearCells(SaveFile s,int start)
    {
        int count=0;
        foreach (byte value in s.Body.AsSpan(start,Bytes))
        {
            if ((value & 15)==15) count++;
            if ((value >> 4)==15) count++;
        }
        return count;
    }

    public static object View(SaveFile s) => Offsets(s).Select((at,index) =>
        new { index, cells=Bytes*2, fullyRevealed=ClearCells(s,at) }).ToArray();

    public static void Reveal(SaveFile s,List<object> changes)
    {
        var offsets=Offsets(s);
        for (int i=0;i<offsets.Length;i++)
        {
            int from=ClearCells(s,offsets[i]);
            if (from==Bytes*2) continue;
            s.Body.AsSpan(offsets[i],Bytes).Fill(0xff);
            changes.Add(new { path=$"revealMap.{i}.fullyRevealed",from,to=Bytes*2 });
        }
    }
}
