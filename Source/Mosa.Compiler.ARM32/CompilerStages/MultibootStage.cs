// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.CompilerStages;

public sealed class MultibootStage : Framework.Platform.BaseMultibootStage
{
	protected override void CreateMultibootMethod()
	{
		var basicBlocks = new BasicBlocks();

		var methodCompiler = new MethodCompiler(Compiler, MultibootMethod, basicBlocks, 0);
		methodCompiler.MethodData.DoNotInline = true;
		methodCompiler.HasPlatformInstructions = true;

		var transform = new Transform();
		transform.SetCompiler(Compiler);
		transform.SetMethodCompiler(methodCompiler);

		var initializeMethod = TypeSystem.GetMethod("Mosa.Runtime.StartUp", "Initialize");
		var entryPoint = Operand.CreateLabel(initializeMethod, Architecture.Is32BitPlatform);

		var lr = transform.PhysicalRegisters.Allocate32(CPURegister.LR);
		var sp = transform.PhysicalRegisters.Allocate32(CPURegister.SP);

		var stackLocation = MosaSettings.InitialStackLocation;

		var prologueBlock = basicBlocks.CreatePrologueBlock();
		var secondaryCoreBlock = basicBlocks.CreateBlock();
		var primaryCoreBlock = basicBlocks.CreateBlock();

		var context = new Context(prologueBlock);
		var coreId = transform.PhysicalRegisters.Allocate32(CPURegister.R0);

		// Only the primary core may use the shared startup stack.
		context.AppendInstruction(ARM32.Mrc, coreId, Operand.CreateConstant32(15), Operand.CreateConstant32(0), new List<Operand> { Operand.CreateConstant32(0), Operand.CreateConstant32(0), Operand.CreateConstant32(5) });
		context.AppendInstruction(ARM32.Tst, null, coreId, Operand.CreateConstant32(3));
		context.AppendInstruction(ARM32.B, ConditionCode.NotEqual, secondaryCoreBlock);
		context.AppendInstruction(ARM32.B, ConditionCode.Always, primaryCoreBlock);

		var secondaryCoreContext = new Context(secondaryCoreBlock);
		secondaryCoreContext.AppendInstruction(ARM32.B, ConditionCode.Always, secondaryCoreBlock);

		var primaryCoreContext = new Context(primaryCoreBlock);
		var fpuMask = transform.PhysicalRegisters.Allocate32(CPURegister.R1);

		// Enable CP10/CP11 and the VFP unit before executing floating-point instructions.
		primaryCoreContext.AppendInstruction(ARM32.Mrc, coreId, Operand.CreateConstant32(15), Operand.Constant32_0, new List<Operand> { Operand.CreateConstant32(1), Operand.Constant32_0, Operand.CreateConstant32(2) });
		primaryCoreContext.AppendInstruction(ARM32.Movw, fpuMask, Operand.Constant32_0);
		primaryCoreContext.AppendInstruction(ARM32.Movt, fpuMask, fpuMask, Operand.CreateConstant32(0x00F0));
		primaryCoreContext.AppendInstruction(ARM32.Orr, coreId, coreId, fpuMask);
		primaryCoreContext.AppendInstruction(ARM32.Mcr, coreId, Operand.CreateConstant32(15), Operand.Constant32_0, new List<Operand> { Operand.CreateConstant32(1), Operand.Constant32_0, Operand.CreateConstant32(2) });
		primaryCoreContext.AppendInstruction(ARM32.Isb);
		primaryCoreContext.AppendInstruction(ARM32.Movw, coreId, Operand.Constant32_0);
		primaryCoreContext.AppendInstruction(ARM32.Movt, coreId, coreId, Operand.CreateConstant32(0x4000));
		primaryCoreContext.AppendInstruction(ARM32.Mcr, coreId, Operand.CreateConstant32(10), Operand.CreateConstant32(7), new List<Operand> { Operand.CreateConstant32(8), Operand.Constant32_0, Operand.Constant32_0 });

		// Set stack location
		primaryCoreContext.AppendInstruction(ARM32.Movw, sp, Operand.CreateConstant32(stackLocation & 0xFFFF));
		primaryCoreContext.AppendInstruction(ARM32.Movt, sp, sp, Operand.CreateConstant32(stackLocation >> 16));

		// Create stack sentinel
		primaryCoreContext.AppendInstruction(ARM32.Movw, lr, Operand.Constant32_0);
		primaryCoreContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, lr);
		primaryCoreContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, lr);

		//// Push registers onto the new stack
		primaryCoreContext.AppendInstruction(ARM32.Mov, lr, sp);
		primaryCoreContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, Operand.Constant32_FFFF);
		primaryCoreContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, sp);

		// Call entry point
		primaryCoreContext.AppendInstruction(ARM32.Bl, null, entryPoint);
		primaryCoreContext.AppendInstruction(ARM32.Pop, null, Operand.Constant32_0);

		Compiler.CompileMethod(transform);
	}
}
