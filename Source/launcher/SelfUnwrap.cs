// C# port of AnyKyty's tools/unwrap_self.py (https://github.com/simnJS/AnyPS5, branch AnyKyty, GPL-2.0) and of
// PlayroomNative's Tools/prepare_eboot.py, so the launcher can convert a dump without Python.
// The port follows the Python step by step; Tools/check_unwrap_port.ps1 compares both outputs byte for byte.
// Only decrypted containers are handled: an encrypted one is refused, as in the original.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PlayroomNative
{
    sealed class RefusedException : Exception
    {
        public RefusedException(string message) : base(message) { }
    }

    static class SelfUnwrap
    {
        const uint SelfMagic = 0x1D3D154F, SelfMagicKernel = 0xEEF51454;
        const int RecordOffset = 0x40, RecordSize = 0x20, FirstRegion = 0x400, RecordSegmentShift = 20;
        const ulong RecordHasSegment = 0x800;
        const long MaxAlignmentPadding = 64L * 1024 * 1024, MinOutputLimit = 256L * 1024 * 1024;
        const int MaxOutputFactor = 4;
        const uint PtNull = 0, PtLoad = 1, PtDynamic = 2, PtInterp = 3, PtNote = 4, PtPhdr = 6, PtTls = 7;
        const double EntropyLimit = 7.5;
        const int EntropySample = 0x10000, EntropyLarge = 0x1000;

        sealed class Header
        {
            public int Index;
            public uint Type, Flags;
            public long Offset, Vaddr, Size, Memory, Align, Source, New;
            public Header Host, Container;
        }

        sealed class Region
        {
            public long Old, Size, Vaddr, Align, New;
        }

        struct Record
        {
            public ulong Flags;
            public long Segment, Size;
        }

        static ulong U64(byte[] data, long offset) { return BitConverter.ToUInt64(data, (int)offset); }
        static uint U32(byte[] data, long offset) { return BitConverter.ToUInt32(data, (int)offset); }
        static ushort U16(byte[] data, long offset) { return BitConverter.ToUInt16(data, (int)offset); }
        static void Put(byte[] data, long offset, ulong value) { Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 8); }
        static void Put(byte[] data, long offset, uint value) { Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 4); }
        static void Put(byte[] data, long offset, ushort value) { Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 2); }
        static long PyMod(long value, long modulus) { long r = value % modulus; return r < 0 ? r + modulus : r; }
        static bool PowerOfTwo(long value) { return value > 0 && (value & (value - 1)) == 0; }

        static double Entropy(byte[] data, long start, long length)
        {
            if (length <= 0) return 0.0;
            var counts = new long[256];
            for (long index = start; index < start + length; ++index) counts[data[index]]++;
            double result = 0;
            foreach (var count in counts)
                if (count != 0) { double p = (double)count / length; result -= p * Math.Log(p, 2); }
            return result;
        }

        static List<Record> ReadRecords(byte[] data)
        {
            var records = new List<Record>();
            long length = data.LongLength;
            for (int offset = RecordOffset; offset + RecordSize <= FirstRegion; offset += RecordSize)
            {
                ulong flags = U64(data, offset), segment = U64(data, offset + 8), size = U64(data, offset + 16), again = U64(data, offset + 24);
                if (size == 0 || size != again) break;
                if (segment >= (ulong)length || segment < 0x350 || segment % 0x10 != 0) break;
                if (size > (ulong)length) break;
                records.Add(new Record { Flags = flags, Segment = (long)segment, Size = (long)size });
            }
            return records;
        }

        static void ParseElfAt(byte[] data, long inner, out byte[] header, out List<Header> headers)
        {
            if (inner + 0x40 > data.LongLength) throw new RefusedException("inner ELF header is truncated");
            header = new byte[0x40];
            Array.Copy(data, inner, header, 0, 0x40);
            if (header[4] != 2 || header[5] != 1) throw new RefusedException("inner ELF is not 64-bit little-endian");
            uint version = U32(header, 0x14);
            if (header[6] != 1 || version != 1) throw new RefusedException("unsupported inner ELF version");
            ulong programOffset = U64(header, 0x20);
            if (U16(header, 0x12) != 62) throw new RefusedException("unsupported inner ELF machine");
            if (U16(header, 0x34) != 64) throw new RefusedException("invalid inner ELF header size");
            int entrySize = U16(header, 0x36), count = U16(header, 0x38);
            if (entrySize != 56 || count == 0) throw new RefusedException("program header table is " + count + " entries of " + entrySize + " bytes");
            if (programOffset < (ulong)header.Length) throw new RefusedException("ELF program header table overlaps the ELF header");
            if ((ulong)inner + programOffset + (ulong)(count * entrySize) > (ulong)data.LongLength) throw new RefusedException("ELF program header table does not fit the file");
            headers = new List<Header>();
            for (int index = 0; index < count; ++index)
            {
                long offset = inner + (long)programOffset + index * 56;
                uint kind = U32(data, offset), flags = U32(data, offset + 4);
                ulong fileOffset = U64(data, offset + 8), vaddr = U64(data, offset + 16), fileSize = U64(data, offset + 32),
                    memorySize = U64(data, offset + 40), alignment = U64(data, offset + 48);
                if (kind != PtNull && alignment != 0 && (alignment & (alignment - 1)) != 0) throw new RefusedException("segment " + index + " alignment is not a power of two");
                if ((kind == PtLoad || kind == PtTls) && fileSize > memorySize) throw new RefusedException("segment " + index + " file size exceeds memory size");
                if (kind == PtTls)
                {
                    if (alignment > 8192) throw new RefusedException("segment " + index + " TLS alignment exceeds 8192");
                    if (memorySize > 0x7FFF0000) throw new RefusedException("segment " + index + " TLS memory size exceeds 0x7fff0000");
                }
                if ((kind == PtLoad || kind == PtTls) && vaddr != 0 && memorySize > unchecked(0UL - vaddr)) throw new RefusedException("segment " + index + " memory range exceeds ELF64");
                if (fileOffset > long.MaxValue || vaddr > long.MaxValue || fileSize > long.MaxValue || memorySize > long.MaxValue || alignment > long.MaxValue)
                    throw new RefusedException("segment " + index + " has values this port does not handle");
                headers.Add(new Header
                {
                    Index = index, Type = kind, Flags = flags, Offset = (long)fileOffset, Vaddr = (long)vaddr, Size = (long)fileSize,
                    Memory = (long)memorySize, Align = (long)alignment, Source = (long)fileOffset
                });
            }
        }

        static long FindElf(byte[] data, long start)
        {
            for (long index = start; index + 4 <= data.LongLength; ++index)
                if (data[index] == 0x7F && data[index + 1] == (byte)'E' && data[index + 2] == (byte)'L' && data[index + 3] == (byte)'F') return index;
            return -1;
        }

        static long ParseElf(byte[] data, out byte[] header, out List<Header> headers)
        {
            long inner = FindElf(data, 0);
            if (inner < 0) throw new RefusedException("no inner ELF header");
            RefusedException first = null;
            while (inner >= 0)
            {
                try { ParseElfAt(data, inner, out header, out headers); return inner; }
                catch (RefusedException error) { if (first == null) first = error; }
                inner = FindElf(data, inner + 1);
            }
            throw first;
        }

        static T MinBy<T>(IEnumerable<T> items, Func<T, long> key) where T : class
        {
            T best = null; long bestKey = 0;
            foreach (var item in items) { var k = key(item); if (best == null || k < bestKey) { best = item; bestKey = k; } }
            return best;
        }

        static T MaxBy<T>(IEnumerable<T> items, Func<T, long> key) where T : class
        {
            T best = null; long bestKey = 0;
            foreach (var item in items) { var k = key(item); if (best == null || k > bestKey) { best = item; bestKey = k; } }
            return best;
        }

        static List<byte> PlaceSegments(byte[] data, List<Header> headers, List<Record> records)
        {
            long length = data.LongLength;
            foreach (var h in headers)
                if (h.Type == PtNull) { h.Flags = 0; h.Offset = 0; h.Vaddr = 0; h.Size = 0; h.Memory = 0; h.Align = 0; h.Source = 0; }
            var loads = headers.Where(h => h.Type == PtLoad).ToList();
            var zeroFilled = new List<byte>();
            var used = new HashSet<int>();
            var placed = new HashSet<int>();
            foreach (var record in records)
            {
                ulong target = record.Flags >> RecordSegmentShift;
                if ((record.Flags & RecordHasSegment) != 0 && target < (ulong)headers.Count && !placed.Contains((int)target) && headers[(int)target].Size == record.Size)
                {
                    headers[(int)target].Source = record.Segment;
                    placed.Add((int)target);
                }
            }
            var recorded = headers.Where(h => placed.Contains(h.Index) && h.Vaddr == 0 && h.Type != PtLoad).ToList();
            foreach (var h in headers)
            {
                if (h.Type != PtInterp || h.Vaddr != 0 || h.Size == 0 || placed.Contains(h.Index)) continue;
                var containers = loads.Where(load => load.Offset <= h.Offset && h.Offset + h.Size <= load.Offset + load.Size).ToList();
                if (containers.Count > 0) { h.Host = MinBy(containers, load => load.Size); placed.Add(h.Index); }
            }
            foreach (var h in headers)
            {
                if (h.Type != PtDynamic || h.Vaddr != 0 || h.Size == 0 || placed.Contains(h.Index)) continue;
                var containers = recorded.Where(other => other.Offset <= h.Offset && h.Offset + h.Size <= other.Offset + other.Size).ToList();
                if (containers.Count > 0)
                {
                    var container = MinBy(containers, other => other.Size);
                    h.Source = container.Source + h.Offset - container.Offset;
                    h.Container = container;
                    placed.Add(h.Index);
                }
            }
            if (recorded.Count > 0)
            {
                var last = MaxBy(recorded, h => h.Offset);
                long cursor = last.Source + last.Size;
                var trailing = headers.Where(h => !placed.Contains(h.Index) && h.Vaddr == 0 && h.Type != PtLoad && h.Size != 0 && h.Offset > last.Offset)
                    .OrderBy(h => h.Offset).ToList();
                foreach (var h in trailing)
                {
                    placed.Add(h.Index);
                    if (h.Type == PtNote) { h.Source = 0; h.Size = 0; continue; }
                    h.Source = cursor;
                    cursor += h.Size;
                    if (cursor > length) { h.Source = 0; h.Size = 0; }
                }
            }
            foreach (var h in loads)
            {
                if (h.Size == 0 || placed.Contains(h.Index)) continue;
                for (int index = 0; index < records.Count; ++index)
                {
                    if ((records[index].Flags & RecordHasSegment) != 0 || used.Contains(index)) continue;
                    if (records[index].Size == h.Size) { used.Add(index); h.Source = records[index].Segment; break; }
                }
            }
            foreach (var h in loads)
                if (h.Size != 0 && (h.Source < 0 || h.Source > length || h.Size > length - h.Source))
                    throw new RefusedException("segment " + h.Index + " does not fit the file");

            Func<long, long, Header> loadFor = (vaddr, size) =>
            {
                Header found = null;
                foreach (var h in loads)
                {
                    long end = h.Vaddr + h.Memory;
                    if (h.Memory != 0 && h.Vaddr <= vaddr && (vaddr < end || (size == 0 && vaddr == end))) found = h;
                }
                return found;
            };

            bool haveTail = false;
            long tailOffset = 0, tailShift = 0;
            foreach (var h in headers)
            {
                if (h.Type == PtLoad) continue;
                if (h.Host != null) h.Source = h.Host.Source + h.Offset - h.Host.Offset;
                if (placed.Contains(h.Index))
                {
                    var host = loadFor(h.Vaddr, h.Size);
                    if (host != null)
                    {
                        long offset = h.Vaddr - host.Vaddr;
                        if (host.Size != 0 && offset <= host.Size && h.Size <= host.Size - offset && h.Source == host.Source + offset) h.Host = host;
                    }
                    if (h.Size != 0 && (!haveTail || h.Offset > tailOffset)) { haveTail = true; tailOffset = h.Offset; tailShift = h.Source - h.Offset; }
                    continue;
                }
                if (h.Vaddr != 0 || h.Type == PtPhdr || h.Type == PtDynamic || h.Type == PtTls)
                {
                    var host = loadFor(h.Vaddr, h.Size);
                    if (host == null)
                    {
                        if (h.Size == 0) { h.Source = 0; continue; }
                        throw new RefusedException("segment " + h.Index + " vaddr is in no PT_LOAD");
                    }
                    long offset = h.Vaddr - host.Vaddr;
                    if (h.Size != 0 && (offset > host.Size || h.Size > host.Size - offset))
                    {
                        if (h.Type != PtTls || h.Size > host.Memory - offset)
                            throw new RefusedException("segment " + h.Index + " does not fit the file-backed range of PT_LOAD " + host.Index);
                        long limit = Math.Max(MaxOutputFactor * length, MinOutputLimit);
                        if (zeroFilled.Count + h.Size > limit) throw new RefusedException("segment " + h.Index + " needs too many output bytes");
                        long backedStart = host.Source + offset, backedEnd = host.Source + host.Size;
                        long backed = offset < host.Size ? Math.Max(0, Math.Min(backedEnd, length) - backedStart) : 0;
                        h.Source = length + zeroFilled.Count;
                        for (long index = 0; index < backed; ++index) zeroFilled.Add(data[backedStart + index]);
                        for (long index = backed; index < h.Size; ++index) zeroFilled.Add(0);
                        continue;
                    }
                    if (host.Size == 0 || offset > host.Size) { h.Source = 0; continue; }
                    h.Host = host;
                    h.Source = host.Source + offset;
                    if (!haveTail || h.Offset > tailOffset) { haveTail = true; tailOffset = h.Offset; tailShift = h.Source - h.Offset; }
                }
                else if (h.Size != 0)
                {
                    h.Source = h.Offset + (haveTail ? tailShift : 0);
                    if (h.Source > length) h.Source = length;
                    long keep = Math.Max(0, length - h.Source);
                    h.Size = Math.Min(h.Size, keep);
                    h.Memory = Math.Min(h.Memory, keep);
                }
            }
            long total = length + zeroFilled.Count;
            foreach (var h in headers)
            {
                if (h.Type == PtLoad && h.Size == 0) continue;
                if (h.Source < 0 || h.Source > total || h.Size > total - h.Source) throw new RefusedException("segment " + h.Index + " does not fit the file");
            }
            return zeroFilled;
        }

        static double SegmentEntropy(byte[] data, Header h)
        {
            long start = h.Source, size = h.Size;
            if (size <= EntropySample) return Entropy(data, start, Math.Min(size, data.LongLength - start));
            var offsets = new[] { 0L, (size - EntropySample) / 2, size - EntropySample };
            return offsets.Min(offset => Entropy(data, start + offset, EntropySample));
        }

        static void CheckDecrypted(byte[] data, List<Header> headers)
        {
            var encrypted = new List<string>();
            long large = 0, total = 0;
            int loadCount = 0;
            foreach (var h in headers)
            {
                if (h.Type != PtLoad || h.Size == 0) continue;
                loadCount++;
                total += h.Size;
                double value = SegmentEntropy(data, h);
                if (value >= EntropyLimit)
                {
                    encrypted.Add("segment " + h.Index + " (" + value.ToString("0.00") + " bits per byte)");
                    if (h.Size >= EntropyLarge) large += h.Size;
                }
            }
            bool every = encrypted.Count == loadCount;
            if (encrypted.Count > 0 && (every || large * 2 > total))
                throw new RefusedException((every ? "every load segment looks encrypted: " : "most load bytes look encrypted: ") + string.Join(", ", encrypted));
        }

        static bool SameBytes(byte[] data, long a, long b, long count)
        {
            long lengthA = Math.Max(0, Math.Min(count, data.LongLength - a)), lengthB = Math.Max(0, Math.Min(count, data.LongLength - b));
            if (lengthA != lengthB) return false;
            for (long index = 0; index < lengthA; ++index) if (data[a + index] != data[b + index]) return false;
            return true;
        }

        // Unwraps a decrypted SELF/fSELF container into a clean ELF. Returns the number of bytes written.
        public static long Unwrap(string input, string output)
        {
            if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                throw new RefusedException("output aliases the input container");
            byte[] data = File.ReadAllBytes(input);
            long length = data.LongLength;
            if (length < FirstRegion) throw new RefusedException("file is smaller than the SELF header area");
            uint magic = U32(data, 0);
            if (magic != SelfMagic && magic != SelfMagicKernel) throw new RefusedException("not a SELF container (magic 0x" + magic.ToString("x") + ")");

            var records = ReadRecords(data);
            byte[] elfHeader;
            List<Header> headers;
            long inner = ParseElf(data, out elfHeader, out headers);
            var phdrs = headers.Where(h => h.Type == PtPhdr).ToList();
            if (phdrs.Count > 1) throw new RefusedException("more than one PT_PHDR segment");
            var phdr = phdrs.FirstOrDefault();
            if (phdr != null)
            {
                if (phdr.Size < headers.Count * 56 || phdr.Memory < headers.Count * 56) throw new RefusedException("PT_PHDR does not cover the program header table");
                if (headers.Any(h => h.Type == PtLoad && h.Index < phdr.Index)) throw new RefusedException("PT_PHDR must precede the load segments");
            }
            var zeroFilled = PlaceSegments(data, headers, records).ToArray();
            if (phdr != null)
            {
                if (phdr.Host == null) throw new RefusedException("PT_PHDR is not in a file-backed load segment");
                long table = inner + (long)U64(elfHeader, 0x20);
                if (!SameBytes(data, phdr.Source, table, headers.Count * 56)) throw new RefusedException("PT_PHDR does not map the program header table");
            }
            CheckDecrypted(data, headers);

            var regions = new List<Region>();
            var loadRegions = new Dictionary<int, Region>();
            foreach (var h in headers)
                if (h.Type == PtLoad && h.Size != 0)
                {
                    var region = new Region { Old = h.Source, Size = h.Size, Vaddr = h.Vaddr, Align = h.Align };
                    regions.Add(region);
                    loadRegions[h.Index] = region;
                }
            Func<long, long, Region> regionFor = (offset, size) => regions.FirstOrDefault(r => r.Old <= offset && offset + size <= r.Old + r.Size);
            foreach (var h in headers)
            {
                if (h.Type == PtLoad || h.Size == 0 || h.Container != null) continue;
                if (regionFor(h.Source, h.Size) == null) regions.Add(new Region { Old = h.Source, Size = h.Size, Vaddr = h.Vaddr, Align = h.Align });
            }
            regions = regions.OrderBy(r => r.Old).ToList();   // stable, as Python's sort
            Func<Header, Region> outputRegion = h =>
            {
                var host = h.Type == PtLoad ? h : h.Host;
                Region region = null;
                if (host != null) loadRegions.TryGetValue(host.Index, out region);
                return region ?? regionFor(h.Source, h.Size);
            };

            foreach (var h in headers)
            {
                if (h.Size == 0 && (h.Type == PtLoad || h.Source == 0)) continue;
                var region = outputRegion(h);
                long alignment = h.Align;
                if (region == null || alignment <= 1 || !PowerOfTwo(alignment)) continue;
                long current = PowerOfTwo(region.Align) ? region.Align : 1;
                long address = h.Vaddr - (h.Source - region.Old);
                if (PyMod(address - region.Vaddr, Math.Min(current, alignment)) != 0)
                    throw new RefusedException("segment " + h.Index + " has incompatible alignment within its output region");
                if (alignment > current) { region.Align = alignment; region.Vaddr = address; }
            }

            long programOffset = (long)U64(elfHeader, 0x20);
            long cursor = Math.Max(FirstRegion, programOffset + headers.Count * 56);
            long padding = 0;
            foreach (var region in regions)
            {
                long alignment = PowerOfTwo(region.Align) ? region.Align : 1;
                long placedAt = cursor + PyMod(region.Vaddr - cursor, alignment);
                padding += placedAt - cursor;
                region.New = placedAt;
                cursor = placedAt + region.Size;
            }
            long emptyEnd = cursor;
            foreach (var h in headers)
                if (h.Type == PtLoad && h.Size == 0) emptyEnd = Math.Max(emptyEnd, h.Vaddr % Math.Max(h.Align, 1));
            padding += emptyEnd - cursor;
            if (padding > MaxAlignmentPadding) throw new RefusedException("segment alignment requires too much output padding");
            cursor = emptyEnd;
            long outputLimit = Math.Max(MaxOutputFactor * length, MinOutputLimit);
            if (cursor > outputLimit) throw new RefusedException("the load segments need more output than allowed");

            var result = new byte[cursor];
            foreach (var region in regions)
            {
                long start = region.Old, end = start + region.Size, target = region.New;
                long filePart = Math.Max(0, Math.Min(end, length) - start);
                if (filePart > 0) Array.Copy(data, start, result, target, filePart);
                if (filePart < region.Size)
                {
                    long tailStart = Math.Max(0, start - length), tailEnd = end - length;
                    Array.Copy(zeroFilled, tailStart, result, target + filePart, tailEnd - tailStart);
                }
            }
            foreach (var h in headers)
            {
                if (h.Size == 0 && (h.Type == PtLoad || h.Source == 0))
                {
                    h.New = h.Type == PtLoad ? h.Vaddr % Math.Max(h.Align, 1) : 0;
                    continue;
                }
                var region = outputRegion(h);
                h.New = region == null ? h.Source : region.New + (h.Source - region.Old);
                if (h.New + h.Size > result.LongLength) throw new RefusedException("segment " + h.Index + " escaped the output");
            }
            if (phdr != null)
            {
                programOffset = phdr.New;
                Put(elfHeader, 0x20, (ulong)programOffset);
            }
            Array.Copy(elfHeader, 0, result, 0, 0x40);
            Put(result, 0x28, 0UL);
            Put(result, 0x3C, (ushort)0);
            Put(result, 0x3E, (ushort)0);
            foreach (var item in headers)
            {
                long at = programOffset + item.Index * 56;
                Put(result, at, item.Type);
                Put(result, at + 4, item.Flags);
                Put(result, at + 8, (ulong)item.New);
                Put(result, at + 16, (ulong)item.Vaddr);
                Put(result, at + 24, (ulong)item.Vaddr);
                Put(result, at + 32, (ulong)item.Size);
                Put(result, at + 40, (ulong)item.Memory);
                Put(result, at + 48, (ulong)item.Align);
            }
            var directory = Path.GetDirectoryName(Path.GetFullPath(output));
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, ".unwrap-self-" + Guid.NewGuid().ToString("N"));
            try
            {
                File.WriteAllBytes(temporary, result);
                if (File.Exists(output)) File.Delete(output);
                File.Move(temporary, output);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return result.LongLength;
        }

        // Port of Tools/prepare_eboot.py: extend the first PT_LOAD's file bytes to the next 16 KiB page so the timestep
        // patch's code cave (zero bytes already in the file) is file-backed. Returns a line describing what it did.
        public static string PrepareEboot(string path)
        {
            byte[] d = File.ReadAllBytes(path);
            long phoff = (long)U64(d, 0x20);
            int phnum = U16(d, 0x38);
            var loads = new List<long[]>();   // header offset, p_offset, vaddr, filesz, memsz
            for (int i = 0; i < phnum; ++i)
            {
                long o = phoff + i * 56;
                if (U32(d, o) == 1) loads.Add(new[] { o, (long)U64(d, o + 8), (long)U64(d, o + 16), (long)U64(d, o + 32), (long)U64(d, o + 40) });
            }
            if (loads.Count < 2) throw new RefusedException("eboot.elf has fewer than two load segments");
            long ho = loads[0][0], off = loads[0][1], va = loads[0][2], fs = loads[0][3], ms = loads[0][4];
            const long page = 0x4000;
            long size = ((va + fs + page - 1) & ~(page - 1)) - va;
            long nextOff = loads.Skip(1).Min(x => x[1]), nextVa = loads.Skip(1).Min(x => x[2]);
            if (fs == size) return "text segment already ends at 0x" + (va + fs).ToString("x");
            bool tailZero = true;
            for (long index = off + fs; index < off + size; ++index) if (d[index] != 0) { tailZero = false; break; }
            if (ms != fs || off + size > nextOff || va + size > nextVa || !tailZero)
                throw new RefusedException("refusing: tail is not free zero bytes before the next segment");
            Put(d, ho + 32, (ulong)size);
            Put(d, ho + 40, (ulong)size);
            File.WriteAllBytes(path, d);
            return "text segment extended: filesz 0x" + fs.ToString("x") + " -> 0x" + size.ToString("x");
        }
    }
}
