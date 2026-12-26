// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class CpuGenerationIntegrationTests
{
	[Theory]
	[InlineData("Core2", false, false, false)]
	[InlineData("Base", false, false, false)]
	[InlineData("SandyBridge", true, false, false)]
	[InlineData("Haswell", true, true, true)]
	[InlineData("Modern", true, true, true)]
	public void CompilerEmitsOnlyInstructionsAvailableForGeneration(string generation, bool popcnt, bool bmi1, bool bmi2)
	{
		using var harness = new CompilerHarness(generation);
		var integerCode = harness.CompileIntegerOperations();
		var wideCode = harness.CompileWideIntegerOperations();
		var roundCode = harness.CompileRoundOperation();
		var roundSingleCode = harness.CompileRoundSingleOperation();

		Assert.True(harness.HasInstruction("CpuGenerationRoundSingleOperation", X64.Roundss));
		Assert.True(ContainsBytes(roundSingleCode, 0x66, 0x0F, 0x3A, 0x0A));
		Assert.Equal(popcnt, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Popcnt32));
		Assert.Equal(bmi1, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Lzcnt32));
		Assert.Equal(bmi1, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Tzcnt32));
		Assert.Equal(bmi1, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Bextr32));
		Assert.Equal(bmi2, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Shlx32));
		Assert.Equal(bmi2, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Shrx32));
		Assert.Equal(bmi2, harness.HasInstruction("CpuGenerationIntegerOperations", X64.Sarx32));
		Assert.Equal(popcnt, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Popcnt64));
		Assert.Equal(bmi1, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Lzcnt64));
		Assert.Equal(bmi1, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Tzcnt64));
		Assert.Equal(bmi1, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Bextr64));
		Assert.Equal(bmi2, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Shlx64));
		Assert.Equal(bmi2, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Shrx64));
		Assert.Equal(bmi2, harness.HasInstruction("CpuGenerationWideIntegerOperations", X64.Sarx64));
		Assert.True(harness.HasInstruction("CpuGenerationRoundOperation", X64.Roundsd));
		Assert.Equal(popcnt, ContainsWideBitCount(wideCode, 0xB8));
		Assert.Equal(bmi1, ContainsWideBitCount(wideCode, 0xBD));
		Assert.Equal(bmi1, ContainsWideBitCount(wideCode, 0xBC));
		Assert.Equal(bmi1, ContainsWideVex(wideCode, 0));
		Assert.Equal(bmi2, ContainsWideVex(wideCode, 1));
		Assert.Equal(bmi2, ContainsWideVex(wideCode, 3));
		Assert.Equal(bmi2, ContainsWideVex(wideCode, 2));
		Assert.Equal(popcnt, ContainsBytes(integerCode, 0xF3, 0x0F, 0xB8));
		Assert.Equal(bmi1, ContainsBytes(integerCode, 0xF3, 0x0F, 0xBD));
		Assert.Equal(bmi1, ContainsBytes(integerCode, 0xF3, 0x0F, 0xBC));
		Assert.Equal(bmi1, ContainsVexOpcode(integerCode, 0, 0xF7)); // BEXTR uses VEX.pp=00.
		Assert.Equal(bmi2, ContainsVexOpcode(integerCode, 1, 0xF7)); // SHLX uses VEX.pp=01.
		Assert.Equal(bmi2, ContainsVexOpcode(integerCode, 3, 0xF7)); // SHRX uses VEX.pp=11.
		Assert.Equal(bmi2, ContainsVexOpcode(integerCode, 2, 0xF7)); // SARX uses VEX.pp=10.
		Assert.True(ContainsBytes(roundCode, 0x66, 0x0F, 0x3A, 0x0B));
	}

	[Fact]
	public void DefaultGenerationEmitsSameFeaturesAsModern()
	{
		using var defaultHarness = new CompilerHarness(null);
		using var modernHarness = new CompilerHarness("Modern");
		var defaultInteger = defaultHarness.CompileIntegerOperations();
		var modernInteger = modernHarness.CompileIntegerOperations();
		var defaultRound = defaultHarness.CompileRoundOperation();

		Assert.Equal("Modern", defaultHarness.Generation);
		Assert.True(ContainsBytes(defaultInteger, 0xF3, 0x0F, 0xB8));
		Assert.True(ContainsBytes(defaultInteger, 0xF3, 0x0F, 0xBD));
		Assert.True(ContainsBytes(defaultInteger, 0xF3, 0x0F, 0xBC));
		Assert.True(ContainsVexOpcode(defaultInteger, 0, 0xF7));
		Assert.True(ContainsVexOpcode(defaultInteger, 1, 0xF7));
		Assert.True(ContainsVexOpcode(defaultInteger, 3, 0xF7));
		Assert.True(ContainsVexOpcode(defaultInteger, 2, 0xF7));
		Assert.Equal(ContainsVexOpcode(modernInteger, 3, 0xF7), ContainsVexOpcode(defaultInteger, 3, 0xF7));
		Assert.Equal(ContainsVexOpcode(modernInteger, 2, 0xF7), ContainsVexOpcode(defaultInteger, 2, 0xF7));
		Assert.Equal(ContainsBytes(modernInteger, 0xF3, 0x0F, 0xB8), ContainsBytes(defaultInteger, 0xF3, 0x0F, 0xB8));
		Assert.Equal(ContainsBytes(modernInteger, 0xF3, 0x0F, 0xBD), ContainsBytes(defaultInteger, 0xF3, 0x0F, 0xBD));
		Assert.Equal(ContainsBytes(modernInteger, 0xF3, 0x0F, 0xBC), ContainsBytes(defaultInteger, 0xF3, 0x0F, 0xBC));
		Assert.Equal(ContainsVexOpcode(modernInteger, 0, 0xF7), ContainsVexOpcode(defaultInteger, 0, 0xF7));
		Assert.Equal(ContainsVexOpcode(modernInteger, 1, 0xF7), ContainsVexOpcode(defaultInteger, 1, 0xF7));
		Assert.True(ContainsBytes(defaultRound, 0x66, 0x0F, 0x3A, 0x0B));
	}

	[Theory]
	[InlineData("SignedMagic7")]
	[InlineData("SignedMagicNegative7")]
	public void SignedMagicDivisionCompilesWithoutDivide(string method)
	{
		using var harness = new CompilerHarness("Modern", maximumOptimization: true);
		harness.CompileSignedMagic(method);

		Assert.True(harness.HasInstruction(method, X64.Mul32));
		Assert.False(harness.HasInstruction(method, X64.IDiv32));
		Assert.False(harness.HasInstruction(method, X64.Div32));
	}

	[Fact]
	public void InvalidGenerationIsRejectedByX64Architecture()
	{
		var settings = new MosaSettings { CpuGeneration = "UnsupportedCpu" };
		var error = Assert.Throws<ArgumentException>(() => new Architecture().GetTargetCpuFeatures(settings));

		Assert.Contains("Core2, SandyBridge, Haswell, Base, Modern", error.Message);
	}

	[Fact]
	public void DisablingSse41ThroughCompilerHookUsesNonRoundInstructionFallback()
	{
		using var harness = new CompilerHarness("Modern", features => features & ~CpuFeature.Sse41);
		var code = harness.CompileRoundOperation();
		var singleCode = harness.CompileRoundSingleOperation();

		Assert.NotEmpty(singleCode);
		Assert.False(harness.HasInstruction("CpuGenerationRoundSingleOperation", X64.Roundss));
		Assert.False(ContainsBytes(singleCode, 0x66, 0x0F, 0x3A, 0x0A));
		Assert.NotEmpty(code);
		Assert.False(harness.HasInstruction("CpuGenerationRoundOperation", X64.Roundsd));
		Assert.False(ContainsBytes(code, 0x66, 0x0F, 0x3A, 0x0B));
	}

	private static bool ContainsBytes(byte[] code, params byte[] sequence)
	{
		for (var start = 0; start <= code.Length - sequence.Length; start++)
		{
			var match = true;
			for (var index = 0; index < sequence.Length; index++)
				match &= code[start + index] == sequence[index];

			if (match)
				return true;
		}

		return false;
	}

	private static bool ContainsWideBitCount(byte[] code, byte opcode)
	{
		for (var i = 0; i + 3 < code.Length; i++)
			if (code[i] == 0xF3 && (code[i + 1] & 0xF8) == 0x48 && code[i + 2] == 0x0F && code[i + 3] == opcode)
				return true;
		return false;
	}

	private static bool ContainsWideVex(byte[] code, byte pp)
	{
		for (var i = 0; i + 3 < code.Length; i++)
			if (code[i] == 0xC4 && (code[i + 1] & 0x1F) == 2 && (code[i + 2] & 0x83) == (0x80 | pp) && code[i + 3] == 0xF7)
				return true;
		return false;
	}

	private static bool ContainsVexOpcode(byte[] code, byte pp, byte opcode)
	{
		for (var index = 0; index + 3 < code.Length; index++)
		{
			if (code[index] == 0xC4
				&& (code[index + 1] & 0x1F) == 2
				&& (code[index + 2] & 0x03) == pp
				&& code[index + 3] == opcode)
				return true;
		}

		return false;
	}

	private sealed class CompilerHarness : IDisposable
	{
		private readonly List<string> compilerEvents = new();
		private readonly Dictionary<string, HashSet<BaseInstruction>> emittedInstructions = new();
		private readonly Mosa.Compiler.Framework.Compiler compiler;
		private readonly MosaCompiler mosaCompiler;
		private readonly TypeSystem typeSystem;

		public string Generation { get; }
		public bool HasInstruction(string method, BaseInstruction instruction) => emittedInstructions[method].Contains(instruction);

		public CompilerHarness(string generation, Func<CpuFeature, CpuFeature> configureFeatures = null, bool maximumOptimization = false)
		{
			Generation = generation ?? "Modern";
			var settings = new MosaSettings();
			settings.SetDefaultSettings();
			if (maximumOptimization)
				settings.LoadArguments(["-o9"]);

			settings.Platform = "x64";
			if (generation != null)
				settings.CpuGeneration = generation;

			var typeResolver = new MinimalTypeResolver();
			typeSystem = TypeSystem.Load(new MinimalMetadata(typeResolver), typeResolver);
			var hooks = new CompilerHooks
			{
				ConfigureCpuFeatures = configureFeatures,
				NotifyEvent = (compilerEvent, message, _) => compilerEvents.Add($"{compilerEvent}: {message}"),
				ExtendMethodCompilerPipeline = (pipeline, _) =>
				{
					pipeline.InsertBefore<Mosa.Compiler.Framework.Stages.CILDecoderStage>(new CpuGenerationIntegrationTests.CpuFeatureIrStage());
					pipeline.InsertAfterLast<Mosa.Compiler.Framework.Stages.CodeGenerationStage>(new CaptureInstructionsStage((name, instructions) => emittedInstructions[name] = instructions));
				}
			};
			PlatformRegistry.Register();
			PlatformRegistry.Add(new Architecture());
			mosaCompiler = new MosaCompiler(settings, hooks, null, typeResolver);
			mosaCompiler.Load(typeSystem);
			mosaCompiler.Initialize();
			compiler = (Mosa.Compiler.Framework.Compiler)typeof(MosaCompiler).GetField("Compiler", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(mosaCompiler);
		}

		public byte[] CompileIntegerOperations() => Compile(typeSystem.CreateLinkerMethod("CpuGenerationIntegerOperations", typeSystem.BuiltIn.I4));

		public byte[] CompileWideIntegerOperations() => Compile(typeSystem.CreateLinkerMethod("CpuGenerationWideIntegerOperations", typeSystem.BuiltIn.I8));

		public byte[] CompileRoundOperation() => Compile(typeSystem.CreateLinkerMethod("CpuGenerationRoundOperation", typeSystem.BuiltIn.R8));

		public byte[] CompileRoundSingleOperation() => Compile(typeSystem.CreateLinkerMethod("CpuGenerationRoundSingleOperation", typeSystem.BuiltIn.R4));

		public byte[] CompileSignedMagic(string name) => Compile(typeSystem.CreateLinkerMethod(name, typeSystem.BuiltIn.I4));

		private byte[] Compile(MosaMethod method)
		{
			compiler.GetMethodData(method).DoNotInline = true;
			compiler.CompileMethod(method, null);
			var eventLog = string.Join(Environment.NewLine, compilerEvents);
			Assert.False(compiler.HasError, $"Compiler failed while generating {method.Name}:{Environment.NewLine}{eventLog}");
			var symbol = compiler.GetMethodData(method).Symbol;
			Assert.True(symbol.IsDataAvailable, $"No emitted instruction stream for {method.Name}. Compiler.HasError={compiler.HasError}.{Environment.NewLine}{eventLog}");
			var code = ((MemoryStream)symbol.Stream).ToArray();
			Assert.True(code.Length > 0, $"No emitted instruction bytes for {method.Name}. Compiler.HasError={compiler.HasError}.{Environment.NewLine}{eventLog}");
			return code;
		}

		public void Dispose() => mosaCompiler.Dispose();
	}

	private sealed class CaptureInstructionsStage(Action<string, HashSet<BaseInstruction>> capture) : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			var instructions = new HashSet<BaseInstruction>();
			foreach (var block in BasicBlocks)
				for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
					if (!node.IsEmptyOrNop && node.Instruction.IsPlatformInstruction && !node.Instruction.IgnoreDuringCodeGeneration)
						instructions.Add(node.Instruction);
			capture(Method.Name, instructions);
		}
	}

	private sealed class CpuFeatureIrStage : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			var prologue = BasicBlocks.CreatePrologueBlock();
			var body = BasicBlocks.CreateStartBlock();
			var epilogue = BasicBlocks.CreateEpilogueBlock();
			var start = new Context(prologue.AfterFirst);
			start.AppendInstruction(IR.Prologue);
			start.AppendInstruction(IR.Jmp, body);

			if (Method.Name == "CpuGenerationRoundOperation")
				EmitRound(body, epilogue);
			else if (Method.Name == "CpuGenerationRoundSingleOperation")
				EmitRoundSingle(body, epilogue);
			else if (Method.Name == "CpuGenerationWideIntegerOperations")
				EmitWideIntegerOperations(body, epilogue);
			else if (Method.Name == "SignedMagic7" || Method.Name == "SignedMagicNegative7")
				EmitSignedMagicDivision(body, epilogue);
			else
				EmitIntegerOperations(body, epilogue);
		}

		private void EmitSignedMagicDivision(BasicBlock body, BasicBlock epilogue)
		{
			var registers = MethodCompiler.VirtualRegisters;
			var address = MethodCompiler.PhysicalRegisters.AllocateNativeInteger(Architecture.RegisterSet[0]);
			var dividend = registers.Allocate32();
			var result = registers.Allocate32();
			var divisor = Method.Name == "SignedMagic7" ? 7 : -7;
			var context = new Context(body.AfterFirst);

			context.AppendInstruction(IR.Load32, dividend, address, Operand.Constant32_0);
			context.AppendInstruction(IR.DivSigned32, result, dividend, Operand.CreateConstant32(divisor));
			context.AppendInstruction(IR.Jmp, epilogue);

			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn32, null, result);
			end.AppendInstruction(IR.Epilogue);
		}

		private void EmitIntegerOperations(BasicBlock body, BasicBlock epilogue)
		{
			var registers = MethodCompiler.VirtualRegisters;
			var physicalRegisters = MethodCompiler.PhysicalRegisters;
			var address = physicalRegisters.AllocateNativeInteger(Architecture.RegisterSet[0]);
			var value = registers.Allocate32();
			var count = registers.Allocate32();
			var shift = registers.Allocate32();
			var popcnt = registers.Allocate32();
			var lzcnt = registers.Allocate32();
			var tzcnt = registers.Allocate32();
			var shifted = registers.Allocate32();
			var extracted = registers.Allocate32();
			var logicalShift = registers.Allocate32();
			var arithmeticShift = registers.Allocate32();
			var total = registers.Allocate32();
			var next = registers.Allocate32();
			var final = registers.Allocate32();
			var withLogicalShift = registers.Allocate32();
			var withArithmeticShift = registers.Allocate32();

			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.Load32, value, address, Operand.Constant32_0);
			context.AppendInstruction(IR.Load32, count, address, Operand.CreateConstant32(4));
			context.AppendInstruction(IR.ShiftLeft32, shift, value, count);
			context.AppendInstruction(IR.IntrinsicMethodCall, popcnt, IntrinsicMethod("Popcnt32", TypeSystem.BuiltIn.I4), value);
			context.AppendInstruction(IR.IntrinsicMethodCall, lzcnt, IntrinsicMethod("Lzcnt32", TypeSystem.BuiltIn.I4), value);
			context.AppendInstruction(IR.IntrinsicMethodCall, tzcnt, IntrinsicMethod("Tzcnt32", TypeSystem.BuiltIn.I4), value);
			context.AppendInstruction(IR.ShiftRight32, shifted, value, count);
			context.AppendInstruction(IR.And32, extracted, shifted, Operand.CreateConstant32(0xFF));
			context.AppendInstruction(IR.ShiftRight32, logicalShift, popcnt, count);
			context.AppendInstruction(IR.ArithShiftRight32, arithmeticShift, value, count);
			context.AppendInstruction(IR.Add32, total, shift, popcnt);
			context.AppendInstruction(IR.Add32, next, total, lzcnt);
			context.AppendInstruction(IR.Add32, final, next, tzcnt);
			context.AppendInstruction(IR.Add32, withLogicalShift, final, logicalShift);
			context.AppendInstruction(IR.Add32, withArithmeticShift, withLogicalShift, arithmeticShift);
			context.AppendInstruction(IR.Add32, total, withArithmeticShift, extracted);
			context.AppendInstruction(IR.Jmp, epilogue);

			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn32, null, total);
			end.AppendInstruction(IR.Epilogue);
		}

		private void EmitWideIntegerOperations(BasicBlock body, BasicBlock epilogue)
		{
			var r = MethodCompiler.VirtualRegisters;
			var address = MethodCompiler.PhysicalRegisters.AllocateNativeInteger(Architecture.RegisterSet[0]);
			var value = r.Allocate64();
			var count = r.Allocate32();
			var left = r.Allocate64();
			var right = r.Allocate64();
			var arithmetic = r.Allocate64();
			var shifted = r.Allocate64();
			var extracted = r.Allocate64();
			var pop = r.Allocate64();
			var leading = r.Allocate64();
			var trailing = r.Allocate64();
			var a = r.Allocate64();
			var b = r.Allocate64();
			var c = r.Allocate64();
			var d = r.Allocate64();
			var e = r.Allocate64();
			var f = r.Allocate64();
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.Load64, value, address, Operand.Constant32_0);
			context.AppendInstruction(IR.Load32, count, address, Operand.CreateConstant32(8));
			context.AppendInstruction(IR.ShiftLeft64, left, value, count);
			context.AppendInstruction(IR.IntrinsicMethodCall, pop, IntrinsicMethod("Popcnt64", TypeSystem.BuiltIn.I8), value);
			context.AppendInstruction(IR.IntrinsicMethodCall, leading, IntrinsicMethod("Lzcnt64", TypeSystem.BuiltIn.I8), value);
			context.AppendInstruction(IR.IntrinsicMethodCall, trailing, IntrinsicMethod("Tzcnt64", TypeSystem.BuiltIn.I8), value);
			context.AppendInstruction(IR.ShiftRight64, shifted, value, count);
			context.AppendInstruction(IR.And64, extracted, shifted, Operand.CreateConstant64(0xFF));
			context.AppendInstruction(IR.ShiftRight64, right, pop, count);
			context.AppendInstruction(IR.ArithShiftRight64, arithmetic, value, count);
			context.AppendInstruction(IR.Add64, a, left, pop);
			context.AppendInstruction(IR.Add64, b, a, leading);
			context.AppendInstruction(IR.Add64, c, b, trailing);
			context.AppendInstruction(IR.Add64, d, c, extracted);
			context.AppendInstruction(IR.Add64, e, d, right);
			context.AppendInstruction(IR.Add64, f, e, arithmetic);
			context.AppendInstruction(IR.Jmp, epilogue);
			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn64, null, f);
			end.AppendInstruction(IR.Epilogue);
		}

		private void EmitRoundSingle(BasicBlock body, BasicBlock epilogue)
		{
			var input = MethodCompiler.PhysicalRegisters.AllocateR4(Architecture.RegisterSet[16]);
			var result = MethodCompiler.VirtualRegisters.AllocateR4();
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.IntrinsicMethodCall, result, IntrinsicMethod("Roundss2Positive", TypeSystem.BuiltIn.R4), input);
			context.AppendInstruction(IR.Jmp, epilogue);
			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturnR4, null, result);
			end.AppendInstruction(IR.Epilogue);
		}

		private void EmitRound(BasicBlock body, BasicBlock epilogue)
		{
			var input = MethodCompiler.PhysicalRegisters.AllocateR8(Architecture.RegisterSet[16]);
			var result = MethodCompiler.VirtualRegisters.AllocateR8();
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.IntrinsicMethodCall, result, IntrinsicMethod("Roundsd2Positive", TypeSystem.BuiltIn.R8), input);
			context.AppendInstruction(IR.Jmp, epilogue);

			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturnR8, null, result);
			end.AppendInstruction(IR.Epilogue);
		}

		private Operand IntrinsicMethod(string name, MosaType returnType)
		{
			var method = TypeSystem.Controller.CreateMethod();
			using (var mutator = TypeSystem.Controller.MutateMethod(method))
			{
				mutator.Module = TypeSystem.LinkerModule;
				mutator.DeclaringType = TypeSystem.DefaultLinkerType;
				mutator.Name = name;
				mutator.Signature = new MosaMethodSignature(returnType, new List<MosaParameter>());
				mutator.IsStatic = true;
				mutator.ExternMethodModule = $"Mosa.Compiler.x64.Intrinsic::{name}";
			}
			return Operand.CreateLabel(method, Is32BitPlatform);
		}
	}

	private sealed class MinimalMetadata : IMetadata
	{
		private readonly MinimalTypeResolver typeResolver;

		public MinimalMetadata(MinimalTypeResolver typeResolver) => this.typeResolver = typeResolver;

		public void Initialize(TypeSystem system, ITypeSystemController controller)
		{
			var module = controller.CreateModule();
			using (var moduleMutator = controller.MutateModule(module))
			{
				moduleMutator.Name = "Mosa.TinyCoreLib";
				moduleMutator.Assembly = "Mosa.TinyCoreLib";
			}

			controller.AddModule(module);
			foreach (var (builtIn, name, code) in BuiltInTypes)
			{
				var type = controller.CreateType();
				using (var typeMutator = controller.MutateType(type))
				{
					typeMutator.Module = module;
					typeMutator.Namespace = "System";
					typeMutator.Name = name;
					typeMutator.TypeCode = code;
				}
				controller.AddType(type);
				typeResolver.AddBuiltIn(module, builtIn, type);
			}

			AddRuntimeType(controller, module, "Mosa.Runtime.x64", "Internal");
			AddRuntimeType(controller, module, "Mosa.Runtime", "Internal");
			controller.SetCorLib(module);
			AddExceptionHandler(controller, typeResolver.GetTypeByName(module, "Mosa.Runtime.x64.Internal"), system.BuiltIn.Void);
		}

		public void LoadMetadata() { }

		public string LookupUserString(MosaModule module, uint id) => null;

		private static void AddRuntimeType(ITypeSystemController controller, MosaModule module, string ns, string name)
		{
			var type = controller.CreateType();
			using (var typeMutator = controller.MutateType(type))
			{
				typeMutator.Module = module;
				typeMutator.Namespace = ns;
				typeMutator.Name = name;
				typeMutator.TypeCode = MosaTypeCode.ReferenceType;
			}
			controller.AddType(type);
		}

		private static void AddExceptionHandler(ITypeSystemController controller, MosaType runtimeType, MosaType returnType)
		{
			var method = controller.CreateMethod();
			using (var methodMutator = controller.MutateMethod(method))
			{
				methodMutator.Module = runtimeType.Module;
				methodMutator.DeclaringType = runtimeType;
				methodMutator.Name = "ExceptionHandler";
				methodMutator.Signature = new MosaMethodSignature(returnType, new List<MosaParameter>());
				methodMutator.IsStatic = true;
			}
			using (var typeMutator = controller.MutateType(runtimeType))
				typeMutator.Methods.Add(method);
		}

		private static readonly (BuiltInType BuiltIn, string Name, MosaTypeCode Code)[] BuiltInTypes =
		[
			(BuiltInType.Void, "Void", MosaTypeCode.Void),
			(BuiltInType.Boolean, "Boolean", MosaTypeCode.Boolean),
			(BuiltInType.Char, "Char", MosaTypeCode.Char),
			(BuiltInType.SByte, "SByte", MosaTypeCode.I1),
			(BuiltInType.Byte, "Byte", MosaTypeCode.U1),
			(BuiltInType.Int16, "Int16", MosaTypeCode.I2),
			(BuiltInType.UInt16, "UInt16", MosaTypeCode.U2),
			(BuiltInType.Int32, "Int32", MosaTypeCode.I4),
			(BuiltInType.UInt32, "UInt32", MosaTypeCode.U4),
			(BuiltInType.Int64, "Int64", MosaTypeCode.I8),
			(BuiltInType.UInt64, "UInt64", MosaTypeCode.U8),
			(BuiltInType.Single, "Single", MosaTypeCode.R4),
			(BuiltInType.Double, "Double", MosaTypeCode.R8),
			(BuiltInType.String, "String", MosaTypeCode.String),
			(BuiltInType.Object, "Object", MosaTypeCode.Object),
			(BuiltInType.IntPtr, "IntPtr", MosaTypeCode.I),
			(BuiltInType.UIntPtr, "UIntPtr", MosaTypeCode.U),
		];
	}

	private sealed class MinimalTypeResolver : ITypeResolver
	{
		private readonly Dictionary<(MosaModule Module, string Name), MosaType> types = new();
		private readonly Dictionary<(MosaModule Module, BuiltInType BuiltIn), MosaType> builtIns = new();

		public void AddType(Tuple<MosaModule, string> key, MosaType value) => types[(key.Item1, key.Item2)] = value;

		public MosaType ResolveType(MosaModule module, BuiltInType type) => builtIns[(module, type)];

		public MosaType ResolveType(MosaModule module, MosaTypeCode type) => module.Types.Values.FirstOrDefault(candidate => candidate.TypeCode == type);

		public MosaType GetTypeByName(IList<MosaModule> modules, string fullName)
		{
			foreach (var module in modules)
				if (types.TryGetValue((module, fullName), out var type))
					return type;
			return null;
		}

		public MosaType GetTypeByName(MosaModule module, string fullName) => types.TryGetValue((module, fullName), out var type) ? type : null;

		public void AddBuiltIn(MosaModule module, BuiltInType builtIn, MosaType type) => builtIns[(module, builtIn)] = type;
	}
}
