###############
Compiler design
###############

The MOSA Compiler framework is designed around two pipelines, each with multiple stages, and a type system.

Type System
-----------

MOSA uses a very similar type system to the one found in .NET, except it's specific to the MOSA compiler. All types,
methods, etc.. get translated from their type system to MOSA's. This is the very first step before the compiler actually
runs.

Compiler Pipeline
-----------------

It's the primary pipeline that executes the steps necessary to compile an application. It:
- Creates the type system
- Compiles each method
- Links the executable
- Emits the final object file

One stage executes the **Method Compiler Pipeline** for each method in the application.

Method Compiler Pipeline
------------------------

It's used to compile a single method by progressively lowering the high level instruction representation to the final
opcode instructions of the target platform. This pipeline is executed at least once for all methods in the application.

All the stages can be grouped into one or more of these categories:

Decoding Stage
	Creates an instruction stream for a method from the source representation, such as a method from a .NET application.

Transformation Stages
	Transforms the instruction stream between various representations, usually from a higher level to a lower level
	representation.

Optimization Stages
	Transforms instructions with the intention to make the code execute faster.

Move coalescing may propagate a virtual-register copy only when both source and destination have a
single definition. Otherwise a later source assignment can change the saved value, for example in
post-increment array indexing when SSA is disabled.

Register Allocation Stage
	Allocates the virtual registers in the instruction stream to platform-specific physical registers.

Platform-Specific Transformation Stages
	Transforms the instructions in the stream into specific platform opcodes.

x64 instruction encodings are generated from ``Data/X64-Instructions.json``. For instructions with an
opcode extension in ModR/M.reg (such as immediate arithmetic, TEST and BT), REX.R must be zero and REX.B
extends the ModR/M.r/m operand to select R8-R15. For SHRD/SHLD, ModR/M.reg contains the source register,
so REX.R extends that register while REX.B extends the destination. Change the encoding data rather than
the generated instruction files, then run the source generator with ``--architecture x64`` from ``Source``.

Compiler-generated native entry stubs, such as Multiboot and Limine startup, set ``HasPlatformInstructions`` on their
method compiler. They use the normal method pipeline, but stages that require IR or would alter preallocated startup
code skip those methods. Code generation and metadata layout still run, and pipeline extensions must respect the flag
when they cannot process allocated platform instructions. The compiler validates these stubs before running the pipeline;
stub authors must provide complete control flow and preserve the intended block order.

The normal x86 and x64 Multiboot and ARM32 startup paths initialize the runtime and invoke the managed
assembly entry point through ``Mosa.Runtime.StartUp.StartApplication``. This selection uses assembly
metadata rather than the input filename; these paths do not call ``LimineInitialize``.

For x64 UEFI, the type containing the managed assembly entry point can declare a single non-generic
``static void LimineInitialize(ulong request)`` method. The Limine stub passes it the address of the
request block. The method is responsible for initializing the runtime and starting the application;
it is not called by ordinary managed startup. If the entry-point type has no such method, the compiler
uses ``Mosa.Kernel.BareMetal.x64.LimineBoot.Initialize``, which initializes Limine memory state and
enters ``Mosa.Runtime.StartUp.Initialize`` to run normal kernel startup and the application entry point.
An invalid or overloaded ``LimineInitialize`` is a compilation error.
This selection does not depend on the input assembly filename.

ARM64 UEFI uses the same Limine framebuffer request and response layout as x64, so GOP-backed
framebuffers are exposed through ``Platform.GetBootFramebufferResponse``. The ARM64 Limine entry
passes the request block to the application's ``static void LimineInitialize(ulong request)``
method and initializes the framebuffer response first. ARM64 UEFI images currently require this
custom entry because the standard ARM64 kernel memory-map and boot initialization path is not yet
implemented.

Intermediate Representations
----------------------------

The compiler framework uses a linear intermediate representation (v.s. an expression tree) to transform the source
application into binary machine code. There are several levels of intermediate representations before code generation.
These are:

- Common Intermediate Language (CIL)
- High-Level Intermediate Representation (IR)
- Machine specific Intermediate Representation (MIR)

During compilation of a CIL method, the instructions are represented by CIL instruction classes, and moving forward, the
linear instruction stream is modified to use instructions from the intermediate representation. In some cases an
instruction from the intermediate representation can not be emitted directly to machine code and it is replaced by a
sequence of machine specific instructions. The machine specific instruction classes are provided by the appropriate
platform.
