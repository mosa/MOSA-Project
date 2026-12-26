// Copyright (c) MOSA Project. Licensed under the New BSD License.

using dnlib.DotNet;
using dnlib.DotNet.Emit;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class MathPlugTests
{
	[Theory]
	[InlineData("Mosa.Plug.Korlib", "Mosa.Plug.Korlib.System.Math", "Log")]
	[InlineData("Mosa.Plug.Korlib", "Mosa.Plug.Korlib.System.Math", "ModF")]
	[InlineData("Mosa.Plug.Korlib", "Mosa.Plug.Korlib.System.MathF", "Log")]
	[InlineData("Mosa.Plug.Korlib", "Mosa.Plug.Korlib.System.MathF", "ModF")]
	[InlineData("Mosa.Plug.Korlib.ARM32", "Mosa.Plug.Korlib.System.ARM32.Math", "Ceiling")]
	[InlineData("Mosa.Plug.Korlib.ARM32", "Mosa.Plug.Korlib.System.ARM32.Math", "Floor")]
	[InlineData("Mosa.Plug.Korlib.ARM32", "Mosa.Plug.Korlib.System.ARM32.MathF", "Ceiling")]
	[InlineData("Mosa.Plug.Korlib.ARM32", "Mosa.Plug.Korlib.System.ARM32.MathF", "Floor")]
	public void UnsupportedOperationsThrowNotImplemented(string assembly, string type, string name)
	{
		using var module = Load(assembly);
		var method = FindMethod(module, type, name);

		Assert.Contains(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Newobj
			&& instruction.Operand is IMethod constructor && constructor.DeclaringType.FullName == "System.NotImplementedException");
		Assert.Contains(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Throw);
		Assert.DoesNotContain(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Ret);
	}

	[Theory]
	[InlineData("Mosa.Plug.Korlib.System.Math")]
	[InlineData("Mosa.Plug.Korlib.System.MathF")]
	public void FModUsesFloatingPointRemainder(string type)
	{
		using var module = Load("Mosa.Plug.Korlib");
		var method = FindMethod(module, type, "FMod");

		Assert.Contains(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Rem);
	}

	[Theory]
	[InlineData("x86")]
	[InlineData("x64")]
	[InlineData("ARM32")]
	[InlineData("ARM64")]
	public void EachPlatformHasExactlyOneCeilingPlugPerPrecision(string platform)
	{
		using var shared = Load("Mosa.Plug.Korlib");
		using var architecture = Load("Mosa.Plug.Korlib." + platform);

		foreach (var target in new[] { "System.Math::Ceiling", "System.MathF::Ceiling" })
		{
			var methods = shared.GetTypes().Concat(architecture.GetTypes())
				.SelectMany(type => type.Methods)
				.Where(method => method.CustomAttributes.Any(attribute =>
					attribute.AttributeType.FullName == "Mosa.Runtime.Plug.PlugAttribute"
					&& attribute.ConstructorArguments.Count == 1
					&& attribute.ConstructorArguments[0].Value?.ToString() == target));

			var method = Assert.Single(methods);

			if (platform != "ARM32")
			{
				Assert.DoesNotContain(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Throw);
			}
		}
	}

	[Theory]
	[InlineData("System.Double")]
	[InlineData("System.Single")]
	public void Arm64CeilingNegatesAroundFloor(string precision)
	{
		using var module = Load("Mosa.Plug.Korlib.ARM64");
		var type = Assert.Single(module.GetTypes(), candidate => candidate.FullName == "Mosa.Plug.Korlib.System.ARM64.MathPlug");
		var method = Assert.Single(type.Methods, candidate => candidate.Name == "Ceiling" && candidate.MethodSig.RetType.FullName == precision);

		Assert.Equal(2, method.Body.Instructions.Count(instruction => instruction.OpCode == OpCodes.Neg));
		Assert.Contains(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Call
			&& instruction.Operand is IMethod called && called.FullName.Contains("Mosa.Runtime.ARM64.Native::Frintm"));
	}

	[Fact]
	public void Arm32SingleSqrtCallsTheArm32Intrinsic()
	{
		using var module = Load("Mosa.Plug.Korlib.ARM32");
		var method = FindMethod(module, "Mosa.Plug.Korlib.System.ARM32.MathF", "Sqrt");

		Assert.Contains(method.Body.Instructions, instruction => instruction.OpCode == OpCodes.Call
			&& instruction.Operand is IMethod called && called.FullName.Contains("Mosa.Runtime.ARM32.Native::SquareRoot"));
	}

	private static ModuleDefMD Load(string name) => ModuleDefMD.Load(Path.Combine(AppContext.BaseDirectory, name + ".dll"));

	private static MethodDef FindMethod(ModuleDef module, string type, string name)
	{
		var definition = Assert.Single(module.GetTypes(), candidate => candidate.FullName == type);
		return Assert.Single(definition.Methods, candidate => candidate.Name == name);
	}
}
