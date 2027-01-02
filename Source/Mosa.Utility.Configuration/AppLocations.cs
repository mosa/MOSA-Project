// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;

namespace Mosa.Utility.Configuration;

public static class AppLocations
{
	private static readonly string ProgramFiles86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
	private static readonly string ProgramFiles = Environment.GetEnvironmentVariable("ProgramFiles");
	private static readonly string UserProfile = Environment.GetEnvironmentVariable("UserProfile");
	private static readonly string PathEnv = Environment.GetEnvironmentVariable("PATH");
	private static readonly string CurrentDirectory = Directory.GetCurrentDirectory();
	private static readonly string AppDirectory = AppDomain.CurrentDomain.BaseDirectory;

	private static readonly bool IsWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
	private static readonly bool IsOSX = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

	private static readonly string[] LinuxBinDirectories = ["/bin", "/usr/bin", "/opt/homebrew/bin", "/usr/local/bin/", "/usr/local/Cellar"];

	public static void GetAppLocations(MosaSettings mosaSettings)
	{
		mosaSettings.QemuX86App = FindQemuX86();
		mosaSettings.QemuX64App = FindQemuX64();
		mosaSettings.QemuARM32App = FindQemuARM32();
		mosaSettings.QemuARM64App = FindQemuARM64();
		mosaSettings.QemuRISCV64App = FindQemuRISCV64();
		mosaSettings.QemuBIOS = FindQemuBIOS();
		mosaSettings.QemuEdk2X86 = FindQemuEDK2X86();
		mosaSettings.QemuEdk2X64 = FindQemuEDK2X64();
		mosaSettings.QemuEdk2ARM32 = FindQemuEDK2ARM32();
		mosaSettings.QemuEdk2ARM64 = FindQemuEDK2ARM64();
		mosaSettings.QemuImgApp = FindQemuImg();
		mosaSettings.BochsApp = FindBochs();
		mosaSettings.BochsBIOS = FindBochsBIOS();
		mosaSettings.BochsVGABIOS = FindBochsVGABIOS();
		mosaSettings.VmwarePlayerApp = FindVmwarePlayer();
		mosaSettings.VmwareWorkstationApp = FindVmwareWorkstation();
		mosaSettings.VirtualBoxApp = FindVirtualBox();
		mosaSettings.NdisasmApp = FindNdisasm();
		mosaSettings.MkisofsApp = FindMkisofs();
		mosaSettings.GDBApp = FindGDB();
		mosaSettings.GraphvizApp = FindGraphviz();
		mosaSettings.BisectorApp = FindUnitTestBisector();
	}

	private static string FindQemuX86() => FindQemuExecutable("x86");

	private static string FindQemuX64() => FindQemuExecutable("x64");

	private static string FindQemuARM32() => FindQemuExecutable("arm32");

	private static string FindQemuARM64() => FindQemuExecutable("arm64");

	private static string FindQemuRISCV64() => FindQemuExecutable("riscv64");

	public static string FindQemuExecutable(string architecture)
	{
		var directories = GetQemuSearchDirectories(CurrentDirectory, AppDirectory, ProgramFiles, ProgramFiles86,
			IsWindows ? Array.Empty<string>() : LinuxBinDirectories, PathEnv, IsWindows);

		return FindQemuExecutable(architecture, directories, IsWindows);
	}

	internal static string FindQemuExecutable(string architecture, IEnumerable<string> directories, bool isWindows)
	{
		var name = architecture?.ToLowerInvariant() switch
		{
			"arm64" => "qemu-system-aarch64",
			"arm32" => "qemu-system-arm",
			"riscv64" => "qemu-system-riscv64",
			"x86" => "qemu-system-i386",
			_ => "qemu-system-x86_64",
		};

		var fileName = isWindows ? name + ".exe" : name;

		foreach (var directory in directories)
		{
			var candidate = Path.Combine(directory, fileName);

			if (File.Exists(candidate))
				return Path.GetFullPath(candidate);
		}

		return null;
	}

	internal static IEnumerable<string> GetQemuSearchDirectories(string currentDirectory, string appDirectory,
		string programFiles, string programFiles86, IEnumerable<string> systemDirectories, string path, bool isWindows)
	{
		foreach (var root in new[] { currentDirectory, appDirectory })
		{
			if (string.IsNullOrEmpty(root))
				continue;

			yield return Path.Combine(root, "qemu");
			yield return Path.Combine(root, "..", "Tools", "qemu");
			yield return Path.Combine(root, "Tools", "qemu");
		}

		if (isWindows)
		{
			if (!string.IsNullOrEmpty(programFiles))
				yield return Path.Combine(programFiles, "qemu");

			if (!string.IsNullOrEmpty(programFiles86))
				yield return Path.Combine(programFiles86, "qemu");
		}

		foreach (var directory in systemDirectories)
			yield return directory;

		if (!string.IsNullOrEmpty(path))
		{
			foreach (var directory in path.Split(isWindows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries))
				yield return directory;
		}
	}

