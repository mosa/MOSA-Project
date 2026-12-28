// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework;

public struct Metadata
{
	public const string AssembliesTable = "<$>AssembliesTable";

	public const string NameString = "$Name$";

	public const string AssemblyDefinition = "$AssemblyDef$";
	public const string TypeDefinition = "$TypeDef$";
	public const string MethodDefinitionTable = "$MethodDefTable$";
	public const string MethodDefinition = "$MethodDef$";
	public const string FieldDefinition = "$FieldDef$";
	public const string FieldsTable = "$FieldsTable$";
	public const string PropertyDefinition = "$PropertyDef$";
	public const string PropertiesTable = "$PropertiesTable$";

	public const string CustomAttributesTable = "$CustomAttributesTable$";
	public const string CustomAttribute = "$CustomAttribute$";
	public const string CustomAttributeArgument = "$CustomAttributeArgument$";

	public const string InterfaceSlotTable = "$InterfaceSlotTable$";
	public const string InterfaceMethodTable = "$InterfaceMethodTable$";
	public const string InterfaceBitmap = "$InterfaceBitmap$";
	public const string VariantTypeTable = "$VariantTypeTable$";

	public const string ProtectedRegionTable = "$ProtectedRegionTable$";
	public const string ExceptionFuncletTable = "$ExceptionFuncletTable$";

	public const string GCData = "$GCData$";
	public const string SafePointTable = "$SafePointTable$";
	public const string GCStackData = "$GCStackData$";
	public const string GCStackEntry = "$GCStackEntry$";
	public const string StaticRootTable = "<$>StaticRootTable";
	public const string GCPollSiteTable = "<$>GCPollSiteTable";

	public const string MethodLookupTable = "<$>MethodLookupTable";
	public const string MethodExceptionLookupTable = "<$>MethodExceptionLookupTable";

	public const string StaticSymbolPrefix = "$static$";

	public const string BootOptions = "$BootOptions$";
}
