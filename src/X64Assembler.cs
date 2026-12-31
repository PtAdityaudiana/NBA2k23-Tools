using System.Buffers.Binary;

namespace NBA2K23ShotTrainer;

/// <summary>
/// Minimal x86-64 machine code emitter with named local labels and RIP-relative fixups.
/// </summary>
public sealed class X64Assembler
{
    private readonly List<byte> _buf = new(1024);
    private readonly Dictionary<string, int> _labels = new(StringComparer.Ordinal);
    private readonly List<(int PatchPos, int NextIp, string Label)> _rel32Fixups = new();

    public int Position => _buf.Count;

    public void Label(string name) => _labels[name] = _buf.Count;

    public void Emit(params byte[] bytes) => _buf.AddRange(bytes);

    public void EmitU32(uint value)
    {
        Span<byte> tmp = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(tmp, value);
        for (int i = 0; i < 4; i++) _buf.Add(tmp[i]);
    }

    public void EmitI32(int value) => EmitU32(unchecked((uint)value));

    public void EmitU64(ulong value)
    {
        Span<byte> tmp = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(tmp, value);
        for (int i = 0; i < 8; i++) _buf.Add(tmp[i]);
    }

    public void Jmp(string label)
    {
        Emit(0xE9);
        int pos = _buf.Count;
        EmitI32(0);
        _rel32Fixups.Add((pos, _buf.Count, label));
    }

    public void Jcc(byte ccOpcode, string label)
    {
        Emit(0x0F, ccOpcode);
        int pos = _buf.Count;
        EmitI32(0);
        _rel32Fixups.Add((pos, _buf.Count, label));
    }

    public void Je(string label) => Jcc(0x84, label);
    public void Jne(string label) => Jcc(0x85, label);
    public void Jz(string label) => Jcc(0x84, label);
    public void Jnz(string label) => Jcc(0x85, label);
    public void Jb(string label) => Jcc(0x82, label);
    public void Jae(string label) => Jcc(0x83, label);
    public void Jbe(string label) => Jcc(0x86, label);
    public void Ja(string label) => Jcc(0x87, label);
    public void Jp(string label) => Jcc(0x8A, label);

    /// <summary>
    /// Emits `call rel32` to another offset within the same cave.
    /// </summary>
    public void CallCaveOffset(int codeStartOffsetInCave, int targetOffsetInCave)
    {
        Emit(0xE8);
        int nextIpInCave = codeStartOffsetInCave + _buf.Count + 4;
        EmitI32(targetOffsetInCave - nextIpInCave);
    }

    /// <summary>
    /// Emits `jmp rel32` to an absolute target address given the cave base address where offset 0 sits.
    /// </summary>
    public void JmpAbsolute(long codeBaseAddr, long targetAddr)
    {
        Emit(0xE9);
        long nextIp = codeBaseAddr + _buf.Count + 4;
        long rel = targetAddr - nextIp;
        if (rel < int.MinValue || rel > int.MaxValue)
            throw new InvalidOperationException($"Jump target 0x{targetAddr:X} is out of rel32 range from 0x{nextIp:X}.");
        EmitI32((int)rel);
    }

    /// <summary>
    /// Emits `lea r10, [rip + disp32]` pointing to targetOffsetInCave (relative to cave base 0).
    /// </summary>
    public void LeaR10Rip(int codeStartOffsetInCave, int targetOffsetInCave)
    {
        Emit(0x4C, 0x8D, 0x15);
        int nextIpInCave = codeStartOffsetInCave + _buf.Count + 4;
        EmitI32(targetOffsetInCave - nextIpInCave);
    }

    public byte[] Build()
    {
        byte[] result = _buf.ToArray();
        foreach (var (patchPos, nextIp, label) in _rel32Fixups)
        {
            if (!_labels.TryGetValue(label, out int target))
                throw new InvalidOperationException($"Undefined label: {label}");
            int rel = target - nextIp;
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(patchPos, 4), rel);
        }
        return result;
    }
}
