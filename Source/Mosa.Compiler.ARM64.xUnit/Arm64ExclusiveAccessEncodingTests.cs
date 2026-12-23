// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Xunit;
using ARM64Instructions = Mosa.Compiler.ARM64.ARM64;
using ARM64Register = Mosa.Compiler.ARM64.CPURegister;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64ExclusiveAccessEncodingTests
{
	[Fact]
	public void ExclusiveAccessInstructionsMatchArchitectureEncodings()
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(ARM64Register.R1);
		var value32 = registers.Allocate32(ARM64Register.R3);
		var value64 = registers.Allocate64(ARM64Register.R3);
		var status = registers.Allocate32(ARM64Register.R2);

		Assert.Equal(0x885F7C23u, EmitWord(new Node(ARM64Instructions.Ldxr32, value32, address)));
		Assert.Equal(0xC85F7C23u, EmitWord(new Node(ARM64Instructions.Ldxr64, value64, address)));
		Assert.Equal(0x88027C23u, EmitWord(new Node(ARM64Instructions.Stxr32, status, address, value32)));
		Assert.Equal(0xC8027C23u, EmitWord(new Node(ARM64Instructions.Stxr64, status, address, value64)));
		Assert.Equal(0xD5033F5Fu, EmitWord(new Node(ARM64Instructions.Clrex)));
		Assert.Equal(0xD5033FBFu, EmitWord(new Node(ARM64Instructions.Dmb)));
		Assert.Equal(0xD503203Fu, EmitWord(new Node(ARM64Instructions.Yield)));
	}

	private static uint EmitWord(Node node)
	{
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x1000;
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Mosa.Compiler.ARM64.Architecture());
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
