// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.RISCV64;
using Mosa.Utility.Configuration;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

if (args.Length != 1)
{
	Console.Error.WriteLine("Usage: RISCV64BootProbe <output-elf>");
	return 1;
}

var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
var settings = new MosaSettings();
settings.SetDefaultSettings();
settings.BaseAddress = 0x80200000;
settings.LinkerFormat = "elf64";
SetProperty(compiler, "MosaSettings", settings);
SetProperty(compiler, "Architecture", new Architecture());
SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
var linker = new MosaLinker(compiler);
var code = linker.DefineSymbol("_start", SectionKind.Text, 4, 0);
linker.SetFirst(code);
linker.EntryPoint = code;
var encoder = new OpcodeEncoder(32);
var emitter = new CodeEmitter("_start", linker, code.Stream, encoder);
var registers = new PhysicalRegisters(false);
var uart = registers.Allocate64(Register.T0);
var value = registers.Allocate64(Register.T1);
var status = registers.Allocate64(Register.T2);
var exitDevice = registers.Allocate64(Register.T3);
var exitValue = registers.Allocate64(Register.T4);
var result = registers.Allocate64(Register.A0);
var expected = registers.Allocate64(Register.A1);
var indirectTarget = registers.Allocate64(Register.A2);
var stackPointer = registers.Allocate64(Register.SP);
var framePointer = registers.Allocate64(Register.S0);
var linkRegister = registers.Allocate64(Register.RA);
var zero = registers.Allocate64(Register.Zero);

var architecture = new Architecture();
var initialization = new BasicBlocks().CreateBlock();
var initializationContext = new Context(initialization.AfterFirst);
architecture.InsertMoveInstruction(initializationContext, stackPointer, Operand.CreateConstant64(0x80800000));
for (var node = initialization.First.Next; !node.IsBlockEndInstruction; node = node.Next)
	if (!node.IsEmptyOrNop)
		node.Instruction.Emit(node, encoder);
Emit(RV.Lui, uart, Operand.CreateConstant64(0x10000), null);
Emit(RV.Lui, exitDevice, Operand.CreateConstant64(0x100), null);
var blocks = new BasicBlocks();
var failure = blocks.CreateBlock();
var finishBlock = blocks.CreateBlock();
var callTarget = Operand.CreateLabel("answer", false);
var call = new Node(RV.Call, 1, 0) { Operand1 = callTarget };
call.Instruction.Emit(call, encoder);
Emit(RV.Lui, uart, Operand.CreateConstant64(0x10000), null);
Emit(RV.Lui, exitDevice, Operand.CreateConstant64(0x100), null);
Emit(RV.Addi, expected, zero, Operand.CreateConstant64(42));
Emit(RV.Sub, status, result, expected);
var callCheck = new Node(RV.Bne, 3, 0) { Operand1 = status, Operand2 = zero };
callCheck.AddBranchTarget(failure);
callCheck.Instruction.Emit(callCheck, encoder);
var loadAddress = new Node(RV.LoadAddress, 1, 1) { Result = indirectTarget, Operand1 = Operand.CreateLabel("answer", false) };
loadAddress.Instruction.Emit(loadAddress, encoder);
var indirectCall = new Node(RV.CallRegister, 1, 0) { Operand1 = indirectTarget };
indirectCall.Instruction.Emit(indirectCall, encoder);
Emit(RV.Sub, status, result, expected);
var indirectCheck = new Node(RV.Bne, 3, 0) { Operand1 = status, Operand2 = zero };
indirectCheck.AddBranchTarget(failure);
indirectCheck.Instruction.Emit(indirectCheck, encoder);
var finishJump = new Node(RV.J, 1, 0) { Operand1 = Operand.CreateLabel("finish", false) };
finishJump.Instruction.Emit(finishJump, encoder);
emitter.Label(failure.Label);
Emit(RV.Addi, value, zero, Operand.CreateConstant64(1));
EmitStore(RV.Sw, exitDevice, 0, value);