	private static string FindGDB()
	{
		return
			IsWindows ? TryFind("gdb.exe",
				[
					@"%CURRENT%\..\Tools\gdb",
					@"%CURRENT%\Tools\gdb",

					@"%APPDIR%\Tools\gdb",
					@"%APPDIR%\..\Tools\gdb",

					@"C:\cygwin64\bin",
					@"C:\mingw64\bin",
					@"C:\cygwin\bin",
					@"C:\mingw\bin",
					@"C:\mingw32\bin",
				])
			: TryFind("gdb", LinuxBinDirectories);
	}

	private static string FindMkisofs()
	{
		return
			IsWindows ? TryFind("mkisofs.exe",
				[
					@"%CURRENT%\..\Tools\mkisofs",
					@"%CURRENT%\Tools\mkisofs",

					@"%APPDIR%\Tools\mkisofs",
					@"%APPDIR%\..\Tools\mkisofs",

					@"%ProgramFiles%\VMware\VMware Player",
					@"%ProgramFiles(x86)%\VMware\VMware Player",
					@"%ProgramFiles%\cdrtools",
					@"%ProgramFiles(x86)%\cdrtools",
				])
			: TryFind("mkisofs", LinuxBinDirectories);
	}

	private static string FindNdisasm()
	{
		return
			IsWindows ? TryFind("ndisasm.exe",
				[
					@"%CURRENT%\..\Tools\nasm",
					@"%CURRENT%\Tools\nasm",

					@"%APPDIR%\Tools\nasm",
					@"%APPDIR%\..\Tools\nasm"
				])
			: TryFind("ndisasm", LinuxBinDirectories);
	}

	private static string FindVmwarePlayer()
	{
		return
			IsWindows ? TryFind("vmplayer.exe",
				[
					@"%ProgramFiles%\VMware\VMware Player",
					@"%ProgramFiles(x86)%\VMware\VMware Player",
				])
			: TryFind("vmplayer", LinuxBinDirectories);
	}

	private static string FindVmwareWorkstation()
	{
		return
			IsWindows ? TryFind("vmware.exe",
				[
					@"%ProgramFiles%\VMware\VMware Workstation",
					@"%ProgramFiles(x86)%\VMware\VMware Workstation",
				])
			: TryFind("vmware", LinuxBinDirectories);
	}

	private static string FindVirtualBox()
	{
		return
			IsWindows ? TryFind("VBoxManage.exe",
				[
					@"%ProgramFiles%\Oracle\VirtualBox",
					@"%ProgramFiles%\Oracle",
					@"%ProgramFiles(x86)%\Oracle",
				])
			: TryFind("VBoxManage", LinuxBinDirectories);
	}

	private static string FindBochs()
	{
		return
			IsWindows ? TryFind("bochs.exe",
				[
					@"%ProgramFiles%\Bochs-2.8",
					@"%ProgramFiles(x86)%\Bochs-2.8",
					@"%ProgramFiles%\Bochs-2.7",
					@"%ProgramFiles(x86)%\Bochs-2.7",
				 ])
			: TryFind("bochs", LinuxBinDirectories);
	}

	private static string FindBochsBIOS()
	{
		return
			IsWindows ? TryFind("BIOS-bochs-latest",
					[
						@"%ProgramFiles%\Bochs-2.8",
						@"%ProgramFiles(x86)%\Bochs-2.8",
						@"%ProgramFiles%\Bochs-2.7",
						@"%ProgramFiles(x86)%\Bochs-2.7",
					])
				: TryFind("BIOS-bochs-latest",
					[
						"/usr/share/bochs",
						"/opt/homebrew/share/bochs/"
					]);
	}

