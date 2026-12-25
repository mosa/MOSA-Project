// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public sealed class ParameterLoadMetadataTests
{
	[Fact]
	public void StackParameterLoadCanBeRecognized()
	{
		var registers = new PhysicalRegisters(true);
		var frame = registers.Allocate32(CPURegister.EBP);
		var result = registers.Allocate32(CPURegister.EAX);
		var parameter = new Parameters(true).Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var load = new Node(X86.MovLoad32, result, frame, parameter);

		Assert.True(new Architecture().IsParameterLoad(load, out var actual));
		Assert.Same(parameter, actual);
	}

	[Fact]
	public void FrameLoadWithRegisterOffsetIsNotAParameterLoad()
	{
		var registers = new PhysicalRegisters(true);
		var frame = registers.Allocate32(CPURegister.EBP);
		var offset = new VirtualRegisters(true).Allocate32();
		var result = registers.Allocate32(CPURegister.EAX);
		var load = new Node(X86.MovLoad32, result, frame, offset);

		Assert.False(new Architecture().IsParameterLoad(load, out _));
	}

	[Fact]
	public void StackLocalLoadIsNotAParameterLoad()
	{
		var registers = new PhysicalRegisters(true);
		var frame = registers.Allocate32(CPURegister.EBP);
		var result = registers.Allocate32(CPURegister.EAX);
		var local = new LocalStack(true).Allocate32();
		var load = new Node(X86.MovLoad32, result, frame, local);

		Assert.False(new Architecture().IsParameterLoad(load, out _));
	}
}
