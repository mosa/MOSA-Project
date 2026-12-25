// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestSerializerTests
{
	[Fact]
	public void X86MessagePreservesTheExistingLayout()
	{
		var unitTest = CreateUnitTest(0x87654321, 17, 0x1122334455667788L);

		Assert.Equal(new[] { unchecked((int)0x87654321), 1, 3, 17, 0x55667788, 0x11223344 },
			UnitTestSerializer.SerializeUnitTestMessage(unitTest));
		Assert.Equal(UnitTestSerializer.SerializeUnitTestMessage(unitTest), UnitTestSerializer.SerializeUnitTestMessage(unitTest, 4));
	}

	[Fact]
	public void X64MessageIncludesBothAddressWords()
	{
		var unitTest = CreateUnitTest(unchecked((long)0xFEDCBA9887654321UL), 17, 0x1122334455667788L);

		Assert.Equal(new[] { unchecked((int)0x87654321), unchecked((int)0xFEDCBA98), 1, 4, 17, 0, 0x55667788, 0x11223344 },
			UnitTestSerializer.SerializeUnitTestMessage(unitTest, 8));
	}

	[Fact]
	public void ARM32SingleReturnUsesDistinctResultType()
	{
		var unitTest = CreateUnitTest(0x1234, 1.5f);
		typeof(MosaType).GetProperty(nameof(MosaType.TypeCode)).SetValue(unitTest.MosaMethod.Signature.ReturnType, MosaTypeCode.R4);

		Assert.Equal(new[] { 0x1234, 4, 1, 0x3fc00000 }, UnitTestSerializer.SerializeUnitTestMessage(unitTest, 4, true));
		Assert.Equal(new[] { 0x1234, 3, 1, 0x3fc00000 }, UnitTestSerializer.SerializeUnitTestMessage(unitTest, 4));
		Assert.Throws<ArgumentException>(() => UnitTestSerializer.SerializeUnitTestMessage(unitTest, 8, true));
	}

	[Fact]
	public void ARM64SingleReturnUsesEightByteSlotsAndDistinctResultType()
	{
		var unitTest = CreateUnitTest(0x1234, 1.5f, -2L);
		typeof(MosaType).GetProperty(nameof(MosaType.TypeCode)).SetValue(unitTest.MosaMethod.Signature.ReturnType, MosaTypeCode.R4);

		Assert.Equal(new[] { 0x1234, 0, 4, 4, 0x3fc00000, 0, -2, -1 }, UnitTestSerializer.SerializeUnitTestMessage(unitTest, 8, arm64: true));
		Assert.Throws<ArgumentException>(() => UnitTestSerializer.SerializeUnitTestMessage(unitTest, 4, arm64: true));
	}

	[Fact]
	public void X64ArgumentsOccupyEightByteSlotsInOrder()
	{
		var unitTest = CreateUnitTest(0x1234, (sbyte)-2, 1.5f, -2.0, uint.MaxValue, ulong.MaxValue);

		Assert.Equal(new[] { 0x1234, 0, 1, 10, -2, 0, 0x3fc00000, 0, 0, unchecked((int)0xc0000000), -1, 0, -1, -1 },
			UnitTestSerializer.SerializeUnitTestMessage(unitTest, 8));
	}

	[Fact]
	public void X64MessageWithNoArgumentsHasZeroWordCount()
	{
		var unitTest = CreateUnitTest(0x1234567887654321);

		Assert.Equal(new[] { unchecked((int)0x87654321), 0x12345678, 1, 0 },
			UnitTestSerializer.SerializeUnitTestMessage(unitTest, 8));
	}

	[Fact]
	public void X64MessageRejectsArgumentsThatExceedTheByteLengthField()
	{
		var largest = CreateUnitTest(0x1234, Enumerable.Repeat<object>(1, 29).ToArray());
		var oversized = CreateUnitTest(0x1234, Enumerable.Repeat<object>(1, 30).ToArray());

		Assert.Equal(248, UnitTestSerializer.SerializeUnitTestMessage(largest, 8).Count * sizeof(int));
		Assert.Throws<NotSupportedException>(() => UnitTestSerializer.SerializeUnitTestMessage(oversized, 8));
	}

	[Fact]
	public void UnsupportedReturnTypeIsRejected()
	{
		var unitTest = CreateUnitTest(0x1234);
		typeof(MosaType).GetProperty(nameof(MosaType.TypeCode)).SetValue(unitTest.MosaMethod.Signature.ReturnType, MosaTypeCode.Object);

		Assert.Throws<NotSupportedException>(() => UnitTestSerializer.SerializeUnitTestMessage(unitTest, 8));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(16)]
	public void InvalidPointerSizeIsRejected(int pointerSize)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => UnitTestSerializer.SerializeUnitTestMessage(CreateUnitTest(0), pointerSize));
	}

	private static UnitTest CreateUnitTest(long address, params object[] values)
	{
		var returnType = (MosaType)RuntimeHelpers.GetUninitializedObject(typeof(MosaType));
		typeof(MosaType).GetProperty(nameof(MosaType.TypeCode)).SetValue(returnType, MosaTypeCode.I4);
		var method = (MosaMethod)RuntimeHelpers.GetUninitializedObject(typeof(MosaMethod));
		typeof(MosaMethod).GetProperty(nameof(MosaMethod.Signature)).SetValue(method, new MosaMethodSignature(returnType, []));

		return new UnitTest(new UnitTestInfo { Values = values }, new LinkerMethodInfo
		{
			MosaMethod = method,
			MosaMethodAddress = new IntPtr(address)
		});
	}
}
