// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Debug
/// </summary>
public static class Debug
{
	private const byte NewLine = (byte)'\n';

	public static bool IsEnabled { get; set; }

	#region Public API

	public static void Setup()
	{
		IsEnabled = BootOptions.Contains("serialdebug");

		WriteLineM1("I", "serial", "debug.enabled", "component", "kernel");
	}

	public static void Initialize()
	{
	}

	public static void Enable() => IsEnabled = true;

	public static void Disable() => IsEnabled = false;

	public static void Kill()
	{
		WriteLine("##KILL##");
	}

	public static void WriteFailureContext(string message)
	{
		Enable();
		WriteLineM1("E", "kernel", "environment.failfast", "message", message);
		WriteLine("*** FailFast ***");
		WriteLine(message);
		var processor = Platform.Scheduler.GetProcessorIndex();
		if (processor >= 0)
			WriteLineM1("E", "kernel", "failure.cpu", "slot", (ulong)processor);
		WriteLineM1("E", "kernel", "failure.memory", "used_pages", PageFrameAllocator.UsedPages, "total_pages", PageFrameAllocator.TotalPages);
		var thread = Scheduler.GetFailureThread();
		if (thread != null)
		{
			WriteLineM1("E", "kernel", "failure.thread", "name", thread.Name, "id", thread.ID);
			WriteLineM1("E", "kernel", "failure.thread_state", "status", (ulong)thread.Status, "priority", (ulong)thread.Priority);
			WriteLineM1("E", "kernel", "failure.thread_ticks", "running", thread.RunTicks, "total", thread.Ticks);
			WriteLineM1HexPair("E", "kernel", "failure.thread_stack", "bottom", thread.StackBottom.ToUInt64(), "top", thread.StackTop.ToUInt64());
			WriteLineM1("E", "kernel", "failure.thread_frame", "address", thread.StackStatePointer);
		}
	}

	public static void Fatal()
	{
		WriteLineM1("E", "kernel", "fatal");
		WriteLine("***Fatal***");
		Kill();

		while (true)
		{
		}
	}

	public static void Assert(bool condition, string message = null)
	{
		if (condition)
			return;

		Write(message);
		WriteLine();
		Kill();
	}

	public static void Assert(bool condition, string message, ulong value)
	{
		if (condition)
			return;

		Write("Assert failed: ");
		Write(message);
		Write(value);
		WriteLine();
		Kill();
	}

	public static void WriteLine()
	{
		if (!IsEnabled)
			return;

		Write(NewLine);
	}

	public static void WriteLine(string message)
	{
		if (!IsEnabled)
			return;

		if (message == null)
		{
			WriteLine();
			return;
		}

		Write(message);
		Write(NewLine);
	}

	public static void Write(string message)
	{
		if (!IsEnabled)
			return;

		if (message == null)
			return;

		foreach (var c in message)
		{
			Write(c);
		}
	}

	public static void Write(char c)
	{
		Write((byte)c);
	}

	public static void Write(byte b)
	{
		if (!IsEnabled)
			return;

		Platform.DebugWrite(b);
	}

	// Helpers

	public static void WriteLine(string message, string value)
	{
		if (!IsEnabled)
			return;

		Write(message);
		Write(value);
		Write(NewLine);
	}

	public static void WriteLine(string message, ulong value)
	{
		if (!IsEnabled)
			return;

		Write(message);
		Write(value);
		Write(NewLine);
	}

	public static void WriteLine(string message, long value)
	{
		if (!IsEnabled)
			return;

		WriteLine(message, (ulong)value);
	}

