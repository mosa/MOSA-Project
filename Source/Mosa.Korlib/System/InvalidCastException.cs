// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace System;

/// <summary>
/// Implementation of the "System.InvalidCastException" class
/// </summary>
[Serializable]
public class InvalidCastException : SystemException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="InvalidCastException"/> class.
	/// </summary>
	public InvalidCastException()
		: base("Specified cast is not valid.")
	{ }

	/// <summary>
	/// Initializes a new instance of the <see cref="InvalidCastException"/> class.
	/// </summary>
	/// <param name="message">The message.</param>
	public InvalidCastException(string message)
		: base(message)
	{ }

	/// <summary>
	/// Initializes a new instance of the <see cref="InvalidCastException"/> class.
	/// </summary>
	/// <param name="message">The error message that explains the reason for the exception.</param>
	/// <param name="innerException">The exception that is the cause of the current exception.</param>
	public InvalidCastException(string message, Exception innerException)
		: base(message, innerException)
	{ }
}
