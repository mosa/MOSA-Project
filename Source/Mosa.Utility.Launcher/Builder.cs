// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Text;
using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Mosa.Utility.BootImage;
using Mosa.Utility.Configuration;

namespace Mosa.Utility.Launcher;

public class Builder : BaseLauncher
{
	public List<string> Counters { get; }

	public Stopwatch Stopwatch { get; } = new Stopwatch();

	public bool IsSucccessful { get; private set; }

	public MosaLinker Linker { get; private set; }

	public TypeSystem TypeSystem { get; private set; }

	public const uint MultibootHeaderLength = 3 * 16;

	public Builder(MosaSettings mosaSettings, CompilerHooks compilerHooks)
		: base(mosaSettings, compilerHooks)
	{
		Counters = new List<string>();

		CompilerHooks.NotifyEvent ??= NotifyEvent;
	}

	public void Build()
	{
		Counters.Clear();
		IsSucccessful = false;

		Stopwatch.Start();

		try
		{
			Directory.CreateDirectory(MosaSettings.ImageFolder);

			if (string.IsNullOrEmpty(MosaSettings.SourceFiles[0]))
			{
				OutputStatus("ERROR: Missing source file");
				return;
			}
			else if (!File.Exists(FileFinder.Find(MosaSettings.SourceFiles[0], MosaSettings.SearchPaths)))
			{
				OutputStatus($"ERROR: File {MosaSettings.SourceFiles[0]} does not exists");
				return;
			}

			if (MosaSettings.ImageFirmware == "uefi" || (MosaSettings.ImageFirmware == "bios" && MosaSettings.Platform == "x64"))
			{
				if (MosaSettings.Platform is not ("x64" or "ARM64"))
					throw new NotImplementCompilerException("UEFI Limine boot is currently supported only for x64 and ARM64.");
				MosaSettings.LinkerFormat = "elf64";
				MosaSettings.BaseAddress = 0xffffffff80000000;
			}
			else if (MosaSettings.MultibootVersion == "pvh")
			{
				MosaSettings.LinkerFormat = "elf64";
			}

			if (!Compile())
			{
				IsSucccessful = false;
				return;
			}

			BuildImage();

			if (!string.IsNullOrWhiteSpace(MosaSettings.NasmFile))
				LaunchNDISASM();

			if (!string.IsNullOrWhiteSpace(MosaSettings.AsmFile))
				GenerateASMFile();

			IsSucccessful = true;
		}
		catch (Exception e)
		{
			IsSucccessful = false;
			OutputStatus($"Exception: {e}");
		}
		finally
		{
			Stopwatch.Stop();
		}
	}

	private bool Compile()
	{
		OutputStatus($"Output file: {MosaSettings.OutputFile}");
		OutputStatus($"Available Cores: {Environment.ProcessorCount} | Max Threads: {MosaSettings.MaxThreads}");
		OutputStatus($"Platform: {MosaSettings.Platform} | Optimization Level: {OptimizationLevel.GetDescription(MosaSettings)}");
		OutputStatus($"Compiling: {MosaSettings.SourceFiles[0]}");

		var compiler = new MosaCompiler(MosaSettings, CompilerHooks, new ClrModuleLoader(), new ClrTypeResolver());
		try
		{
			compiler.Load();
			compiler.Initialize();
			compiler.Setup();
			compiler.Compile();

			Linker = compiler.Linker;
			TypeSystem = compiler.TypeSystem;

			return compiler.IsSuccess;
		}
		finally
		{
			compiler.Dispose();
		}
	}

	private void BuildImage()
	{
		if (string.IsNullOrWhiteSpace(MosaSettings.ImageFormat) || MosaSettings.ImageFormat == "bin")
			return;

		OutputStatus($"Generating Image: {MosaSettings.ImageFormat}");

		switch (MosaSettings.ImageFormat)
		{
			case "vmdk":
				{
					var imageFile = Path.Combine(MosaSettings.TemporaryFolder, $"{Path.GetFileNameWithoutExtension(MosaSettings.ImageFile)}.img");
					CreateDiskImage(imageFile);
					CreateVMDK(imageFile);
					break;
				}
			case "vdi":
				{
					var imageFile = Path.Combine(MosaSettings.TemporaryFolder, $"{Path.GetFileNameWithoutExtension(MosaSettings.ImageFile)}.img");
					CreateDiskImage(imageFile);
					CreateVDI(imageFile);
					break;
				}
			default:
				{
					CreateDiskImage(MosaSettings.ImageFile);
					break;
				}
		}
	}

