// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class ExceptionManagerTests
{
	[Fact]
	public void MissingPlatformHandler_OnlyFailsWhenExceptionLoweringRequiresIt()
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		typeof(Compiler).GetField("<Architecture>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(compiler, new Mosa.Compiler.x64.Architecture());
		typeof(Compiler).GetField("<PlatformInternalRuntimeType>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
			.SetValue(compiler, null);
		var manager = new ExceptionManager();

		manager.Initialize(compiler);

		Assert.Null(manager.ExceptionHandler);
		Assert.Null(manager.ExceptionHandlerMethod);
		var exception = Assert.Throws<NotImplementCompilerException>(() => manager.RequireExceptionHandler(compiler));
		Assert.Contains("Exception handling is not implemented", exception.Message);
	}
}
