// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

public static partial class IDT
{
	private static void SetExceptionHandlers()
	{
		Set(0, GetAddress(new Action(IRQ0)));
		Set(1, GetAddress(new Action(IRQ1)));
		Set(2, GetAddress(new Action(IRQ2)));
		Set(3, GetAddress(new Action(IRQ3)));
		Set(4, GetAddress(new Action(IRQ4)));
		Set(5, GetAddress(new Action(IRQ5)));
		Set(6, GetAddress(new Action(IRQ6)));
		Set(7, GetAddress(new Action(IRQ7)));
		Set(8, GetAddress(new Action(IRQ8)));
		Set(9, GetAddress(new Action(IRQ9)));
		Set(10, GetAddress(new Action(IRQ10)));
		Set(11, GetAddress(new Action(IRQ11)));
		Set(12, GetAddress(new Action(IRQ12)));
		Set(13, GetAddress(new Action(IRQ13)));
		Set(14, GetAddress(new Action(IRQ14)));
		Set(15, GetAddress(new Action(IRQ15)));
		Set(16, GetAddress(new Action(IRQ16)));
		Set(17, GetAddress(new Action(IRQ17)));
		Set(18, GetAddress(new Action(IRQ18)));
		Set(19, GetAddress(new Action(IRQ19)));
		Set(20, GetAddress(new Action(IRQ20)));
		Set(21, GetAddress(new Action(IRQ21)));
		Set(22, GetAddress(new Action(IRQ22)));
		Set(23, GetAddress(new Action(IRQ23)));
		Set(24, GetAddress(new Action(IRQ24)));
		Set(25, GetAddress(new Action(IRQ25)));
		Set(26, GetAddress(new Action(IRQ26)));
		Set(27, GetAddress(new Action(IRQ27)));
		Set(28, GetAddress(new Action(IRQ28)));
		Set(29, GetAddress(new Action(IRQ29)));
		Set(30, GetAddress(new Action(IRQ30)));
		Set(31, GetAddress(new Action(IRQ31)));
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ0()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ0(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ1()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ1(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ2()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ2(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ3()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ3(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ4()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ4(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ5()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ5(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ6()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ6(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ7()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ7(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ8()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ8(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ9()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ9(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ10()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ10(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ11()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ11(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ12()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ12(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ13()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ13(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ14()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ14(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ15()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ15(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ16()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ16(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ17()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ17(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ18()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ18(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ19()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ19(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ20()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ20(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ21()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ21(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ22()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ22(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ23()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ23(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ24()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ24(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ25()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ25(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ26()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ26(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ27()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ27(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ28()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ28(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ29()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ29(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ30()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ30(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ31()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ31(); }

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ48()
	{ Intrinsic.SuppressStackFrame(); Native.IRQ48(); }
}
