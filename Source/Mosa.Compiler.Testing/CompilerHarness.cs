// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Testing;

internal class CompilerHarness : IDisposable
{
	private readonly List<string> compilerEvents = new();
	private readonly Dictionary<string, List<BaseInstruction>> emittedInstructions = new();
	private readonly Mosa.Compiler.Framework.Compiler compiler;
	private readonly MosaCompiler mosaCompiler;
	private readonly TypeSystem typeSystem;

	public string Generation { get; }
	public bool HasInstruction(string method, BaseInstruction instruction) => emittedInstructions[method].Contains(instruction);
	public IReadOnlyList<BaseInstruction> GetInstructions(string method) => emittedInstructions[method];

	public CompilerHarness(string platform, BaseArchitecture architecture, BaseMethodCompilerStage irStage, string generation = null, Func<CpuFeature, CpuFeature> configureFeatures = null, bool maximumOptimization = false)
	{
		Generation = generation ?? "Modern";
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		if (maximumOptimization)
			settings.LoadArguments(["-o9"]);

		settings.Platform = platform;
		if (generation != null)
			settings.CpuGeneration = generation;

		var typeResolver = new MinimalTypeResolver();
		typeSystem = TypeSystem.Load(new MinimalMetadata(typeResolver, platform), typeResolver);
		var hooks = new CompilerHooks
		{
			ConfigureCpuFeatures = configureFeatures,
			NotifyEvent = (compilerEvent, message, _) => compilerEvents.Add($"{compilerEvent}: {message}"),
			ExtendMethodCompilerPipeline = (pipeline, _) =>
			{
				pipeline.InsertBefore<Mosa.Compiler.Framework.Stages.CILDecoderStage>(irStage);
				pipeline.InsertAfterLast<Mosa.Compiler.Framework.Stages.CodeGenerationStage>(new CaptureInstructionsStage((name, instructions) => emittedInstructions[name] = instructions));
			}
		};
		PlatformRegistry.Register();
		PlatformRegistry.Add(architecture);
		mosaCompiler = new MosaCompiler(settings, hooks, null, typeResolver);
		mosaCompiler.Load(typeSystem);
		mosaCompiler.Initialize();
		compiler = (Mosa.Compiler.Framework.Compiler)typeof(MosaCompiler).GetField("Compiler", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(mosaCompiler);
	}

	public byte[] Compile(string name, Func<BuiltInTypes, MosaType> returnType) => Compile(typeSystem.CreateLinkerMethod(name, returnType(typeSystem.BuiltIn)));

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

internal sealed class CaptureInstructionsStage(Action<string, List<BaseInstruction>> capture) : BaseMethodCompilerStage
{
	protected override void Run()
	{
		var instructions = new List<BaseInstruction>();
		foreach (var block in BasicBlocks)
			for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
				if (!node.IsEmptyOrNop && node.Instruction.IsPlatformInstruction && !node.Instruction.IgnoreDuringCodeGeneration)
					instructions.Add(node.Instruction);
		capture(Method.Name, instructions);
	}
}

internal sealed class MinimalMetadata : IMetadata
{
	private readonly MinimalTypeResolver typeResolver;
	private readonly string platform;

	public MinimalMetadata(MinimalTypeResolver typeResolver, string platform)
	{
		this.typeResolver = typeResolver;
		this.platform = platform;
	}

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

		var runtimeNamespace = $"Mosa.Runtime.{platform}";
		AddRuntimeType(controller, module, runtimeNamespace, "Internal");
		AddRuntimeType(controller, module, "Mosa.Runtime", "Internal");
		controller.SetCorLib(module);
		AddExceptionHandler(controller, typeResolver.GetTypeByName(module, $"{runtimeNamespace}.Internal"), system.BuiltIn.Void);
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

internal sealed class MinimalTypeResolver : ITypeResolver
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
