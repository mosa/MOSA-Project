// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Framework;
using Mosa.Utility.Configuration;
using Mosa.Utility.Launcher;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class LauncherDiagnosticTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ApplicationDetailsAreNotReportedRegardlessOfDiagnostics(bool diagnostic)
	{
		var messages = new List<string>();
		var settings = new MosaSettings { Diagnostic = diagnostic };
		var launcher = new TestLauncher(settings, new CompilerHooks { NotifyStatus = messages.Add });

		using var process = launcher.CreateProcess("test-application", "--test-argument");

		Assert.Equal("test-application", process.StartInfo.FileName);
		Assert.Equal("--test-argument", process.StartInfo.Arguments);
		Assert.Empty(messages);
	}

	private sealed class TestLauncher(MosaSettings settings, CompilerHooks hooks) : BaseLauncher(settings, hooks)
	{
		public Process CreateProcess(string app, string args) => CreateApplicationProcess(app, args);
	}
}
