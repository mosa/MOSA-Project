// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.SourceCodeGenerator;

public static class Program
{
	public static int Main(string[] args)
	{
		if (args.Length != 0 && (args.Length != 2 || args[0] != "--architecture"))
		{
			Console.Error.WriteLine("Usage: Mosa.Utility.SourceCodeGenerator [--architecture IR|x86|x64|ARM32|ARM64|RISCV64]");
			return 1;
		}

		var architecture = args.Length == 0 ? "all" : args[1].ToLowerInvariant();
		if (architecture is not ("all" or "ir" or "x86" or "x64" or "arm32" or "arm64" or "riscv64") || (args.Length != 0 && architecture == "all"))
		{
			Console.Error.WriteLine($"Unknown architecture: {args[1]}");
			return 1;
		}

		var dataPath = @"../Source/Data";
		var targetPath = @"../Source/";

		if (architecture is "all" or "ir") GenerateIR(dataPath, targetPath);
		if (architecture is "all" or "x86") GenerateX86(dataPath, targetPath);
		if (architecture is "all" or "x64") GenerateX64(dataPath, targetPath);
		if (architecture is "all" or "arm32") GenerateARM32(dataPath, targetPath);
		if (architecture is "all" or "arm64") GenerateARM64(dataPath, targetPath);
		if (architecture is "all" or "riscv64") GenerateRISCV64(dataPath, targetPath);
		return 0;
	}

	private static void GenerateIR(string dataPath, string targetPath)
	{
		new BuildInstructionList(
			Path.Combine(dataPath, @"IR-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/"),
			"IR.cs",
			"IR",
			"Framework"
		).Execute();

		new BuildIRInstructionFiles(
			Path.Combine(dataPath, @"IR-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Instructions/")
		).Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-ConstantFolding.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-ConstantMove.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-Simplification.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-StrengthReduction.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-StrengthReduction-Complex.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-Reorder.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-ConstantMove-Expression.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-ConstantFolding-Expression.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-ConstantFolding-MemoryAccess.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-ConstantFolding-MemoryAccess2.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-Rewrite.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-Phi.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-LowerTo32.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-Algebraic.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-Useless.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"IR-Optimizations-BitValue.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformationListFile(
			Path.Combine(targetPath, @"Mosa.Compiler.Framework/Transforms/Optimizations/Auto"),
			"AutoTransforms.cs",
			"Mosa.Compiler.Framework.Transforms.Optimizations.Auto",
			"AutoTransforms",
			new List<string>
			{
				"Mosa.Compiler.Framework.Transforms.Optimizations.Auto",
			}
		).Execute();
	}

	private static void GenerateX86(string dataPath, string targetPath)
	{
		new BuildInstructionList(
			Path.Combine(dataPath, @"X86-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x86/"),
			"X86.cs",
			"X86",
			"x86")
			.Execute();

		new BuildInstructionFiles(
			Path.Combine(dataPath, @"X86-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x86/Instructions"),
			"Mosa.Compiler.x86",
			"X86Instruction")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X86-Optimizations-Standard.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x86.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X86-Optimizations-ConstantMove.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x86.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X86-Optimizations-Ordering.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x86.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X86-Optimizations-Lea.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x86.Transforms.Optimizations.Auto")
			.Execute();

		//new BuildTransformations(
		//	Path.Combine(dataPath, @"X86-Optimizations-IRTransform.json"),
		//	Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/BaseIR/Auto"),
		//	"Mosa.Compiler.x86.Transforms.BaseIR.Auto")
		//	.Execute();

		new BuildTransformationListFile(
			Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/Optimizations/Auto"),
			"AutoTransforms.cs",
			"Mosa.Compiler.x86.Transforms.Optimizations.Auto",
			"AutoTransforms",
			new List<string>
			{
				"Mosa.Compiler.x86.Transforms.Optimizations.Auto."
			})
			.Execute();

		//new BuildTransformationListFile(
		//	Path.Combine(targetPath, @"Mosa.Compiler.x86/Transforms/BaseIR/Auto"),
		//	"AutoTransforms.cs",
		//	"Mosa.Compiler.x86.Transforms.BaseIR.Auto",
		//	"AutoTransforms",
		//	new List<string>
		//	{
		//		"Mosa.Compiler.x86.Transforms.BaseIR.Auto"
		//	})
		//	.Execute();
	}

	private static void GenerateX64(string dataPath, string targetPath)
	{
		new BuildInstructionList(
			Path.Combine(dataPath, @"X64-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x64/"),
			"X64.cs",
			"X64",
			"x64")
			.Execute();

		new BuildInstructionFiles(
			Path.Combine(dataPath, @"X64-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x64/Instructions"),
			"Mosa.Compiler.x64",
			"X64Instruction")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X64-Optimizations-Standard.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x64/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x64.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X64-Optimizations-ConstantMove.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x64/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x64.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X64-Optimizations-Ordering.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x64/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x64.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformations(
			Path.Combine(dataPath, @"X64-Optimizations-Lea.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.x64/Transforms/Optimizations/Auto"),
			"Mosa.Compiler.x64.Transforms.Optimizations.Auto")
			.Execute();

		new BuildTransformationListFile(
			Path.Combine(targetPath, @"Mosa.Compiler.x64/Transforms/Optimizations/Auto"),
			"AutoTransforms.cs",
			"Mosa.Compiler.x64.Transforms.Optimizations.Auto",
			"AutoTransforms",
			new List<string>
			{
				"Mosa.Compiler.x64.Transforms.Optimizations.Auto."
			}
		).Execute();
	}

	private static void GenerateARM32(string dataPath, string targetPath)
	{
		new BuildInstructionList(
			Path.Combine(dataPath, @"ARM32-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.ARM32/"),
			"ARM32.cs",
			"ARM32",
			"ARM32")
			.Execute();

		new BuildInstructionFiles(
			Path.Combine(dataPath, @"ARM32-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.ARM32/Instructions"),
			"Mosa.Compiler.ARM32",
			"ARM32Instruction")
			.Execute();
	}

	private static void GenerateARM64(string dataPath, string targetPath)
	{
		new BuildInstructionList(
			Path.Combine(dataPath, @"ARM64-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.ARM64/"),
			"ARM64.cs",
			"ARM64",
			"ARM64")
			.Execute();

		new BuildInstructionFiles(
			Path.Combine(dataPath, @"ARM64-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.ARM64/Instructions"),
			"Mosa.Compiler.ARM64",
			"ARM64Instruction")
			.Execute();
	}

	private static void GenerateRISCV64(string dataPath, string targetPath)
	{
		new BuildInstructionList(
			Path.Combine(dataPath, @"RISCV64-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.RISCV64/"),
			"RISCV64.cs",
			"RISCV64",
			"RISCV64")
			.Execute();

		new BuildInstructionFiles(
			Path.Combine(dataPath, @"RISCV64-Instructions.json"),
			Path.Combine(targetPath, @"Mosa.Compiler.RISCV64/Instructions"),
			"Mosa.Compiler.RISCV64",
			"RISCV64Instruction")
			.Execute();
	}
}
