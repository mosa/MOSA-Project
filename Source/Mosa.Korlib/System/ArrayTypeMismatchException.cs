// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace System;

/// <summary>
/// Implementation of the "System.ArrayTypeMismatchException" class
/// </summary>
[Serializable]
public class ArrayTypeMismatchException : SystemException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ArrayTypeMismatchException"/> class.
	/// </summary>
	public ArrayTypeMismatchException()
		: base("Attempted to store an object of the wrong type within an array.")
	{ }

	/// <summary>
	/// Initializes a new instance of the <see cref="ArrayTypeMismatchException"/> class.
	/// </summary>
	/// <param name="message">The message.</param>
	public ArrayTypeMismatchException(string message)
		: base(message)
	{ }

	/// <summary>
	/// Initializes a new instance of the <see cref="ArrayTypeMismatchException"/> class.
	/// </summary>
	/// <param name="message">The error message that explains the reason for the exception.</param>
	/// <param name="innerException">The exception that is the cause of the current exception.</param>
	public ArrayTypeMismatchException(string message, Exception innerException)
		: base(message, innerException)
	{ }
}
