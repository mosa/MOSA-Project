// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Tool.Explorer.Common;

public static class FuzzyTestAssembly
{
	public const string FileName = "Mosa.UnitTests.Fuzzy.dll";
	public const string MissingMessage = "Fuzzy tests are not built. Build Source/Mosa.UnitTests.Fuzzy/Mosa.UnitTests.Fuzzy.csproj before enabling fuzzy tests.";

	public static string Find(string sourceFile, string fallbackDirectory = null)
	{
		var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sourceFile)), FileName);
		if (File.Exists(path))
			return path;

		path = Path.Combine(fallbackDirectory ?? AppContext.BaseDirectory, FileName);
		return File.Exists(path) ? path : null;
	}
}
