// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;

namespace Mosa.Compiler.ARM32.xUnit;

internal static class ArmEncodingTestHelper
{
	internal static uint EmitWord(Node node)
	{
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x1000;
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		node.Instruction.Emit(node, encoder);
		return BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray());
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
