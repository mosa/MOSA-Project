// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

namespace Mosa.Kernel.BareMetal.Benchmark;

public sealed class BenchmarkWorkloads
{
	public const int Count = 5;

	private readonly bool[] composite = new bool[500001];
	private readonly int[] matrixA = new int[64 * 64];
	private readonly int[] matrixB = new int[64 * 64];
	private readonly int[] matrixC = new int[64 * 64];
	private readonly byte[] crcBuffer = new byte[65536];
	private readonly uint[] crcTable = new uint[256];

	public BenchmarkWorkloads()
	{
		for (var i = 0; i < crcBuffer.Length; i++)
			crcBuffer[i] = (byte)i;

		for (var i = 0; i < crcTable.Length; i++)
		{
			var value = (uint)i;
			for (var bit = 0; bit < 8; bit++)
				value = (value >> 1) ^ ((value & 1) != 0 ? 0xEDB88320u : 0u);
			crcTable[i] = value;
		}
	}

	public static string GetName(int benchmark)
	{
		return benchmark switch
		{
			0 => "fib(27)",
			1 => "sieve(500000)",
			2 => "matmul(64)",
			3 => "mandel(128,96,64)",
			4 => "crc32(65536,4)",
			_ => throw new ArgumentOutOfRangeException(nameof(benchmark))
		};
	}

	public static uint GetExpectedChecksum(int benchmark)
	{
		return benchmark switch
		{
			0 => 196418u,
			1 => 41538u,
			2 => 520224768u,
			3 => 424823747u,
			4 => 3348152310u,
			_ => throw new ArgumentOutOfRangeException(nameof(benchmark))
		};
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public uint Execute(int benchmark)
	{
		return benchmark switch
		{
			0 => (uint)Fib(27),
			1 => Sieve(500000),
			2 => MatMul(64),
			3 => Mandel(128, 96, 64),
			4 => Crc32(65536, 4),
			_ => throw new ArgumentOutOfRangeException(nameof(benchmark))
		};
	}

	public static int Fib(int number)
	{
		if (number < 0 || number > 46)
			throw new ArgumentOutOfRangeException(nameof(number));
		return Fibonacci(number);
	}

	private static int Fibonacci(int number)
	{
		return number < 2 ? number : Fibonacci(number - 1) + Fibonacci(number - 2);
	}

	public uint Sieve(int limit)
	{
		if (limit < 0 || limit >= composite.Length)
			throw new ArgumentOutOfRangeException(nameof(limit));

		for (var i = 0; i <= limit; i++)
			composite[i] = false;

		for (var prime = 2; prime * prime <= limit; prime++)
		{
			if (!composite[prime])
			{
				for (var multiple = prime * prime; multiple <= limit; multiple += prime)
					composite[multiple] = true;
			}
		}

		var count = 0u;
		for (var i = 2; i <= limit; i++)
		{
			if (!composite[i])
				count++;
		}
		return count;
	}

	public uint MatMul(int size)
	{
		if (size < 1 || size > 64)
			throw new ArgumentOutOfRangeException(nameof(size));

		for (var row = 0; row < size; row++)
		{
			for (var column = 0; column < size; column++)
			{
				matrixA[row * size + column] = row;
				matrixB[row * size + column] = 2 * column;
				matrixC[row * size + column] = 0;
			}
		}

		for (var row = 0; row < size; row++)
		{
			for (var column = 0; column < size; column++)
			{
				var sum = 0;
				for (var k = 0; k < size; k++)
					sum += matrixA[row * size + k] * matrixB[k * size + column];
				matrixC[row * size + column] = sum;
			}
		}

		var checksum = 0u;
		for (var i = 0; i < size * size; i++)
			checksum += (uint)matrixC[i];
		return checksum;
	}

	public static uint Mandel(int width, int height, int iterations)
	{
		if (width < 8 || width > 128 || width % 8 != 0)
			throw new ArgumentOutOfRangeException(nameof(width));
		if (height < 1 || height > 96)
			throw new ArgumentOutOfRangeException(nameof(height));
		if (iterations < 1 || iterations > 64)
			throw new ArgumentOutOfRangeException(nameof(iterations));

		var checksum = 2166136261u;
		for (var y = 0; y < height; y++)
		{
			var imaginary = 2.0 * y / height - 1.0;
			for (var x = 0; x < width; x += 8)
			{
				var packed = 0u;
				for (var bit = 0; bit < 8; bit++)
				{
					var real = 2.0 * (x + bit) / width - 1.5;
					var zr = 0.0;
					var zi = 0.0;
					var inside = true;
					for (var iteration = 0; iteration < iterations; iteration++)
					{
						var nextReal = zr * zr - zi * zi + real;
						zi = 2.0 * zr * zi + imaginary;
						zr = nextReal;
						if (zr * zr + zi * zi > 4.0)
						{
							inside = false;
							break;
						}
					}
					packed = (packed << 1) | (inside ? 1u : 0u);
				}
				checksum = unchecked((checksum ^ packed) * 16777619u);
			}
		}
		return checksum;
	}

	public uint Crc32(int length, int appends)
	{
		if (length < 0 || length > crcBuffer.Length)
			throw new ArgumentOutOfRangeException(nameof(length));
		if (appends < 1 || appends > 4)
			throw new ArgumentOutOfRangeException(nameof(appends));

		var crc = uint.MaxValue;
		for (var append = 0; append < appends; append++)
		{
			for (var i = 0; i < length; i++)
				crc = (crc >> 8) ^ crcTable[(crc ^ crcBuffer[i]) & 255];
		}
		return ~crc;
	}
}
