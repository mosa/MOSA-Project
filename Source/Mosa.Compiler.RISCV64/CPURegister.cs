// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.RISCV64;

public static class CPURegister
{
	public static readonly PhysicalRegister Zero = new(-1, 0, "zero", false, false);
	public static readonly PhysicalRegister RA = new(0, 1, "ra", true, false);
	public static readonly PhysicalRegister SP = new(1, 2, "sp", true, false);
	public static readonly PhysicalRegister GP = new(-1, 3, "gp", false, false);
	public static readonly PhysicalRegister TP = new(-1, 4, "tp", false, false);
	public static readonly PhysicalRegister T0 = new(2, 5, "t0", true, false);
	public static readonly PhysicalRegister T1 = new(3, 6, "t1", true, false);
	public static readonly PhysicalRegister T2 = new(4, 7, "t2", true, false);
	public static readonly PhysicalRegister S0 = new(5, 8, "s0", true, false);
	public static readonly PhysicalRegister S1 = new(-1, 9, "s1", false, false);
	public static readonly PhysicalRegister A0 = new(6, 10, "a0", true, false);
	public static readonly PhysicalRegister A1 = new(7, 11, "a1", true, false);
	public static readonly PhysicalRegister A2 = new(8, 12, "a2", true, false);
	public static readonly PhysicalRegister A3 = new(9, 13, "a3", true, false);
	public static readonly PhysicalRegister A4 = new(10, 14, "a4", true, false);
	public static readonly PhysicalRegister A5 = new(11, 15, "a5", true, false);
	public static readonly PhysicalRegister A6 = new(12, 16, "a6", true, false);
	public static readonly PhysicalRegister A7 = new(13, 17, "a7", true, false);
	public static readonly PhysicalRegister S2 = new(-1, 18, "s2", false, false);
	public static readonly PhysicalRegister S3 = new(-1, 19, "s3", false, false);
	public static readonly PhysicalRegister S4 = new(-1, 20, "s4", false, false);
	public static readonly PhysicalRegister S5 = new(-1, 21, "s5", false, false);
	public static readonly PhysicalRegister S6 = new(-1, 22, "s6", false, false);
	public static readonly PhysicalRegister S7 = new(-1, 23, "s7", false, false);
	public static readonly PhysicalRegister S8 = new(-1, 24, "s8", false, false);
	public static readonly PhysicalRegister S9 = new(-1, 25, "s9", false, false);
	public static readonly PhysicalRegister S10 = new(-1, 26, "s10", false, false);
	public static readonly PhysicalRegister S11 = new(-1, 27, "s11", false, false);
	public static readonly PhysicalRegister T3 = new(14, 28, "t3", true, false);
	public static readonly PhysicalRegister T4 = new(15, 29, "t4", true, false);
	public static readonly PhysicalRegister T5 = new(16, 30, "t5", true, false);
	public static readonly PhysicalRegister T6 = new(17, 31, "t6", true, false);

	public static readonly PhysicalRegister F0 = new(18, 0, "f0", false, true);
	public static readonly PhysicalRegister F1 = new(19, 1, "f1", false, true);
	public static readonly PhysicalRegister F2 = new(20, 2, "f2", false, true);
	public static readonly PhysicalRegister F3 = new(21, 3, "f3", false, true);
	public static readonly PhysicalRegister F4 = new(22, 4, "f4", false, true);
	public static readonly PhysicalRegister F5 = new(23, 5, "f5", false, true);
	public static readonly PhysicalRegister F6 = new(24, 6, "f6", false, true);
	public static readonly PhysicalRegister F7 = new(25, 7, "f7", false, true);
	public static readonly PhysicalRegister F8 = new(-1, 8, "f8", false, false);
	public static readonly PhysicalRegister F9 = new(-1, 9, "f9", false, false);
	public static readonly PhysicalRegister F10 = new(26, 10, "f10", false, true);
	public static readonly PhysicalRegister F11 = new(27, 11, "f11", false, true);
	public static readonly PhysicalRegister F12 = new(28, 12, "f12", false, true);
	public static readonly PhysicalRegister F13 = new(29, 13, "f13", false, true);
	public static readonly PhysicalRegister F14 = new(30, 14, "f14", false, true);
	public static readonly PhysicalRegister F15 = new(31, 15, "f15", false, true);
	public static readonly PhysicalRegister F16 = new(32, 16, "f16", false, true);
	public static readonly PhysicalRegister F17 = new(33, 17, "f17", false, true);
	public static readonly PhysicalRegister F18 = new(-1, 18, "fs2", false, false);
	public static readonly PhysicalRegister F19 = new(-1, 19, "fs3", false, false);
	public static readonly PhysicalRegister F20 = new(-1, 20, "fs4", false, false);
	public static readonly PhysicalRegister F21 = new(-1, 21, "fs5", false, false);
	public static readonly PhysicalRegister F22 = new(-1, 22, "fs6", false, false);
	public static readonly PhysicalRegister F23 = new(-1, 23, "fs7", false, false);
	public static readonly PhysicalRegister F24 = new(-1, 24, "fs8", false, false);
	public static readonly PhysicalRegister F25 = new(-1, 25, "fs9", false, false);
	public static readonly PhysicalRegister F26 = new(-1, 26, "fs10", false, false);
	public static readonly PhysicalRegister F27 = new(-1, 27, "fs11", false, false);
	public static readonly PhysicalRegister F28 = new(34, 28, "ft8", false, true);
	public static readonly PhysicalRegister F29 = new(35, 29, "ft9", false, true);
	public static readonly PhysicalRegister F30 = new(36, 30, "ft10", false, true);
	public static readonly PhysicalRegister F31 = new(37, 31, "ft11", false, true);

	public static PhysicalRegister FT0 => F0;

	public static PhysicalRegister FT1 => F1;

	public static PhysicalRegister FT2 => F2;

	public static PhysicalRegister FT3 => F3;

	public static PhysicalRegister FT4 => F4;

	public static PhysicalRegister FT5 => F5;

	public static PhysicalRegister FT6 => F6;

	public static PhysicalRegister FT7 => F7;

	public static PhysicalRegister FS0 => F8;

	public static PhysicalRegister FS1 => F9;

	public static PhysicalRegister FA0 => F10;

	public static PhysicalRegister FA1 => F11;

	public static PhysicalRegister FA2 => F12;

	public static PhysicalRegister FA3 => F13;

	public static PhysicalRegister FA4 => F14;

	public static PhysicalRegister FA5 => F15;

	public static PhysicalRegister FA6 => F16;

	public static PhysicalRegister FA7 => F17;

	public static PhysicalRegister FS2 => F18;

	public static PhysicalRegister FS3 => F19;

	public static PhysicalRegister FS4 => F20;

	public static PhysicalRegister FS5 => F21;

	public static PhysicalRegister FS6 => F22;

	public static PhysicalRegister FS7 => F23;

	public static PhysicalRegister FS8 => F24;

	public static PhysicalRegister FS9 => F25;

	public static PhysicalRegister FS10 => F26;

	public static PhysicalRegister FS11 => F27;

	public static PhysicalRegister FT8 => F28;

	public static PhysicalRegister FT9 => F29;

	public static PhysicalRegister FT10 => F30;

	public static PhysicalRegister FT11 => F31;
}
