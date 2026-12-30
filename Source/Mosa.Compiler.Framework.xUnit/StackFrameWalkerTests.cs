// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class StackFrameWalkerTests
{
	[Fact]
	public void ReadsValid32And64BitHeaders()
	{
		AssertValid(pointerSize: 4, frame: 0x2000, previous: 0x3000, returnAddress: 0x5000);
		AssertValid(pointerSize: 8, frame: 0x2000, previous: 0x3000, returnAddress: 0x5000);
	}

	[Fact]
	public void PreservesNullTermination()
	{
		var words = new FakeWords(8, (0x2000, 0, 0));
		var header = StackFrameWalker.Read(words, 0x2000, 8, StackFrameBounds.Unknown);

		Assert.Equal(StackFrameReadStatus.Terminal, header.Status);
		Assert.Equal(0ul, header.PreviousFrame);
		Assert.Equal(0ul, header.ReturnAddress);
	}

	[Fact]
	public void ProcessesCurrentFrameBeforeNullPreviousLink()
	{
		var words = new FakeWords(8, (0x2000, 0, 0x5000));
		var header = StackFrameWalker.Read(words, 0x2000, 8, StackFrameBounds.Unknown, minimumPreviousFrame: 0x2000);

		Assert.Equal(StackFrameReadStatus.Valid, header.Status);
		Assert.Equal(0ul, header.PreviousFrame);
		Assert.Equal(0x5000ul, header.ReturnAddress);
	}

	[Theory]
	[InlineData(0x2001u)]
	[InlineData(0x0fffu)]
	[InlineData(ulong.MaxValue - 7)]
	public void RejectsInvalidInitialHeaders(ulong frame)
	{
		var words = new FakeWords(8);
		var header = StackFrameWalker.Read(words, frame, 8, StackFrameBounds.Unknown);

		Assert.Equal(StackFrameReadStatus.Invalid, header.Status);
		Assert.Equal(0, words.State.ReadCount);
	}

	[Fact]
	public void RejectsUnsupportedPointerWidthBeforeReading()
	{
		var words = new FakeWords(4, (0x2000, 0, 0));
		var header = StackFrameWalker.Read(words, 0x2000, 4, StackFrameBounds.Unknown);

		Assert.Equal(StackFrameReadStatus.Terminal, header.Status);
		var invalid = StackFrameWalker.Read(words, 0x2000, 2, StackFrameBounds.Unknown);
		Assert.Equal(StackFrameReadStatus.Invalid, invalid.Status);
	}

	[Theory]
	[InlineData(0x2000ul, 0x2000ul)]
	[InlineData(0x2000ul, 0x1000ul)]
	[InlineData(0x2000ul, 0x3001ul)]
	public void RejectsNonProgressingOrMisalignedLinks(ulong frame, ulong previous)
	{
		var words = new FakeWords(8, (frame, previous, 0x5000));
		var header = StackFrameWalker.Read(words, frame, 8, StackFrameBounds.Unknown, minimumPreviousFrame: frame);

		Assert.Equal(StackFrameReadStatus.Invalid, header.Status);
	}

	[Fact]
	public void RejectsTwoFrameCycle()
	{
		var first = StackFrameWalker.Read(new FakeWords(8, (0x2000, 0x3000, 0x5000)),
			0x2000, 8, StackFrameBounds.Unknown, minimumPreviousFrame: 0x2000);
		var second = StackFrameWalker.Read(new FakeWords(8, (0x3000, 0x2000, 0x6000)),
			0x3000, 8, StackFrameBounds.Unknown, minimumPreviousFrame: 0x3000);

		Assert.Equal(StackFrameReadStatus.Valid, first.Status);
		Assert.Equal(StackFrameReadStatus.Invalid, second.Status);
	}

	[Fact]
	public void RejectsOutOfBoundsAndTruncatedHeadersBeforeReading()
	{
		var bounds = new StackFrameBounds(0x2000, 0x3000);
		var words = new FakeWords(8, (0x2ff8, 0x3000, 0x5000));

		var initial = StackFrameWalker.Read(words, 0x1ff8, 8, bounds);
		var truncated = StackFrameWalker.Read(words, 0x2ff8, 8, bounds);

		Assert.Equal(StackFrameReadStatus.Invalid, initial.Status);
		Assert.Equal(StackFrameReadStatus.Invalid, truncated.Status);
		Assert.Equal(0, words.State.ReadCount);
	}

	[Fact]
	public void AcceptsHeaderEndingExactlyAtStackTop()
	{
		var bounds = new StackFrameBounds(0x2000, 0x3000);
		var words = new FakeWords(8, (0x2ff0, 0, 0));
		var header = StackFrameWalker.Read(words, 0x2ff0, 8, bounds);

		Assert.Equal(StackFrameReadStatus.Terminal, header.Status);
	}

	[Fact]
	public void RejectsPreviousFrameOutsideRegisteredBounds()
	{
		var bounds = new StackFrameBounds(0x2000, 0x3000);
		var words = new FakeWords(8, (0x2000, 0x4000, 0x5000));
		var header = StackFrameWalker.Read(words, 0x2000, 8, bounds, minimumPreviousFrame: 0x2000);

		Assert.Equal(StackFrameReadStatus.Invalid, header.Status);
		Assert.Equal(2, words.State.ReadCount);
	}

	[Fact]
	public void RejectsOverflowing32BitHeaderAndInvalidBounds()
	{
		var words = new FakeWords(4);
		var overflow = StackFrameWalker.Read(words, uint.MaxValue - 3, 4, StackFrameBounds.Unknown);
		var invalidBounds = StackFrameWalker.Read(words, 0x2000, 4, new StackFrameBounds(0x3000, 0x2000));

		Assert.Equal(StackFrameReadStatus.Invalid, overflow.Status);
		Assert.Equal(StackFrameReadStatus.Invalid, invalidBounds.Status);
		Assert.Equal(0, words.State.ReadCount);
	}

	private static void AssertValid(uint pointerSize, ulong frame, ulong previous, ulong returnAddress)
	{
		var words = new FakeWords(pointerSize, (frame, previous, returnAddress), (previous, 0, 0));
		var header = StackFrameWalker.Read(words, frame, pointerSize, StackFrameBounds.Unknown, minimumPreviousFrame: frame);

		Assert.Equal(StackFrameReadStatus.Valid, header.Status);
		Assert.Equal(previous, header.PreviousFrame);
		Assert.Equal(returnAddress, header.ReturnAddress);
	}

	private struct FakeWords : IStackFrameWords
	{
		private readonly uint pointerSize;
		private readonly (ulong Frame, ulong Previous, ulong Return)[] entries;

		public FakeWords(uint pointerSize, params (ulong Frame, ulong Previous, ulong Return)[] entries)
		{
			this.pointerSize = pointerSize;
			this.entries = entries;
			State = new FakeState();
		}

		public FakeState State { get; }

		public ulong Read(ulong address)
		{
			State.ReadCount++;
			foreach (var entry in entries)
			{
				if (address == entry.Frame)
					return entry.Previous;
				if (address == entry.Frame + pointerSize)
					return entry.Return;
			}

			throw new InvalidOperationException($"Unexpected read at 0x{address:X}");
		}
	}

	private sealed class FakeState
	{
		public int ReadCount;
	}
}
