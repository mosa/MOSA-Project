// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class ExceptionFuncletTableParserTests
{
	[Fact]
	public void FindsRangeOnlyAfterValidatingEntireTable()
	{
		var words = new ArrayWords(new uint[] { 24, 1, 3, 1, 0x100, 0x200 }, 4);

		Assert.True(ExceptionFuncletTableParser.Contains(words, 4, 3, 0x100));
		Assert.True(ExceptionFuncletTableParser.Contains(words, 4, 3, 0x1FF));
		Assert.False(ExceptionFuncletTableParser.Contains(words, 4, 3, 0x200));
		Assert.False(ExceptionFuncletTableParser.Contains(words, 4, 2, 0x100));
	}

	[Fact]
	public void SupportsNative64BitWords()
	{
		var words = new ArrayWords(new uint[] { 48, 0, 1, 0, 3, 0, 1, 0, 0x100, 0, 0x200, 0 }, 8);

		Assert.True(ExceptionFuncletTableParser.Contains(words, 8, 3, 0x100));
		Assert.False(ExceptionFuncletTableParser.Contains(words, 8, 3, 0x200));
	}

	[Theory]
	[InlineData(new uint[] { 4, 0 }, 4u)]
	[InlineData(new uint[] { 8, 0 }, 4u)]
	[InlineData(new uint[] { 12, 1, 0 }, 4u)]
	[InlineData(new uint[] { 20, 1, 0, 2, 0x100 }, 4u)]
	[InlineData(new uint[] { 24, 1, 0, 1, 0x200, 0x100 }, 4u)]
	[InlineData(new uint[] { 24, 2, 0, 0 }, 4u)]
	[InlineData(new uint[] { 28, 1, 0, 1, 0x100, 0x200, 0 }, 4u)]
	public void RejectsMalformedTables(uint[] words, uint wordSize)
	{
		Assert.False(ExceptionFuncletTableParser.Contains(new ArrayWords(words, wordSize), wordSize, 0, 0x100));
	}

	[Fact]
	public void ValidatesEntriesAfterAnEarlyMatch()
	{
		var words = new ArrayWords(new uint[] { 32, 2, 0, 1, 0x100, 0x200, 1, uint.MaxValue }, 4);

		Assert.False(ExceptionFuncletTableParser.Contains(words, 4, 0, 0x100));
	}

	private readonly struct ArrayWords : IExceptionFuncletTableWords
	{
		private readonly uint[] words;
		private readonly uint wordSize;

		public ArrayWords(uint[] words, uint wordSize)
		{
			this.words = words;
			this.wordSize = wordSize;
			Length = (uint)words.Length / (wordSize / 4);
		}

		public uint Length { get; }
		public uint Read(uint index) => words[index * (wordSize / 4)];
	}
}
