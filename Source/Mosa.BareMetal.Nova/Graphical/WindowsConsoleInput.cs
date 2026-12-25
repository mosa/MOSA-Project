// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Routes line requests to the desktop's sole keyboard consumer.</summary>
internal sealed class WindowsConsoleInput : IScreenConsoleInput
{
	private readonly object sync = new object();
	private readonly ConsoleLineEditor editor = new ConsoleLineEditor(1024);
	private readonly ConsoleSession session;
	private readonly uint desktopOwner;
	private SystemCallRequest request;

	public WindowsConsoleInput(ConsoleSession session)
	{
		this.session = session ?? throw new ArgumentNullException(nameof(session));
		desktopOwner = Scheduler.CurrentMonitorOwner;
	}

	public bool HasReader
	{
		get
		{
			lock (sync)
				return request != null;
		}
	}

	public string ReadLine()
	{
		if (Scheduler.CurrentMonitorOwner == desktopOwner)
			throw new InvalidOperationException("The desktop event loop cannot wait for its own keyboard input.");
		SystemCallRequest current;
		lock (sync)
		{
			if (request != null)
				throw new InvalidOperationException("A console line read is already in progress.");
			current = Scheduler.BeginSystemCall();
			request = current;
		}
		Debug.WriteLineM1("I", "nova", "terminal.input.waiting");
		return (string)Scheduler.WaitSystemCall(current);
	}

	/// <summary>Returns true if a pending reader consumed the character.</summary>
	public bool Accept(char character)
	{
		lock (sync)
		{
			if (request == null)
				return false;
			var completed = editor.Accept(character, out var echo);
			if (echo.Length != 0 && !session.Write(echo))
				Debug.WriteLineM1("W", "nova", "terminal.input_echo.rejected");
			if (completed)
			{
				var current = request;
				request = null;
				if (!Scheduler.TryCompleteSystemCall(current, editor.TakeLine()))
					throw new InvalidOperationException("Console line request could not be completed.");
			}
			return true;
		}
	}
}