	private void AddCounters(string data)
	{
		if (data == null)
			return;

		Counters.Add(data);
	}

	private void CreateDiskImage(string imageFile)
	{
		var useV12 = !string.Equals(MosaSettings.Platform, "ARM64", StringComparison.OrdinalIgnoreCase);
		var bootImageOptions = new BootImageOptions { RootLongFileNames = useV12, LimineV12Bios = useV12 };

		bootImageOptions.IncludeFiles.Add(new IncludeFile(useV12 ? "limine.conf" : "limine.cfg", GetLimineCFG(useV12)));
		if (MosaSettings.ImageFirmware == "uefi")
		{
			var bootloaderName = useV12 ? "BOOTX64.EFI" : "BOOTAA64.EFI";
			var resource = useV12 ? "BOOTX64-v12.EFI" : bootloaderName;
			bootImageOptions.IncludeFiles.Add(new IncludeFile($"EFI\\BOOT\\{bootloaderName}", GetResource("limine", resource)));
		}
		else
		{
			var bootloaderName = useV12 ? "limine-bios.sys" : "limine.sys";
			bootImageOptions.IncludeFiles.Add(new IncludeFile(bootloaderName, GetResource("limine", useV12 ? "limine-v12-bios.sys" : bootloaderName)));
		}
		bootImageOptions.IncludeFiles.Add(new IncludeFile(MosaSettings.OutputFile, "kernel.bin"));
		bootImageOptions.IncludeFiles.Add(new IncludeFile("TEST.TXT", Encoding.ASCII.GetBytes("This is a test file.")));

		if (!string.IsNullOrEmpty(MosaSettings.FileSystemRootInclude))
		{
			var dir = Path.GetFullPath(MosaSettings.FileSystemRootInclude);
			foreach (var file in Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories))
			{
				var name = Path.GetFileName(file).ToUpper();

				OutputStatus($"Adding file: {name}");
				bootImageOptions.IncludeFiles.Add(new IncludeFile(name, File.ReadAllBytes(file)));
			}
		}

		bootImageOptions.VolumeLabel = MosaSettings.VolumeLabel;
		if (MosaSettings.DiskBlocks < 0)
			throw new ArgumentOutOfRangeException(nameof(MosaSettings.DiskBlocks), "Image block count cannot be negative.");

		bootImageOptions.DiskImageFileName = imageFile;
		bootImageOptions.ImageFirmware = MosaSettings.ImageFirmware switch
		{
			"bios" => ImageFirmware.Bios,
			"uefi" => ImageFirmware.Uefi,
			_ => throw new NotImplementCompilerException($"Unknown image firmware: {MosaSettings.ImageFirmware}")
		};
		bootImageOptions.ImageFormat = MosaSettings.ImageFormat switch
		{
			"img" => ImageFormat.IMG,
			"vhd" => ImageFormat.VHD,
			"vdi" => ImageFormat.VDI,
			"vmdk" => ImageFormat.VMDK,
			_ => throw new NotImplementCompilerException($"Unknown image format: {MosaSettings.ImageFormat}")
		};
		bootImageOptions.FileSystem = MosaSettings.FileSystem?.ToLowerInvariant() switch
		{
			"fat12" => BootImage.FileSystem.FAT12,
			"fat16" => BootImage.FileSystem.FAT16,
			"fat32" => BootImage.FileSystem.FAT32,
			_ => throw new NotImplementCompilerException($"Unknown file system: {MosaSettings.FileSystem}")
		};
		bootImageOptions.BlockCount = bootImageOptions.ImageFirmware == ImageFirmware.Uefi && MosaSettings.DiskBlocks == 0
			&& bootImageOptions.FileSystem != BootImage.FileSystem.FAT32 ? 131072u : (uint)MosaSettings.DiskBlocks;