	private static string FindBochsVGABIOS()
	{
		return
			IsWindows ? TryFind("VGABIOS-lgpl-latest",
					[
						@"%ProgramFiles%\Bochs-2.6.9",
						@"%ProgramFiles(x86)%\Bochs-2.6.9",
						@"%ProgramFiles%\Bochs-2.6.8",
						@"%ProgramFiles(x86)%\Bochs-2.6.8",
						@"%ProgramFiles%\Bochs-2.6.5",
						@"%ProgramFiles(x86)%\Bochs-2.6.5",
						@"%ProgramFiles%\Bochs-2.6.2",
						@"%ProgramFiles(x86)%\Bochs-2.6.2",
						@"%ProgramFiles%\Bochs-2.7",
						@"%ProgramFiles(x86)%\Bochs-2.7",

						@"%CURRENT%\..\Tools\Bochs",
						@"%CURRENT%\Tools\Bochs",

						@"%APPDIR%\Tools\Bochs",
						@"%APPDIR%\..\Tools\Bochs"
					])
				: TryFind("VGABIOS-lgpl-latest",
					[
						"/usr/share/bochs",
						"/opt/homebrew/share/bochs/"
					]);
	}

	private static string FindQemuImg()
	{
		return
			IsWindows ? TryFind("qemu-img.exe",
				[
					@"%CURRENT%\..\Tools\qemu",
					@"%CURRENT%\Tools\qemu",

					@"%APPDIR%\Tools\qemu",
					@"%APPDIR%\..\Tools\qemu",

					@"%ProgramFiles%\qemu",
					@"%ProgramFiles(x86)%\qemu",
					@"%ProgramFiles(x86)%\Mosa-Project\Tools\qemu",
				])
			: TryFind("qemu-img", LinuxBinDirectories);
	}

	private static string FindQemuBIOS()
	{
		return Path.GetDirectoryName(
			IsWindows ? TryFind("bios.bin",
					[
						@"%CURRENT%\..\Tools\qemu\share",
						@"%CURRENT%\Tools\qemu\share",

						@"%APPDIR%\Tools\qemu\share",
						@"%APPDIR%\..\Tools\qemu\share",

						@"%ProgramFiles%\qemu",
						@"%ProgramFiles%\qemu\share",
						@"%ProgramFiles(x86)%\qemu",
						@"%ProgramFiles(x86)%\qemu\share",
					])
				: TryFind("bios.bin",
					[
						"/usr/share/qemu",
						"/usr/share/seabios",
						"/opt/homebrew/share/qemu/"
					])
		);
	}

	private static string FindQemuEDK2X86()
	{
		return
			IsWindows ? TryFind("edk2-i386-code.fd",
				[
					@"%CURRENT%\..\Tools\qemu\share",
					@"%CURRENT%\Tools\qemu\share",

					@"%APPDIR%\Tools\qemu\share",
					@"%APPDIR%\..\Tools\qemu\share",

					@"%ProgramFiles%\qemu",
					@"%ProgramFiles%\qemu\share",
					@"%ProgramFiles(x86)%\qemu",
					@"%ProgramFiles(x86)%\qemu\share",
				])
			: TryFind("edk2-i386-code.fd",
				[
					"%CURRENT%/../Tools/qemu/share",
					"%CURRENT%/Tools/qemu/share",
					"%APPDIR%/../Tools/qemu/share",
					"/usr/share/qemu",
					"/usr/share/ovmf",
					"/usr/share/OVMF",
					"/opt/homebrew/share/qemu/"
				]);
	}

	private static string FindQemuEDK2X64()
	{
		return
			IsWindows ? TryFind("edk2-x86_64-code.fd",
				[
					@"%CURRENT%\..\Tools\qemu\share",
					@"%CURRENT%\Tools\qemu\share",

					@"%APPDIR%\Tools\qemu\share",
					@"%APPDIR%\..\Tools\qemu\share",

					@"%ProgramFiles%\qemu",
					@"%ProgramFiles%\qemu\share",
					@"%ProgramFiles(x86)%\qemu",
					@"%ProgramFiles(x86)%\qemu\share"
				])
			: TryFind("edk2-x86_64-code.fd",
				[
					"/usr/share/qemu",
					"/usr/share/ovmf",
					"/usr/share/OVMF",
					"/opt/homebrew/share/qemu/"
				])
				?? TryFind("OVMF_CODE_4M.fd", ["/usr/share/OVMF", "/usr/share/ovmf"])
				?? TryFind("OVMF_CODE.fd", ["/usr/share/OVMF", "/usr/share/ovmf"]);
	}

	private static string FindQemuEDK2ARM32()
	{
		return
			IsWindows ? TryFind("edk2-arm-code.fd",
				[
					@"%CURRENT%\..\Tools\qemu\share",
					@"%CURRENT%\Tools\qemu\share",

					@"%APPDIR%\Tools\qemu\share",
					@"%APPDIR%\..\Tools\qemu\share",

					@"%ProgramFiles%\qemu",
					@"%ProgramFiles%\qemu\share",
					@"%ProgramFiles(x86)%\qemu",
					@"%ProgramFiles(x86)%\qemu\share"
				])
			: IsOSX ? TryFind("edk2-arm-code.fd", "/opt/homebrew/bin/qemu-system-arm32")
			: TryFind("edk2-arm-code.fd",
				[
					"%CURRENT%/../Tools/qemu/share",
					"%CURRENT%/Tools/qemu/share",
					"%APPDIR%/../Tools/qemu/share",
					"/usr/share/qemu",
					"/usr/share/ovmf",
					"/usr/share/OVMF",
					"/opt/homebrew/share/qemu/"
				]);
	}

