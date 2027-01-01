// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common;
using Mosa.UnitTests;
using Mosa.Utility.Configuration;
using Mosa.Utility.UnitTests.DebugEngine;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public sealed class ExpectedTerminationEngineTests
{
	[Fact]
	public void ExactResponsePassesAndDisconnectsWithoutParsingNormalResult()
	{
		var worker = CreateWorker(out var messages, out var transport, out var source, out var state);
		var test = CreateTest(1, 0x0000000000020301ul);
		Active(worker).Add(1, test);

		Callback(worker, source, 1, Expected(0x0000000000020301ul));

		Assert.Equal(UnitTestStatus.Passed, test.Status);
		Assert.Empty(Active(worker));
		Assert.Null(transport.Stream);
		Assert.Equal(1, Completed(state));
		Assert.Equal(0, Errors(state));
		Assert.True((bool)Field(worker, "ExpectedTerminationCompleted"));
		Assert.Empty(messages);
	}

	[Theory]
	[InlineData(0ul)]
	[InlineData(0x4D4F000000000201ul)]
	[InlineData(0x4D4F008000030201ul)]
	public void MissingMagicTypeOrWrongTraceFailsWithoutConnectionErrorAccounting(ulong data)
	{
		var worker = CreateWorker(out var messages, out var transport, out var source, out var state);
		var test = CreateTest(1, 0x0000000000020301ul);
		Active(worker).Add(1, test);
		Settings(worker).MaxErrors = 100;

		Callback(worker, source, 1, data);

		Assert.Equal(UnitTestStatus.Failed, test.Status);
		Assert.Empty(Active(worker));
		Assert.Null(transport.Stream);
		Assert.Equal(1, Completed(state));
		Assert.Equal(1, Errors(state));
		Assert.Equal(0, ConnectionErrors(state));
		Assert.True((bool)Field(worker, "ExpectedTerminationCompleted"));
		Assert.Contains(messages, message => message.Contains("Expected pre-termination response"));
	}

	[Fact]
	public void FinalResponseDrainsWorkerWithoutConnectionLossOrRestart()
	{
		var worker = CreateWorker(out var messages, out var transport, out var source, out var state);
		var test = CreateTest(1, 1);
		Active(worker).Add(1, test);
		SetField(worker, "_lock", new object());
		SetField(worker, "Process", null);
		Callback(worker, source, 1, Expected(1));
		var check = typeof(UnitTestEngine).GetMethod("CheckEngine", BindingFlags.Instance | BindingFlags.NonPublic);

		check.Invoke(worker, null);
		check.Invoke(worker, null);

		Assert.True((bool)Field(worker, "TerminationDrained"));
		Assert.Equal(UnitTestStatus.Passed, test.Status);
		Assert.Equal(0, ConnectionErrors(state));
		Assert.Equal(0, Errors(state));
		Assert.DoesNotContain(messages, message => message.Contains("Connection lost") || message.Contains("Re-starting engine"));
	}

	[Fact]
	public void BatchSelectionIsolatesTerminationAndStopsBeforeIt()
	{
		var ordinary1 = CreateTest(1, 0);
		var ordinary2 = CreateTest(2, 0);
		var termination = CreateTest(3, 1);
		var ordinary3 = CreateTest(4, 0);
		var queue = new Queue<UnitTest>([ordinary1, ordinary2, termination, ordinary3]);
		var resolve = typeof(UnitTestEngine).GetMethod("ResolveSendCount", BindingFlags.NonPublic | BindingFlags.Static);

		object[] arguments = [queue, 4, true, null];
		Assert.Equal(2, resolve.Invoke(null, arguments));
		Assert.True((bool)arguments[3]);
		queue.Dequeue();
		queue.Dequeue();
		arguments = [queue, 2, true, null];
		Assert.Equal(1, resolve.Invoke(null, arguments));
		arguments = [queue, 2, false, null];
		Assert.Equal(0, resolve.Invoke(null, arguments));
		Assert.True((bool)arguments[3]);
		queue.Dequeue();
		arguments = [queue, 1, true, null];
		Assert.Equal(1, resolve.Invoke(null, arguments));
		Assert.False((bool)arguments[3]);
	}

	[Fact]
	public void TerminationBoundaryIsReportedInLargeQueue()
	{
		var queue = new Queue<UnitTest>(Enumerable.Range(1, 201).Select(id => CreateTest(id, id == 201 ? 1ul : 0ul)));
		var resolve = typeof(UnitTestEngine).GetMethod("ResolveSendCount", BindingFlags.NonPublic | BindingFlags.Static);
		object[] arguments = [queue, 200, true, null];

		Assert.Equal(200, resolve.Invoke(null, arguments));
		Assert.False((bool)arguments[3]);
		for (var index = 0; index < 200; index++)
			queue.Dequeue();
		arguments = [queue, 1, true, null];
		Assert.Equal(1, resolve.Invoke(null, arguments));
		Assert.True((bool)arguments[3]);
	}

	private static UnitTestEngine CreateWorker(out List<string> messages, out DebugServerEngine transport, out MemoryStream source, out object state)
	{
		messages = new List<string>();
		var worker = (UnitTestEngine)RuntimeHelpers.GetUninitializedObject(typeof(UnitTestEngine));
		state = Activator.CreateInstance(typeof(UnitTestEngine).GetNestedType("RunState", BindingFlags.NonPublic), nonPublic: true);
		SetField(worker, "State", state);
		SetField(worker, "Active", new Dictionary<int, UnitTest>());
		SetField(worker, "RetryQueue", new Queue<UnitTest>());
		SetField(worker, "OutputStatus", (OutputStatusDelegate)messages.Add);
		SetField(worker, "MosaSettings", new MosaSettings { MaxErrors = 100 });
		SetField(worker, "WatchDog", new WatchDog(10000));
		transport = new DebugServerEngine();
		source = new MemoryStream();
		transport.Stream = source;
		SetField(worker, "DebugServerEngine", transport);
		return worker;
	}

	private static UnitTest CreateTest(int id, ulong trace) => new(new UnitTestInfo
	{
		FullMethodName = "TerminationTests.Fixture",
		Values = [],
		ExpectedTerminationException = trace == 0 ? null : typeof(InvalidOperationException),
		ExpectedTerminationTrace = trace,
		UnitTestAttribute = new MosaUnitTestAttribute(),
	}, new LinkerMethodInfo { MethodTypeName = "TerminationTests", MethodName = "Fixture" }) { UnitTestID = id };

	private static ulong Expected(ulong trace) => TerminationTrace.ResponseMagic | TerminationTrace.TypeMask | trace;
	private static Dictionary<int, UnitTest> Active(UnitTestEngine worker) => (Dictionary<int, UnitTest>)Field(worker, "Active");
	private static MosaSettings Settings(UnitTestEngine worker) => (MosaSettings)Field(worker, "MosaSettings");
	private static int Completed(object state) => (int)Field(state, "Completed");
	private static int Errors(object state) => (int)Field(state, "Errors");
	private static int ConnectionErrors(object state) => (int)Field(state, "ConnectionErrors");
	private static object Field(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(target);
	private static void SetField(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(target, value);
	private static void Callback(UnitTestEngine worker, Stream source, int id, ulong data) => typeof(UnitTestEngine).GetMethod("MessageCallBack", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(worker, [source, id, data]);
}
