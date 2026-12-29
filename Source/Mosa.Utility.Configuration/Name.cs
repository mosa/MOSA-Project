// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Configuration;

public static class Name
{
	public const string AppLocation_Bochs = "AppLocation.Bochs";
	public const string AppLocation_Bochs_BIOS = "AppLocation.Bochs.BIOS";
	public const string AppLocation_Bochs_VGABIOS = "AppLocation.Bochs.VGABIOS";
	public const string AppLocation_GDB = "AppLocation.GDB";
	public const string AppLocation_Mkisofs = "AppLocation.Mkisofs";
	public const string AppLocation_Ndisasm = "AppLocation.Ndisasm";
	public const string AppLocation_QemuX86 = "AppLocation.QemuX86";
	public const string AppLocation_QemuX64 = "AppLocation.QemuX64";
	public const string AppLocation_QemuARM32 = "AppLocation.QemuARM32";
	public const string AppLocation_QemuARM64 = "AppLocation.QemuARM64";
	public const string AppLocation_QemuBIOS = "AppLocation.QemuBIOS";
	public const string AppLocation_QemuImg = "AppLocation.QemuImg";
	public const string AppLocation_VmwarePlayer = "AppLocation.VmwarePlayer";
	public const string AppLocation_VmwareWorkstation = "AppLocation.VmwareWorkstation";
	public const string AppLocation_Graphviz = "AppLocation.Graphviz";

	public const string AppLocation_QemuEDK2X86 = "AppLocation.QemuEDK2X86";
	public const string AppLocation_QemuEDK2X64 = "AppLocation.QemuEDK2X64";
	public const string AppLocation_QemuEDK2ARM32 = "AppLocation.QemuEDK2ARM32";
	public const string AppLocation_QemuEDK2ARM64 = "AppLocation.QemuEDK2ARM64";
	public const string AppLocation_VirtualBox = "AppLocation.VirtualBox";
	public const string AppLocation_UnitTestBisector = "AppLocation.UnitTestBisector";

	public const string Compiler_BaseAddress = "Compiler.BaseAddress";
	public const string Compiler_InitialStackAddress = "Compiler.InitialStackAddress";
	public const string Compiler_Binary = "Compiler.Binary";
	public const string Compiler_MethodScanner = "Compiler.MethodScanner";
	public const string Compiler_Multithreading = "Compiler.Multithreading";
	public const string Compiler_Multithreading_MaxThreads = "Compiler.Multithreading.MaxThreads";
	public const string Compiler_OutputFile = "Compiler.OutputFile";
	public const string Compiler_Platform = "Compiler.Platform";
	public const string Compiler_SourceFiles = "Compiler.SourceFiles";
	public const string Compiler_TraceLevel = "Compiler.TraceLevel";
	public const string Compiler_CpuGeneration = "Compiler.CpuGeneration";
	public const string CompilerDebug_AsmFile = "CompilerDebug.AsmFile";
	public const string CompilerDebug_CompileTimeFile = "CompilerDebug.CompileTimeFile";
	public const string CompilerDebug_DebugFile = "CompilerDebug.DebugFile";
	public const string CompilerDebug_InlinedFile = "CompilerDebug.InlinedFile";
	public const string CompilerDebug_MapFile = "CompilerDebug.MapFile";
	public const string CompilerDebug_CounterFile = "CompilerDebug.CounterFile";
	public const string CompilerDebug_NasmFile = "CompilerDebug.NasmFile";
	public const string CompilerDebug_PostLinkHashFile = "CompilerDebug.PostLinkHashFile";
	public const string CompilerDebug_PreLinkHashFile = "CompilerDebug.PreLinkHashFile";
	public const string CompilerDebug_Statistics = "CompilerDebug.Statistics";
	public const string CompilerDebug_CounterFilter = "CompilerDebug.CounterFilter";
	public const string Compiler_CheckMode = "Compiler.CheckMode";
	public const string Compiler_Diagnostic = "Compiler.Diagnostic";
	public const string Debugger_BreakpointFile = "Debugger.BreakpointFile";
	public const string Debugger_WatchFile = "Debugger.WatchFile";
	public const string DefaultFolder = "DefaultFolder";
	public const string Emulator = "Emulator";
	public const string Emulator_Cores = "Emulator.Cores";
	public const string Emulator_Display = "Emulator.Display";
	public const string Emulator_FullScreen = "Emulator.FullScreen";
	public const string Emulator_HostScreen = "Emulator.HostScreen";
	public const string Emulator_GDB = "Emulator.GDB";
	public const string Emulator_MaxRuntime = "Emulator.MaxRuntime";
	public const string Emulator_Memory = "Emulator.Memory";
	public const string Emulator_Network = "Emulator.Network";
	public const string Emulator_Serial = "Emulator.Serial";
	public const string Emulator_Serial_Host = "Emulator.Serial.Host";
	public const string Emulator_Serial_Pipe = "Emulator.Serial.Pipe";
	public const string Emulator_Serial_Port = "Emulator.Serial.Port";
	public const string Emulator_Graphics = "Emulator.Graphics";
	public const string Emulator_Acceleration = "Emulator.Acceleration";
	public const string Emulator_Machine = "Emulator.Machine";
	public const string Emulator_KernelCommandLine = "Emulator.KernelCommandLine";

