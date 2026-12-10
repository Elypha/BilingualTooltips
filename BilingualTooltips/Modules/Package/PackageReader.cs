using System.Buffers.Binary;

namespace BilingualTooltips.Modules.Package;

// reads package data front to back, running past the end throws
internal ref struct PackageReader
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public PackageReader(ReadOnlySpan<byte> data)
    {
        _data = data;
    }

    public bool AtEnd => _position == _data.Length;

    public byte U8() => _data[Skip(1)];

    public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Bytes(4));

    public int Count() => checked((int)U32());

    public int[] Counts(int count)
    {
        var values = new int[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = Count();
        }

        return values;
    }

    // returns where the skipped bytes start
    public int Skip(int length)
    {
        if ((uint)length > (uint)(_data.Length - _position))
            throw new InvalidOperationException("Package data is shorter than its counts say.");

        var start = _position;
        _position += length;
        return start;
    }

    public ReadOnlySpan<byte> Bytes(int length) => _data.Slice(Skip(length), length);

    public string Utf8(int length) => StrictUtf8.GetString(Bytes(length));

    public string[] Utf8s(int[] lengths)
    {
        var values = new string[lengths.Length];
        for (var index = 0; index < lengths.Length; index++)
        {
            values[index] = Utf8(lengths[index]);
        }

        return values;
    }

    public void End()
    {
        if (!AtEnd)
            throw new InvalidOperationException("Package data has trailing bytes.");
    }
}
