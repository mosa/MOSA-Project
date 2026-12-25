// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Mosa.Tool.HardwareServices;

internal sealed class TeeTextWriter : TextWriter
{
	[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The original console writer is process-owned and must remain open.")]
	private readonly TextWriter consoleWriter;
	private readonly TextWriter logWriter;
	private readonly object sync = new();

	public override Encoding Encoding => consoleWriter.Encoding;

	public TeeTextWriter(TextWriter consoleWriter, TextWriter logWriter)
	{
		this.consoleWriter = consoleWriter;
		this.logWriter = logWriter;
	}

	public override void Write(char value)
	{
		lock (sync)
		{
			consoleWriter.Write(value);
			logWriter.Write(value);
		}
	}

	public override void Write(string value)
	{
		lock (sync)
		{
			consoleWriter.Write(value);
			logWriter.Write(value);
		}
	}

	public override void WriteLine()
	{
		lock (sync)
		{
			consoleWriter.WriteLine();
			logWriter.WriteLine();
			logWriter.Flush();
		}
	}

	public override void WriteLine(string value)
	{
		lock (sync)
		{
			consoleWriter.WriteLine(value);
			logWriter.WriteLine(value);
			logWriter.Flush();
		}
	}

	public override void Flush()
	{
		lock (sync)
		{
			consoleWriter.Flush();
			logWriter.Flush();
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
			logWriter.Dispose();

		base.Dispose(disposing);
	}
}
