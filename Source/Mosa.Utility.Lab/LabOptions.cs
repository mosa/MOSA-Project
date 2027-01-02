// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

public sealed record LabOptions(
	string Home,
	int Port,
	string BindAddress,
	string ScriptPath,
	bool Automated,
	IReadOnlyDictionary<string, string> ScriptVariables = null,
	bool NoTemplateLibrary = false,
	bool LaunchConsole = false,
	bool NoAutorun = false,
	bool NoPowerRegistry = false,
	bool PowerRegistry = false);
