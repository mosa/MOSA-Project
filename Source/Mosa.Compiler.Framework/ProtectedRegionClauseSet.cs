// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework;

/// <summary>
/// Immutable set of IL exception clauses whose try intervals contain a block.
/// </summary>
public sealed class ProtectedRegionClauseSet
{
	public static readonly ProtectedRegionClauseSet Empty = new([]);

	private readonly int[] clauses;

	private ProtectedRegionClauseSet(int[] clauses) => this.clauses = clauses;

	public int Count => clauses.Length;

	public ProtectedRegionClauseSet Add(int clauseIndex)
	{
		if (clauseIndex < 0)
			throw new ArgumentOutOfRangeException(nameof(clauseIndex));
		if (Contains(clauseIndex))
			return this;

		var updated = new int[clauses.Length + 1];
		clauses.CopyTo(updated, 0);
		updated[^1] = clauseIndex;
		Array.Sort(updated);
		return new ProtectedRegionClauseSet(updated);
	}

	public bool Contains(int clauseIndex)
	{
		return Array.BinarySearch(clauses, clauseIndex) >= 0;
	}

	public bool Equals(ProtectedRegionClauseSet other)
	{
		return other != null && clauses.AsSpan().SequenceEqual(other.clauses);
	}

	public override bool Equals(object obj) => Equals(obj as ProtectedRegionClauseSet);

	public override int GetHashCode()
	{
		var hash = new HashCode();
		foreach (var clause in clauses)
			hash.Add(clause);
		return hash.ToHashCode();
	}
}