	//public const string Explorer_DebugDiagnostic = "Explorer.DebugDiagnostic";
	public const string Explorer_Filter = "Explorer.Filter";

	public const string Explorer_Start = "Explorer.Start";
	public const string GDB_Host = "GDB.Host";
	public const string GDB_Port = "GDB.Port";
	public const string Image_Destination = "Image.Destination";
	public const string Image_FileSystem = "Image.FileSystem";
	public const string Image_FileSystem_RootInclude = "Image.FileSystem.RootInclude";
	public const string Image_Folder = "Image.Folder";
	public const string Image_Format = "Image.Format";
	public const string Image_ImageFile = "Image.ImageFile";
	public const string Image_Firmware = "Image.Firmware";  //
	public const string Import = "Import";
	public const string Launcher_Debugger = "Launcher.Debugger";
	public const string Launcher_Exit = "Launcher.Exit";
	public const string Launcher_GDB = "Launcher.GDB";
	public const string Launcher_Launch = "Launcher.Launch";
	public const string Launcher_PlugKernel = "Launcher.PlugKernel";
	public const string Launcher_PlugKorlib = "Launcher.PlugKorlib";
	public const string Launcher_Serial = "Launcher.Serial";
	public const string Launcher_Serial_MarkersOnly = "Launcher.Serial.MarkersOnly";
	public const string SerialDebugLog = "SerialDebugLog";
	public const string Launcher_Start = "Launcher.Start";
	public const string Launcher_Test = "Launcher.Test";
	public const string SerialValidateRules = "SerialValidateRules";
	public const string SerialValidateOnly = "SerialValidateOnly";
	public const string HardwareDebugger_Command = "HardwareDebugger.Command";
	public const string HardwareDebugger_Arguments = "HardwareDebugger.Arguments";
	public const string HardwareDebugger_Help = "HardwareDebugger.Help";
	public const string HardwareDebugger_SerialPort = "HardwareDebugger.SerialPort";
	public const string HardwareDebugger_TargetMac = "HardwareDebugger.TargetMac";
	public const string HardwareDebugger_LogFile = "HardwareDebugger.LogFile";
	public const string HardwareDebugger_ImageFile = "HardwareDebugger.ImageFile";
	public const string HardwareDebugger_Timeout = "HardwareDebugger.Timeout";
	public const string Linker_Dwarf = "Linker.Dwarf";
	public const string Linker_Format = "Linker.Format";
	public const string Linker_ShortSymbolNames = "Linker.ShortSymbolNames";
	public const string Linker_StaticRelocations = "Linker.StaticRelocations";
	public const string Linker_Symbols = "Linker.Symbols";
	public const string Multiboot_Version = "Multiboot.Version";
	public const string Multiboot_Video = "Multiboot.Video";
	public const string Multiboot_Video_Height = "Multiboot.Video.Height";
	public const string Multiboot_Video_Width = "Multiboot.Video.Width";
	public const string Optimizations_Basic = "Optimizations.Basic";
	public const string Optimizations_ScanWindow = "Optimizations.ScanWindow";
	public const string Optimizations_BitTracker = "Optimizations.BitTracker";
	public const string Optimizations_LoopRangeTracker = "Optimizations.LoopRangeTracker";
	public const string Optimizations_LoopStrengthReduction = "Optimizations.LoopStrengthReduction";
	public const string Optimizations_Devirtualization = "Optimizations.Devirtualization";
	public const string Optimizations_Inline = "Optimizations.Inline";
	public const string Optimizations_Inline_Aggressive = "Optimizations.Inline.Aggressive";
	public const string Optimizations_Inline_AggressiveMaximum = "Optimizations.Inline.AggressiveMaximum";
	public const string Optimizations_Inline_Exclude = "Optimizations.Inline.Exclude";
	public const string Optimizations_Inline_Explicit = "Optimizations.Inline.Explicit";
	public const string Optimizations_Inline_Maximum = "Optimizations.Inline.Maximum";
	public const string Optimizations_LongExpansion = "Optimizations.LongExpansion";
	public const string Optimizations_ReduceCodeSize = "Optimizations.ReduceCodeSize";
	public const string Optimizations_LoopInvariantCodeMotion = "Optimizations.LoopInvariantCodeMotion";
	public const string Optimizations_Platform = "Optimizations.Platform";
	public const string Optimizations_SCCP = "Optimizations.SCCP";
	public const string Optimizations_SSA = "Optimizations.SSA";
	public const string Optimizations_TwoPass = "Optimizations.TwoPass";
	public const string Optimizations_ValueNumbering = "Optimizations.ValueNumbering";