		Generator.Create(bootImageOptions);
	}

	private byte[] GetLimineCFG(bool useV12)
	{
		var protocol = MosaSettings.ImageFirmware == "uefi" || MosaSettings.Platform == "x64" ? "limine" : "multiboot2";
		var resolution = MosaSettings.MultibootVideo && MosaSettings.MultibootVideoWidth > 0 && MosaSettings.MultibootVideoHeight > 0
			? $"{MosaSettings.MultibootVideoWidth}x{MosaSettings.MultibootVideoHeight}" : null;

		return Encoding.ASCII.GetBytes(useV12 ? $"""
			timeout: {MosaSettings.BootLoaderTimeout}
			interface_resolution: 640x480
			interface_branding: Managed Operating System Alliance
			/{MosaSettings.OSName}
			protocol: {protocol}
			path: boot():/kernel.bin
			{(resolution == null ? string.Empty : $"resolution: {resolution}")}
			""" : $"""
			TIMEOUT={MosaSettings.BootLoaderTimeout}
			INTERFACE_RESOLUTION=640x480
			INTERFACE_BRANDING=Managed Operating System Alliance
			:{MosaSettings.OSName}
			PROTOCOL={protocol}
			KERNEL_PATH=boot:///kernel.bin
			{(resolution == null ? string.Empty : $"RESOLUTION={resolution}")}
			""");
	}

	private void CreateVMDK(string source)
		=> LaunchApplicationWithOutput(MosaSettings.QemuImgApp, $"convert -f raw -O vmdk \"{source}\" \"{MosaSettings.ImageFile}\"");

	private void CreateVDI(string source)
		=> LaunchApplicationWithOutput(MosaSettings.QemuImgApp, $"convert -f raw -O vdi \"{source}\" \"{MosaSettings.ImageFile}\"");

	private void LaunchNDISASM()
	{
		OutputStatus($"Executing NDISASM: {MosaSettings.NasmFile}");

		var startingAddress = MosaSettings.BaseAddress + MultibootHeaderLength;
		var fileOffset = Linker.BaseFileOffset + MultibootHeaderLength;
		var process = LaunchApplication(MosaSettings.NdisasmApp, $"-b 32 -o0x{startingAddress:x} -e0x{fileOffset:x} \"{MosaSettings.OutputFile}\"");
		var output = GetOutput(process);

		File.WriteAllText(MosaSettings.NasmFile, output);
	}

	private void GenerateASMFile()
	{
		OutputStatus($"Executing Reko Disassembly: {MosaSettings.AsmFile}");

		var map = new Dictionary<ulong, List<string>>();

		foreach (var symbol in Linker.Symbols)
		{
			if (!map.TryGetValue(symbol.VirtualAddress, out List<string> list))
			{
				list = new List<string>();
				map.Add(symbol.VirtualAddress, list);
			}

			list.Add(symbol.Name);
		}

		var textSection = Linker.Sections[(int)SectionKind.Text];
		var startingAddress = textSection.VirtualAddress + MultibootHeaderLength;
		var fileOffset = Linker.BaseFileOffset + MultibootHeaderLength;
		var length = textSection.Size;

		var code2 = File.ReadAllBytes(MosaSettings.OutputFile);
		var code = new byte[code2.Length];

		for (ulong i = fileOffset; i < (ulong)code2.Length; i++)
			code[i - fileOffset] = code2[i];

		var disassembler = new Disassembler.Disassembler(MosaSettings.Platform, code, startingAddress);

		using var dest = File.CreateText(MosaSettings.AsmFile);

		var instruction = disassembler.DecodeNext();
		while (instruction != null)
		{
			if (map.TryGetValue(instruction.Address, out List<string> list))
				foreach (var entry in list)
					dest.WriteLine($"; {entry}");

			dest.WriteLine(instruction.Full);

			if (instruction.Address > startingAddress + length)
				break;

			instruction = disassembler.DecodeNext();
		}
	}

	private void NotifyEvent(CompilerEvent compilerEvent, string message, int threadID)
	{
		switch (compilerEvent)
		{
			case CompilerEvent.Counter:
				{
					AddCounters(message);
					break;
				}
			case CompilerEvent.Error
				or CompilerEvent.Warning
				//or CompilerEvent.CompilerStart
				//or CompilerEvent.CompilerEnd
				//or CompilerEvent.CompilingMethodsStart
				//or CompilerEvent.CompilingMethodsCompleted
				//or CompilerEvent.InlineMethodsScheduled
				//or CompilerEvent.LinkingStart
				//or CompilerEvent.LinkingEnd
				or CompilerEvent.Diagnostic:
				{
					if (compilerEvent == CompilerEvent.Diagnostic && !MosaSettings.Diagnostic)
						return;

					OutputStatus(CompilerHooks.GetStandardNotifyEventStatus(compilerEvent, message));
					break;
				}

			case CompilerEvent.Exception:
				{
					var status = $"[Exception] {message}";

					OutputStatus(status);
					break;
				}
		}
	}
}
