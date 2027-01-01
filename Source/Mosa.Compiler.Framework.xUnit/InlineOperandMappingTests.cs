// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class InlineOperandMappingTests
{
	[Theory]
	[InlineData(0UL)]
	[InlineData(0x0000000100000001UL)]
	[InlineData(0xFEDCBA9876543210UL)]
	public void SplitParameterMapsToConstantHalves(ulong value)
	{
		var argument = Operand.CreateConstant64(value);
		var (low, high) = MapParameterHalves(argument);

		Assert.NotNull(low);
		Assert.NotNull(high);
		Assert.Equal((uint)value, low.ConstantUnsigned32);
		Assert.Equal((uint)(value >> 32), high.ConstantUnsigned32);
		Assert.Null(argument.Low);
		Assert.Null(argument.High);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SplitParameterMapsToRegisterHalves(bool alreadySplit)
	{
		var registers = new VirtualRegisters(true);
		var argument = registers.Allocate64();
		if (alreadySplit)
			registers.SplitOperand(argument);
		var (low, high) = MapParameterHalves(argument);

		Assert.Same(argument.Low, low);
		Assert.Same(argument.High, high);
		Assert.NotNull(low);
		Assert.NotNull(high);
	}

	[Fact]
	public void SplitParameterMapsToStackHalves()
	{
		var argument = new LocalStack(true).Allocate64();
		var (low, high) = MapParameterHalves(argument);

		Assert.Same(argument.Low, low);
		Assert.Same(argument.High, high);
		Assert.NotNull(low);
		Assert.NotNull(high);
	}

	[Fact]
	public void SplitParameterMapsTo32BitArgumentAndZero()
	{
		var argument = Operand.Constant32_1;
		var (low, high) = MapParameterHalves(argument);

		Assert.Same(argument, low);
		Assert.Same(Operand.Constant32_0, high);
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(2, true)]
	[InlineData(3, false)]
	public void DetectUnsupportedCompoundParameterAccess(int kind, bool expected)
	{
		var parameters = new Parameters(false);
		var parameter = parameters.Allocate(kind == 3 ? PrimitiveType.Int64 : PrimitiveType.ValueType, default, "value", 8, 8);
		var blocks = new BasicBlocks();
		var context = new Context(blocks.CreateBlock().AfterFirst);
		var registers = new VirtualRegisters(false);

		if (kind == 0)
			context.SetInstruction(IR.LoadParamCompound, new LocalStack(false).Allocate(PrimitiveType.ValueType), parameter);
		else if (kind == 2)
			context.SetInstruction(IR.StoreParam64, null, parameter, registers.Allocate64());
		else
			context.SetInstruction(IR.LoadParam64, registers.Allocate64(), parameter);

		var method = typeof(InlineEvaluationStage).GetMethod("HasUnsupportedCompoundParameterAccess", BindingFlags.Static | BindingFlags.NonPublic);
		Assert.Equal(expected, (bool)method.Invoke(null, [blocks]));
	}

	private static (Operand Low, Operand High) MapParameterHalves(Operand argument)
	{
		var parameters = new Parameters(true);
		var parameter = parameters.Allocate(PrimitiveType.Int64, default, "value", 0, 8);
		parameters.SplitOperand(parameter);
		var call = new Node(IR.CallStatic, 2, 0);
		call.SetOperand(1, argument);

		var compiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, true);
		typeof(MethodCompiler).GetField("<VirtualRegisters>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, new VirtualRegisters(true));
		typeof(MethodCompiler).GetField("<LocalStack>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, new LocalStack(true));
		var stage = new InlineStage();
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, compiler);
		var map = new Dictionary<Operand, Operand>();
		var mapMethod = typeof(InlineStage).GetMethod("Map", BindingFlags.Instance | BindingFlags.NonPublic);
		var low = (Operand)mapMethod.Invoke(stage, [parameter.Low, map, call]);
		var high = (Operand)mapMethod.Invoke(stage, [parameter.High, map, call]);
		return (low, high);
	}
}
