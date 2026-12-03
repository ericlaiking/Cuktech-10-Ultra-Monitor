using System.Buffers.Binary;
using System.Text;

namespace Cuktech.Core.Protocol;

public sealed class SpecProtocolException : Exception
{
    public SpecProtocolException(string message) : base(message) { }
}

public enum SpecOpcode : byte
{
    SetProperties = 0x00,
    SetPropertiesRsp = 0x01,
    GetProperties = 0x02,
    GetPropertiesRsp = 0x03,
    PropertiesChanged = 0x04,
    Action = 0x05,
    ActionRsp = 0x06,
    EventOccured = 0x07,
    ProtocolExchange = 0xF0
}

public enum SpecValueType : byte
{
    Bool = 0,
    UInt8 = 1,
    Int8 = 2,
    UInt16 = 3,
    Int16 = 4,
    UInt32 = 5,
    Int32 = 6,
    UInt64 = 7,
    Int64 = 8,
    Float = 9,
    String = 10,
    Raw = 15
}

public sealed record PropertyReadReq(byte Siid, ushort Piid);
public sealed record PropertyWriteReq(byte Siid, ushort Piid, SpecValueType ValueType, object Value);
public sealed record PropertyValue(byte Siid, ushort Piid, short Code = 0, SpecValueType? ValueType = null, object? Value = null);
public sealed record ActionArg(ushort Piid, SpecValueType ValueType, object Value);

public sealed record SpecFrame(
    int Version,
    ushort Tid,
    SpecOpcode Opcode,
    IReadOnlyList<PropertyValue> Properties,
    short? ActionCode = null,
    IReadOnlyList<ActionArg>? ActionOut = null,
    byte? EventSiid = null,
    byte? EventEiid = null,
    IReadOnlyList<ActionArg>? EventArgs = null,
    byte[]? RawPayload = null
);

public static class SpecV2
{
    public static byte[] EncodeValue(SpecValueType valueType, object value)
    {
        switch (valueType)
        {
            case SpecValueType.Bool:
                return [Convert.ToBoolean(value) ? (byte)1 : (byte)0];
            case SpecValueType.UInt8:
                return [Convert.ToByte(value)];
            case SpecValueType.Int8:
                return [unchecked((byte)Convert.ToSByte(value))];
            case SpecValueType.UInt16:
            {
                var buf = new byte[2];
                BinaryPrimitives.WriteUInt16LittleEndian(buf, Convert.ToUInt16(value));
                return buf;
            }
            case SpecValueType.Int16:
            {
                var buf = new byte[2];
                BinaryPrimitives.WriteInt16LittleEndian(buf, Convert.ToInt16(value));
                return buf;
            }
            case SpecValueType.UInt32:
            {
                var buf = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(buf, Convert.ToUInt32(value));
                return buf;
            }
            case SpecValueType.Int32:
            {
                var buf = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(buf, Convert.ToInt32(value));
                return buf;
            }
            case SpecValueType.UInt64:
            {
                var buf = new byte[8];
                BinaryPrimitives.WriteUInt64LittleEndian(buf, Convert.ToUInt64(value));
                return buf;
            }
            case SpecValueType.Int64:
            {
                var buf = new byte[8];
                BinaryPrimitives.WriteInt64LittleEndian(buf, Convert.ToInt64(value));
                return buf;
            }
            case SpecValueType.Float:
            {
                var buf = new byte[4];
                BinaryPrimitives.WriteSingleLittleEndian(buf, Convert.ToSingle(value));
                return buf;
            }
            case SpecValueType.String:
                if (value is byte[] rawBytes) return rawBytes;
                return Encoding.UTF8.GetBytes(value.ToString() ?? string.Empty);
            default:
                throw new SpecProtocolException($"Unsupported value type: {valueType}");
        }
    }

