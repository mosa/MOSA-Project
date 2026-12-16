// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace System.Runtime.Intrinsics.X86;

/// <summary>
/// Provides access to the RDSEED hardware instruction.
/// </summary>
[Intrinsic]
[CLSCompliant(false)]
public abstract class RdSeed : X86Base
{
	internal RdSeed() { }

	public static new bool IsSupported { get => IsSupported; }

	[Intrinsic]
	public new abstract class X64 : X86Base.X64
	{
		internal X64() { }

		public static new bool IsSupported { get => IsSupported; }

		/// <summary>
		/// Generates a 64-bit hardware seed when one is available.
		/// </summary>
		public static bool GenerateSeed(out ulong value) => GenerateSeed(out value);
	}

	/// <summary>
	/// Generates a 32-bit hardware seed when one is available.
	/// </summary>
	public static bool GenerateSeed(out uint value) => GenerateSeed(out value);
}
