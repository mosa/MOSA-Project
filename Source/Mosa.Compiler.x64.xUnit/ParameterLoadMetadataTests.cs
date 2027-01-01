// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public sealed class ParameterLoadMetadataTests
{
	[Fact]
	public void StackParameterLoadCanBeRecognized()
	{
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.RBP);
		var result = registers.Allocate64(CPURegister.RAX);
		var parameter = new Parameters(false).Allocate(PrimitiveType.Int64, ElementType.I8, "value", 16, 8);
		var load = new Node(X64.MovLoad64, result, frame, parameter);

		Assert.True(new Architecture().IsParameterLoad(load, out var actual));
		Assert.Same(parameter, actual);
	}

	[Fact]
	public void FrameLoadWithRegisterOffsetIsNotAParameterLoad()
	{
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.RBP);
		var offset = new VirtualRegisters(false).Allocate64();
		var result = registers.Allocate64(CPURegister.RAX);
		var load = new Node(X64.MovLoad64, result, frame, offset);

		Assert.False(new Architecture().IsParameterLoad(load, out _));
	}

	[Fact]
	public void StackLocalLoadIsNotAParameterLoad()
	{
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(CPURegister.RBP);
		var result = registers.Allocate64(CPURegister.RAX);
		var local = new LocalStack(false).Allocate64();
		var load = new Node(X64.MovLoad64, result, frame, local);

		Assert.False(new Architecture().IsParameterLoad(load, out _));
	}
}
