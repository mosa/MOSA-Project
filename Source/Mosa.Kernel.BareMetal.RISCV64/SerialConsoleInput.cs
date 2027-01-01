// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Line input for the polling QEMU virt serial console.
/// </summary>
public sealed class SerialConsoleInput : IScreenConsoleInput
{
	private const int MaximumLineLength = 1024;
	private readonly char[] buffer = new char[MaximumLineLength];
	private bool skipLineFeed;

	public string ReadLine()
	{
		var length = 0;

		while (true)
		{
			var value = SerialController.Read();
			if (skipLineFeed)
			{
				skipLineFeed = false;
				if (value == (byte)'\n')
					continue;
			}

			switch (value)
			{
				case (byte)'\r':
					skipLineFeed = true;
					ScreenConsole.Write(ScreenConsole.Newline);
					return new string(buffer, 0, length);

				case (byte)'\n':
					ScreenConsole.Write(ScreenConsole.Newline);
					return new string(buffer, 0, length);

				case (byte)'\b':
				case 0x7F:
					if (length > 0)
					{
						length--;
						ScreenConsole.Write(ScreenConsole.Backspace);
						ScreenConsole.Write(' ');
						ScreenConsole.Write(ScreenConsole.Backspace);
					}
					break;

				default:
					if (value < 0x20 || length >= buffer.Length)
						continue;

					buffer[length++] = (char)value;
					ScreenConsole.Write(value);
					break;
			}
		}
	}
}
