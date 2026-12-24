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
		var secondaryMailboxWaitBlock = basicBlocks.CreateBlock();
		var primaryCoreBlock = basicBlocks.CreateBlock();
		var modeReadyBlock = basicBlocks.CreateBlock();

		var context = new Context(prologueBlock);
		var coreId = transform.PhysicalRegisters.Allocate32(CPURegister.R0);

		// Only the primary core may use the shared startup stack.
		context.AppendInstruction(ARM32.Mrc, coreId, Operand.CreateConstant32(15), Operand.CreateConstant32(0), new List<Operand> { Operand.CreateConstant32(0), Operand.CreateConstant32(0), Operand.CreateConstant32(5) });
		context.AppendInstruction(ARM32.Tst, null, coreId, Operand.CreateConstant32(3));
		context.AppendInstruction(ARM32.B, ConditionCode.NotEqual, secondaryCoreBlock);
		context.AppendInstruction(ARM32.B, ConditionCode.Always, primaryCoreBlock);

		var secondaryCoreContext = new Context(secondaryCoreBlock);
		var mailboxAddress = transform.PhysicalRegisters.Allocate32(CPURegister.R1);
		var mailboxValue = transform.PhysicalRegisters.Allocate32(CPURegister.R2);
		secondaryCoreContext.AppendInstruction(ARM32.And, coreId, coreId, Operand.CreateConstant32(3));
		secondaryCoreContext.AppendInstruction(ARM32.Movw, mailboxAddress, Operand.CreateConstant32(0x00CC));
		secondaryCoreContext.AppendInstruction(ARM32.Movt, mailboxAddress, mailboxAddress, Operand.CreateConstant32(0x4000));
		secondaryCoreContext.AppendInstruction(ARM32.Lsl, coreId, coreId, Operand.CreateConstant32(4));
		secondaryCoreContext.AppendInstruction(ARM32.Add, mailboxAddress, mailboxAddress, coreId);
		secondaryCoreContext.AppendInstruction(ARM32.B, ConditionCode.Always, secondaryMailboxWaitBlock);

		var secondaryMailboxWaitContext = new Context(secondaryMailboxWaitBlock);
		secondaryMailboxWaitContext.AppendInstruction(ARM32.Ldr32, mailboxValue, mailboxAddress, Operand.Constant32_0);
		secondaryMailboxWaitContext.AppendInstruction(ARM32.Cmp, null, mailboxValue, Operand.Constant32_0);
		secondaryMailboxWaitContext.AppendInstruction(ARM32.B, ConditionCode.Equal, secondaryMailboxWaitBlock);
		secondaryMailboxWaitContext.AppendInstruction(ARM32.Str32, null, mailboxAddress, Operand.Constant32_0, mailboxValue);
		secondaryMailboxWaitContext.AppendInstruction(ARM32.Bx, null, mailboxValue);

		var primaryCoreContext = new Context(primaryCoreBlock);
		var status = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var spsr = transform.PhysicalRegisters.Allocate32(CPURegister.R1);
		var returnAddress = transform.PhysicalRegisters.Allocate32(CPURegister.R2);

		// Raspberry Pi firmware can enter the kernel in Hyp mode, which cannot switch modes through CPSR.
		primaryCoreContext.AppendInstruction(ARM32.Mrs, status, Operand.Constant32_0);
		primaryCoreContext.AppendInstruction(ARM32.And, status, status, Operand.CreateConstant32(0x1F));
		primaryCoreContext.AppendInstruction(ARM32.Cmp, null, status, Operand.CreateConstant32(0x1A));
		primaryCoreContext.AppendInstruction(ARM32.B, ConditionCode.NotEqual, modeReadyBlock);
		primaryCoreContext.AppendInstruction(ARM32.Movw, spsr, Operand.CreateConstant32(0xD3));
		primaryCoreContext.AppendInstruction(ARM32.Msr, null, Operand.Constant32_1, Operand.Constant32_1, spsr);
		primaryCoreContext.AppendInstruction(ARM32.Add, returnAddress, transform.PhysicalRegisters.Allocate32(CPURegister.PC), Operand.CreateConstant32(4));
		primaryCoreContext.AppendInstruction(ARM32.Mcr, returnAddress, Operand.CreateConstant32(15), Operand.CreateConstant32(4),
			new List<Operand> { Operand.CreateConstant32(14), Operand.Constant32_0, Operand.CreateConstant32(2) });
		primaryCoreContext.AppendInstruction(ARM32.Eret);
		primaryCoreContext.AppendInstruction(ARM32.B, ConditionCode.Always, modeReadyBlock);

		var modeReadyContext = new Context(modeReadyBlock);
		var fpuMask = transform.PhysicalRegisters.Allocate32(CPURegister.R1);

		// Enable CP10/CP11 and the VFP unit before executing floating-point instructions.
		modeReadyContext.AppendInstruction(ARM32.Mrc, coreId, Operand.CreateConstant32(15), Operand.Constant32_0, new List<Operand> { Operand.CreateConstant32(1), Operand.Constant32_0, Operand.CreateConstant32(2) });
		modeReadyContext.AppendInstruction(ARM32.Movw, fpuMask, Operand.Constant32_0);
		modeReadyContext.AppendInstruction(ARM32.Movt, fpuMask, fpuMask, Operand.CreateConstant32(0x00F0));
		modeReadyContext.AppendInstruction(ARM32.Orr, coreId, coreId, fpuMask);
		modeReadyContext.AppendInstruction(ARM32.Mcr, coreId, Operand.CreateConstant32(15), Operand.Constant32_0, new List<Operand> { Operand.CreateConstant32(1), Operand.Constant32_0, Operand.CreateConstant32(2) });
		modeReadyContext.AppendInstruction(ARM32.Isb);
		modeReadyContext.AppendInstruction(ARM32.Movw, coreId, Operand.Constant32_0);
		modeReadyContext.AppendInstruction(ARM32.Movt, coreId, coreId, Operand.CreateConstant32(0x4000));
		modeReadyContext.AppendInstruction(ARM32.Mcr, coreId, Operand.CreateConstant32(10), Operand.CreateConstant32(7), new List<Operand> { Operand.CreateConstant32(8), Operand.Constant32_0, Operand.Constant32_0 });

		// Set stack location
		modeReadyContext.AppendInstruction(ARM32.Movw, sp, Operand.CreateConstant32(stackLocation & 0xFFFF));
		modeReadyContext.AppendInstruction(ARM32.Movt, sp, sp, Operand.CreateConstant32(stackLocation >> 16));

		// Create stack sentinel
		modeReadyContext.AppendInstruction(ARM32.Movw, lr, Operand.Constant32_0);
		modeReadyContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, lr);
		modeReadyContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, lr);

		//// Push registers onto the new stack
		modeReadyContext.AppendInstruction(ARM32.Mov, lr, sp);
		modeReadyContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, Operand.Constant32_FFFF);
		modeReadyContext.AppendInstruction(ARM32.Stm, null, sp, Operand.Constant32_0, sp);

		// Call entry point
		modeReadyContext.AppendInstruction(ARM32.Bl, null, entryPoint);
		modeReadyContext.AppendInstruction(ARM32.Pop, null, Operand.Constant32_0);

		Compiler.CompileMethod(transform);
	}
}
