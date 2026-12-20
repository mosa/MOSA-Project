// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading.Tasks;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsConsoleSessionTests
{
	[Fact]
	public void SnapshotCanBeReusedAcrossSessions()
	{
		var first = new ConsoleSession(2, 1, 2, 1, 2);
		var second = new ConsoleSession(2, 1, 2, 1, 2);
		var snapshot = new ConsoleSnapshot(2, 1);
		Assert.True(first.Write("a"));
		Assert.True(second.Write("b"));
		Assert.True(first.Capture(snapshot));
		Assert.False(first.Capture(snapshot));
		var revision = snapshot.Revision;
		Assert.True(second.Capture(snapshot));
		Assert.NotEqual(revision, snapshot.Revision);
		Assert.Equal('b', snapshot.GetVisibleCell(0, 0).Character);
	}

	[Fact]
	public void CharacterWritesAndClearUpdateSnapshots()
	{
		var session = new ConsoleSession(2, 1, 2, 1, 2);
		var snapshot = new ConsoleSnapshot(2, 1);
		Assert.True(session.Write('x'));
		Assert.True(session.Capture(snapshot));
		Assert.Equal('x', snapshot.GetVisibleCell(0, 0).Character);
		session.Clear();
		Assert.True(session.Capture(snapshot));
		Assert.Equal(' ', snapshot.GetVisibleCell(0, 0).Character);
	}

	[Fact]
	public void RelativeScrollbackIsClampedAndCanReturnToLatest()
	{
		var session = new ConsoleSession(2, 1, 4, 1, 2);
		var snapshot = new ConsoleSnapshot(2, 1);
		Assert.True(session.Write("a\nb\nc"));
		session.ScrollBy(int.MaxValue);
		session.Capture(snapshot);
		Assert.Equal('a', snapshot.GetVisibleCell(0, 0).Character);
		session.ScrollBy(int.MinValue);
		session.Capture(snapshot);
		Assert.Equal('c', snapshot.GetVisibleCell(0, 0).Character);
	}

	[Fact]
	public void ResizeRetainsTextAndParserState()
	{
		var session = new ConsoleSession(4, 2, 4, 0xFFFFFFFF, 0xFF000000);
		Assert.True(session.Write("abc\x1b[3"));
		session.Resize(6, 2, 4);
		Assert.True(session.Write("1mZ"));
		var snapshot = new ConsoleSnapshot(6, 2);
		session.Capture(snapshot);
		Assert.Equal('a', snapshot.GetVisibleCell(0, 0).Character);
		Assert.Equal('Z', snapshot.GetVisibleCell(3, 0).Character);
		Assert.Equal(0xFFAA0000u, snapshot.GetVisibleCell(3, 0).Foreground);
	}

	[Fact]
	public void ByteBatchesContinueAfterUnsupportedSequences()
	{
		var session = new ConsoleSession(8, 1, 2, 1, 2);
		var snapshot = new ConsoleSnapshot(8, 1);
		Assert.False(session.WriteBytes("a\x1b[1Kb\u0141"));
		session.Capture(snapshot);
		Assert.Equal('a', snapshot.GetVisibleCell(0, 0).Character);
		Assert.Equal('b', snapshot.GetVisibleCell(1, 0).Character);
		Assert.Equal('A', snapshot.GetVisibleCell(2, 0).Character);
	}

	[Fact]
	public async Task ConcurrentWritesAndCapturesPreserveCompleteRows()
	{
		var session = new ConsoleSession(4, 3, 8, 1, 2);
		var snapshot = new ConsoleSnapshot(4, 3);
		var writer = Task.Run(() =>
		{
			for (var i = 0; i < 2000; i++)
				Assert.True(session.Write((i & 1) == 0 ? "AAAA\n" : "BBBB\n"));
		});
		while (!writer.IsCompleted)
		{
			session.Capture(snapshot);
			for (var row = 0; row < 3; row++)
			{
				var first = snapshot.GetVisibleCell(0, row).Character;
				for (var column = 1; column < 4; column++)
					Assert.Equal(first, snapshot.GetVisibleCell(column, row).Character);
			}
			await Task.Yield();
		}
		await writer;
		session.Capture(snapshot);
		Assert.Equal('B', snapshot.GetVisibleCell(0, 1).Character);
	}

	[Fact]
	public async Task ConcurrentByteBatchesDoNotInterleaveRows()
	{
		var session = new ConsoleSession(4, 3, 32, 1, 2);
		var first = Task.Run(() =>
		{
			for (var i = 0; i < 200; i++)
				Assert.True(session.WriteBytes("AAAA\n"));
		});
		var second = Task.Run(() =>
		{
			for (var i = 0; i < 200; i++)
				Assert.True(session.WriteBytes("BBBB\n"));
		});
		await Task.WhenAll(first, second);
		var snapshot = new ConsoleSnapshot(4, 3);
		session.Capture(snapshot);
		for (var row = 0; row < 2; row++)
		{
			var character = snapshot.GetVisibleCell(0, row).Character;
			Assert.True(character == 'A' || character == 'B');
			for (var column = 1; column < 4; column++)
				Assert.Equal(character, snapshot.GetVisibleCell(column, row).Character);
		}
	}
}
