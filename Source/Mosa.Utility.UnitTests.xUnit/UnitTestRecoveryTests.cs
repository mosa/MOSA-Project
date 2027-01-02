// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.TestSupport;
using Mosa.Utility.Configuration;
using Mosa.Utility.UnitTests;
using Mosa.Utility.UnitTests.DebugEngine;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestRecoveryTests
{
	private readonly ITestOutputHelper output;

	public UnitTestRecoveryTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public void RetiringWorkerTransfersOutstandingTestsWithoutAbortingHealthyWorkers()
	{
		var messages = new List<string>();
		var failed = CreateWorker(messages);
		var healthy = CreateWorker(messages);
		var state = GetField(failed, "State");
		SetField(healthy, "State", state);
		var workers = (IList)GetField(state, "Workers");
		workers.Add(failed);
		workers.Add(healthy);
		SetField(healthy, "WorkerNumber", 2);
		var active = new UnitTest(new UnitTestInfo(), null) { UnitTestID = 1 };
		var retry = new UnitTest(new UnitTestInfo(), null) { UnitTestID = 2 };
		((Dictionary<int, UnitTest>)GetField(failed, "Active")).Add(1, active);
		((Queue<UnitTest>)GetField(failed, "RetryQueue")).Enqueue(retry);

		Retire(failed);

		Assert.False(failed.IsAborted);
		Assert.True((bool)GetField(failed, "Unavailable"));
		Assert.Empty((Dictionary<int, UnitTest>)GetField(failed, "Active"));
		Assert.Empty((Queue<UnitTest>)GetField(failed, "RetryQueue"));
		Assert.Equal(new[] { active, retry }, ((Queue<UnitTest>)GetField(healthy, "RetryQueue")).ToArray());
		Assert.All(new[] { active, retry }, test => Assert.Equal(UnitTestStatus.Pending, test.Status));
		Assert.Contains(messages, message => message.Contains("Outstanding tests transferred to worker 2."));
	}

	[Fact]
	public void ExhaustingEveryWorkerAbortsWithExplicitError()
	{
		var messages = new List<string>();
		var worker = CreateWorker(messages);
		((IList)GetField(GetField(worker, "State"), "Workers")).Add(worker);

		Retire(worker);

		Assert.True(worker.IsAborted);
		Assert.Contains(messages, message => message.StartsWith("ERROR: No QEMU workers remain available;"));
	}

	[Fact]
	public void PhysicalDisconnectAbortsWithoutRetryingOrMarkingPendingTestAsCrashed()
	{
		var messages = new List<string>();
		var worker = CreateWorker(messages);
		SetField(worker, "_lock", new object());
		SetField(worker, "PhysicalEndpoint", new IPEndPoint(IPAddress.Loopback, 4000));
		SetField(worker, "DebugServerEngine", new DebugServerEngine());
		var active = new UnitTest(new UnitTestInfo(), null) { UnitTestID = 1 };
		((Dictionary<int, UnitTest>)GetField(worker, "Active")).Add(1, active);

		typeof(UnitTestEngine).GetMethod("CheckEngine", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(worker, null);

		Assert.True(worker.IsAborted);
		Assert.Equal(UnitTestStatus.Pending, active.Status);
		Assert.Same(active, ((Dictionary<int, UnitTest>)GetField(worker, "Active"))[1]);
		Assert.Empty((Queue<UnitTest>)GetField(worker, "RetryQueue"));
		Assert.Contains(messages, message => message.Contains("no automatic hardware restart"));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void CrashIsolatesSingleTestOrRetriesBatchAndContinuesOnHealthyWorker(int activeCount)
	{
		var messages = new List<string>();
		var failed = CreateWorker(messages);
		var healthy = CreateWorker(messages);
		var state = GetField(failed, "State");
		SetField(healthy, "State", state);
		var workers = (IList)GetField(state, "Workers");
		workers.Add(failed);
		workers.Add(healthy);
		var tests = Enumerable.Range(1, activeCount).Select(id => new UnitTest(
			new UnitTestInfo { Values = [], Expected = 1 },
			new LinkerMethodInfo { MethodTypeName = "CrashTests", MethodName = "Crash" }) { UnitTestID = id }).ToArray();
		foreach (var test in tests)
			((Dictionary<int, UnitTest>)GetField(failed, "Active")).Add(test.UnitTestID, test);
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.MaxAttempts = 0;
		SetField(failed, "MosaSettings", settings);
		SetField(failed, "_lock", new object());

		typeof(UnitTestEngine).GetMethod("CheckEngine", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(failed, null);

		Assert.False(failed.IsAborted);
		Assert.Empty((Dictionary<int, UnitTest>)GetField(failed, "Active"));
		Assert.Equal(1, (int)GetField(state, "ConnectionErrors"));
		if (activeCount == 1)
		{
			Assert.Equal(UnitTestStatus.FailedByCrash, tests[0].Status);
			Assert.Equal(1, (int)GetField(state, "Errors"));
			Assert.Equal(1, (int)GetField(state, "Completed"));
			Assert.Contains(messages, message => message.Contains("CRASHED: CrashTests::Crash"));
		}
		else
		{
			Assert.All(tests, test => Assert.Equal(UnitTestStatus.Pending, test.Status));
			Assert.Equal(tests, ((Queue<UnitTest>)GetField(healthy, "RetryQueue")).ToArray());
			Assert.Equal(0, (int)GetField(state, "Errors"));
		}
	}

	[Theory]
	[InlineData(1244814107)]
	[InlineData(2)]
	public void UnexpectedResponseDisconnectsWithoutCompletingOutstandingTests(int responseId)
	{
		var messages = new List<string>();
		var worker = CreateWorker(messages);
		var transport = new DebugServerEngine();
		using var source = new MemoryStream();
		transport.Stream = source;
		SetField(worker, "DebugServerEngine", transport);
		SetField(worker, "MosaSettings", new MosaSettings());
		var active = new UnitTest(new UnitTestInfo(), null) { UnitTestID = 1 };
		((Dictionary<int, UnitTest>)GetField(worker, "Active")).Add(1, active);

		typeof(UnitTestEngine).GetMethod("MessageCallBack", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(worker, [source, responseId, 42ul]);

		Assert.Null(transport.Stream);
		Assert.Same(active, ((Dictionary<int, UnitTest>)GetField(worker, "Active"))[1]);
		Assert.Equal(UnitTestStatus.Pending, active.Status);
		var state = GetField(worker, "State");
		Assert.Equal(0, (int)GetField(state, "Completed"));
		Assert.Equal(0, (int)GetField(state, "Errors"));
		Assert.Contains(messages, message => message.StartsWith($"ERROR: Unexpected unit test response ID {responseId} "));
	}

	[Theory]
	[InlineData(1244814107)]
	[InlineData(2)]
	public async Task UnexpectedX64ResponseDisconnectsAsyncReceiverAndDiscardsUnsentBatch(int responseId)
	{
		var messages = new List<string>();
		var worker = CreateWorker(messages);
		var transport = new DebugServerEngine(synchronizeStartup: true);
		SetField(worker, "DebugServerEngine", transport);
		SetField(worker, "MosaSettings", new MosaSettings());
		var callback = typeof(UnitTestEngine).GetMethod("MessageCallBack", BindingFlags.Instance | BindingFlags.NonPublic)
			.CreateDelegate<CallBack>(worker);
		var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((source, id, data) =>
		{
			callback(source, id, data);
			if (id != 0)
				disconnected.TrySetResult();
		});
		var tests = new[] { 1, responseId }.Select(id => new UnitTest(new UnitTestInfo(), new LinkerMethodInfo())
		{
			UnitTestID = id,
			SerializedUnitTest = [0x11223344]
		}).ToArray();
		((Dictionary<int, UnitTest>)GetField(worker, "Active")).Add(1, tests[0]);

		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		transport.Stream = new DebugNetworkStream(client.Client, true);
		try
		{
			var stream = peer.GetStream();
			await Write(session, stream, new byte[] { 0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 });
			var acknowledgment = new byte[5];
			await session.RunAsync("ready acknowledgment", token => stream.ReadExactlyAsync(acknowledgment, token).AsTask());
			Assert.Equal(new byte[5], acknowledgment);
			transport.Send([tests[0]]);
			transport.Send([tests[1]]);
			await session.RunAsync("test batch receive", token => stream.ReadExactlyAsync(new byte[18], token).AsTask());

			using var frame = new MemoryStream();
			using var writer = new BinaryWriter(frame);
			writer.Write(responseId);
			writer.Write(42ul);
			var bytes = frame.ToArray();
			await Write(session, stream, bytes.AsMemory(0, 3));
			await Write(session, stream, bytes.AsMemory(3));
			await session.RunAsync("response disconnect", token => disconnected.Task.WaitAsync(token));

			Assert.Null(transport.Stream);
			Assert.Equal(0, await session.RunAsync("disconnect EOF", token => stream.ReadAsync(new byte[18], token).AsTask()));
			Assert.Same(tests[0], ((Dictionary<int, UnitTest>)GetField(worker, "Active"))[1]);
			Assert.Equal(UnitTestStatus.Pending, tests[0].Status);
			var state = GetField(worker, "State");
			Assert.Equal(0, (int)GetField(state, "Completed"));
			Assert.Equal(0, (int)GetField(state, "Errors"));
			Assert.Contains(messages, message => message.Contains($"Unexpected unit test response ID {responseId} (0x{responseId:X8})"));
			Assert.Contains(messages, message => message.Contains("Received serial bytes: 24;"));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	private static Task Write(SocketTestSession session, Stream stream, ReadOnlyMemory<byte> bytes)
		=> session.RunAsync("peer send", token => stream.WriteAsync(bytes, token).AsTask());

	[Fact]
	public void DuplicateResponseDoesNotCountCompletedTestAgain()
	{
		var messages = new List<string>();
		var worker = CreateWorker(messages);
		var transport = new DebugServerEngine();
		using var source = new MemoryStream();
		transport.Stream = source;
		SetField(worker, "DebugServerEngine", transport);
		SetField(worker, "MosaSettings", new MosaSettings());
		var state = GetField(worker, "State");
		SetField(state, "Completed", 1);

		typeof(UnitTestEngine).GetMethod("MessageCallBack", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(worker, [source, 1, 42ul]);

		Assert.Null(transport.Stream);
		Assert.Empty((Dictionary<int, UnitTest>)GetField(worker, "Active"));
		Assert.Equal(1, (int)GetField(state, "Completed"));
		Assert.Equal(0, (int)GetField(state, "Errors"));
		Assert.Contains(messages, message => message.StartsWith("ERROR: Unexpected unit test response ID 1 "));
	}

	[Fact]
	public void ResponseFromPreviousConnectionLeavesCurrentConnectionAndTestsUntouched()
	{
		var messages = new List<string>();
		var worker = CreateWorker(messages);
		var transport = new DebugServerEngine();
		using var source = new MemoryStream();
		using var previousSource = new MemoryStream();
		transport.Stream = source;
		SetField(worker, "DebugServerEngine", transport);
		var active = new UnitTest(new UnitTestInfo(), null) { UnitTestID = 1 };
		((Dictionary<int, UnitTest>)GetField(worker, "Active")).Add(1, active);

		typeof(UnitTestEngine).GetMethod("MessageCallBack", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(worker, [previousSource, 1, 42ul]);

		Assert.Same(source, transport.Stream);
		Assert.Same(active, ((Dictionary<int, UnitTest>)GetField(worker, "Active"))[1]);
		Assert.Equal(UnitTestStatus.Pending, active.Status);
		Assert.Equal(0, (int)GetField(GetField(worker, "State"), "Completed"));
		Assert.Empty(messages);

		SetField(worker, "Ready", false);
		typeof(UnitTestEngine).GetMethod("MessageCallBack", BindingFlags.Instance | BindingFlags.NonPublic)
			.Invoke(worker, [previousSource, 0, 0ul]);
		Assert.False((bool)GetField(worker, "Ready"));
		Assert.False(transport.Send([active]));
	}

	[Fact]
	public void ActiveTimeoutUsesLongestRequestedTimeoutAndReturnsToDefaultAfterCompletion()
	{
		var slow = Assert.Single(Discovery.DiscoverUnitTests("WindowsWallpaperTests.RenderDesktopSize"));
		Assert.Equal(180000, slow.UnitTestAttribute.TimeoutMilliseconds);
		var regular = Assert.Single(Discovery.DiscoverUnitTests("WindowsWallpaperTests.RenderSample"));
		var tests = new[] { new UnitTest(regular, null), new UnitTest(slow, null) };
		var resolve = typeof(UnitTestEngine).GetMethod("ResolveActiveTimeout", BindingFlags.Static | BindingFlags.NonPublic);

		Assert.Equal(180000, resolve.Invoke(null, [15000, tests]));
		Assert.Equal(200000, resolve.Invoke(null, [200000, tests]));
		Assert.Equal(15000, resolve.Invoke(null, [15000, tests.Take(1)]));
		Assert.Equal(15000, resolve.Invoke(null, [15000, Array.Empty<UnitTest>()]));
		Assert.Throws<ArgumentOutOfRangeException>(() => slow.UnitTestAttribute.TimeoutMilliseconds = -1);
	}

	private static UnitTestEngine CreateWorker(List<string> messages)
	{
		var worker = (UnitTestEngine)RuntimeHelpers.GetUninitializedObject(typeof(UnitTestEngine));
		var stateType = typeof(UnitTestEngine).GetNestedType("RunState", BindingFlags.NonPublic);
		SetField(worker, "State", Activator.CreateInstance(stateType, nonPublic: true));
		SetField(worker, "Active", new Dictionary<int, UnitTest>());
		SetField(worker, "RetryQueue", new Queue<UnitTest>());
		SetField(worker, "OutputStatus", (OutputStatusDelegate)messages.Add);
		return worker;
	}

	private static object GetField(object target, string name)
	{
		return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(target);
	}

	private static void SetField(object target, string name, object value)
	{
		target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(target, value);
	}

	private static void Retire(UnitTestEngine worker)
	{
		typeof(UnitTestEngine).GetMethod("RetireWorker", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(worker, null);
	}
}
