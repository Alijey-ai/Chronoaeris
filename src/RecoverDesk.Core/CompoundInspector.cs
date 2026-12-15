using System.Buffers.Binary;
using System.Text;

namespace RecoverDesk.Core;

// Reads only allocation tables, root-level directory entries and the first record of the main stream.
internal sealed class CompoundInspector(Stream stream)
{
    private const uint End = 0xFFFFFFFE;
    private const uint Free = 0xFFFFFFFF;
    private const int MaxFatSectors = 8192;
    private const int MaxDirectorySectors = 1024;
    private readonly List<uint> _fatSectors = [];
    private readonly Dictionary<uint, byte[]> _fat = [];
    private int _sectorSize;
    private long _sectorCount;

    public static DocumentKind Identify(Stream stream) => new CompoundInspector(stream).Identify();

    private DocumentKind Identify()
    {
        Span<byte> header = stackalloc byte[512];
        stream.Position = 0;
        stream.ReadExactly(header);
        ushort version = U16(header, 26);
        ushort shift = U16(header, 30);
        if (U16(header, 28) != 0xFFFE || U16(header, 32) != 6 ||
            !((version == 3 && shift == 9) || (version == 4 && shift == 12))) throw Bad();
        _sectorSize = 1 << shift;
        _sectorCount = stream.Length / _sectorSize - 1;
        uint fatCount = U32(header, 44);
        if (fatCount is 0 or > MaxFatSectors || fatCount > _sectorCount ||
            U32(header, 56) != 4096 || stream.Length % _sectorSize != 0) throw Bad();

        var usedFat = new HashSet<uint>();
        for (int offset = 76; offset < 512 && _fatSectors.Count < fatCount; offset += 4)
            AddFatSector(U32(header, offset), usedFat);
        uint difat = U32(header, 68);
        uint difatCount = U32(header, 72);
        if (difatCount > 80) throw Bad();
        var visitedDifat = new HashSet<uint>();
        for (int index = 0; index < difatCount && _fatSectors.Count < fatCount; index++)
        {
            if (!visitedDifat.Add(difat)) throw Bad();
            var sector = ReadSector(difat);
            for (int offset = 0; offset < sector.Length - 4 && _fatSectors.Count < fatCount; offset += 4)
                AddFatSector(U32(sector, offset), usedFat);
            difat = U32(sector, sector.Length - 4);
        }
        if (_fatSectors.Count != fatCount) throw Bad();

        var directory = new List<byte[]>();
        var visited = new HashSet<uint>();
        uint next = U32(header, 48);
        while (next != End)
        {
            if (directory.Count >= MaxDirectorySectors || !visited.Add(next)) throw Bad();
            directory.Add(ReadSector(next));
            next = Next(next);
        }
        var root = ReadEntry(directory, 0);
        if (root.Type != 5) throw Bad();

        var entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<uint>();
        stack.Push(root.Child);
        visited.Clear();
        while (stack.TryPop(out uint id))
        {
            if (id == Free) continue;
            if (id == 0 || !visited.Add(id)) throw Bad();
            var entry = ReadEntry(directory, id);
            if (entry.Type is not (1 or 2) || !entries.TryAdd(entry.Name, entry)) throw Bad();
            stack.Push(entry.Left);
            stack.Push(entry.Right);
        }

        if (entries.TryGetValue("WordDocument", out var word) &&
            (entries.ContainsKey("0Table") || entries.ContainsKey("1Table")) &&
            StreamCode(word, root, U32(header, 60), U32(header, 64)) == 0xA5EC) return DocumentKind.Word;

        if ((entries.TryGetValue("Workbook", out var book) || entries.TryGetValue("Book", out book)) &&
            StreamCode(book, root, U32(header, 60), U32(header, 64)) is 0x0809 or 0x0409 or 0x0209 or 0x0009)
            return DocumentKind.Excel;
        return DocumentKind.Unknown;
    }

    private ushort StreamCode(Entry streamEntry, Entry root, uint miniFat, uint miniFatCount)
    {
        if (streamEntry.Type != 2 || streamEntry.Size < 4) throw Bad();
        if (streamEntry.Size >= 4096)
        {
            if (streamEntry.Size > (ulong)stream.Length) throw Bad();
            return U16(ReadSector(streamEntry.Start), 0);
        }
        ulong miniOffset = (ulong)streamEntry.Start * 64;
        if (root.Size > (ulong)stream.Length || miniOffset + 64 > root.Size || miniFatCount == 0 ||
            (ulong)streamEntry.Start * 4 >= (ulong)miniFatCount * (uint)_sectorSize) throw Bad();
        var fatSector = ReadAtChainIndex(miniFat, (ulong)streamEntry.Start * 4 / (uint)_sectorSize);
        var flag = U32(fatSector, (int)((ulong)streamEntry.Start * 4 % (uint)_sectorSize));
        if (flag == Free || (streamEntry.Size > 64 && flag == End)) throw Bad();
        var mini = ReadAtChainIndex(root.Start, miniOffset / (uint)_sectorSize);
        return U16(mini, (int)(miniOffset % (uint)_sectorSize));
    }

    private byte[] ReadAtChainIndex(uint current, ulong index)
    {
        if (index >= MaxDirectorySectors) throw Bad();
        var visited = new HashSet<uint>();
        for (ulong i = 0; i < index; i++)
        {
            if (!visited.Add(current)) throw Bad();
            current = Next(current);
        }
        if (visited.Contains(current)) throw Bad();
        return ReadSector(current);
    }

    private void AddFatSector(uint sector, HashSet<uint> used)
    {
        if (sector >= _sectorCount || !used.Add(sector)) throw Bad();
        _fatSectors.Add(sector);
    }

    private uint Next(uint sector)
    {
        uint perSector = (uint)_sectorSize / 4;
        if (sector >= _sectorCount || sector / perSector >= _fatSectors.Count) throw Bad();
        uint id = _fatSectors[(int)(sector / perSector)];
        if (!_fat.TryGetValue(id, out var bytes))
        {
            bytes = ReadSector(id);
            if (_fat.Count >= 64) _fat.Clear();
            _fat.Add(id, bytes);
        }
        return U32(bytes, (int)(sector % perSector * 4));
    }

    private byte[] ReadSector(uint id)
    {
        if (id >= _sectorCount) throw Bad();
        var sector = new byte[_sectorSize];
        stream.Position = ((long)id + 1) * _sectorSize;
        stream.ReadExactly(sector);
        return sector;
    }

    private Entry ReadEntry(List<byte[]> directory, uint id)
    {
        uint perSector = (uint)_sectorSize / 128;
        if (id / perSector >= directory.Count) throw Bad();
        var data = directory[(int)(id / perSector)].AsSpan((int)(id % perSector * 128), 128);
        ushort bytes = U16(data, 64);
        if (bytes is < 2 or > 64 || bytes % 2 != 0 || U16(data, bytes - 2) != 0) throw Bad();
        return new(Encoding.Unicode.GetString(data[..(bytes - 2)]), data[66], U32(data, 68),
            U32(data, 72), U32(data, 76), U32(data, 116), BinaryPrimitives.ReadUInt64LittleEndian(data[120..]));
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    private static uint U32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
    private static InvalidDataException Bad() => new("Conteneur OLE invalide ou hors limites.");
    private sealed record Entry(string Name, byte Type, uint Left, uint Right, uint Child, uint Start, ulong Size);
}
