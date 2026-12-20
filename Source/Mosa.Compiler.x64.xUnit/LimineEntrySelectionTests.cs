// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.x64.CompilerStages;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class LimineEntrySelectionTests
{
	private static readonly Func<MosaMethod, MosaMethod, MosaMethod> Select = typeof(LimineStage)
		.GetMethod("SelectManagedEntry", BindingFlags.NonPublic | BindingFlags.Static)
		.CreateDelegate<Func<MosaMethod, MosaMethod, MosaMethod>>();

	[Fact]
	public void SelectsEntryOnApplicationTypeRegardlessOfNames()
	{
		var fixture = new Fixture();
		var entry = fixture.AddMethod("LimineInitialize");
		var unrelated = fixture.CreateType("Unrelated");
		fixture.AddMethod("LimineInitialize", type: unrelated);

		Assert.Same(entry, Select(fixture.ApplicationEntry, fixture.Fallback));
	}

	[Fact]
	public void FallsBackOnlyWhenNoEntryIsDeclared()
	{
		var fixture = new Fixture();
		Assert.Same(fixture.Fallback, Select(fixture.ApplicationEntry, fixture.Fallback));
		Assert.Throws<InvalidOperationException>(() => Select(fixture.ApplicationEntry, null));
		Assert.Throws<InvalidOperationException>(() => Select(null, fixture.Fallback));
	}

	[Theory]
	[InlineData(false, false, false, MosaTypeCode.Void, MosaTypeCode.U8, 1)]
	[InlineData(true, true, false, MosaTypeCode.Void, MosaTypeCode.U8, 1)]
	[InlineData(true, false, true, MosaTypeCode.Void, MosaTypeCode.U8, 1)]
	[InlineData(true, false, false, MosaTypeCode.U8, MosaTypeCode.U8, 1)]
	[InlineData(true, false, false, MosaTypeCode.Void, MosaTypeCode.I8, 1)]
	[InlineData(true, false, false, MosaTypeCode.Void, MosaTypeCode.U8, 0)]
	[InlineData(true, false, false, MosaTypeCode.Void, MosaTypeCode.U8, 2)]
	public void RejectsInvalidEntry(bool isStatic, bool isAbstract, bool isGeneric, MosaTypeCode returnType, MosaTypeCode parameterType, int parameterCount)
	{
		var fixture = new Fixture();
		fixture.AddMethod("LimineInitialize", isStatic, isAbstract, isGeneric, returnType, parameterType, parameterCount);

		Assert.Throws<InvalidOperationException>(() => Select(fixture.ApplicationEntry, fixture.Fallback));
	}

	[Fact]
	public void RejectsOverloads()
	{
		var fixture = new Fixture();
		fixture.AddMethod("LimineInitialize");
		fixture.AddMethod("LimineInitialize");

		Assert.Throws<InvalidOperationException>(() => Select(fixture.ApplicationEntry, fixture.Fallback));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RejectsExternalAndInternalEntries(bool isExternal)
	{
		var fixture = new Fixture();
		var method = fixture.AddMethod("LimineInitialize");
		fixture.SetImplementationKind(method, isExternal);

		Assert.Throws<InvalidOperationException>(() => Select(fixture.ApplicationEntry, fixture.Fallback));
	}

	[Fact]
	public void RejectsEntryOnOpenGenericType()
	{
		var fixture = new Fixture();
		fixture.AddMethod("LimineInitialize");
		fixture.MakeEntryTypeGeneric();

		Assert.Throws<InvalidOperationException>(() => Select(fixture.ApplicationEntry, fixture.Fallback));
	}

	private sealed class Fixture : IMetadata, ITypeResolver
	{
		private ITypeSystemController controller;
		private MosaType entryType;

		public MosaMethod ApplicationEntry { get; }
		public MosaMethod Fallback { get; }

		public Fixture()
		{
			TypeSystem.Load(this, this);
			entryType = CreateType("DifferentApplicationName");
			ApplicationEntry = AddMethod("Main");
			Fallback = AddMethod("Fallback", type: CreateType("FallbackType"));
		}

		public MosaType CreateType(string name, MosaTypeCode code = MosaTypeCode.ReferenceType)
		{
			var type = controller.CreateType();
			using (var mutator = controller.MutateType(type))
			{
				mutator.Name = name;
				mutator.TypeCode = code;
			}
			return type;
		}

		public MosaMethod AddMethod(string name, bool isStatic = true, bool isAbstract = false, bool isGeneric = false,
			MosaTypeCode returnType = MosaTypeCode.Void, MosaTypeCode parameterType = MosaTypeCode.U8, int parameterCount = 1, MosaType type = null)
		{
			type ??= entryType;
			var method = controller.CreateMethod();
			var parameters = new List<MosaParameter>();
			for (var i = 0; i < parameterCount; i++)
			{
				var parameter = controller.CreateParameter();
				using (var mutator = controller.MutateParameter(parameter))
					mutator.ParameterType = CreateType("Parameter", parameterType);
				parameters.Add(parameter);
			}
			using (var mutator = controller.MutateMethod(method))
			{
				mutator.Name = name;
				mutator.DeclaringType = type;
				mutator.IsStatic = isStatic;
				mutator.IsAbstract = isAbstract;
				mutator.HasOpenGenericParams = isGeneric;
				mutator.Signature = new MosaMethodSignature(CreateType("Return", returnType), parameters);
			}
			using (var mutator = controller.MutateType(type))
				mutator.Methods.Add(method);
			return method;
		}

		public void SetImplementationKind(MosaMethod method, bool isExternal)
		{
			using var mutator = controller.MutateMethod(method);
			mutator.IsExternal = isExternal;
			mutator.IsInternalCall = !isExternal;
		}

		public void MakeEntryTypeGeneric()
		{
			using var mutator = controller.MutateType(entryType);
			mutator.HasOpenGenericParams = true;
		}

		public void Initialize(TypeSystem system, ITypeSystemController controller) => this.controller = controller;
		public void LoadMetadata() => controller.SetCorLib(controller.CreateModule());
		public string LookupUserString(MosaModule module, uint id) => null;
		public void AddType(Tuple<MosaModule, string> key, MosaType value) { }
		public MosaType ResolveType(MosaModule module, BuiltInType type) => controller.CreateType();
		public MosaType ResolveType(MosaModule module, MosaTypeCode type) => controller.CreateType();
		public MosaType GetTypeByName(IList<MosaModule> modules, string fullName) => null;
		public MosaType GetTypeByName(MosaModule module, string fullName) => null;
	}
}
