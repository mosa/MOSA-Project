// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;

namespace Mosa.Utility.SourceCodeGenerator;

public class BuildInstructionFiles : BuildBaseTemplate
{
	protected virtual string Namespace { get; }

	protected virtual string BaseInstruction { get; }

	private readonly Dictionary<string, string> EncodingTemplates = new();

	public BuildInstructionFiles(string jsonFile, string destinationPath, string @namespace, string baseInstruction)
		: base(jsonFile, destinationPath)
	{
		Namespace = @namespace;
		BaseInstruction = baseInstruction;
	}

	protected override void Iterator()
	{
		ReadEncodingTemplates();

		foreach (var entry in Entries.Instructions)
		{
			Lines.Clear();

			DestinationFile = entry.Name + ".cs";
			AddSourceHeader();
			Body(entry);
			Save();
		}
	}

	protected void ReadEncodingTemplates()
	{
		if (Entries.Encoding == null)
			return;

		foreach (var array in Entries.Encoding)
		{
			if (string.IsNullOrWhiteSpace(array))
				continue;

			var line = (string)array;

			var position = line.IndexOf('=');

			var name = line.Substring(0, position);
			var value = line.Substring(position + 1);

			EncodingTemplates.Add(name, value);
		}
	}

	protected override void Body(dynamic node = null)
	{
		//int id = Identifiers.GetInstructionID();

		Lines.AppendLine("using Mosa.Compiler.Framework;");

		if (node.ResultType != null || node.ResultType2 != null)
		{
			Lines.AppendLine("using Mosa.Compiler.MosaTypeSystem;");
		}

		Lines.AppendLine();
		Lines.AppendLine($"namespace {Namespace}.Instructions;");
		Lines.AppendLine();
		Lines.AppendLine("/// <summary>");
		Lines.Append("/// " + node.Name);

		if (!string.IsNullOrWhiteSpace(node.Description))
		{
			Lines.Append(" - " + node.Description);
		}

		Lines.AppendLine();
		Lines.AppendLine("/// </summary>");
		Lines.AppendLine("public sealed class " + node.Name + " : " + BaseInstruction);
		Lines.AppendLine("{");
		Lines.AppendLine("\tinternal " + node.Name + "()");
		Lines.AppendLine("\t\t: base(" + node.ResultCount + ", " + node.OperandCount + ")");
		Lines.AppendLine("\t{");
		Lines.AppendLine("\t}");

		var FlagsUsed = node.FlagsUsed == null ? string.Empty : node.FlagsUsed.ToUpperInvariant(); // tested_f
		var FlagsSet = node.FlagsSet == null ? string.Empty : node.FlagsSet.ToUpperInvariant(); // values_f (upper=set, lower=cleared)
		var FlagsCleared = node.FlagsCleared == null ? string.Empty : node.FlagsCleared.ToUpperInvariant(); // above
		var FlagsModified = node.FlagsModified == null ? string.Empty : node.FlagsModified.ToUpperInvariant(); // modif_f
		var FlagsUndefined = node.FlagsUndefined == null ? string.Empty : node.FlagsUndefined.ToUpperInvariant(); // undef_f

		if (node.AlternativeName != null)
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override string AlternativeName => \"" + node.AlternativeName + "\";");
		}

		if (node.FlowControl != null && node.FlowControl != "Next")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsFlowNext => false;");
		}

		if (node.FlowControl != null && node.FlowControl == "Call")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCall => true;");
		}

		if (node.FlowControl != null && node.FlowControl == "Return")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsReturn => true;");
		}

		if (node.FlowControl != null && node.FlowControl == "ConditionalBranch")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsConditionalBranch => true;");
		}

		if (node.FlowControl != null && node.FlowControl == "UnconditionalBranch")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsUnconditionalBranch => true;");
		}

		if (node.IgnoreDuringCodeGeneration != null && node.IgnoreDuringCodeGeneration == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IgnoreDuringCodeGeneration => true;");
		}

		if (node.IgnoreInstructionBasicBlockTargets != null && node.IgnoreInstructionBasicBlockTargets == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IgnoreInstructionBasicBlockTargets => true;");
		}

		if (node.VariableOperands != null && node.VariableOperands == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool HasVariableOperands => true;");
		}

		if (node.Commutative != null && node.Commutative == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCommutative => true;");
		}

		if (node.MemoryWrite != null && node.MemoryWrite == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsMemoryWrite => true;");
		}

		if (node.MemoryRead != null && node.MemoryRead == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsMemoryRead => true;");
		}

		if (node.IOOperation != null && node.IOOperation == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsIOOperation => true;");
		}

		if (node.UnspecifiedSideEffect != null && node.UnspecifiedSideEffect == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool HasUnspecifiedSideEffect => true;");
		}

		if (node.EarlyClobberResult != null && node.EarlyClobberResult == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool HasEarlyClobberResult => true;");
		}

		if (node.RequiresRegisterOperands != null && node.RequiresRegisterOperands == "true")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool RequiresRegisterOperands => true;");
		}

		//if (node.ThreeTwoAddressConversion != null && node.ThreeTwoAddressConversion == "true")
		//{
		//	Lines.AppendLine();
		//	Lines.AppendLine("\tpublic override bool ThreeTwoAddressConversion => true;");
		//}

		if (FlagsUsed.Contains("Z") || FlagsUsed == "CONDITIONAL")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsZeroFlagUsed => true;");
		}

		if (FlagsSet.Contains("Z"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsZeroFlagSet => true;");
		}

		if (FlagsCleared.Contains("Z"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsZeroFlagCleared => true;");
		}

		if (FlagsModified.Contains("Z") || FlagsSet.Contains("Z") || FlagsCleared.Contains("Z"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsZeroFlagModified => true;");
		}

		if (FlagsUndefined.Contains("Z"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsZeroFlagUnchanged => true;");
		}

		if (FlagsUndefined.Contains("Z"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsZeroFlagUndefined => true;");
		}

		if (FlagsUsed.Contains("C") || FlagsUsed == "CONDITIONAL")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCarryFlagUsed => true;");
		}

		if (FlagsSet.Contains("C"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCarryFlagSet => true;");
		}

		if (FlagsCleared.Contains("C"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCarryFlagCleared => true;");
		}

		if (FlagsModified.Contains("C") || FlagsSet.Contains("C") || FlagsCleared.Contains("C"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCarryFlagModified => true;");
		}

		if (FlagsUndefined.Contains("C"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCarryFlagUnchanged => true;");
		}

		if (FlagsUndefined.Contains("C"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsCarryFlagUndefined => true;");
		}

		if (FlagsUsed.Contains("S") || FlagsUsed.Contains("N") || FlagsUsed == "CONDITIONAL")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsSignFlagUsed => true;");
		}

		if (FlagsSet.Contains("S") || FlagsSet.Contains("N"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsSignFlagSet => true;");
		}

		if (FlagsCleared.Contains("S") || FlagsCleared.Contains("N"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsSignFlagCleared => true;");
		}

		if (FlagsModified.Contains("S") || FlagsSet.Contains("S") || FlagsCleared.Contains("S")
			|| FlagsModified.Contains("N") || FlagsSet.Contains("N") || FlagsCleared.Contains("N")
		   )
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsSignFlagModified => true;");
		}

		if (FlagsUndefined.Contains("S") || FlagsUndefined.Contains("N"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsSignFlagUnchanged => true;");
		}

		if (FlagsUndefined.Contains("S") || FlagsUndefined.Contains("N"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsSignFlagUndefined => true;");
		}

		if (FlagsUsed.Contains("O") || FlagsUsed.Contains("V") || FlagsUsed == "CONDITIONAL")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsOverflowFlagUsed => true;");
		}

		if (FlagsSet.Contains("O") || FlagsSet.Contains("V"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsOverflowFlagSet => true;");
		}

		if (FlagsCleared.Contains("O") || FlagsCleared.Contains("V"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsOverflowFlagCleared => true;");
		}

		if (FlagsModified.Contains("O") || FlagsSet.Contains("O") || FlagsCleared.Contains("O")
			|| FlagsModified.Contains("V") || FlagsSet.Contains("V") || FlagsCleared.Contains("V"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsOverflowFlagModified => true;");
		}

		if (FlagsUndefined.Contains("O") || FlagsUndefined.Contains("V"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsOverflowFlagUnchanged => true;");
		}

		if (FlagsUndefined.Contains("O") || FlagsUndefined.Contains("V"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsOverflowFlagUndefined => true;");
		}

		if (FlagsUsed.Contains("P") || FlagsUsed == "CONDITIONAL")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsParityFlagUsed => true;");
		}

		if (FlagsSet.Contains("P"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsParityFlagSet => true;");
		}

		if (FlagsCleared.Contains("P"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsParityFlagCleared => true;");
		}

		if (FlagsModified.Contains("P") || FlagsSet.Contains("P") || FlagsCleared.Contains("P"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsParityFlagModified => true;");
		}

		if (FlagsUndefined.Contains("P"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsParityFlagUnchanged => true;");
		}

		if (FlagsUndefined.Contains("P"))
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool IsParityFlagUndefined => true;");
		}

		if (FlagsUsed != null && FlagsUsed == "CONDITIONAL")
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override bool AreFlagUseConditional => true;");
		}

		if (node.StaticEmitMethod != null)
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override void Emit(Node node, OpcodeEncoder opcodeEncoder)");
			Lines.AppendLine("\t{");

			if (node.VariableOperands == null || node.VariableOperands == "false")
			{
				Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.ResultCount == DefaultResultCount);");
				Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.OperandCount == DefaultOperandCount);");
				Lines.AppendLine();
			}

			Lines.AppendLine("\t\t" + node.StaticEmitMethod.Replace("%", node.Name) + "(node, emitter);");
			Lines.AppendLine("\t}");
		}

		if (node.OpcodeEncoding != null)
		{
			Lines.AppendLine();
			Lines.AppendLine("\tpublic override void Emit(Node node, OpcodeEncoder opcodeEncoder)");
			Lines.AppendLine("\t{");

			if (node.VariableOperands == null || node.VariableOperands == "false")
			{
				Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.ResultCount == " + node.ResultCount + ");");
				Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.OperandCount == " + node.OperandCount + ");");

				if (node.ThreeTwoAddressConversion != null && node.ThreeTwoAddressConversion == "true")
				{
					Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.Result.IsPhysicalRegister);");
					Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.Operand1.IsPhysicalRegister);");
					Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(node.Result.Register == node.Operand1.Register);");
				}

				Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());");
				Lines.AppendLine();
			}

			CreateEncoding(node);

			Lines.AppendLine("\t}");
		}

		Lines.AppendLine("}");
	}

	private void CreateEncoding(dynamic node)
	{
		var first = true;
		var cond = false;

		foreach (var entry in node.OpcodeEncoding)
		{
			string end = entry.End;
			string comment = entry.Comment;

			if (first)
			{
				first = false;
			}
			else
			{
				Lines.AppendLine();
			}

			if (!String.IsNullOrEmpty(comment))
			{
				Lines.Append("\t\t // ");
				Lines.AppendLine(comment);
			}

			var condition = DecodeCondition(entry.Condition) ?? string.Empty;
			var encoding = DecodeEncoding(entry.Encoding, entry.Append, node.OpcodeEncodingAppend);

			encoding = encoding.Replace("\t", string.Empty);

			if (!String.IsNullOrEmpty(condition))
			{
				cond = true;
				EmitCondition(condition, encoding, true, 0);
			}
			else
			{
				EmitBits(encoding, 0);
			}
		}

		if (cond)
		{
			Lines.AppendLine();
			Lines.AppendLine("\t\tthrow new Common.Exceptions.CompilerException($\"Invalid Opcode: {node}\");");
		}
		else
		{
			Lines.AppendLine();
			Lines.AppendLine("\t\tSystem.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());");
		}
	}

	private string ReduceEncoding(string template)
	{
		if (string.IsNullOrWhiteSpace(template))
			return string.Empty;

		var encoding = string.Empty;

		var parts = template.Split(',');

		foreach (var p in parts)
		{
			var part = p.Trim(' ');  // trim away spaces

			if (string.IsNullOrWhiteSpace(part))
				continue;

			if (part.StartsWith("[") && part.Contains("|"))
			{
				if (string.IsNullOrEmpty(encoding))
					encoding = part;
				else
					encoding = encoding + '|' + part;

				continue;
			}
			else if (part.StartsWith("["))
			{
				// template
				var subTemplate = string.Empty;

				EncodingTemplates.TryGetValue(part, out subTemplate);

				if (!string.IsNullOrWhiteSpace(subTemplate))
				{
					if (string.IsNullOrEmpty(encoding))
						encoding = ReduceEncoding(subTemplate);
					else
						encoding = encoding + '|' + ReduceEncoding(subTemplate);
				}
				continue;
			}

			if (parts.Length == 1)
			{
				encoding = part;
			}
			else
			{
				if (!part.Contains('='))
				{
					encoding += part;
				}
				else
				{
					// substitution
					var split = part.Split('=');

					encoding = encoding.Replace('[' + split[0] + ']', split[1]);
				}
			}
		}

		Debug.Assert(!encoding.Contains('='));
		Debug.Assert(!encoding.Contains(','));

		return encoding;
	}

	private string DecodeEncoding(string opcode, string append, string append2)
	{
		if (string.IsNullOrWhiteSpace(opcode))
			return null;

		var rawEncoding = opcode.Trim();

		if (!string.IsNullOrWhiteSpace(append))
		{
			rawEncoding = rawEncoding + "," + append.Trim();
		}

		if (!string.IsNullOrWhiteSpace(append2))
		{
			rawEncoding = rawEncoding + "," + append2.Trim();
		}

		var encoding = ReduceEncoding(rawEncoding);
		return Namespace == "Mosa.Compiler.x64" ? OrderX64Prefixes(encoding) : encoding;
	}

	private static string OrderX64Prefixes(string encoding)
	{
		var steps = encoding.Split('|').ToList();
		var rex = steps.IndexOf("supress8:0x40");
		if (rex < 0)
			return encoding;

		// REX follows legacy prefixes and precedes the 0F opcode escape.
		if (rex > 0 && steps[rex - 1] is "0x0F" or "00001111" or "0b00001111")
		{
			var escape = steps[rex - 1];
			steps.RemoveAt(rex - 1);
			rex--;
			steps.Insert(rex + 6, escape);
		}

		var opcode = rex + 6;
		if (opcode < steps.Count && steps[opcode] is
			"0x66" or "01100110" or "0b01100110" or
			"0xF2" or "11110010" or "0b11110010" or
			"0xF3" or "11110011" or "0b11110011")
		{
			var prefix = steps[opcode];
			steps.RemoveAt(opcode);
			steps.Insert(rex, prefix);
		}

		return string.Join('|', steps);
	}

	private string DecodeCondition(string condition)
	{
		if (string.IsNullOrWhiteSpace(condition))
			return null;

		var expression = string.Empty;

		var parts = condition.Split(']');
		for (var i = 0; i < parts.Length; i++)
		{
			var part = parts[i];
			var normalized = part.Replace(" ", string.Empty).TrimStart('[').ToLowerInvariant();

			if (string.IsNullOrWhiteSpace(normalized))
				continue;

			var subparts = normalized.Split(':');

			var partexpression = string.Empty;

			foreach (var subpart in subparts)
			{
				var operand = string.Empty;

				if (string.IsNullOrEmpty(subpart))
					continue;

				if (subpart.StartsWith("#"))
					continue;

				var opp = subpart.StartsWith("!");

				var subpart2 = opp ? subpart.Substring(1) : subpart;

				operand = i switch
				{
					0 => "Operand1",
					1 => "Operand2",
					2 => "Operand3",
					3 => "Operand4",
					4 => "Operand5",
					_ => $"GetOperand({i})"
				};

				var cond1 = string.Empty;
				var cond2 = string.Empty;
				var cond3 = string.Empty;

				switch (subpart2.ToLowerInvariant())
				{
					case "skip": continue;
					case "ignore": continue;
					case "register": cond1 = ".IsPhysicalRegister"; break;
					case "sameasresult": cond1 = ".IsPhysicalRegister"; cond2 = ".Register == node.Result.Register"; break;
					case "floatregister": cond1 = ".IsFloatingPointRegister"; break;
					case "a32vfpbase": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && !node." + operand + ".IsFloatingPoint && node." + operand + ".Register.RegisterCode < 15"; break;
					case "a32vfpdata": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".Register.RegisterCode < 16"; break;
					case "a32vfpload": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && !node." + operand + ".IsFloatingPoint && node." + operand + ".Register.RegisterCode < 15 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.Register.RegisterCode < 16"; break;
					case "gpr": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && (node." + operand + ".IsInt64 || node." + operand + ".IsManagedPointer || node." + operand + ".IsObject)"; break;
					case "gpr32nosp": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".IsInt32 && node." + operand + ".Register.RegisterCode != 31"; break;
					case "gpr64nosp": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".IsInt64 && node." + operand + ".Register.RegisterCode != 31"; break;
					case "gpr64result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".IsInt64 && node." + operand + ".Register.RegisterCode != 31 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.IsInt64 && node.Result.Register.RegisterCode != 31"; break;
					case "gpr64orobjectresult": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && (node." + operand + ".IsInt64 || node." + operand + ".IsManagedPointer || node." + operand + ".IsObject) && node." + operand + ".Register.RegisterCode != 31 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && (node.Result.IsInt64 || node.Result.IsManagedPointer || node.Result.IsObject) && node.Result.Register.RegisterCode != 31"; break;
					case "gpr32result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".IsInt32 && node." + operand + ".Register.RegisterCode != 31 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.IsInt32 && node.Result.Register.RegisterCode != 31"; break;
					case "gprpair32result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && (node." + operand + ".IsInt64 || node." + operand + ".IsManagedPointer || node." + operand + ".IsObject) && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.IsInt32 && node.Result.Register.RegisterCode != 31 && node.Result2.IsPhysicalRegister && node.Result2.Register.IsInteger && node.Result2.IsInt32 && node.Result2.Register.RegisterCode != 31 && node.Result.Register != node.Result2.Register"; break;
					case "gprpair64result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && (node." + operand + ".IsInt64 || node." + operand + ".IsManagedPointer || node." + operand + ".IsObject) && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.IsInt64 && node.Result.Register.RegisterCode != 31 && node.Result2.IsPhysicalRegister && node.Result2.Register.IsInteger && node.Result2.IsInt64 && node.Result2.Register.RegisterCode != 31 && node.Result.Register != node.Result2.Register"; break;
					case "resultgpr64nosp": operand = "Result"; cond1 = ".IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.IsInt64 && node.Result.Register.RegisterCode != 31"; break;
					case "fp32": cond1 = ".IsFloatingPointRegister"; cond2 = ".Register.IsFloatingPoint"; cond3 = ".IsR4"; break;
					case "fp64": cond1 = ".IsFloatingPointRegister"; cond2 = ".Register.IsFloatingPoint"; cond3 = ".IsR8"; break;
					case "fp32result": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR4 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR4"; break;
					case "fp64result": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR8 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR8"; break;
					case "fp32tofp64": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR4 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR8"; break;
					case "fp64tofp32": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR8 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR4"; break;
					case "gprfp32result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && (node." + operand + ".IsInt64 || node." + operand + ".IsManagedPointer || node." + operand + ".IsObject) && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR4"; break;
					case "gprfp64result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && (node." + operand + ".IsInt64 || node." + operand + ".IsManagedPointer || node." + operand + ".IsObject) && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR8"; break;
					case "int32fpresult": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".Register.RegisterCode != 31 && node." + operand + ".IsInt32 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR4"; break;
					case "int32fp64result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".Register.RegisterCode != 31 && node." + operand + ".IsInt32 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR8"; break;
					case "int64fpresult": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".Register.RegisterCode != 31 && node." + operand + ".IsInt64 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR8"; break;
					case "int64fp32result": cond1 = ".IsPhysicalRegister && node." + operand + ".Register.IsInteger && node." + operand + ".Register.RegisterCode != 31 && node." + operand + ".IsInt64 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR4"; break;
					case "fp32intresult": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR4 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.Register.RegisterCode != 31 && node.Result.IsInt32"; break;
					case "fp32int64result": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR4 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.Register.RegisterCode != 31 && node.Result.IsInt64"; break;
					case "fp64int32result": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR8 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.Register.RegisterCode != 31 && node.Result.IsInt32"; break;
					case "fp64intresult": cond1 = ".IsFloatingPointRegister && node." + operand + ".Register.IsFloatingPoint && node." + operand + ".IsR8 && node.Result.IsPhysicalRegister && node.Result.Register.IsInteger && node.Result.Register.RegisterCode != 31 && node.Result.IsInt64"; break;
					case "imm8fp32result": cond1 = ".IsResolvedConstant && node." + operand + ".IsInt32 && node." + operand + ".ConstantUnsigned64 <= 255 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR4"; break;
					case "imm8fp64result": cond1 = ".IsResolvedConstant && node." + operand + ".IsInt32 && node." + operand + ".ConstantUnsigned64 <= 255 && node.Result.IsFloatingPointRegister && node.Result.Register.IsFloatingPoint && node.Result.IsR8"; break;
					case "constant": cond1 = ".IsConstant"; break;
					case "resolvedconstant": cond1 = ".IsResolvedConstant"; break;
					case "resolvedstack": cond1 = ".IsOnStack"; cond2 = ".IsResolvedConstant"; break;
					case "unresolvedconstant": cond1 = ".IsUnresolvedConstant"; break;
					case "unresolvedsymbol": cond1 = ".IsUnresolvedConstant && (node." + operand + ".IsLabel || node." + operand + ".IsStaticField)"; break;
					case "eax": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 0"; break;
					case "ecx": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 1"; break;
					case "xgetbv": cond1 = ".IsPhysicalRegister && node." + operand + ".IsInt32 && node." + operand + ".Register.RegisterCode == 1 && node.Result.IsPhysicalRegister && node.Result.IsInt32 && node.Result.Register.RegisterCode == 0 && node.Result2.IsPhysicalRegister && node.Result2.IsInt32 && node.Result2.Register.RegisterCode == 2"; break;
					case "edx": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 2"; break;
					case "ebx": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 3"; break;
					case "esp": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 4"; break;
					case "notesp": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode != 4"; break;
					case "ebp": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 5"; break;
					case "esi": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 6"; break;
					case "edi": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 7"; break;
					case "rsp": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 4"; break;
					case "rbp": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode == 5"; break;
					case "base4": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode % 8 == 4"; break;
					case "base5": cond1 = ".IsPhysicalRegister"; cond2 = ".Register.RegisterCode % 8 == 5"; break;
					case "zero":
					case "0": cond1 = ".IsConstantZero"; break;
					case "one":
					case "1": cond1 = ".IsConstantOne"; break;
					case "constant_imm8": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantSigned32 >= " + sbyte.MinValue; cond3 = ".ConstantSigned32 <= " + sbyte.MaxValue; break;
					case "constant_imm9": cond1 = ".IsResolvedConstant && (node." + operand + ".IsInteger || node." + operand + ".IsOnStack) && (node." + operand + ".IsInt32 ? node." + operand + ".ConstantSigned32 : node." + operand + ".ConstantSigned64) is >= -256 and <= 255"; break;
					case "vfpoffset": cond1 = ".IsResolvedConstant && ARMHelper.IsVfpOffset(node." + operand + ")"; break;
					case "constant_pair32": cond1 = ".IsResolvedConstant && node." + operand + ".IsInteger && (node." + operand + ".IsInt32 ? node." + operand + ".ConstantSigned32 : node." + operand + ".ConstantSigned64) is >= -256 and <= 252 && node." + operand + ".ConstantUnsigned64 % 4 == 0"; break;
					case "constant_pair64": cond1 = ".IsResolvedConstant && node." + operand + ".IsInteger && (node." + operand + ".IsInt32 ? node." + operand + ".ConstantSigned32 : node." + operand + ".ConstantSigned64) is >= -512 and <= 504 && node." + operand + ".ConstantUnsigned64 % 8 == 0"; break;
					case "constant_imm12": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantSigned32 >= " + (short.MinValue >> 4); cond3 = ".ConstantSigned32 <= " + (short.MaxValue >> 4); break;
					case "constant_imm16": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantSigned32 >= " + short.MinValue; cond3 = ".ConstantSigned32 <= " + short.MaxValue; break;
					case "constant_imm32": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantSigned32 >= " + int.MinValue; cond3 = ".ConstantSigned32 <= " + int.MaxValue; break;
					case "constant_imm8u": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 0"; cond3 = ".ConstantUnsigned32 <= " + byte.MaxValue; break;
					case "constant_imm12u": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned64 <= 4095"; break;
					case "constant_imm12shift12": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned64 % 4096 == 0"; cond3 = ".ConstantUnsigned64 <= 16773120"; break;
					case "constant_imm12s1": cond1 = ".IsResolvedConstant && (node." + operand + ".IsInteger || node." + operand + ".IsOnStack)"; cond2 = ".ConstantUnsigned64 % 2 == 0"; cond3 = ".ConstantUnsigned64 <= 8190"; break;
					case "constant_imm12s2": cond1 = ".IsResolvedConstant && (node." + operand + ".IsInteger || node." + operand + ".IsOnStack)"; cond2 = ".ConstantUnsigned64 % 4 == 0"; cond3 = ".ConstantUnsigned64 <= 16380"; break;
					case "constant_imm12s3": cond1 = ".IsResolvedConstant && (node." + operand + ".IsInteger || node." + operand + ".IsOnStack)"; cond2 = ".ConstantUnsigned64 % 8 == 0"; cond3 = ".ConstantUnsigned64 <= 32760"; break;
					case "constant_0to31": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned64 <= 31"; break;
					case "constant_0to63": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned64 <= 63"; break;
					case "constant_imm16u": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned64 <= " + ushort.MaxValue; break;
					case "constant_imm24u": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 0"; cond3 = ".ConstantUnsigned32 <= 0xFFFFFF"; break;
					case "constant_imm4u": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 0"; cond3 = ".ConstantUnsigned32 <= 15"; break;
					case "constant_imm32u": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 0"; cond3 = ".ConstantUnsigned32 <= " + uint.MaxValue; break;
					case "constant_1to4": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 1"; cond3 = ".ConstantUnsigned32 <= 4"; break;
					case "constant_1to8": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 1"; cond3 = ".ConstantUnsigned32 <= 8"; break;
					case "constant_0or1": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 0"; cond3 = ".ConstantUnsigned32 <= 1"; break;
					case "boolean": cond1 = ".IsResolvedConstant"; cond2 = ".ConstantUnsigned32 >= 0"; cond3 = ".ConstantUnsigned32 <= 1"; break;
				}

				var subexpression = $"node.{operand}{cond1}";

				if (!string.IsNullOrWhiteSpace(cond3))
				{
					subexpression = $"{subexpression} && node.{operand}{cond2} && node.{operand}{cond3}";
				}
				else if (!string.IsNullOrWhiteSpace(cond2))
				{
					subexpression = $"{subexpression} && node.{operand}{cond2}";
				}

				if (opp)
				{
					subexpression = $"!{subexpression}";
				}

				partexpression = subexpression;
			}

			if (string.IsNullOrWhiteSpace(expression))
			{
				expression = partexpression;
			}
			else
			{
				expression = $"{expression} && {partexpression}";
			}
		}

		return expression;
	}

	private void EmitCondition(string condition, string encoding, bool end, int index = 0)
	{
		var tabs = "\t\t\t\t\t\t\t\t\t".Substring(0, index + 2);
		Lines.Append(tabs);

		Lines.AppendLine($"if ({condition})");

		Lines.Append(tabs);
		Lines.AppendLine("{");

		EmitBits(encoding, index + 1);

		if (end)
		{
			Lines.AppendLine();
			Lines.Append(tabs);
			Lines.AppendLine("\tSystem.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());");
			Lines.Append(tabs);
			Lines.AppendLine("\treturn;");
		}

		Lines.Append(tabs);
		Lines.AppendLine("}");
	}

	private void EmitBits(string bits, int index = 0)
	{
		var steps = bits.Split('|');
		var tabs = "\t\t\t\t\t\t\t\t\t".Substring(0, index + 2);
		var start = Lines.Length;

		foreach (var s in steps)
		{
			if (string.IsNullOrWhiteSpace(s))
				continue;

			if (s.StartsWith("[")) // ignore these
				continue;

			if (s.StartsWith("0x") | s.StartsWith("x"))
			{
				// hex
				var hex = s.StartsWith("x") ? s.Substring(1) : s.Substring(2);

				Lines.Append(tabs);

				switch (hex.Length)
				{
					case 1:
						Lines.AppendLine("opcodeEncoder.Append4Bits(0x" + hex + ");");
						break;

					case 2:
						Lines.AppendLine("opcodeEncoder.Append8Bits(0x" + hex + ");");
						break;

					case 3:
						Lines.AppendLine("opcodeEncoder.Append8Bits(0x" + hex.Substring(0, 2) + ");");
						Lines.Append(tabs);
						Lines.AppendLine("opcodeEncoder.Append4Bits(0x" + hex.Substring(1) + ");");
						break;

					case 4:
						Lines.AppendLine("opcodeEncoder.AppendShort(0x" + hex + ");");
						break;

					case 5:
						Lines.AppendLine("opcodeEncoder.AppendShort(0x" + hex.Substring(0, 4) + ");");
						Lines.Append(tabs);
						Lines.AppendLine("opcodeEncoder.Append4Bits(0x" + hex.Substring(5) + ");");
						break;

					case 8:
						Lines.AppendLine("opcodeEncoder.Append32Bits(0x" + hex + ");");
						break;

					default: throw new Exception("ERROR!");
				}
			}
			else if (s.StartsWith("0b") | s.StartsWith("b") | s.StartsWith("0") | s.StartsWith("1"))
			{
				// binary
				var binary = s;

				if (binary.StartsWith("0b"))
					binary = s.Substring(2);

				if (binary.StartsWith("b"))
					binary = s.Substring(1);

				Lines.Append(tabs);

				switch (binary.Length)
				{
					case 1:
						Lines.AppendLine($"opcodeEncoder.Append1Bit(0b{binary});");
						break;

					case 2:
						Lines.AppendLine($"opcodeEncoder.Append2Bits(0b{binary});");
						break;

					case 3:
						Lines.AppendLine($"opcodeEncoder.Append3Bits(0b{binary});");
						break;

					case 4:
						Lines.AppendLine($"opcodeEncoder.Append4Bits(0b{binary});");
						break;

					case 5:
						Lines.AppendLine($"opcodeEncoder.Append4Bits(0b{binary[..4]});");
						Lines.Append(tabs);
						Lines.AppendLine($"opcodeEncoder.Append1Bit(0b{binary[4..]});");
						break;

					case 6:
						Lines.AppendLine($"opcodeEncoder.Append4Bits(0b{binary[..4]});");
						Lines.Append(tabs);
						Lines.AppendLine($"opcodeEncoder.Append2Bits(0b{binary[4..]});");
						break;

					case 7:
						Lines.AppendLine($"opcodeEncoder.Append4Bits(0b{binary[..4]});");
						Lines.Append(tabs);
						Lines.AppendLine($"opcodeEncoder.Append3Bits(0b{binary[4..]});");
						break;

					case 8:
						Lines.AppendLine($"opcodeEncoder.Append8Bits(0b{binary[..8]});");
						break;

					case 12:
						Lines.AppendLine($"opcodeEncoder.Append12Bits(0b{binary[..12]});");
						break;

					case 13:
						Lines.AppendLine($"opcodeEncoder.Append8Bits(0b{binary[..8]});");
						Lines.Append(tabs);
						Lines.AppendLine($"opcodeEncoder.Append5Bits(0b{binary[8..]});");
						break;

					case 14:
						Lines.AppendLine($"opcodeEncoder.Append14Bits(0b{binary[..14]});");
						break;

					case 32:
						Lines.AppendLine($"opcodeEncoder.Append32Bits(0b{binary[..32]});");
						break;

					default: throw new Exception("ERROR!");
				}
			}
			else
			{
				if (s.StartsWith("riscv:"))
				{
					var fields = s.Split(':');
					if (fields.Length is not (5 or 6) || !Enum.TryParse<RISCV64Format>(fields[1], out var format))
						throw new Exception($"Invalid RISC-V encoding directive: {s}");
					var roundingMode = fields.Length == 6 ? $", {fields[5]}" : string.Empty;
					Lines.Append(tabs);
					Lines.AppendLine($"RISCV64Instruction.Emit(node, opcodeEncoder, RISCV64Format.{format}, {fields[2]}, {fields[3]}, {fields[4]}{roundingMode});");
					continue;
				}

				var parts = s.Split(':');

				var code = string.Empty;
				var postcode = string.Empty;
				var postparam = string.Empty;

				GetCodes(parts[0], ref code, ref postcode, ref postparam);

				var operand = parts.Length > 1 ? GetOperand(parts[1]) : string.Empty;
				var operand2 = parts.Length > 2 ? GetOperand(parts[2]) : null;

				Lines.Append(tabs);

				if (operand2 == null)
				{
					Lines.AppendLine($"opcodeEncoder.{code}({operand}{postcode}{postparam});");
				}
				else
				{
					Lines.AppendLine($"opcodeEncoder.{code}({operand}{postcode}{postparam}, {operand2});");
				}
			}
		}

		var emitted = Lines.ToString(start, Lines.Length - start);
		Lines.Length = start;
		Lines.Append(OpcodeAppendCombiner.Combine(emitted));
	}

	private static void GetCodes(string part, ref string code, ref string postcode, ref string postparam)
	{
		postcode = string.Empty;
		postparam = string.Empty;

		switch (part)
		{
			case "reg1": code = "Append1Bits"; postcode = ".Register.RegisterCode"; return;
			case "reg3": code = "Append3Bits"; postcode = ".Register.RegisterCode"; return;
			case "reg4": code = "Append4Bits"; postcode = ".Register.RegisterCode"; return;
			case "reg5": code = "Append5Bits"; postcode = ".Register.RegisterCode"; return;
			case "reg6": code = "Append6Bits"; postcode = ".Register.RegisterCode"; return;
			case "reg4x": code = "Append1Bit"; postcode = ".Register.RegisterCode >> 3"; return;
			case "reg4xnot": code = "Append1BitNot"; postcode = ".Register.RegisterCode >> 3"; return;
			case "reg1not": code = "Append1BitsNot"; postcode = ".Register.RegisterCode"; return;
			case "reg3not": code = "Append3BitsNot"; postcode = ".Register.RegisterCode"; return;
			case "reg4not": code = "Append4BitsNot"; postcode = ".Register.RegisterCode"; return;
			case "reg3s1": code = "Append3Bits"; postcode = ".Register.RegisterCode >> 1"; return;
			case "reg16pow2": code = "Append16Bits(ToPower2"; postcode = ".Register.RegisterCode)"; return;

			case "int8": code = "AppendInteger8"; return;
			case "int16": code = "AppendInteger16"; return;
			case "int32": code = "AppendInteger32"; return;
			case "int64": code = "AppendInteger64"; return;

			case "imm1": code = "Append1BitImmediate"; return;
			case "imm2": code = "Append2BitImmediate"; return;
			case "imm3": code = "Append3BitImmediate"; return;
			case "imm4": code = "Append4BitImmediate"; return;
			case "imm5": code = "Append5BitImmediate"; return;
			case "imm6": code = "Append6BitImmediate"; return;
			case "imm7": code = "Append7BitImmediate"; return;
			case "imm7s2": code = "Append7BitImmediate"; postparam = ", 2"; return;
			case "imm7s3": code = "Append7BitImmediate"; postparam = ", 3"; return;
			case "imm8": code = "Append8BitImmediate"; return;
			case "vfpimm8": code = "Append8Bits(ARMHelper.GetVfpImmediate"; postcode = ")"; return;
			case "vfpup": code = "Append1Bit"; postcode = ".ConstantSigned32 >= 0 ? 1 : 0"; return;
			case "imm9": code = "Append9BitImmediate"; return;
			case "imm12": code = "Append12BitImmediate"; return;
			case "imm12s12": code = "Append12BitImmediate"; postparam = ", 12"; return;
			case "imm12s1": code = "Append12BitImmediate"; postparam = ", 1"; return;
			case "imm12s2": code = "Append12BitImmediate"; postparam = ", 2"; return;
			case "imm12s3": code = "Append12BitImmediate"; postparam = ", 3"; return;
			case "logicalimm32": code = "AppendLogicalImmediate32"; return;
			case "logicalimm64": code = "AppendLogicalImmediate64"; return;
			case "logicalimmnot32": code = "AppendLogicalImmediateNot32"; return;
			case "logicalimmnot64": code = "AppendLogicalImmediateNot64"; return;
			case "immr_lsl32": code = "AppendLSLImmediateR32"; return;
			case "imms_lsl32": code = "AppendLSLImmediateS32"; return;
			case "immr_lsl64": code = "AppendLSLImmediateR64"; return;
			case "imms_lsl64": code = "AppendLSLImmediateS64"; return;
			case "imm16": code = "Append16BitImmediate"; return;
			case "imm16s16": code = "Append16BitImmediate"; postparam = ", 16"; return;
			case "imm16s32": code = "Append16BitImmediate"; postparam = ", 32"; return;
			case "imm16s48": code = "Append16BitImmediate"; postparam = ", 48"; return;
			case "imm24": code = "Append24BitImmediate"; return;
			case "imm32": code = "Append32BitImmediate"; return;
			case "imm64": code = "Append64BitImmediate"; return;

			//case "imm1": code = "AppendNBitImmediate"; postparam = ", 1, 0"; return;
			//case "imm2": code = "AppendNBitImmediate"; postparam = ", 2, 0"; return;
			//case "imm3": code = "AppendNBitImmediate"; postparam = ", 3, 0"; return;
			//case "imm4": code = "AppendNBitImmediate"; postparam = ", 4, 0"; return;
			//case "imm5": code = "AppendNBitImmediate"; postparam = ", 5, 0"; return;
			//case "imm6": code = "AppendNBitImmediate"; postparam = ", 6, 0"; return;
			//case "imm7": code = "AppendNBitImmediate"; postparam = ", 7, 0"; return;
			//case "imm8": code = "AppendNBitImmediate"; postparam = ", 8, 0"; return;
			//case "imm12": code = "AppendNBitImmediate"; postparam = ", 12, 0"; return;
			//case "imm16": code = "AppendNBitImmediate"; postparam = ", 16, 0"; return;
			//case "imm32": code = "AppendNBitImmediate"; postparam = ", 32, 0"; return;
			//case "imm64": code = "AppendNBitImmediate"; postparam = ", 64, 0"; return;

			case "imm2scale": code = "Append2BitScale"; return;
			case "imm32+": code = "AppendInteger32WithOffset"; return;

			case "imm4s4": code = "Append4BitImmediate"; postparam = ", 4"; return;
			case "imm4s12": code = "Append4BitImmediate"; postparam = ", 12"; return;
			case "imm4s28": code = "Append4BitImmediate"; postparam = ", 28"; return;
			case "imm12s4": code = "Append12BitImmediate"; postparam = ", 4"; return;
			case "imm12s16": code = "Append12BitImmediate"; postparam = ", 16"; return;

			//case "imm4s4": code = "AppendNBitImmediate"; postparam = ", 4, 4"; return;
			//case "imm4s12": code = "AppendNBitImmediate"; postparam = ", 4, 12"; return;
			//case "imm4s28": code = "AppendNBitImmediate"; postparam = ", 4, 28"; return;
			//case "imm12s16": code = "AppendNBitImmediate"; postparam = ", 12, 16"; return;

			case "rel24": code = "EmitRelative24"; return;
			case "rel24x4": code = "EmitRelative24x4"; return;
			case "rel26": code = "EmitRelative26"; return;
			case "rel26x4": code = "EmitRelative26x4"; return;
			case "rel19x4": code = "EmitRelative19x4"; return;
			case "rel32": code = "EmitRelative32"; return;
			case "rel64": code = "EmitRelative64"; return;

			case "forward32": code = "EmitForward32"; return;
			case "supress8": code = "SuppressByte"; return;
			case "conditional": code = "Append4Bits"; postcode = "GetConditionCode(node.ConditionCode)"; return;
			case "conditionalnot": code = "Append4Bits"; postcode = "GetConditionCode(node.ConditionCode.GetOpposite())"; return;
			case "setflag": code = "Append1Bit"; postcode = ".IsSetFlags ? 1 : 0"; return;
			case "updir": code = "Append1Bit"; postcode = ".IsUpDirection ? 1 : 0"; return;
			case "downdir": code = "Append1Bit"; postcode = ".IsDownDirection ? 1 : 0"; return;
			case "writeback": code = "Append1Bit"; postcode = ".IsWriteback ? 1 : 0"; return;
			case "prefixadd": code = "Append1Bit"; postcode = ".IsPrefixAdd ? 1 : 0"; return;
			case "fp": code = "Append1Bit"; postcode = ".IsR4 ? 0 : 1"; return;
			case "int": code = "Append1Bit"; postcode = ".IsInteger ? 1 : 0"; return;
			case "float": code = "Append1Bit"; postcode = ".IsFloatingPoint ? 1 : 0"; return;

			case "": return;

			default: break;
		}

		if (part.StartsWith("reg("))
		{
			var open = part.IndexOf('(');
			var comma = part.IndexOf('-');
			var closed = part.IndexOf(')');

			if (open >= 0)
			{
				var start = Convert.ToInt32(part.Substring(open + 1, comma - open - 1).Trim());
				var end = comma < 0 ? start : Convert.ToInt32(part.Substring(comma + 1, closed - comma - 1).Trim());
				var length = end - start + 1;

				if (start == 0)
				{
					postcode = $".Register.RegisterCode) & 0x{"111111111111111111111111111111"[..length]}";
				}
				else
				{
					postcode = $".Register.RegisterCode >> {start}) & 0x{"111111111111111111111111111111"[..length]}";
				}

				switch (length)
				{
					case 1: code = "Append1Bit("; break;
					case 2: code = "Append2Bits("; break;
					case 3: code = "Append3Bits("; break;
					case 4: code = "Append4Bits("; break;
					case 5: code = "Append5Bits("; break;
					case 6: code = "Append6Bits("; break;
					case 7: code = "Append7Bits("; break;
					case 8: code = "Append8Bits("; break;
					default: code = "AppendBits("; postcode += ", " + length; break;
				}

				return;
			}
		}

		throw new Exception("ERROR!");
	}

	private static string GetOperand(string part)
	{
		return part switch
		{
			"o1" => "node.Operand1",
			"o2" => "node.Operand2",
			"o3" => "node.Operand3",
			"o4" => "node.Operand4",
			"o5" => "node.Operand5",
			"o6" => "node.GetOperand(5)",
			"r" => "node.Result",
			"r1" => "node.Result",
			"r2" => "node.Result2",
			"label" => "node.BranchTarget1.Label",
			"status" => "node",
			_ => part
		};
	}
}
