// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

public sealed class LabException : Exception
{
	public LabException(string code, string message)
		: base(message)
	{
		Code = code;
	}

	public string Code { get; }
}
