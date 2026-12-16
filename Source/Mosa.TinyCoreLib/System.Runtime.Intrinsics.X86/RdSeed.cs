namespace System.Runtime.Intrinsics.X86;

[CLSCompliant(false)]
public abstract class RdSeed : X86Base
{
	public new abstract class X64 : X86Base.X64
	{
		public new static bool IsSupported => throw new NotImplementedException();

		internal X64()
		{
		}

		public static bool GenerateSeed(out ulong value)
		{
			throw new NotImplementedException();
		}
	}

	public new static bool IsSupported => throw new NotImplementedException();

	internal RdSeed()
	{
	}

	public static bool GenerateSeed(out uint value)
	{
		throw new NotImplementedException();
	}
}