    public static object? DecodeValue(SpecValueType valueType, ReadOnlySpan<byte> raw)
    {
        switch (valueType)
        {
            case SpecValueType.String:
                return Encoding.UTF8.GetString(raw);
            case SpecValueType.Bool:
                if (raw.Length < 1) throw new SpecProtocolException("Empty bool payload.");
                return raw[0] != 0;
            case SpecValueType.Raw:
                return raw.IsEmpty ? null : raw.ToArray();
            case SpecValueType.UInt8:
                return PadUnsigned(raw, 1)[0];
            case SpecValueType.Int8:
                EnsureLength(valueType, raw, 1);
                return unchecked((sbyte)raw[0]);
            case SpecValueType.UInt16:
                return BinaryPrimitives.ReadUInt16LittleEndian(PadUnsigned(raw, 2));
            case SpecValueType.Int16:
                EnsureLength(valueType, raw, 2);
                return BinaryPrimitives.ReadInt16LittleEndian(raw);
            case SpecValueType.UInt32:
                return BinaryPrimitives.ReadUInt32LittleEndian(PadUnsigned(raw, 4));
            case SpecValueType.Int32:
                EnsureLength(valueType, raw, 4);
                return BinaryPrimitives.ReadInt32LittleEndian(raw);
            case SpecValueType.UInt64:
                return BinaryPrimitives.ReadUInt64LittleEndian(PadUnsigned(raw, 8));
            case SpecValueType.Int64:
                EnsureLength(valueType, raw, 8);
                return BinaryPrimitives.ReadInt64LittleEndian(raw);
            case SpecValueType.Float:
                EnsureLength(valueType, raw, 4);
                return BinaryPrimitives.ReadSingleLittleEndian(raw);
            default:
                return raw.IsEmpty ? null : raw.ToArray();
        }
    }

    private static byte[] PadUnsigned(ReadOnlySpan<byte> raw, int expected)
    {
        if (raw.Length == expected) return raw.ToArray();
        if (raw.Length < expected)
        {
            var padded = new byte[expected];
            raw.CopyTo(padded);
            return padded;
        }
        throw new SpecProtocolException($"Length mismatch: expected {expected}, got {raw.Length}.");
    }

    private static void EnsureLength(SpecValueType type, ReadOnlySpan<byte> raw, int expected)
    {
        if (raw.Length != expected)
            throw new SpecProtocolException($"Length mismatch for {type}: expected {expected}, got {raw.Length}.");
    }

    private static ushort EncodeTypeAndLen(SpecValueType valueType, int length)
    {
        if (length is < 0 or > 0x0FFF)
            throw new SpecProtocolException($"Value too large for 12-bit length field: {length}");
        return (ushort)((((int)valueType & 0x0F) << 12) | (length & 0x0FFF));
    }

    private static (SpecValueType ValueType, int Length) DecodeTypeAndLen(ushort word)
    {
        byte typeId = (byte)((word >> 12) & 0x0F);
        int length = word & 0x0FFF;
        var vtype = Enum.IsDefined(typeof(SpecValueType), typeId)
            ? (SpecValueType)typeId
            : SpecValueType.Raw;
        return (vtype, length);
    }