	private static string FindQemuEDK2ARM64()
	{
		return
			IsWindows ? TryFind("edk2-aarch64-code.fd",
				[
					@"%CURRENT%\..\Tools\qemu\share",
					@"%CURRENT%\Tools\qemu\share",

					@"%APPDIR%\Tools\qemu\share",
					@"%APPDIR%\..\Tools\qemu\share",

					@"%ProgramFiles%\qemu",
					@"%ProgramFiles%\qemu\share",
					@"%ProgramFiles(x86)%\qemu",
					@"%ProgramFiles(x86)%\qemu\share"
				])
			: IsOSX ? TryFind("edk2-aarch64-code.fd", "/opt/homebrew/bin/qemu-system-aarch64")
			: TryFind("edk2-aarch64-code.fd",
				[					"%CURRENT%/../Tools/qemu/share",
					"%CURRENT%/Tools/qemu/share",
					"%APPDIR%/../Tools/qemu/share",					"%CURRENT%/../Tools/qemu/share",
					"%CURRENT%/Tools/qemu/share",
					"%APPDIR%/../Tools/qemu/share",
					"/usr/share/qemu",
					"/usr/share/ovmf",
					"/usr/share/OVMF",
					"/opt/homebrew/share/qemu/"
				]);
	}

	private static string FindGraphviz()
	{
		return
			IsWindows ? TryFind("dot.exe",
				[
					@"%ProgramFiles%\Graphviz\bin",
					@"%ProgramFiles(x86)%\Graphviz\bin",
				])
			: TryFind("dot", LinuxBinDirectories);
	}

	public static string ReplaceWithParameters(string directory)
	{
		if (!string.IsNullOrWhiteSpace(ProgramFiles))
			directory = directory.Replace("%PROGRAMFILES%", ProgramFiles);

		if (!string.IsNullOrWhiteSpace(ProgramFiles86))
			directory = directory.Replace("%PROGRAMFILES(x86)%", ProgramFiles86);

		if (!string.IsNullOrWhiteSpace(ProgramFiles))
			directory = directory.Replace("%ProgramFiles%", ProgramFiles);

		if (!string.IsNullOrWhiteSpace(ProgramFiles86))
			directory = directory.Replace("%ProgramFiles(x86)%", ProgramFiles86);

		if (!string.IsNullOrWhiteSpace(UserProfile))
			directory = directory.Replace("%USERPROFILE%", UserProfile);

		if (!string.IsNullOrWhiteSpace(CurrentDirectory))
			directory = directory.Replace("%CURRENT%", CurrentDirectory);

		if (!string.IsNullOrWhiteSpace(AppDirectory))
			directory = directory.Replace("%APPDIR%", AppDirectory);

		if (directory.Contains('%'))
			return null;

		return directory;
	}

	private static string TryFind(string file, IList<string> searchdirectories = null)
	{
		if (searchdirectories != null)
			foreach (var directory in searchdirectories)
			{
				var location = TryFind(file, directory);
				if (location != null)
					return location;
			}

		if (!string.IsNullOrEmpty(PathEnv))
			foreach (var directory in PathEnv.Split(IsWindows ? ';' : ':'))
			{
				var location = TryFind(file, directory);
				if (location != null)
					return location;
			}

		return null;
	}

	private static string TryFind(string file, string searchdirectory)
	{
		var dir = ReplaceWithParameters(searchdirectory);
		if (dir == null)
			return null;

		var location = Path.Combine(dir, file);
		if (File.Exists(location))
			return location;

		return null;
	}

	private static string FindUnitTestBisector()
	{
		var searchDirectories = new[]
		{
			@"%APPDIR%",
			@"%CURRENT%",
			@"%CURRENT%\..\bin",
			@"%APPDIR%\..\bin"
		};

		var location = TryFind("Mosa.Utility.UnitTestBisector.exe", searchDirectories);
		if (location != null)
			return location;

		location = TryFind("Mosa.Utility.UnitTestBisector", searchDirectories);
		if (location != null)
			return location;

		return TryFind("Mosa.Utility.UnitTestBisector.dll", searchDirectories);
	}
}
