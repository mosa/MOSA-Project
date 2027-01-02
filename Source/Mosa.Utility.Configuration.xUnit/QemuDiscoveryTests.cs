// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Configuration.xUnit;

public class QemuDiscoveryTests
{
	[Theory]
	[InlineData("x86", "qemu-system-i386")]
	[InlineData("x64", "qemu-system-x86_64")]
	[InlineData("ARM32", "qemu-system-arm")]
	[InlineData("ARM64", "qemu-system-aarch64")]
	[InlineData("RISCV64", "qemu-system-riscv64")]
	public void FindsArchitectureSpecificExecutable(string arch, string name)
	{
		var directory = Path.Combine(Path.GetTempPath(), "mosa-qemu-discovery-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);

		try
		{
			var file = Path.Combine(directory, name + (OperatingSystem.IsWindows() ? ".exe" : ""));
			File.WriteAllText(file, "");

			Assert.Equal(file, AppLocations.FindQemuExecutable(arch, new[] { directory }, OperatingSystem.IsWindows()));
			Assert.Null(AppLocations.FindQemuExecutable(arch, Array.Empty<string>(), OperatingSystem.IsWindows()));
		}
		finally
		{
			Directory.Delete(directory, true);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void SearchesBundledThenInstalledThenPath(bool isWindows)
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-qemu-discovery-" + Guid.NewGuid().ToString("N"));
		var current = Path.Combine(root, "repo");
		var app = Path.Combine(root, "app");
		var bundled = Path.Combine(current, "Tools", "qemu");
		var installed = isWindows ? Path.Combine(root, "programs", "qemu") : Path.Combine(root, "system");
		var onPath = Path.Combine(root, "path");
		var secondPath = Path.Combine(root, "path2");
		var fileName = isWindows ? "qemu-system-i386.exe" : "qemu-system-i386";

		Directory.CreateDirectory(bundled);
		Directory.CreateDirectory(installed);
		Directory.CreateDirectory(onPath);
		Directory.CreateDirectory(secondPath);

		try
		{
			// A Windows drive colon cannot be represented in a simulated Unix PATH entry.
			var simulatedUnixOnWindows = !isWindows && OperatingSystem.IsWindows();
			var firstPathEntry = simulatedUnixOnWindows ? "first-path-entry" : onPath;
			var secondPathEntry = simulatedUnixOnWindows ? "second-path-entry" : secondPath;
			var path = string.Join(isWindows ? ';' : ':', firstPathEntry, secondPathEntry);
			var directories = AppLocations.GetQemuSearchDirectories(current, app, Path.Combine(root, "programs"), null,
				isWindows ? Array.Empty<string>() : new[] { installed }, path, isWindows).ToArray();
			Assert.Contains(firstPathEntry, directories);
			Assert.Contains(secondPathEntry, directories);

			if (simulatedUnixOnWindows)
				directories = directories.Select(directory => directory == firstPathEntry ? onPath : directory == secondPathEntry ? secondPath : directory).ToArray();

			var bundledFile = Path.Combine(bundled, fileName);
			var installedFile = Path.Combine(installed, fileName);
			var pathFile = Path.Combine(onPath, fileName);
			var secondPathFile = Path.Combine(secondPath, fileName);
			File.WriteAllText(bundledFile, "");
			File.WriteAllText(installedFile, "");
			File.WriteAllText(pathFile, "");
			File.WriteAllText(secondPathFile, "");

			Assert.Contains(onPath, directories);
			Assert.Contains(secondPath, directories);
			Assert.Equal(Path.GetFullPath(bundledFile), AppLocations.FindQemuExecutable("x86", directories, isWindows));
			File.Delete(bundledFile);
			Assert.Equal(Path.GetFullPath(installedFile), AppLocations.FindQemuExecutable("x86", directories, isWindows));
			File.Delete(installedFile);
			Assert.Equal(Path.GetFullPath(pathFile), AppLocations.FindQemuExecutable("x86", directories, isWindows));
			File.Delete(pathFile);
			Assert.Equal(Path.GetFullPath(secondPathFile), AppLocations.FindQemuExecutable("x86", directories, isWindows));
			File.Delete(secondPathFile);
			Assert.Null(AppLocations.FindQemuExecutable("x86", directories, isWindows));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
