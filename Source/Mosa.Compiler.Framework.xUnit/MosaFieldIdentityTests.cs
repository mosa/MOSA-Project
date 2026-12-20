// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class MosaFieldIdentityTests
{
	[Fact]
	public void FieldsWithTheSameTypeRemainDistinct()
	{
		var fieldType = (MosaType)Activator.CreateInstance(typeof(MosaType), true);
		var first = (MosaField)RuntimeHelpers.GetUninitializedObject(typeof(MosaField));
		var second = (MosaField)RuntimeHelpers.GetUninitializedObject(typeof(MosaField));
		typeof(MosaField).GetProperty(nameof(MosaField.FieldType)).SetValue(first, fieldType);
		typeof(MosaField).GetProperty(nameof(MosaField.FieldType)).SetValue(second, fieldType);

		Assert.True(first.Equals(first));
		Assert.False(first.Equals(second));
		Assert.False(first.Equals(null));
		Assert.False(EqualityComparer<MosaField>.Default.Equals(first, second));
	}

	[Fact]
	public void UnresolvedFieldDoesNotEqualNullOrAnotherField()
	{
		var first = (MosaField)RuntimeHelpers.GetUninitializedObject(typeof(MosaField));
		var second = (MosaField)RuntimeHelpers.GetUninitializedObject(typeof(MosaField));

		Assert.True(first.Equals(first));
		Assert.False(first.Equals(second));
		Assert.False(first.Equals(null));
	}
}
