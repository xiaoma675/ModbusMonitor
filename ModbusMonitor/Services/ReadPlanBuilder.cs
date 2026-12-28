using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed record ReadBlock(RegisterKind Kind, ushort Start, ushort Count, List<TagPlan> Tags);
public sealed record TagPlan(TagConfig Tag, int Offset, int RegCount);

public static class ReadPlanBuilder
{
    public const int MaxHoldingRegs = 125;
    public const int MaxCoils = 2000;
    public const int MergeGapRegs = 4;

    public static List<ReadBlock> Build(DeviceConfig dev)
    {
        var blocks = new List<ReadBlock>();

        foreach (var grp in dev.Tags.GroupBy(t => t.Kind))
        {
            var isCoil = grp.Key is RegisterKind.Coil or RegisterKind.DiscreteInput;
            var maxCount = isCoil ? MaxCoils : MaxHoldingRegs;
            var gap = isCoil ? MergeGapRegs * 16 : MergeGapRegs;

            var items = grp
                .Select(t => (Tag: t, Start: (int)t.Address, Len: RegCount(t.DataType)))
                .OrderBy(x => x.Start)
                .ToList();

            var current = new List<(TagConfig Tag, int Start, int Len)>();
            int blockStart = 0, blockEnd = 0;

            void Flush()
            {
                if (current.Count == 0) return;
                var count = (ushort)(blockEnd - blockStart);
                var plans = current.Select(x => new TagPlan(x.Tag, x.Start - blockStart, x.Len)).ToList();
                blocks.Add(new ReadBlock(grp.Key, (ushort)blockStart, count, plans));
                current.Clear();
            }

            foreach (var it in items)
            {
                if (current.Count == 0)
                {
                    blockStart = it.Start;
                    blockEnd = it.Start + it.Len;
                    current.Add(it);
                    continue;
                }

                var newEnd = Math.Max(blockEnd, it.Start + it.Len);
                if (it.Start - blockEnd <= gap && newEnd - blockStart <= maxCount)
                {
                    blockEnd = newEnd;
                    current.Add(it);
                }
                else
                {
                    Flush();
                    blockStart = it.Start;
                    blockEnd = it.Start + it.Len;
                    current.Add(it);
                }
            }

            Flush();
        }

        return blocks;
    }

    public static int RegCount(TagDataType t) => t switch
    {
        TagDataType.UInt32 or TagDataType.Int32 or TagDataType.Float32 => 2,
        TagDataType.Float64 => 4,
        _ => 1
    };
}