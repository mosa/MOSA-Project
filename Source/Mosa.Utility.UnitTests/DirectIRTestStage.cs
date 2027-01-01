// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Utility.UnitTests;

public abstract class DirectIRTestStage : BaseMethodCompilerStage
{
	private string Target;
	private Action OnApplied;

	public virtual bool AfterParameterPromotion => false;

	internal void Configure(string target, Action onApplied)
	{
		Target = target;
		OnApplied = onApplied;
	}

	protected sealed override void Run()
	{
		if (Method.FullName != Target)
			return;

		if (Rewrite() <= 0)
			throw new InvalidOperationException($"Direct IR test stage {GetType().FullName} made no replacements in {Method.FullName}.");

		OnApplied();
	}

	protected abstract int Rewrite();
}
