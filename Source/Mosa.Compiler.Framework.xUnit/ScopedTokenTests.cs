// Copyright (c) MOSA Project. Licensed under the New BSD License.

using dnlib.DotNet;
using Mosa.Compiler.MosaTypeSystem.CLR.Utils;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class ScopedTokenTests
{
	[Fact]
	public void EqualityAndHashingHandleDefaultAndModuleTokens()
	{
		var empty = default(ScopedToken);
		var otherEmpty = new ScopedToken(null, default);
		Assert.True(empty == otherEmpty);
		Assert.False(empty != otherEmpty);
		Assert.Equal(empty.GetHashCode(), otherEmpty.GetHashCode());

		using var module = new ModuleDefUser("test");
		var token = new ScopedToken(module, default);
		var sameToken = new ScopedToken(module, default);
		Assert.True(token == sameToken);
		Assert.False(token != sameToken);
		Assert.Equal(token.GetHashCode(), sameToken.GetHashCode());
		Assert.True(token != empty);
		Assert.False(token == empty);
		Assert.Equal(2, new HashSet<ScopedToken> { empty, otherEmpty, token, sameToken }.Count);
	}
}
