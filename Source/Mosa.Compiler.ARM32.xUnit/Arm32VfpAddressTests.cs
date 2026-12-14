// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Numerics;
using System.Reflection;
using Mosa.Compiler.ARM32;
using Mosa.Compiler.ARM32.Transforms;
using Mosa.Compiler.Common.Exceptions;
using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;
using Arm64FloatingPointEncodingTests = Mosa.Compiler.ARM32.xUnit.ArmEncodingTestHelper;

namespace Mosa.Compiler.ARM32.xUnit;

public class Arm32VfpAddressTests
{
	private static uint Emit(Node node) => Arm64FloatingPointEncodingTests.EmitWord(node);

	private static Transform CreateTransform()
	{
		var transform = new Transform();
		typeof(Transform).GetField("<VirtualRegisters>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(transform, new VirtualRegisters(true));
		return transform;
	}

	[Fact]
	public void LoadsAndStores_EncodeSignedScaledOffsets()
	{
		var regs = new PhysicalRegisters(true);
		var r4 = regs.Allocate32(CPURegister.R4);
		var fp = regs.Allocate32(CPURegister.FP);
		var s6 = regs.AllocateR4(CPURegister.d3);
		var d3 = regs.AllocateR8(CPURegister.d3);
		Assert.Equal(0xED943AFFu, Emit(new Node(A32.VLdr, s6, r4, Operand.CreateConstant32(1020))));
		Assert.Equal(0xED143AFFu, Emit(new Node(A32.VLdr, s6, r4, Operand.CreateConstant32(-1020))));
		Assert.Equal(0xED943B00u, Emit(new Node(A32.VLdr, d3, r4, Operand.Constant32_0)));
		Assert.Equal(0xED843A01u, Emit(new Node(A32.VStr) { Operand1 = r4, Operand2 = Operand.CreateConstant32(4), Operand3 = s6 }));
		Assert.Equal(0xED0B3B02u, Emit(new Node(A32.VStr) { Operand1 = fp, Operand2 = Operand.CreateConstant32(-8), Operand3 = d3 }));
		Assert.True(A32.VLdr.IsMemoryRead);
		Assert.True(A32.VStr.IsMemoryWrite);
		Assert.False(A32.VLdr.IsCommutative);
		Assert.False(A32.VStr.IsCommutative);
	}

	[Theory]
	[InlineData(-1024)]
	[InlineData(-1)]
	[InlineData(2)]
	[InlineData(1024)]
	public void InvalidDirectOffsets_AreRejected(int offset)
	{
		var regs = new PhysicalRegisters(true);
		var r4 = regs.Allocate32(CPURegister.R4);
		var d3 = regs.AllocateR8(CPURegister.d3);
		Assert.Throws<CompilerException>(() => Emit(new Node(A32.VLdr, d3, r4, Operand.CreateConstant32(offset))));
		Assert.Throws<CompilerException>(() => Emit(new Node(A32.VStr) { Operand1 = r4, Operand2 = Operand.CreateConstant32(offset), Operand3 = d3 }));
	}

	[Theory]
	[InlineData(-1020, true)]
	[InlineData(1020, true)]
	[InlineData(-1024, false)]
	[InlineData(1024, false)]
	[InlineData(-1, false)]
	[InlineData(2, false)]
	public void Lowering_UsesDirectOffsetOnlyWhenEncodable(int offset, bool direct)
	{
		var transform = CreateTransform();
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Nop);
		var address = transform.VirtualRegisters.Allocate32();
		var result = transform.VirtualRegisters.AllocateR8();
		BaseARM32Transform.TransformFloatingPointLoad(transform, context, A32.VLdr, result, address, Operand.CreateConstant32(offset));
		Assert.Same(A32.VLdr, context.Instruction);
		if (direct)
		{
			Assert.Same(address, context.Operand1);
			Assert.Equal(offset, context.Operand2.ConstantSigned32);
			Assert.Same(context.Node, block.AfterFirst);
		}
		else
		{
			var add = context.Node.Previous;
			Assert.Same(A32.Add, add.Instruction);
			Assert.Same(address, add.Operand1);
			Assert.Same(add.Result, context.Operand1);
			Assert.True(context.Operand2.IsConstantZero);
			Assert.False(add.IsSetFlags);
			Assert.True(add.Operand2.IsVirtualRegister);
			var physical = new PhysicalRegisters(true).Allocate32(CPURegister.R2);
			uint value = 0;
			for (var node = block.AfterFirst; node != add; node = node.Next)
			{
				Assert.Same(add.Operand2, node.Result);
				var emitted = node.Instruction == A32.Movt
					? new Node(node.Instruction, physical, physical, node.Operand2)
					: new Node(node.Instruction, physical, node.Operand1);
				var word = Emit(emitted);
				if (node.Instruction == A32.Mov || node.Instruction == A32.Mvn)
				{
					value = BitOperations.RotateRight(word & 0xFF, (int)((word >> 8 & 15) * 2));
					if (node.Instruction == A32.Mvn)
						value = ~value;
				}
				else
				{
					var half = ((word >> 4) & 0xF000) | (word & 0xFFF);
					if (node.Instruction == A32.Movw)
						value = half;
					else
					{
						Assert.Same(A32.Movt, node.Instruction);
						value = (value & 0xFFFF) | (half << 16);
					}
				}
			}
			Assert.Equal(unchecked((uint)offset), value);
		}
	}

	[Fact]
	public void Spills_SelectFloatingPointOperationsAndResolveSignedStackOffsets()
	{
		var regs = new PhysicalRegisters(true);
		var frame = regs.Allocate32(CPURegister.FP);
		var value = regs.AllocateR8(CPURegister.d3);
		var stack = new LocalStack(true);
		var slot = stack.AllocateR8();
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Nop);
		var architecture = new Architecture();
		architecture.InsertStoreInstruction(context, frame, slot, value);
		var store = context.Node;
		architecture.InsertLoadInstruction(context, value, frame, slot);
		var load = context.Node;
		Assert.Same(A32.VStr, store.Instruction);
		Assert.Same(A32.VLdr, load.Instruction);
		Assert.Throws<CompilerException>(() => Emit(store));
		slot.Offset = -8;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(slot, true);
		Assert.Equal(0xED0B3B02u, Emit(store));
		Assert.Equal(0xED1B3B02u, Emit(load));

		var largeSlot = stack.AllocateR8();
		largeSlot.Offset = -1024;
		typeof(Operand).GetProperty(nameof(Operand.IsResolved)).SetValue(largeSlot, true);
		architecture.InsertLoadInstruction(context, value, frame, largeSlot);
		Assert.Throws<CompilerException>(() => Emit(context.Node));
	}

	[Fact]
	public void StoreWithPhysicalRegisterOffset_AddsTheOffsetWithoutChangingFlags()
	{
		var transform = CreateTransform();
		var regs = new PhysicalRegisters(true);
		var address = regs.Allocate32(CPURegister.R4);
		var offset = regs.Allocate32(CPURegister.R5);
		var value = regs.AllocateR4(CPURegister.d3);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Nop);
		BaseARM32Transform.TransformFloatingPointStore(transform, context, A32.VStr, address, offset, value);
		var add = context.Node.Previous;
		Assert.Same(A32.Add, add.Instruction);
		Assert.Same(address, add.Operand1);
		Assert.Same(offset, add.Operand2);
		Assert.False(add.IsSetFlags);
		Assert.Same(add.Result, context.Operand1);
		Assert.True(context.Operand2.IsConstantZero);
		Assert.Same(value, context.Operand3);
	}
}
