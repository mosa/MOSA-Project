// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Runtime;

/// <summary>
/// Marks a method, constructor or type whose code must never allocate managed (garbage collected) memory.
/// Used for code that runs while the garbage collector owns the heap, such as the collector itself,
/// safepoint/poll fault handling and allocator internals.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class NoManagedAllocationAttribute : Attribute
{
}
