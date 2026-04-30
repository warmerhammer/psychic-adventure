namespace ImageViewer_AVN.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public abstract record BValue;

public sealed record BInt(long Value) : BValue;

public sealed record BString(byte[] Bytes) : BValue
{
    public string AsUtf8String()
        => Encoding.UTF8.GetString(Bytes);
}

public sealed record BList(List<BValue> Values) : BValue;

public sealed record BDict(Dictionary<string, BValue> Values) : BValue
{
    public bool TryGetValue(string key, out BValue? value) => Values.TryGetValue(key, out value);

    public bool TryGetString(string key, out string? value)
    {
        value = null;
        if (!Values.TryGetValue(key, out var v) || v is not BString s) return false;
        value = s.AsUtf8String();
        return true;
    }

    public bool TryGetInt64(string key, out long value)
    {
        value = 0;
        if (!Values.TryGetValue(key, out var v) || v is not BInt i) return false;
        value = i.Value;
        return true;
    }
}

public sealed class BencodeDecoder
{
    private readonly byte[] _data;
    private int _pos;

    public BencodeDecoder(byte[] data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _pos = 0;
    }

    public BValue ReadValue()
    {
        if (_pos >= _data.Length) throw new EndOfStreamException("Unexpected end of data.");

        var b = _data[_pos];

        return b switch
        {
            (byte)'i' => ReadInt(),
            (byte)'l' => ReadList(),
            (byte)'d' => ReadDict(),
            >= (byte)'0' and <= (byte)'9' => ReadString(),
            _ => throw new InvalidDataException($"Invalid bencode token at {_pos}: 0x{b:X2}")
        };
    }

    private BInt ReadInt()
    {
        Expect('i');
        long val = ReadLongUntil('e');
        Expect('e');
        return new BInt(val);
    }

    private BString ReadString()
    {
        long len = ReadLongUntil(':');
        Expect(':');

        if (len < 0 || len > int.MaxValue) throw new InvalidDataException("String length out of range.");
        if (_pos + len > _data.Length) throw new EndOfStreamException("Unexpected end of data in string.");

        var bytes = new byte[len];
        Buffer.BlockCopy(_data, _pos, bytes, 0, (int)len);
        _pos += (int)len;
        return new BString(bytes);
    }

    private BList ReadList()
    {
        Expect('l');
        var list = new List<BValue>();
        while (Peek() != (byte)'e')
            list.Add(ReadValue());
        Expect('e');
        return new BList(list);
    }

    private BDict ReadDict()
    {
        Expect('d');
        var dict = new Dictionary<string, BValue>(StringComparer.Ordinal);

        while (Peek() != (byte)'e')
        {
            // keys are bencoded strings
            var keyBytes = ReadString().Bytes;
            var key = Encoding.UTF8.GetString(keyBytes);

            var value = ReadValue();
            dict[key] = value;
        }

        Expect('e');
        return new BDict(dict);
    }

    private byte Peek()
    {
        if (_pos >= _data.Length) throw new EndOfStreamException("Unexpected end of data.");
        return _data[_pos];
    }

    private void Expect(char c)
    {
        if (_pos >= _data.Length) throw new EndOfStreamException("Unexpected end of data.");
        if (_data[_pos] != (byte)c) throw new InvalidDataException($"Expected '{c}' at {_pos}.");
        _pos++;
    }

    private long ReadLongUntil(char terminator)
    {
        // reads optional '-' + digits until terminator, does not consume terminator
        if (_pos >= _data.Length) throw new EndOfStreamException();

        bool neg = false;
        if (_data[_pos] == (byte)'-')
        {
            neg = true;
            _pos++;
        }

        if (_pos >= _data.Length) throw new EndOfStreamException();

        long value = 0;
        bool any = false;

        while (_pos < _data.Length && _data[_pos] != (byte)terminator)
        {
            byte b = _data[_pos];
            if (b < (byte)'0' || b > (byte)'9')
                throw new InvalidDataException($"Non-digit in integer at {_pos}.");

            any = true;
            value = checked(value * 10 + (b - (byte)'0'));
            _pos++;
        }

        if (!any) throw new InvalidDataException("Empty integer.");
        if (_pos >= _data.Length) throw new EndOfStreamException();

        return neg ? -value : value;
    }
}