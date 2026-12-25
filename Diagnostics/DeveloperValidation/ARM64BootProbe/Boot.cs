// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.ARM64;
using Mosa.Runtime;
using Mosa.Runtime.Metadata;

namespace ARM64BootProbe;

public static class Boot
{
    [DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
    private static extern ulong Call64(ulong address, ulong first, ulong second, ulong third, ulong fourth, ulong fifth);

    [DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
    private static extern uint Call32(ulong address, ulong first);

    [DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
    private static extern void CallVoid(ulong address, ulong first);

    [DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
    private static extern float CallR4(ulong address, ulong first);

    [DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
    private static extern double CallR8(ulong address, ulong first);

    [StructLayout(LayoutKind.Explicit)]
    private struct FloatingBits
    {
        [FieldOffset(0)] public float Single;
        [FieldOffset(0)] public double Double;
        [FieldOffset(0)] public uint Word;
        [FieldOffset(0)] public ulong Wide;
    }

    private static ulong indirectValue;

    public static void Main() => Halt();

    public static void ForceInclude() => PlatformPlug.ForceInclude();

    public static void LimineInitialize(ulong request)
    {
        var directMap = new Pointer(request).Load64(136);

        if (directMap == 0)
            Halt();

        var offset = new Pointer(directMap).Load64(8);
        var serial = new Pointer(offset + 0x09000000UL);
        var passed = ValidateArithmetic(123, 0x10000007BUL, 5)
            && ValidateFloatingArithmetic(7.5f, 2.5f, 7.5, 2.5)
            && CompareSingle(1f, 2f) == 14 && CompareSingle(2f, 1f) == 50 && CompareSingle(-0f, 0f) == 41
            && CompareSingle(new FloatingBits { Word = 0x7FC00000 }.Single, 1f) == 2
            && CompareSingle(1f, new FloatingBits { Word = 0x7FC00000 }.Single) == 2
            && CompareDouble(1d, 2d) == 14 && CompareDouble(2d, 1d) == 50 && CompareDouble(-0d, 0d) == 41
            && CompareDouble(new FloatingBits { Wide = 0x7FF8000000000000UL }.Double, 1d) == 2
            && CompareDouble(1d, new FloatingBits { Wide = 0x7FF8000000000000UL }.Double) == 2
            && ConvertSingleBits(1.5f) == 0x3FF8000000000000UL && ConvertSingleBits(-0f) == 0x8000000000000000UL
            && ConvertSingleBits(new FloatingBits { Word = 1 }.Single) == 0x36A0000000000000UL
            && ConvertSingleBits(new FloatingBits { Word = 0x7F800000 }.Single) == 0x7FF0000000000000UL
            && ConvertDoubleBits(-2.25) == 0xC0100000u && ConvertDoubleBits(-0d) == 0x80000000u
            && ConvertDoubleBits(new FloatingBits { Wide = 0x3FF0000010000000UL }.Double) == 0x3F800000u
            && ConvertDoubleBits(new FloatingBits { Wide = 0x3FF0000010000001UL }.Double) == 0x3F800001u
            && ConvertDoubleBits(new FloatingBits { Wide = 0x7FF0000000000000UL }.Double) == 0x7F800000u
            && (ConvertDoubleBits(new FloatingBits { Wide = 0x7FF8000000000000UL }.Double) & 0x7FC00000u) == 0x7FC00000u
            && SignedToSingleBits(-23) == 0xC1B80000u && SignedToSingleBits(int.MinValue) == 0xCF000000u
            && SignedToSingleBits(16777217) == 0x4B800000u && SignedToSingleBits(int.MaxValue) == 0x4F000000u
            && SignedToDoubleBits(-23) == 0xC037000000000000UL && SignedToDoubleBits(int.MaxValue) == 0x41DFFFFFFFC00000UL
            && SignedToDoubleBits(int.MinValue) == 0xC1E0000000000000UL
            && LongToDoubleBits(long.MinValue) == 0xC3E0000000000000UL
            && LongToDoubleBits(long.MaxValue) == 0x43E0000000000000UL
            && UIntToDoubleBits(uint.MaxValue) == 0x41EFFFFFFFE00000UL
            && ULongToDoubleBits(ulong.MaxValue) == 0x43F0000000000000UL
            && SingleToSigned(23.75f) == 23 && SingleToSigned(-23.75f) == -23
            && DoubleToSigned(2147483647.9) == int.MaxValue && DoubleToSigned(-2147483648.0) == int.MinValue
            && DoubleToSigned(-0.75) == 0 && SingleToSigned(-0.75f) == 0
            && SingleToLong(-2147483648f) == -2147483648L && DoubleToLong(-4294967297.75) == -4294967297L
            && SingleToUInt(2147483648f) == 0x80000000u && DoubleToUInt(4294967295.75) == uint.MaxValue
            && SingleToULong(4294967296f) == 0x100000000UL && DoubleToULong(4294967297.75) == 0x100000001UL
            && SqrtDoubleBits(9d) == 0x4008000000000000UL && SqrtDoubleBits(-0d) == 0x8000000000000000UL
            && (SqrtDoubleBits(-1d) & 0x7FF8000000000000UL) == 0x7FF8000000000000UL
            && SqrtSingleBits(16f) == 0x40800000u && SqrtSingleBits(-0f) == 0x80000000u
            && FloorDoubleBits(1.25d) == 0x3FF0000000000000UL && FloorDoubleBits(-1.25d) == 0xC000000000000000UL
            && FloorDoubleBits(-0d) == 0x8000000000000000UL && FloorDoubleBits(new FloatingBits { Wide = 0x8000000000000001UL }.Double) == 0xBFF0000000000000UL
            && FloorDoubleBits(new FloatingBits { Wide = 0x7FF0000000000000UL }.Double) == 0x7FF0000000000000UL
            && (FloorDoubleBits(new FloatingBits { Wide = 0x7FF8000000000000UL }.Double) & 0x7FF8000000000000UL) == 0x7FF8000000000000UL
            && FloorSingleBits(1.25f) == 0x3F800000u && FloorSingleBits(-1.25f) == 0xC0000000u
            && FloorSingleBits(-0f) == 0x80000000u && FloorSingleBits(new FloatingBits { Word = 0x80000001u }.Single) == 0xBF800000u
            && FloorSingleBits(new FloatingBits { Word = 0x7F800000u }.Single) == 0x7F800000u
            && (FloorSingleBits(new FloatingBits { Word = 0x7FC00000u }.Single) & 0x7FC00000u) == 0x7FC00000u
            && RemainderDoubleBits(-5d, 3d) == 0xC000000000000000UL
            && RemainderDoubleBits(-0d, 3d) == 0x8000000000000000UL
            && RemainderSingleBits(5f, -3f) == 0x40000000u
            && RemainderSingleBits(-23f, 1f) == 0x80000000u
            && NarrowByte(0xFFFFFFAB) == 0xAB
            && WidenByte(0xFFFFFF80) == 0x80
            && ValidateIndirectCall()
            && ValidateAllocation(request, offset)
            && ValidateInactiveSchedulerCalls(serial);

        Write(serial, (byte)'#');
        Write(serial, (byte)'#');
        Write(serial, passed ? (byte)'P' : (byte)'F');
        Write(serial, (byte)'A');
        Write(serial, passed ? (byte)'S' : (byte)'I');
        Write(serial, passed ? (byte)'S' : (byte)'L');
        Write(serial, (byte)'#');
        Write(serial, (byte)'#');
        Write(serial, 10);
        Halt();
    }

    private static bool ValidateInactiveSchedulerCalls(Pointer serial)
    {
        if (Scheduler.ClockTicks != 0)
            return false;

        WriteSvcProgress(serial, (byte)'0');
        Mosa.Runtime.ARM64.Native.TriggerSchedulerStart();
        WriteSvcProgress(serial, (byte)'1');
        Mosa.Runtime.ARM64.Native.TriggerSchedulerYield();
        WriteSvcProgress(serial, (byte)'2');
        Mosa.Runtime.ARM64.Native.TriggerThreadTermination();
        WriteSvcProgress(serial, (byte)'3');
        Mosa.Runtime.ARM64.Native.TriggerSchedulerSystemCall();
        WriteSvcProgress(serial, (byte)'4');
        return Scheduler.ClockTicks == 0;
    }

    private static void WriteSvcProgress(Pointer serial, byte step)
    {
        Write(serial, (byte)'S');
        Write(serial, (byte)'V');
        Write(serial, (byte)'C');
        Write(serial, (byte)' ');
        Write(serial, step);
        Write(serial, 10);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ValidateArithmetic(uint value, ulong wide, uint divisor)
    {
        return value / divisor == 24 && value % divisor == 3
            && wide / divisor == 858993483UL && wide % divisor == 4
            && -(int)value / (int)divisor == -24 && -(int)value % (int)divisor == -3
            && -(long)wide / (long)divisor == -858993483L && -(long)wide % (long)divisor == -4;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ValidateFloatingArithmetic(float a, float b, double x, double y)
    {
        return new FloatingBits { Single = a + b }.Word == 0x41200000u
            && new FloatingBits { Single = a - b }.Word == 0x40A00000u
            && new FloatingBits { Single = a * b }.Word == 0x41960000u
            && new FloatingBits { Single = a / b }.Word == 0x40400000u
            && new FloatingBits { Double = x + y }.Wide == 0x4024000000000000UL
            && new FloatingBits { Double = x - y }.Wide == 0x4014000000000000UL
            && new FloatingBits { Double = x * y }.Wide == 0x4032C00000000000UL
            && new FloatingBits { Double = x / y }.Wide == 0x4008000000000000UL;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint CompareSingle(float a, float b)
    {
        return (a == b ? 1u : 0u) | (a != b ? 2u : 0u) | (a < b ? 4u : 0u)
            | (a <= b ? 8u : 0u) | (a > b ? 16u : 0u) | (a >= b ? 32u : 0u);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint CompareDouble(double a, double b)
    {
        return (a == b ? 1u : 0u) | (a != b ? 2u : 0u) | (a < b ? 4u : 0u)
            | (a <= b ? 8u : 0u) | (a > b ? 16u : 0u) | (a >= b ? 32u : 0u);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong ConvertSingleBits(float value) => new FloatingBits { Double = value }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint ConvertDoubleBits(double value) => new FloatingBits { Single = (float)value }.Word;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint SignedToSingleBits(int value) => new FloatingBits { Single = value }.Word;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SignedToDoubleBits(int value) => new FloatingBits { Double = value }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong LongToDoubleBits(long value) => new FloatingBits { Double = value }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong UIntToDoubleBits(uint value) => new FloatingBits { Double = value }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong ULongToDoubleBits(ulong value) => new FloatingBits { Double = value }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int SingleToSigned(float value) => (int)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int DoubleToSigned(double value) => (int)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long SingleToLong(float value) => (long)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long DoubleToLong(double value) => (long)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint SingleToUInt(float value) => (uint)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint DoubleToUInt(double value) => (uint)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SingleToULong(float value) => (ulong)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong DoubleToULong(double value) => (ulong)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SqrtDoubleBits(double value) => new FloatingBits { Double = System.Math.Sqrt(value) }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint SqrtSingleBits(float value) => new FloatingBits { Single = System.MathF.Sqrt(value) }.Word;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong FloorDoubleBits(double value) => new FloatingBits { Double = System.Math.Floor(value) }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint FloorSingleBits(float value) => new FloatingBits { Single = System.MathF.Floor(value) }.Word;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong RemainderDoubleBits(double left, double right) => new FloatingBits { Double = left % right }.Wide;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint RemainderSingleBits(float left, float right) => new FloatingBits { Single = left % right }.Word;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint NarrowByte(uint value) => (byte)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong WidenByte(uint value) => (byte)value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong ProbeIndirectTarget(ulong first, ulong second, ulong third, ulong fourth, ulong fifth)
        => first + second * 3 + third * 7 + fourth * 11 + fifth * 13;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint ProbeIndirect32(uint value) => value ^ 0xA5A51234u;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ProbeIndirectVoid(ulong value) => indirectValue = value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float ProbeIndirectR4(float value) => value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double ProbeIndirectR8(double value) => value;

    private static bool ValidateIndirectCall()
    {
        var expected = ProbeIndirectTarget(0x100000001UL, 17, 29, 0x200000003UL, 41);
        var expected32 = ProbeIndirect32(0x87654321u);
        var directSingle = new FloatingBits { Single = ProbeIndirectR4(1.25f) }.Word;
        var directDouble = new FloatingBits { Double = ProbeIndirectR8(-2.5) }.Wide;
        ProbeIndirectVoid(1);
        var wide = FindMethod("ARM64BootProbe.Boot::ProbeIndirectTarget(System.UInt64, System.UInt64, System.UInt64, System.UInt64, System.UInt64):System.UInt64");
        var word = FindMethod("ARM64BootProbe.Boot::ProbeIndirect32(System.UInt32):System.UInt32");
        var noResult = FindMethod("ARM64BootProbe.Boot::ProbeIndirectVoid(System.UInt64):System.Void");
        var single = FindMethod("ARM64BootProbe.Boot::ProbeIndirectR4(System.Single):System.Single");
        var doublePrecision = FindMethod("ARM64BootProbe.Boot::ProbeIndirectR8(System.Double):System.Double");
        if (wide == 0 || word == 0 || noResult == 0 || single == 0 || doublePrecision == 0)
            return false;

        var actual = Call64(wide, 0x100000001UL, 17, 29, 0x200000003UL, 41);
        var actual32 = Call32(word, 0x87654321u);
        var actualSingle = new FloatingBits { Single = CallR4(single, 0x3FA00000u) }.Word;
        var actualDouble = new FloatingBits { Double = CallR8(doublePrecision, 0xC004000000000000UL) }.Wide;
        CallVoid(noResult, 0xABCDEF1234567890UL);
        return actual == expected && actual32 == expected32 && indirectValue == 0xABCDEF1234567890UL
            && actualSingle == directSingle && actualSingle == 0x3FA00000u
            && actualDouble == directDouble && actualDouble == 0xC004000000000000UL;
    }

    private static ulong FindMethod(string target)
    {
        var table = Intrinsic.GetMethodLookupTable();
        var count = table.Load32();
        table += Pointer.Size;

        for (var index = 0u; index < count; index++)
        {
            var definition = new MethodDefinition(table.LoadPointer(Pointer.Size * 2));
            var name = definition.Name;
            var matches = name.Length == target.Length;
            for (var character = 0; matches && character < target.Length; character++)
                matches = name[character] == target[character];

            if (matches)
                return table.Load64();

            table += Pointer.Size * 3;
        }

        return 0;
    }

    private static bool ValidateAllocation(ulong request, ulong directMapOffset)
    {
        const uint heapSize = 1024 * 1024;
        var response = new Pointer(request).Load64(88);
        if (response == 0)
            return false;

        var map = new Pointer(response);
        var count = map.Load64(8);
        var entries = map.Load64(16);
        if (count == 0 || count > 4096 || entries == 0)
            return false;

        for (var index = 0UL; index < count; index++)
        {
            var entryAddress = new Pointer(entries + index * 8).Load64();
            if (entryAddress == 0)
                return false;

            var entry = new Pointer(entryAddress);
            var start = entry.Load64();
            var length = entry.Load64(8);
            if (entry.Load64(16) != 0 || length < heapSize || start > ulong.MaxValue - length
                || start > ulong.MaxValue - directMapOffset || heapSize > ulong.MaxValue - (start + directMapOffset))
                continue;

            InitialGCMemory.Initialize(new AddressRange(start + directMapOffset, heapSize));
            var values = new byte[64];
            if (values.Length != 64 || values[0] != 0 || values[63] != 0)
                return false;

            values[0] = 123;
            values[63] = 45;
            var signed = new short[] { short.MinValue, -1, short.MaxValue };
            var unsigned = new ushort[] { 0, 0x8000, 0xffff };
            var signedBytes = new sbyte[] { sbyte.MinValue, -1, sbyte.MaxValue };
            return values[0] == 123 && values[63] == 45 && values[1] == 0
                && LoadSignedHalfword(signed, 0) == short.MinValue && LoadSignedHalfword(signed, 1) == -1
                && LoadSignedHalfword(signed, 2) == short.MaxValue && LoadUnsignedHalfword(unsigned, 0) == 0
                && LoadUnsignedHalfword(unsigned, 1) == 0x8000 && LoadUnsignedHalfword(unsigned, 2) == 0xffff
                && LoadSignedByte(signedBytes, 0) == sbyte.MinValue && LoadSignedByte(signedBytes, 1) == -1
                && LoadSignedByte(signedBytes, 2) == sbyte.MaxValue;
        }

        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long LoadSignedHalfword(short[] values, int index) => values[index];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong LoadUnsignedHalfword(ushort[] values, int index) => values[index];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long LoadSignedByte(sbyte[] values, int index) => values[index];

    private static void Write(Pointer serial, byte value)
    {
        while ((serial.Load32(0x18) & 0x20) != 0)
        { }

        serial.Store32(value);
    }

    private static void Halt()
    {
        while (true)
        { }
    }
}
