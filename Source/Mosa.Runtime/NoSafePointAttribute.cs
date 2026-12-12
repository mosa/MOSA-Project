// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Runtime;

/// <summary>
/// Prevents the compiler from inserting garbage collection safepoints (the page poll at the prologue and loop
/// backedges) into a method, or into every method of a type. Required for code that runs while a collection is
/// requesting a stop, such as the poll-fault handler, parking, and the collector itself; polling there would fault again.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class NoSafePointAttribute : Attribute
{
}