    private static byte[] BuildFrame(int version, ushort tid, SpecOpcode opcode, ReadOnlySpan<byte> body)
    {
        int totalLen = 5 + body.Length;
        if (totalLen > 0x0FFF)
            throw new SpecProtocolException($"Spec frame too long: {totalLen}");

        var frame = new byte[totalLen];
        ushort header = (ushort)(((version & 0x0F) << 12) | (totalLen & 0x0FFF));
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(0, 2), header);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2, 2), tid);
        frame[4] = (byte)opcode;
        body.CopyTo(frame.AsSpan(5));
        return frame;
    }

    public static byte[] EncodeProtocolExchange(ushort tid, int version = 2)
        => BuildFrame(version, tid, SpecOpcode.ProtocolExchange, []);

    public static byte[] EncodeGetProperties(ushort tid, IReadOnlyList<PropertyReadReq> props, int version = 2)
    {
        if (props.Count is < 1 or > 255)
            throw new SpecProtocolException($"Invalid property count: {props.Count}");

        var body = new byte[1 + props.Count * 3];
        body[0] = (byte)props.Count;
        int offset = 1;
        foreach (var p in props)
        {
            body[offset++] = p.Siid;
            BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(offset, 2), p.Piid);
            offset += 2;
        }
        return BuildFrame(version, tid, SpecOpcode.GetProperties, body);
    }

    public static byte[] EncodeSetProperties(ushort tid, IReadOnlyList<PropertyWriteReq> props, int version = 2)
    {
        if (props.Count is < 1 or > 255)
            throw new SpecProtocolException($"Invalid property count: {props.Count}");

        using var ms = new MemoryStream();
        ms.WriteByte((byte)props.Count);
        Span<byte> hdr = stackalloc byte[5];
        foreach (var p in props)
        {
            var encoded = EncodeValue(p.ValueType, p.Value);
            hdr[0] = p.Siid;
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(1, 2), p.Piid);
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(3, 2), EncodeTypeAndLen(p.ValueType, encoded.Length));
            ms.Write(hdr);
            ms.Write(encoded);
        }
        return BuildFrame(version, tid, SpecOpcode.SetProperties, ms.ToArray());
    }

    public static byte[] EncodeAction(ushort tid, byte siid, byte aiid, IReadOnlyList<ActionArg>? args = null, int version = 2)
    {
        args ??= [];
        using var ms = new MemoryStream();
        ms.WriteByte(siid);
        ms.WriteByte(aiid);
        ms.WriteByte((byte)args.Count);
        Span<byte> hdr = stackalloc byte[4];
        foreach (var arg in args)
        {
            var encoded = EncodeValue(arg.ValueType, arg.Value);
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(0, 2), arg.Piid);
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(2, 2), EncodeTypeAndLen(arg.ValueType, encoded.Length));
            ms.Write(hdr);
            ms.Write(encoded);
        }
        return BuildFrame(version, tid, SpecOpcode.Action, ms.ToArray());
    }

    public static byte[] EncodeGetPropertiesRsp(ushort tid, IReadOnlyList<PropertyValue> props, int version = 2)
    {
        using var ms = new MemoryStream();
        ms.WriteByte((byte)props.Count);
        Span<byte> hdr = stackalloc byte[5];
        Span<byte> tl = stackalloc byte[2];
        foreach (var p in props)
        {
            hdr[0] = p.Siid;
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(1, 2), p.Piid);
            BinaryPrimitives.WriteInt16LittleEndian(hdr.Slice(3, 2), p.Code);
            ms.Write(hdr);
            if (p.Code == 0 && p.ValueType.HasValue && p.Value is not null)
            {
                var enc = EncodeValue(p.ValueType.Value, p.Value);
                BinaryPrimitives.WriteUInt16LittleEndian(tl, EncodeTypeAndLen(p.ValueType.Value, enc.Length));
                ms.Write(tl);
                ms.Write(enc);
            }
        }
        return BuildFrame(version, tid, SpecOpcode.GetPropertiesRsp, ms.ToArray());
    }

    public static byte[] EncodeSetPropertiesRsp(ushort tid, IReadOnlyList<PropertyValue> props, int version = 2)
    {
        var body = new byte[1 + props.Count * 5];
        body[0] = (byte)props.Count;
        int offset = 1;
        foreach (var p in props)
        {
            body[offset] = p.Siid;
            BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(offset + 1, 2), p.Piid);
            BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(offset + 3, 2), p.Code);
            offset += 5;
        }
        return BuildFrame(version, tid, SpecOpcode.SetPropertiesRsp, body);
    }

    public static byte[] EncodePropertiesChanged(IReadOnlyList<PropertyValue> props, int version = 2)
    {
        using var ms = new MemoryStream();
        ms.WriteByte((byte)props.Count);
        Span<byte> hdr = stackalloc byte[5];
        foreach (var p in props)
        {
            if (!p.ValueType.HasValue || p.Value is null) continue;
            var enc = EncodeValue(p.ValueType.Value, p.Value);
            hdr[0] = p.Siid;
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(1, 2), p.Piid);
            BinaryPrimitives.WriteUInt16LittleEndian(hdr.Slice(3, 2), EncodeTypeAndLen(p.ValueType.Value, enc.Length));
            ms.Write(hdr);
            ms.Write(enc);
        }
        return BuildFrame(version, 0, SpecOpcode.PropertiesChanged, ms.ToArray());
    }

    public static byte[] EncodeActionRsp(ushort tid, short code, int version = 2)
    {
        var body = new byte[3];
        BinaryPrimitives.WriteInt16LittleEndian(body.AsSpan(0, 2), code);
        body[2] = 0;
        return BuildFrame(version, tid, SpecOpcode.ActionRsp, body);
    }

    public static SpecFrame DecodeFrame(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 5)
            throw new SpecProtocolException($"Spec frame too short ({frame.Length} bytes).");

        ushort header = BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(0, 2));
        ushort tid = BinaryPrimitives.ReadUInt16LittleEndian(frame.Slice(2, 2));
        byte opcodeRaw = frame[4];

        int version = (header >> 12) & 0x0F;
        int declaredLen = header & 0x0FFF;
        if (declaredLen > frame.Length)
            throw new SpecProtocolException($"Truncated Spec frame: declared {declaredLen}, got {frame.Length}.");

        if (!Enum.IsDefined(typeof(SpecOpcode), opcodeRaw))
            throw new SpecProtocolException($"Unknown MIoT-BLE Spec opcode: 0x{opcodeRaw:X2}");

        var opcode = (SpecOpcode)opcodeRaw;
        var body = frame.Slice(5, declaredLen - 5);

        switch (opcode)
        {
            case SpecOpcode.ProtocolExchange:
                return new SpecFrame(version, tid, opcode, [], RawPayload: body.ToArray());

            case SpecOpcode.SetPropertiesRsp:
            {
                if (body.Length < 1) throw new SpecProtocolException("Empty set_properties-rsp body.");
                int count = body[0];
                int offset = 1;
                var props = new List<PropertyValue>(count);
                for (int i = 0; i < count; i++)
                {
                    if (offset + 5 > body.Length) throw new SpecProtocolException("Truncated set_properties-rsp entry.");
                    byte siid = body[offset];
                    ushort piid = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset + 1, 2));
                    short code = BinaryPrimitives.ReadInt16LittleEndian(body.Slice(offset + 3, 2));
                    offset += 5;
                    props.Add(new PropertyValue(siid, piid, code));
                }
                return new SpecFrame(version, tid, opcode, props, RawPayload: body.ToArray());
            }

            case SpecOpcode.GetPropertiesRsp:
            {
                if (body.Length < 1) throw new SpecProtocolException("Empty get_properties-rsp body.");
                int count = body[0];
                int offset = 1;
                var props = new List<PropertyValue>(count);
                for (int i = 0; i < count; i++)
                {
                    if (offset + 5 > body.Length) throw new SpecProtocolException("Truncated get_properties-rsp entry header.");
                    byte siid = body[offset];
                    ushort piid = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset + 1, 2));
                    short code = BinaryPrimitives.ReadInt16LittleEndian(body.Slice(offset + 3, 2));
                    offset += 5;
                    if (code != 0)
                    {
                        props.Add(new PropertyValue(siid, piid, code));
                        continue;
                    }
                    if (offset + 2 > body.Length) throw new SpecProtocolException("Truncated get_properties-rsp type_len.");
                    ushort typeLen = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset, 2));
                    offset += 2;
                    var (vtype, vlen) = DecodeTypeAndLen(typeLen);
                    if (offset + vlen > body.Length) throw new SpecProtocolException("Truncated get_properties-rsp value bytes.");
                    var val = DecodeValue(vtype, body.Slice(offset, vlen));
                    offset += vlen;
                    props.Add(new PropertyValue(siid, piid, 0, vtype, val));
                }
                return new SpecFrame(version, tid, opcode, props, RawPayload: body.ToArray());
            }

            case SpecOpcode.PropertiesChanged:
            {
                if (body.Length < 1) throw new SpecProtocolException("Empty properties_changed body.");
                int count = body[0];
                int offset = 1;
                var props = new List<PropertyValue>(count);
                for (int i = 0; i < count; i++)
                {
                    if (offset + 5 > body.Length) throw new SpecProtocolException("Truncated properties_changed entry header.");
                    byte siid = body[offset];
                    ushort piid = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset + 1, 2));
                    ushort typeLen = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset + 3, 2));
                    offset += 5;
                    var (vtype, vlen) = DecodeTypeAndLen(typeLen);
                    if (offset + vlen > body.Length) throw new SpecProtocolException("Truncated properties_changed value bytes.");
                    var val = DecodeValue(vtype, body.Slice(offset, vlen));
                    offset += vlen;
                    props.Add(new PropertyValue(siid, piid, 0, vtype, val));
                }
                return new SpecFrame(version, tid, opcode, props, RawPayload: body.ToArray());
            }

            case SpecOpcode.ActionRsp:
            {
                if (body.Length < 2) throw new SpecProtocolException("Truncated action-rsp code.");
                short code = BinaryPrimitives.ReadInt16LittleEndian(body.Slice(0, 2));
                var outArgs = new List<ActionArg>();
                if (code == 0 && body.Length >= 3)
                {
                    int count = body[2];
                    int offset = 3;
                    for (int i = 0; i < count; i++)
                    {
                        if (offset + 4 > body.Length) throw new SpecProtocolException("Truncated action-rsp output entry.");
                        ushort piid = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset, 2));
                        ushort typeLen = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset + 2, 2));
                        offset += 4;
                        var (vtype, vlen) = DecodeTypeAndLen(typeLen);
                        if (offset + vlen > body.Length) throw new SpecProtocolException("Truncated action-rsp value bytes.");
                        var val = DecodeValue(vtype, body.Slice(offset, vlen));
                        offset += vlen;
                        if (val is not null)
                            outArgs.Add(new ActionArg(piid, vtype, val));
                    }
                }
                return new SpecFrame(version, tid, opcode, [], ActionCode: code, ActionOut: outArgs, RawPayload: body.ToArray());
            }

            case SpecOpcode.EventOccured:
            {
                if (body.Length < 3) throw new SpecProtocolException("Truncated event_occured header.");
                byte siid = body[0];
                byte eiid = body[1];
                int count = body[2];
                int offset = 3;
                var evArgs = new List<ActionArg>();
                for (int i = 0; i < count; i++)
                {
                    if (offset + 4 > body.Length) throw new SpecProtocolException("Truncated event_occured arg header.");
                    ushort piid = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset, 2));
                    ushort typeLen = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset + 2, 2));
                    offset += 4;
                    var (vtype, vlen) = DecodeTypeAndLen(typeLen);
                    if (offset + vlen > body.Length) throw new SpecProtocolException("Truncated event_occured arg value.");
                    var val = DecodeValue(vtype, body.Slice(offset, vlen));
                    offset += vlen;
                    if (val is not null)
                        evArgs.Add(new ActionArg(piid, vtype, val));
                }
                return new SpecFrame(version, tid, opcode, [], EventSiid: siid, EventEiid: eiid, EventArgs: evArgs, RawPayload: body.ToArray());
            }

            default:
                return new SpecFrame(version, tid, opcode, [], RawPayload: body.ToArray());
        }
    }
}