// Emit the separately linked callee using the same P-16 frame convention.
var callee = linker.DefineSymbol("answer", SectionKind.Text, 4, 0);
var calleeEncoder = new OpcodeEncoder(32);
_ = new CodeEmitter("answer", linker, callee.Stream, calleeEncoder);
var calleeContext = new Context(new BasicBlocks().CreateBlock().AfterFirst);
calleeContext.AppendInstruction(RV.Addi, stackPointer, stackPointer, Operand.CreateConstant64(-16));
calleeContext.AppendInstruction(RV.Sd, null, stackPointer, Operand.CreateConstant64(8), linkRegister);
calleeContext.AppendInstruction(RV.Sd, null, stackPointer, Operand.Constant64_0, framePointer);
calleeContext.AppendInstruction(RV.Addi, framePointer, stackPointer, Operand.Constant64_0);
calleeContext.AppendInstruction(RV.Addi, result, zero, Operand.CreateConstant64(42));
calleeContext.AppendInstruction(RV.Addi, stackPointer, framePointer, Operand.Constant64_0);
calleeContext.AppendInstruction(RV.Ld, linkRegister, stackPointer, Operand.CreateConstant64(8));
calleeContext.AppendInstruction(RV.Ld, framePointer, stackPointer, Operand.Constant64_0);
calleeContext.AppendInstruction(RV.Addi, stackPointer, stackPointer, Operand.Constant64_16);
calleeContext.AppendInstruction(RV.Ret);
for (var node = calleeContext.Block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
	if (!node.IsEmptyOrNop)
		node.Instruction.Emit(node, calleeEncoder);

var finish = linker.DefineSymbol("finish", SectionKind.Text, 4, 0);
var finishEncoder = new OpcodeEncoder(32);
var finishEmitter = new CodeEmitter("finish", linker, finish.Stream, finishEncoder);
foreach (var character in "MOSA-RV64\n")
{
	EmitFinish(RV.Addi, value, zero, Operand.CreateConstant64(character));
	EmitFinishStore(RV.Sb, uart, 0, value);
}
var loop = blocks.CreateBlock();
finishEmitter.Label(loop.Label);
EmitFinish(RV.Addi, status, uart, Operand.CreateConstant64(5));
EmitFinish(RV.Lbu, status, status, Operand.Constant64_0);
EmitFinish(RV.Addi, value, zero, Operand.CreateConstant64(0x20));
var wait = new Node(RV.And, status, status, value);
wait.Instruction.Emit(wait, finishEncoder);
var branch = new Node(RV.Beq, 3, 0) { Operand1 = status, Operand2 = zero };
branch.AddBranchTarget(loop);
branch.Instruction.Emit(branch, finishEncoder);
EmitFinish(RV.Lui, exitValue, Operand.CreateConstant64(5), null);
EmitFinish(RV.Addi, exitValue, exitValue, Operand.CreateConstant64(0x555));
EmitFinishStore(RV.Sw, exitDevice, 0, exitValue);
var halt = blocks.CreateBlock();
finishEmitter.Label(halt.Label);
	var haltJump = new Node(RV.J, 1, 0);
haltJump.AddBranchTarget(halt);
haltJump.Instruction.Emit(haltJump, finishEncoder);
finishEmitter.ResolvePatches(null);

emitter.ResolvePatches(null);
linker.FinalizeLayout();
using (var output = File.Create(args[0]))
	linker.Emit(output);
Console.WriteLine($"Wrote {args[0]} ({new FileInfo(args[0]).Length} bytes), entry 0x{code.VirtualAddress:X}");
return 0;

static void SetProperty(object instance, string name, object value)
{
	instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
}

void Emit(BaseInstruction instruction, Operand result, Operand operand1, Operand operand2)
{
	var node = new Node(instruction, instruction.DefaultOperandCount, instruction.DefaultResultCount)
	{
		Result = result,
		Operand1 = operand1,
		Operand2 = operand2,
	};
	node.Instruction.Emit(node, encoder);
}

void EmitStore(BaseInstruction instruction, Operand baseRegister, int offset, Operand value)
{
	var node = new Node(instruction, 3, 0)
	{
		Operand1 = baseRegister,
		Operand2 = Operand.CreateConstant64(offset),
		Operand3 = value,
	};
	node.Instruction.Emit(node, encoder);
}

void EmitFinish(BaseInstruction instruction, Operand result, Operand operand1, Operand operand2)
{
	var node = new Node(instruction, instruction.DefaultOperandCount, instruction.DefaultResultCount)
	{
		Result = result,
		Operand1 = operand1,
		Operand2 = operand2,
	};
	node.Instruction.Emit(node, finishEncoder);
}

void EmitFinishStore(BaseInstruction instruction, Operand baseRegister, int offset, Operand value)
{
	var node = new Node(instruction, 3, 0)
	{
		Operand1 = baseRegister,
		Operand2 = Operand.CreateConstant64(offset),
		Operand3 = value,
	};
	node.Instruction.Emit(node, finishEncoder);
}
