// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public sealed class CpuGenerationCompilerTests
{
	[Theory]
	[InlineData("Base", false)]
	[InlineData("Modern", true)]
	public void CompilesConstantHeavyMethodForSelectedGeneration(string generation, bool expectWideMoves)
	{
		var (code, instructions) = Compile(generation);

		Assert.NotEmpty(code);
		Assert.Equal(expectWideMoves, instructions.Contains(ARM32.Movw));
		Assert.Equal(expectWideMoves, instructions.Contains(ARM32.Movt));
		Assert.Equal(expectWideMoves, ContainsWideMove(code, 0x03000000));
		Assert.Equal(expectWideMoves, ContainsWideMove(code, 0x03400000));
	}

	[Fact]
	public void DefaultCompilerOutputMatchesModern()
	{
		var (defaultCode, _) = Compile(null);
		var (modernCode, _) = Compile("Modern");

		Assert.Equal(modernCode, defaultCode);
	}

	[Fact]
	public void HookCanDisableWideMovesForModern()
	{
		var (code, instructions) = Compile("Modern", features => features & ~CpuFeature.MovwMovt);

		Assert.DoesNotContain(ARM32.Movw, instructions);
		Assert.DoesNotContain(ARM32.Movt, instructions);
		Assert.False(ContainsWideMove(code, 0x03000000));
		Assert.False(ContainsWideMove(code, 0x03400000));
	}

	private static bool ContainsWideMove(byte[] code, uint opcode)
	{
		for (var index = 0; index + 4 <= code.Length; index += 4)
			if ((BitConverter.ToUInt32(code, index) & 0x0FF00000) == opcode)
				return true;

		return false;
	}

	private static (byte[] Code, HashSet<BaseInstruction> Instructions) Compile(string generation, Func<CpuFeature, CpuFeature> configureFeatures = null)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM32";
		if (generation != null)
			settings.CpuGeneration = generation;

		var resolver = new MinimalTypeResolver();
		var typeSystem = TypeSystem.Load(new MinimalMetadata(resolver), resolver);
		var events = new List<string>();
		var instructions = new HashSet<BaseInstruction>();
		var hooks = new CompilerHooks
		{
			ConfigureCpuFeatures = configureFeatures,
			NotifyEvent = (kind, message, _) => events.Add($"{kind}: {message}"),
			ExtendMethodCompilerPipeline = (pipeline, _) =>
			{
				pipeline.InsertBefore<CILDecoderStage>(new ConstantIrStage());
				pipeline.InsertAfterLast<CodeGenerationStage>(new CaptureStage(instructions));
			}
		};
		PlatformRegistry.Register();
		PlatformRegistry.Add(new Architecture());
		var mosa = new MosaCompiler(settings, hooks, null, resolver);

		try
		{
			mosa.Load(typeSystem);
			mosa.Initialize();
			var compiler = (Framework.Compiler)typeof(MosaCompiler).GetField("Compiler", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(mosa);
			var method = typeSystem.CreateLinkerMethod("Arm32ConstantGeneration", typeSystem.BuiltIn.I4);
			compiler.GetMethodData(method).DoNotInline = true;
			compiler.CompileMethod(method, null);
			Assert.False(compiler.HasError, string.Join(Environment.NewLine, events));
			var symbol = compiler.GetMethodData(method).Symbol;
			Assert.True(symbol.IsDataAvailable, string.Join(Environment.NewLine, events));
			return (((MemoryStream)symbol.Stream).ToArray(), instructions);
		}
		finally
		{
			mosa.Dispose();
		}
	}

	private sealed class CaptureStage(HashSet<BaseInstruction> instructions) : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			foreach (var block in BasicBlocks)
				for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
					if (!node.IsEmptyOrNop && node.Instruction.IsPlatformInstruction)
						instructions.Add(node.Instruction);
		}
	}

	private sealed class ConstantIrStage : BaseMethodCompilerStage
	{
		protected override void Run()
		{
			var prologue = BasicBlocks.CreatePrologueBlock();
			var body = BasicBlocks.CreateStartBlock();
			var epilogue = BasicBlocks.CreateEpilogueBlock();
			var input = MethodCompiler.PhysicalRegisters.Allocate32(CPURegister.R0);
			var first = MethodCompiler.VirtualRegisters.Allocate32();
			var second = MethodCompiler.VirtualRegisters.Allocate32();
			var start = new Context(prologue.AfterFirst);
			start.AppendInstruction(IR.Prologue);
			start.AppendInstruction(IR.Jmp, body);
			var context = new Context(body.AfterFirst);
			context.AppendInstruction(IR.Add32, first, input, Operand.CreateConstant32(0x12345678));
			context.AppendInstruction(IR.Xor32, second, first, Operand.CreateConstant32(0xA5C39678));
			context.AppendInstruction(IR.Jmp, epilogue);
			var end = new Context(epilogue.AfterFirst);
			end.AppendInstruction(IR.SetReturn32, null, second);
			end.AppendInstruction(IR.Epilogue);
		}
	}

	private sealed class MinimalMetadata(MinimalTypeResolver resolver) : IMetadata
	{
		public void Initialize(TypeSystem system, ITypeSystemController controller)
		{
			var module = controller.CreateModule();
			using (var mutator = controller.MutateModule(module))
			{
				mutator.Name = "Mosa.TinyCoreLib";
				mutator.Assembly = "Mosa.TinyCoreLib";
			}

			controller.AddModule(module);
			foreach (var (builtIn, name, code) in BuiltIns)
			{
				var type = controller.CreateType();
				using (var mutator = controller.MutateType(type))
				{
					mutator.Module = module;
					mutator.Namespace = "System";
					mutator.Name = name;
					mutator.TypeCode = code;
				}

				controller.AddType(type);
				resolver.AddBuiltIn(module, builtIn, type);
			}

			AddRuntimeType(controller, module, "Mosa.Runtime.ARM32");
			AddRuntimeType(controller, module, "Mosa.Runtime");
			controller.SetCorLib(module);
			var runtime = resolver.GetTypeByName(module, "Mosa.Runtime.ARM32.Internal");
			var method = controller.CreateMethod();
			using (var mutator = controller.MutateMethod(method))
			{
				mutator.Module = module;
				mutator.DeclaringType = runtime;
				mutator.Name = "ExceptionHandler";
				mutator.Signature = new MosaMethodSignature(system.BuiltIn.Void, new List<MosaParameter>());
				mutator.IsStatic = true;
			}

			using (var mutator = controller.MutateType(runtime))
				mutator.Methods.Add(method);
		}

		private static void AddRuntimeType(ITypeSystemController controller, MosaModule module, string ns)
		{
			var type = controller.CreateType();
			using (var mutator = controller.MutateType(type))
			{
				mutator.Module = module;
				mutator.Namespace = ns;
				mutator.Name = "Internal";
				mutator.TypeCode = MosaTypeCode.ReferenceType;
			}

			controller.AddType(type);
		}

		public void LoadMetadata() { }
		public string LookupUserString(MosaModule module, uint id) => null;

		private static readonly (BuiltInType, string, MosaTypeCode)[] BuiltIns =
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
		private readonly Dictionary<(MosaModule, string), MosaType> types = new();
		private readonly Dictionary<(MosaModule, BuiltInType), MosaType> builtIns = new();

		public void AddType(Tuple<MosaModule, string> key, MosaType value) => types[(key.Item1, key.Item2)] = value;
		public MosaType ResolveType(MosaModule module, BuiltInType type) => builtIns[(module, type)];
		public MosaType ResolveType(MosaModule module, MosaTypeCode type) => module.Types.Values.FirstOrDefault(candidate => candidate.TypeCode == type);
		public MosaType GetTypeByName(IList<MosaModule> modules, string name) => modules.Select(module => GetTypeByName(module, name)).FirstOrDefault(type => type != null);
		public MosaType GetTypeByName(MosaModule module, string name) => types.TryGetValue((module, name), out var type) ? type : null;
		public void AddBuiltIn(MosaModule module, BuiltInType builtIn, MosaType type) => builtIns[(module, builtIn)] = type;
	}
}
