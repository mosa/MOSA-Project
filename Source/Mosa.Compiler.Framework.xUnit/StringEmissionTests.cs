// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class StringEmissionTests
{
	[Theory]
	[InlineData(1)]
	[InlineData(512)]
	public void RepeatedStringTokenEmitsOneImageAndOneTypeFixup(int requests)
	{
		var architecture = new Mosa.Compiler.x64.Architecture();
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		SetField(typeof(Compiler), compiler, "MosaSettings", settings);
		SetField(typeof(Compiler), compiler, "Architecture", architecture);
		SetField(typeof(Compiler), compiler, "ObjectHeaderSize", 16u);
		SetField(typeof(Compiler), compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var module = (MosaModule)RuntimeHelpers.GetUninitializedObject(typeof(MosaModule));
		SetField(typeof(MosaUnit), module, "Name", "test");
		var method = (MosaMethod)RuntimeHelpers.GetUninitializedObject(typeof(MosaMethod));
		SetField(typeof(MosaMethod), method, "Module", module);
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		SetField(typeof(MethodCompiler), methodCompiler, "Method", method);
		SetField(typeof(MethodCompiler), methodCompiler, "Linker", linker);
		var stage = new CILDecoderStage();
		const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
		typeof(BaseMethodCompilerStage).GetProperty("Compiler", flags).SetValue(stage, compiler);
		typeof(BaseMethodCompilerStage).GetProperty("Architecture", flags).SetValue(stage, architecture);
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", flags).SetValue(stage, methodCompiler);
		typeof(BaseMethodCompilerStage).GetField("ObjectHeaderSize", flags).SetValue(stage, 16u);
		var emit = typeof(CILDecoderStage).GetMethod("EmitString", flags);
		const string text = "A shared exception message";
		Parallel.For(0, requests, _ => Assert.Equal("$ldstr$test$7", emit.Invoke(stage, new object[] { text, 7u })));
		var symbol = linker.GetSymbol("$ldstr$test$7");
		var bytes = ((MemoryStream)symbol.Stream).ToArray();
		Assert.Equal(24 + text.Length * 2, bytes.Length);
		Assert.Equal(new byte[16], bytes[..16]);
		Assert.Equal((ulong)text.Length, BitConverter.ToUInt64(bytes, 16));
		Assert.Equal(Encoding.Unicode.GetBytes(text), bytes[24..]);
		var patch = Assert.Single(symbol.LinkRequests);
		Assert.Equal(1, linker.Symbols.Count(item => item.Name == "$ldstr$test$7"));
		Assert.Equal(Metadata.TypeDefinition + "System.String", patch.ReferenceSymbol.Name);
		Assert.Equal(8, patch.PatchOffset);
		Assert.Equal(64, patch.PatchBitSize);
	}

	private static void SetField(Type type, object target, string property, object value)
	{
		type.GetField($"<{property}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
	}
}
