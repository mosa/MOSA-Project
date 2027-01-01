// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Linker;

/// <summary>
/// Specifies the type of link to perform by the linker.
/// </summary>
[Flags]
public enum LinkType
{
	/// <summary>
	/// The link destination receives a relative address.
	/// </summary>
	RelativeOffset,

	/// <summary>
	/// The link destination receives the absolute address.
	/// </summary>
	AbsoluteAddress,

	/// <summary>
	/// The size of the object
	/// </summary>
	Size,

	/// <summary>
	/// An ARM32 PC-relative branch displacement, in bytes.
	/// </summary>
	RelativeOffset24x4,

	/// <summary>
	/// An ARM64 PC-relative branch displacement, in bytes.
	/// </summary>
	RelativeOffset26x4,

	/// <summary>A RISC-V B-type PC-relative displacement.</summary>
	RISCV64Branch,

	/// <summary>A RISC-V J-type PC-relative displacement.</summary>
	RISCV64Jump,

	/// <summary>A RISC-V U-type PC-relative upper immediate.</summary>
	RISCV64PCRelHi20,

	/// <summary>A RISC-V I-type low immediate linked to a PC-relative HI20 site.</summary>
	RISCV64PCRelLo12I,

	/// <summary>A RISC-V S-type low immediate linked to a PC-relative HI20 site.</summary>
	RISCV64PCRelLo12S,

	/// <summary>A fixed RISC-V AUIPC/JALR call pair.</summary>
	RISCV64Call,
}