	public const string OS_Name = "OS.Name";
	public const string OS_BootOptions = "OS.BootOptions";
	public const string OS_UserInterface = "OS.UserInterface";

	public const string BootLoaderTimeout = "BootLoader.Timeout";

	public const string FilePostfix = "FilePostfix";
	public const string SearchPaths = "SearchPaths";
	public const string TemporaryFolder = "TemporaryFolder";

	public const string UnitTest_Connection_MaxAttempts = "UnitTest.Connection.MaxAttempts";
	public const string UnitTest_Connection_TimeOut = "UnitTest.Connection.TimeOut";
	public const string UnitTest_Filter = "UnitTest.Filter";
	public const string UnitTest_Fuzzy = "UnitTest.Fuzzy";
	public const string UnitTest_MaxErrors = "UnitTest.MaxErrors";
	public const string UnitTest_Workers = "UnitTest.Workers";
	public const string UnitTest_Bisector_Stage = "UnitTest.Bisector.Stage";
	public const string UnitTest_Bisector_Masking = "UnitTest.Bisector.Masking";
	public const string UnitTest_Bisector_Pairwise = "UnitTest.Bisector.Pairwise";
	public const string UnitTest_Bisector_DisabledTransformsFile = "UnitTest.Bisector.DisabledTransformsFile";
	public const string UnitTest_Bisector_StateFile = "UnitTest.Bisector.StateFile";
	public const string UnitTest_Bisector_Plan = "UnitTest.Bisector.Plan";
	public const string UnitTest_Bisector_ResetState = "UnitTest.Bisector.ResetState";
	public const string UnitTest_Bisector_Order = "UnitTest.Bisector.Order";
	public const string UnitTest_Bisector_Iterations = "UnitTest.Bisector.Iterations";
	public const string UnitTest_Bisector_RandomSeed = "UnitTest.Bisector.RandomSeed";
	public const string UnitTest_Bisector_WorkerIteration = "UnitTest.Bisector.WorkerIteration";
	public const string UnitTest_Bisector_Supervisor_WorkingDirectory = "UnitTest.Bisector.Supervisor.WorkingDirectory";
	public const string UnitTest_Bisector_Supervisor_MaxRestarts = "UnitTest.Bisector.Supervisor.MaxRestarts";
	public const string UnitTest_FailFast = "UnitTest.FailFast";

	public const string Image_DiskBlocks = "Image.DiskBlocks";
	public const string Image_VolumeLabel = "Image.VolumeLabel";
	//public const string Image_MasterBootRecordFile = "Image.MasterBootRecordFile";
	//public const string Image_BootBlockFile = "Image.BootBlockFile";
	//public const string Launcher_Serial_File = "Launcher.Serial_File";

	public const string X86_InterruptMethodName = "X86.InterruptMethodName";
}
