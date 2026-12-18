// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;
using Mosa.Utility.FuzzyGenerator;
using Xunit;

namespace Mosa.Utility.FuzzyGenerator.xUnit;

public class FuzzyGeneratorTests
{
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void SameSeedProducesIdenticalFilesAcrossCultures(int generation)
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-fuzzy-" + Guid.NewGuid());
		var culture = CultureInfo.CurrentCulture;
		try
		{
			var first = Path.Combine(root, "first");
			var second = Path.Combine(root, "second");
			new FuzzyGenerator(generation, -42, 23, 10).WriteTo(first);
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
			new FuzzyGenerator(generation, -42, 23, 10).WriteTo(second);
			var names = Directory.GetFiles(first).Select(Path.GetFileName).OrderBy(name => name).ToArray();
			Assert.Equal(3, names.Length);
			Assert.Equal(names, Directory.GetFiles(second).Select(Path.GetFileName).OrderBy(name => name).ToArray());
			foreach (var name in names)
				Assert.Equal(File.ReadAllBytes(Path.Combine(first, name)), File.ReadAllBytes(Path.Combine(second, name)));
			var text = string.Concat(names.Select(name => File.ReadAllText(Path.Combine(first, name))));
			Assert.Equal(23, text.Split("[MosaUnitTest]").Length - 1);
			Assert.Contains($"public static int FuzzGen{generation}_Method0000()", text);
			Assert.Contains($"public static int FuzzGen{generation}_Method0022()", text);
			Assert.DoesNotContain($"public static int FuzzGen{generation}_Method0023()", text);
			Assert.DoesNotContain("\r", text);
			Assert.DoesNotContain("\n\n\t\t\t{", text);
			Assert.EndsWith("}\n", text);
		}
		finally
		{
			CultureInfo.CurrentCulture = culture;
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Fact]
	public void DifferentSeedsChangeGeneratedMethods()
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-fuzzy-" + Guid.NewGuid());
		try
		{
			var first = Path.Combine(root, "first");
			var second = Path.Combine(root, "second");
			new FuzzyGenerator(1, 1, 10, 10).WriteTo(first);
			new FuzzyGenerator(1, 2, 10, 10).WriteTo(second);
			var a = File.ReadAllText(Path.Combine(first, "FuzzGen1_0000.cs"));
			var b = File.ReadAllText(Path.Combine(second, "FuzzGen1_0000.cs"));
			Assert.NotEqual(a[a.IndexOf("public static class", StringComparison.Ordinal)..], b[b.IndexOf("public static class", StringComparison.Ordinal)..]);
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Fact]
	public void DefaultSeedMatchesExplicitSeed()
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-fuzzy-" + Guid.NewGuid());
		try
		{
			var first = Path.Combine(root, "default");
			var second = Path.Combine(root, "explicit");
			Assert.Equal(0, Program.Main(["--output", first, "--count", "3"]));
			Assert.Equal(0, Program.Main(["--output", second, "--count", "3", "--seed", "1"]));
			Assert.Equal(File.ReadAllBytes(Path.Combine(first, "FuzzGen1_0000.cs")), File.ReadAllBytes(Path.Combine(second, "FuzzGen1_0000.cs")));
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Fact]
	public void ExistingOutputIsNeverOverwritten()
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-fuzzy-" + Guid.NewGuid());
		try
		{
			Directory.CreateDirectory(root);
			var path = Path.Combine(root, "FuzzGen1_0001.cs");
			File.WriteAllText(path, "keep");
			Assert.Throws<IOException>(() => new FuzzyGenerator(1, 1, 2, 1).WriteTo(root));
			Assert.Equal("keep", File.ReadAllText(path));
			Assert.False(File.Exists(Path.Combine(root, "FuzzGen1_0000.cs")));
		}
		finally
		{
			if (Directory.Exists(root))
				Directory.Delete(root, true);
		}
	}

	[Fact]
	public void InvalidOptionsAreRejected()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new FuzzyGenerator(3, 1, 1, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FuzzyGenerator(1, 1, 0, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => new FuzzyGenerator(1, 1, 1, 0));
		Assert.Equal(1, Program.Main(["--seed", "invalid"]));
		Assert.Equal(1, Program.Main(["--count", "0"]));
	}
}