	public static void WriteLine(string message1, ulong value1, string message2, ulong value2)
	{
		if (!IsEnabled)
			return;

		Write(message1);
		Write(value1);
		Write(message2);
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLine(string message1, ulong value1, string message2, Hex8 value2)
	{
		if (!IsEnabled)
			return;

		Write(message1);
		Write(value1);
		Write(message2);
		Write(value2);
		Write(NewLine);
	}

	public static void WriteHex(ulong value)
	{
		if (!IsEnabled)
			return;

		WriteValue(value, 16, -1);
	}

	public static void Write(Pointer value)
	{
		if (!IsEnabled)
			return;

		var address = value.ToUInt64();

		Write("0x");
		WriteValue(address, 16, (address >> 32) == 0 ? 8 : 16);
	}

	public static void WriteLine(Pointer value)
	{
		if (!IsEnabled)
			return;

		Write(value);
		Write(NewLine);
	}

	public static void WriteLine(string message, Pointer value)
	{
		if (!IsEnabled)
			return;

		Write(message);
		Write(value);
		Write(NewLine);
	}

	public static void WriteLineHex(string message, ulong value)
	{
		if (!IsEnabled)
			return;

		Write(message);
		WriteHex(value);
		Write(NewLine);
	}

	public static void WriteLineHex(string message1, ulong value1, string message2, ulong value2)
	{
		if (!IsEnabled)
			return;

		Write(message1);
		WriteHex(value1);
		Write(message2);
		WriteHex(value2);
		Write(NewLine);
	}

	public static void Write(Hex value) => WriteHex(value.Value);

	public static void Write(Hex8 value)
	{
		if (!IsEnabled)
			return;

		WriteValue(value.Value, 16, 8);
	}

	public static void WriteLine(Hex value)
	{
		if (!IsEnabled)
			return;

		WriteValue(value.Value, 16, -1);
		WriteLine();
	}

	public static void WriteLine(Hex8 value)
	{
		if (!IsEnabled)
			return;

		WriteValue(value.Value, 16, 8);
		WriteLine();
	}

	public static void WriteLine(string message, Hex value)
	{
		if (!IsEnabled)
			return;

		Write(message);
		Write(value);
		Write(NewLine);
	}

	public static void WriteLine(string message, Hex8 value)
	{
		if (!IsEnabled)
			return;

		Write(message);
		Write(value);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key, ulong value)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key);
		Write('=');
		Write(value);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key1, ulong value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key1);
		Write('=');
		Write(value1);
		Write(' ');
		Write(key2);
		Write('=');
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key1, Pointer value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key1);
		Write('=');
		Write(value1);
		Write(' ');
		Write(key2);
		Write('=');
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		if (value1 != null)
		{
			Write(' ');
			Write(key1);
			Write('=');
			WriteQuoted(value1);
		}
		Write(' ');
		Write(key2);
		Write('=');
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key, string value)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		if (value != null)
		{
			Write(' ');
			Write(key);
			Write('=');
			WriteQuoted(value);
		}
		Write(NewLine);
	}

	public static void WriteLineM1Hex(string severity, string component, string eventName, string key, ulong value)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key);
		Write("=0x");
		WriteHex(value);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key, Pointer value)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key);
		Write('=');
		Write(value);
		Write(NewLine);
	}

	public static void WriteLineM1(string severity, string component, string eventName, string key1, ulong value1, string key2, Pointer value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key1);
		Write('=');
		Write(value1);
		Write(' ');
		Write(key2);
		Write('=');
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLineM1Hex(string severity, string component, string eventName, string key1, ulong value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key1);
		Write('=');
		Write(value1);
		Write(' ');
		Write(key2);
		Write("=0x");
		WriteHex(value2);
		Write(NewLine);
	}

	public static void WriteLineM1HexPair(string severity, string component, string eventName, string key1, ulong value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key1);
		Write("=0x");
		WriteHex(value1);
		Write(' ');
		Write(key2);
		Write("=0x");
		WriteHex(value2);
		Write(NewLine);
	}

	public static void WriteLineM1Address(string severity, string component, string eventName, string key1, ulong value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key1);
		Write("=0x");
		WriteHex(value1);
		Write(' ');
		Write(key2);
		Write('=');
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLineM1Hex(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		if (value1 != null)
		{
			Write(' ');
			Write(key1);
			Write('=');
			WriteQuoted(value1);
		}

		Write(' ');
		Write(key2);
		Write("=0x");
		WriteHex(value2);
		Write(NewLine);
	}

	public static void WriteLineM1Date(string severity, string component, string eventName, string key, ulong year, ulong month, ulong day)
		=> WriteLineM1Triple(severity, component, eventName, key, year, '-', month, day);

	public static void WriteLineM1Time(string severity, string component, string eventName, string key, ulong hour, ulong minute, ulong second)
		=> WriteLineM1Triple(severity, component, eventName, key, hour, ':', minute, second);

	private static void WriteLineM1Triple(string severity, string component, string eventName, string key, ulong first, char separator, ulong second, ulong third)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key);
		Write('=');
		Write('"');
		Write(first);
		Write(separator);
		Write(second);
		Write(separator);
		Write(third);
		Write('"');
		Write(NewLine);
	}

	public static void WriteLineM1IPv4(string severity, string component, string eventName, string key, uint address)
	{
		if (!IsEnabled)
			return;

		WriteM1Header(severity, component, eventName);
		Write(' ');
		Write(key);
		Write('=');
		Write((ulong)((address >> 24) & 0xFF));
		Write('.');
		Write((ulong)((address >> 16) & 0xFF));
		Write('.');
		Write((ulong)((address >> 8) & 0xFF));
		Write('.');
		Write((ulong)(address & 0xFF));
		Write(NewLine);
	}

	public static void WriteLine(string message1, Hex value1, string message2, Hex value2)
	{
		if (!IsEnabled)
			return;

		Write(message1);
		Write(value1);
		Write(message2);
		Write(value2);
		Write(NewLine);
	}

	public static void WriteLine(string message1, ulong value1, string message2, Hex value2)
	{
		if (!IsEnabled)
			return;

		Write(message1);
		Write(value1);
		Write(message2);
		Write(value2);
		Write(NewLine);
	}

	// Following 4 methods copied from Console.cs

	public static void Write(ulong value)
	{
		WriteValue(value, 10, -1);
	}

	public static void Write(ulong value, int length)
	{
		WriteValue(value, 10, length);
	}

	#endregion Public API

	#region Private API

	private static void WriteM1Header(string severity, string component, string eventName)
	{
		Write("M1 ");
		Write(severity);
		Write(' ');
		Write(component);
		Write(' ');
		Write(eventName);
	}

	private static void WriteQuoted(string value)
	{
		Write('"');
		for (var index = 0; index < value.Length; index++)
		{
			var character = value[index];
			switch (character)
			{
				case '\\': Write("\\\\"); break;
				case '"': Write("\\\""); break;
				case '\r': Write("\\r"); break;
				case '\n': Write("\\n"); break;
				default:
					if (character >= ' ' && character <= '~')
						Write(character);
					else
						WriteEscapedUtf8(value, ref index);
					break;
			}
		}
		Write('"');
	}

	private static void WriteEscapedUtf8(string value, ref int index)
	{
		var character = value[index];
		uint codePoint;
		if (character >= 0xD800 && character <= 0xDBFF && index + 1 < value.Length && value[index + 1] >= 0xDC00 && value[index + 1] <= 0xDFFF)
		{
			codePoint = 0x10000u + (((uint)character - 0xD800u) << 10) + ((uint)value[++index] - 0xDC00u);
		}
		else if (character >= 0xD800 && character <= 0xDFFF)
		{
			codePoint = 0xFFFD;
		}
		else
		{
			codePoint = character;
		}

		if (codePoint <= 0x7F)
			WriteEscapedByte((byte)codePoint);
		else if (codePoint <= 0x7FF)
		{
			WriteEscapedByte((byte)(0xC0 | (codePoint >> 6)));
			WriteEscapedByte((byte)(0x80 | (codePoint & 0x3F)));
		}
		else if (codePoint <= 0xFFFF)
		{
			WriteEscapedByte((byte)(0xE0 | (codePoint >> 12)));
			WriteEscapedByte((byte)(0x80 | ((codePoint >> 6) & 0x3F)));
			WriteEscapedByte((byte)(0x80 | (codePoint & 0x3F)));
		}
		else
		{
			WriteEscapedByte((byte)(0xF0 | (codePoint >> 18)));
			WriteEscapedByte((byte)(0x80 | ((codePoint >> 12) & 0x3F)));
			WriteEscapedByte((byte)(0x80 | ((codePoint >> 6) & 0x3F)));
			WriteEscapedByte((byte)(0x80 | (codePoint & 0x3F)));
		}
	}

	private static void WriteEscapedByte(byte value)
	{
		Write("\\x");
		WriteValue(value, 16, 2);
	}

	// Copied from Console.cs

	private static void WriteValue(ulong value, byte @base, int length)
	{
		if (@base == 16)
		{
			var remaining = value;
			var digitCount = 0;
			do
			{
				remaining >>= 4;
				digitCount++;
			} while (remaining != 0);

			var digitLength = length >= 0 ? length : digitCount;
			var low = (uint)value;
			var high = (uint)(value >> 32);

			for (var position = digitLength - 1; position >= 0; position--)
			{
				var digit = position >= 8
					? (high >> ((position - 8) * 4)) & 0xF
					: (low >> (position * 4)) & 0xF;

				if (digit < 10)
					Write((char)('0' + digit));
				else
					Write((char)('A' + digit - 10));
			}

			return;
		}

		int minlength = length >= 0 ? length : (int)GetValueLength(value, @base);

		for (int i = minlength - 1; i >= 0; i--)
		{
			WriteValueDigit(value, i, @base);
		}
	}

	private static uint GetValueLength(ulong value, byte @base)
	{
		uint length = 0;

		do
		{
			value /= @base;
			length++;
		} while (value != 0);

		return length;
	}

	private static void WriteValueDigit(ulong val, int position, byte @base)
	{
		int index = -1;
		ulong digit;

		do
		{
			digit = val % @base;
			val /= @base;
			index++;
		}
		while (index != position);

		if (digit < 10)
			Write((char)('0' + digit));
		else
			Write((char)('A' + digit - 10));
	}

	#endregion Private API
}

public struct Hex
{
	public ulong Value;

	public Hex(ulong value) => Value = value;

	public Hex(Pointer value) => Value = value.ToUInt64();
}

public struct Hex8
{
	public ulong Value;

	public Hex8(ulong value) => Value = value;

	public Hex8(Pointer value) => Value = value.ToUInt64();
}
