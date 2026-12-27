// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework;

/// <summary>
/// Performs memory layout of a type for compilation.
/// </summary>
public class MosaTypeLayout
{
	#region Data Members

	/// <summary>
	/// Holds a set of types
	/// </summary>
	private readonly HashSet<MosaType> resolvedTypes = new HashSet<MosaType>();

	/// <summary>
	/// Holds a list of interfaces
	/// </summary>
	private readonly List<MosaType> interfaces = new List<MosaType>();

	/// <summary>
	/// Holds the method table slot index
	/// </summary>
	private readonly Dictionary<MosaMethod, uint> methodSlots = new Dictionary<MosaMethod, uint>();

	/// <summary>
	/// Holds the slot value for each interface
	/// </summary>
	private readonly Dictionary<MosaType, uint> interfaceSlots = new Dictionary<MosaType, uint>();

	/// <summary>
	/// Holds every closed interface in the type system, grouped by its open generic definition.
	/// Used to discover the variance-closed interfaces a type satisfies.
	/// </summary>
	private readonly Dictionary<string, List<MosaType>> interfacesByDefinition = new Dictionary<string, List<MosaType>>();

	/// <summary>
	/// Holds every closed delegate type in the type system, grouped by its open generic definition.
	/// </summary>
	private readonly Dictionary<string, List<MosaType>> delegateTypesByDefinition = new Dictionary<string, List<MosaType>>();

	/// <summary>
	/// Holds every single-dimensional array type in the type system, grouped by element type name.
	/// </summary>
	private readonly Dictionary<string, List<MosaType>> szArrayTypesByElementType = new Dictionary<string, List<MosaType>>();

	/// <summary>
	/// Holds the size of each type
	/// </summary>
	private readonly Dictionary<MosaType, uint> typeLayoutSize = new Dictionary<MosaType, uint>();

	/// <summary>
	/// Holds the size of each field
	/// </summary>
	private readonly Dictionary<MosaField, uint> fieldSizes = new Dictionary<MosaField, uint>();

	/// <summary>
	/// Holds the offset for each field
	/// </summary>
	private readonly Dictionary<MosaField, uint> fieldOffsets = new Dictionary<MosaField, uint>();

	/// <summary>
	/// Holds a list of methods for each type
	/// </summary>
	private readonly Dictionary<MosaType, List<MosaMethod>> typeMethodTables = new Dictionary<MosaType, List<MosaMethod>>();

	/// <summary>
	/// The parameter stack size
	/// </summary>
	private readonly Dictionary<MosaMethod, MethodInfo> methodData = new Dictionary<MosaMethod, MethodInfo>();

	/// <summary>
	/// The overridden methods
	/// </summary>
	private readonly HashSet<MosaMethod> overriddenMethods = new HashSet<MosaMethod>();

	/// <summary>
	/// The derived children of the base type
	/// </summary>
	private readonly Dictionary<MosaType, List<MosaType>> derivedTypes = new Dictionary<MosaType, List<MosaType>>();

	private readonly object _lock = new object();

	#endregion Data Members

	#region Nested Class

	public class MethodInfo
	{
		public bool HasThis { get; set; }

		public int ReturnSize { get; set; }

		public bool ReturnInRegister { get; set; }

		public int ParameterStackSize { get; set; }

		public List<uint> ParameterOffsets { get; set; }

		public List<uint> ParameterSizes { get; set; }

		public int ParameterCount => ParameterSizes.Count;
	}

	#endregion Nested Class

	#region Properties

	/// <summary>
	/// Gets the type system associated with this instance.
	/// </summary>
	/// <value>The type system.</value>
	public TypeSystem TypeSystem { get; }

	public bool Is32BitPlatform { get; }

	/// <summary>
	/// Gets the size of the native pointer.
	/// </summary>
	/// <value>The size of the native pointer.</value>
	public uint NativePointerSize { get; }

	/// <summary>
	/// Gets the native pointer alignment.
	/// </summary>
	/// <value>The native pointer alignment.</value>
	public uint NativePointerAlignment { get; }

	/// <summary>
	/// Get a list of interfaces
	/// </summary>
	/// <value>
	/// The interfaces.
	/// </value>
	public IList<MosaType> Interfaces
	{
		get
		{
			lock (_lock)
			{
				return interfaces.ToArray();
			}
		}
	}

	#endregion Properties

	/// <summary>
	/// Initializes a new instance of the <see cref="MosaTypeLayout" /> class.
	/// </summary>
	/// <param name="typeSystem">The type system.</param>
	/// <param name="nativePointerSize">Size of the native pointer.</param>
	/// <param name="nativePointerAlignment">The native pointer alignment.</param>
	public MosaTypeLayout(TypeSystem typeSystem, bool is32BitPlatform, uint nativePointerSize, uint nativePointerAlignment)
	{
		Debug.Assert(nativePointerSize is 4 or 8);

		TypeSystem = typeSystem;
		Is32BitPlatform = is32BitPlatform;

		NativePointerAlignment = nativePointerAlignment;
		NativePointerSize = nativePointerSize;

		ResolveLayouts();
	}

	#region Public Methods

	/// <summary>
	/// Gets the method slot number
	/// </summary>
	/// <param name="method">The method.</param>
	/// <returns></returns>
	public uint GetMethodSlot(MosaMethod method)
	{
		lock (_lock)
		{
			ResolveType(method.DeclaringType);
			return methodSlots[method];
		}
	}

	public MosaMethod GetMethodBySlot(MosaType type, uint slot)
	{
		lock (_lock)
		{
			ResolveType(type);

			var methodTable = GetMethodTable(type);

			return methodTable[(int)slot];
		}
	}

	/// <summary>
	/// Gets the interface slot number
	/// </summary>
	/// <param name="type">The type.</param>
	/// <returns></returns>
	public uint GetInterfaceSlot(MosaType type)
	{
		lock (_lock)
		{
			ResolveType(type);
			return interfaceSlots[type];
		}
	}

	/// <summary>
	/// Gets the size of the type.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <returns></returns>
	public uint GetTypeLayoutSize(MosaType type)
	{
		lock (_lock)
		{
			ResolveType(type);

			Debug.Assert(typeLayoutSize.ContainsKey(type));

			return typeLayoutSize[type];
		}
	}

	/// <summary>
	/// Gets the size in bytes of one element of the specified array type, as stored in the array.
	/// </summary>
	public uint GetArrayElementSize(MosaType arrayType)
	{
		lock (_lock)
		{
			var underlyingType = GetUnderlyingType(arrayType.ElementType);
			ResolveType(underlyingType);

			return GetSize(underlyingType);
		}
	}

	/// <summary>
	/// Gets the size of the field.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns></returns>
	public uint GetFieldSize(MosaField field)
	{
		lock (_lock)
		{
			return ComputeFieldSize(field);
		}
	}

	/// <summary>
	/// Gets the size of the field.
	/// </summary>
	/// <param name="field">The field.</param>
	/// <returns></returns>
	public uint GetFieldOffset(MosaField field)
	{
		lock (_lock)
		{
			ResolveType(field.DeclaringType);

			Debug.Assert(fieldOffsets.ContainsKey(field));

			return fieldOffsets[field];
		}
	}

	/// <summary>
	/// Gets the type methods.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <returns></returns>
	public List<MosaMethod> GetMethodTable(MosaType type)
	{
		if (type.IsModule || type.HasOpenGenericParams)
			return null;

		if (type.Modifier != null)   // For types having modifiers, use the method table of element type instead.
			return GetMethodTable(type.ElementType);

		lock (_lock)
		{
			ResolveType(type);

			typeMethodTables.TryGetValue(type, out var table);

			return table;
		}
	}

	public static bool ImplementsInterface(MosaType type, MosaType interfaceType)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			foreach (var declared in current.Interfaces)
			{
				if (SignatureComparer.Equals(declared, interfaceType))
					return true;

				// A variance-closed interface is satisfied by the declared interface it converts from.
				if (GenericVariance.IsVariantCompatible(interfaceType, declared))
					return true;

				// An interface inherited through another interface is also satisfied.
				if (IsInterfaceOrBaseInterface(declared, interfaceType))
					return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Gets every interface <paramref name="interfaceType" /> inherits from, transitively.
	/// </summary>
	public static List<MosaType> GetBaseInterfaces(MosaType interfaceType)
	{
		var result = new List<MosaType>();
		var visited = new HashSet<MosaType>();
		var queue = new Queue<MosaType>();

		foreach (var declared in interfaceType.Interfaces)
		{
			queue.Enqueue(declared);
		}

		while (queue.Count > 0)
		{
			var current = queue.Dequeue();

			if (!visited.Add(current))
				continue;

			result.Add(current);

			foreach (var declared in current.Interfaces)
			{
				queue.Enqueue(declared);
			}
		}

		return result;
	}

	/// <summary>
	/// Determines whether <paramref name="candidate" /> is <paramref name="interfaceType" /> or
	/// one of the interfaces it inherits from.
	/// </summary>
	public static bool IsInterfaceOrBaseInterface(MosaType interfaceType, MosaType candidate)
	{
		if (candidate == null)
			return false;

		if (SignatureComparer.Equals(interfaceType, candidate))
			return true;

		foreach (var baseInterface in GetBaseInterfaces(interfaceType))
		{
			if (SignatureComparer.Equals(baseInterface, candidate))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Gets every interface the type satisfies, including interfaces inherited from base types,
	/// interfaces inherited through other interfaces, and interfaces reachable through a
	/// variance conversion.
	/// </summary>
	public List<MosaType> GetInterfaces(MosaType type)
	{
		var result = new List<MosaType>();

		for (var current = type; current != null; current = current.BaseType)
		{
			foreach (var declared in current.Interfaces)
			{
				result.AddIfNew(declared);
			}
		}

		// Interfaces inherited through another interface are part of the type's interface set.
		var declaredCount = result.Count;

		for (var i = 0; i < declaredCount; i++)
		{
			foreach (var inherited in GetBaseInterfaces(result[i]))
			{
				result.AddIfNew(inherited);
			}
		}

		// Variance-closed interfaces are discovered from the declared interfaces, so the
		// result stays bounded by the closed interfaces already present in the type system.
		declaredCount = result.Count;

		for (var i = 0; i < declaredCount; i++)
		{
			foreach (var variant in GetVariantInterfaces(result[i]))
			{
				result.AddIfNew(variant);
			}
		}

		return result;
	}

	/// <summary>
	/// Gets the closed interfaces that <paramref name="interfaceType" /> converts to through
	/// the variance declared by its open generic definition.
	/// </summary>
	private List<MosaType> GetVariantInterfaces(MosaType interfaceType)
	{
		var result = new List<MosaType>();

		var definition = GenericVariance.GetOpenGenericDefinition(interfaceType);

		if (definition == null)
			return result;

		if (!interfacesByDefinition.TryGetValue(definition.FullName, out var candidates))
			return result;

		foreach (var candidate in candidates)
		{
			if (SignatureComparer.Equals(candidate, interfaceType))
				continue;

			if (GenericVariance.IsVariantCompatible(candidate, interfaceType))
				result.Add(candidate);
		}

		return result;
	}

	/// <summary>
	/// Gets the closed types that <paramref name="type" /> converts to through variance.
	/// </summary>
	/// <remarks>
	/// Covers delegate variance (a closed delegate type converts to another closed delegate
	/// type of the same open definition) and array covariance (a reference-type array converts
	/// to an array of a base element type). The result is bounded by the closed types already
	/// present in the type system.
	/// </remarks>
	public List<MosaType> GetVariantTypes(MosaType type)
	{
		var result = new List<MosaType>();

		if (type == null || type.IsModule || type.HasOpenGenericParams)
			return result;

		if (type.IsDelegate)
		{
			var definition = GenericVariance.GetOpenGenericDefinition(type);

			if (definition != null && delegateTypesByDefinition.TryGetValue(definition.FullName, out var candidates))
			{
				foreach (var candidate in candidates)
				{
					if (SignatureComparer.Equals(candidate, type))
						continue;

					if (GenericVariance.IsVariantCompatible(candidate, type))
						result.Add(candidate);
				}
			}

			return result;
		}

		if (type.TypeCode == MosaTypeCode.SZArray && type.ElementType != null && type.ElementType.IsReferenceType)
		{
			// Array covariance: T[] converts to Base[] for every reference type Base that T
			// derives from or implements. Only arrays already present in the type system are
			// considered, so the set stays bounded.
			foreach (var candidate in szArrayTypesByElementType.Values.SelectMany(x => x))
			{
				if (SignatureComparer.Equals(candidate, type))
					continue;

				if (candidate.ElementType == null || !candidate.ElementType.IsReferenceType)
					continue;

				if (GenericVariance.IsAssignableFrom(candidate.ElementType, type.ElementType))
					result.Add(candidate);
			}
		}

		return result;
	}

	/// <summary>
	/// Gets the interface table.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="interfaceType">Type of the interface.</param>
	/// <returns></returns>
	public MosaMethod[] GetInterfaceTable(MosaType type, MosaType interfaceType)
	{
		if (!ImplementsInterface(type, interfaceType))
			return null;

		lock (_lock)
		{
			ResolveType(type);

			// Find the nearest type in the base chain that declares an interface the requested
			// interface is satisfied by, either exactly or through a variance conversion.
			var implementationType = type;
			MosaType declaredInterface = null;

			while (implementationType != null && declaredInterface == null)
			{
				foreach (var declared in implementationType.DeclaredInterfaces)
				{
					if (SignatureComparer.Equals(declared, interfaceType)
						|| GenericVariance.IsVariantCompatible(interfaceType, declared))
					{
						declaredInterface = declared;
						break;
					}
				}

				if (declaredInterface == null)
					implementationType = implementationType.BaseType;
			}

			// The requested interface may be reached only through interface inheritance, in which
			// case no type in the base chain declares it directly. The requested interface is then
			// its own declared form, so its own method list defines the dispatch surface.
			if (declaredInterface == null)
			{
				implementationType = type;
				declaredInterface = interfaceType;
			}

			if (implementationType == null || declaredInterface == null)
				throw new InvalidOperationCompilerException($"Missing interface declaration for type {type} and interface {interfaceType}");

			// Closed generic instances are appended to each constructed type independently. Only
			// interfaces with generic methods need the requested list as their dispatch surface;
			// ordinary and variant interfaces retain the declared-interface mapping used for arrays
			// and variance conversions.
			var dispatchInterface = HasGenericMethods(interfaceType) ? interfaceType : declaredInterface;
			var methodTable = new MosaMethod[dispatchInterface.Methods.Count];

			for (var slot = 0; slot < dispatchInterface.Methods.Count; slot++)
			{
				var interfaceMethod = dispatchInterface.Methods[slot];

				// Static members, constructors, and open generic definitions never produce a
				// callable interface-table entry. Their slots are retained so indices do not shift.
				if (!IsDispatchableInterfaceMethod(interfaceMethod) || interfaceMethod.HasOpenGenericParams)
				{
					methodTable[slot] = null;
					continue;
				}

				var method = FindInterfaceMethod(implementationType, interfaceMethod);

				// Fall back to a default implementation when the type provides no implementation.
				method ??= FindDefaultInterfaceMethod(declaredInterface, interfaceType, interfaceMethod);

				if (method == null)
					throw new InvalidOperationCompilerException($"Failed to find implicit interface implementation for type {type} and interface method {interfaceMethod}");

				methodTable[slot] = method;
			}

			ScanExplicitInterfaceImplementations(implementationType, dispatchInterface, methodTable);

			for (var slot = 0; slot < methodTable.Length; slot++)
			{
				var method = methodTable[slot];

				if (method == null)
					continue;

				// A default interface implementation is dispatched directly from the interface method
				// table. Remapping it through the concrete class vtable would resolve to an unrelated
				// method, because its slot is an interface slot rather than a class slot.
				if (method.DeclaringType.IsInterface)
					continue;

				if (method.IsVirtual && !method.IsFinal)
					methodTable[slot] = GetMethodBySlot(type, GetMethodSlot(method));
			}

			return methodTable;
		}
	}

	/// <summary>
	/// Determines whether [is method overridden] [the specified method].
	/// </summary>
	/// <param name="method">The method.</param>
	/// <returns>
	///   <c>true</c> if [is method overridden] [the specified method]; otherwise, <c>false</c>.
	/// </returns>
	public bool IsMethodOverridden(MosaMethod method)
	{
		var originalMethod = method;

		lock (_lock)
		{
			if (overriddenMethods.Contains(method))
				return true;

			var slot = methodSlots[method];
			var type = method.DeclaringType.BaseType;

			while (type != null)
			{
				var table = typeMethodTables[type];

				if (slot >= table.Count)
					return false;

				method = table[(int)slot];

				if (overriddenMethods.Contains(method))
				{
					// cache this for next time
					overriddenMethods.Add(originalMethod);
					return true;
				}

				type = type.BaseType;
			}

			return false;
		}
	}

	public MethodInfo GetMethodInfo(MosaMethod method)
	{
		lock (_lock)
		{
			if (methodData.TryGetValue(method, out MethodInfo value))
			{
				return value;
			}

			return ResolveMethodParameters(method);
		}
	}

	public MosaType[] GetDerivedTypes(MosaType baseType)
	{
		lock (_lock)
		{
			if (derivedTypes.TryGetValue(baseType, out List<MosaType> derivedList))
			{
				return derivedList.ToArray();
			}
		}

		return null;
	}

	public static bool IsUnderlyingPrimitive(MosaType type)
	{
		var basetype = GetUnderlyingType(type);

		var fits = IsPrimitive(basetype);

		return fits;
	}

	public static bool IsPrimitive(MosaType underlyingType)
	{
		if (underlyingType == null)
			return false;

		if (underlyingType.TypeCode is MosaTypeCode.ValueType or MosaTypeCode.Var)
			return false; // no search

		return true;
	}

	public static List<MosaField> GetImmediateNonStaticFields(MosaType type)
	{
		return type.Fields.Where(x => !x.IsStatic).ToList();
	}

	public static MosaType GetUnderlyingType(MosaType type)
	{
		if (type.IsValueType && type.Fields != null)
		{
			var nonStaticFields = GetImmediateNonStaticFields(type);

			if (nonStaticFields.Count != 1)
				return type;

			var basetype = nonStaticFields[0].FieldType;

			if (!basetype.IsUserValueType)
				return basetype;

			var result = GetUnderlyingType(basetype);

			return result;
		}

		return type;
	}

	#endregion Public Methods

	#region Internal - Layout

	private static bool HasNonStaticField(MosaType type)
	{
		foreach (var field in type.Fields)
		{
			if (!field.IsStatic)
				return true;
		}

		if (type.BaseType == null)
			return false;

		return HasNonStaticField(type.BaseType);
	}

	private static List<MosaField> GetAllNonStaticFields(MosaType type)
	{
		var fields = new List<MosaField>();
		var at = type;

		while (at != null)
		{
			foreach (var field in at.Fields)
			{
				if (field.IsStatic)
					continue;

				fields.Add(field);
			}

			at = at.BaseType;
		}

		return fields;
	}

	/// <summary>
	/// Resolves the layouts.
	/// </summary>
	private void ResolveLayouts()
	{
		// Index every closed interface, delegate and array type first so variance-closed
		// types can be discovered while resolving types, and so every closed interface
		// receives a global slot.
		foreach (var type in TypeSystem.AllTypes)
		{
			if (type.IsModule || type.HasOpenGenericParams)
				continue;

			if (type.IsInterface)
			{
				ResolveInterfaceType(type);
			}
			else if (type.IsDelegate)
			{
				IndexDelegateType(type);
			}
			else if (type.TypeCode == MosaTypeCode.SZArray && type.ElementType != null)
			{
				IndexSZArrayType(type);
			}
		}

		// Enumerate all types and do an appropriate type layout
		foreach (var type in TypeSystem.AllTypes)
		{
			ResolveType(type);
		}
	}

	private void IndexDelegateType(MosaType type)
	{
		var definition = GenericVariance.GetOpenGenericDefinition(type);

		if (definition == null)
			return;

		if (!delegateTypesByDefinition.TryGetValue(definition.FullName, out var group))
		{
			group = new List<MosaType>();
			delegateTypesByDefinition.Add(definition.FullName, group);
		}

		if (!group.Contains(type))
			group.Add(type);
	}

	private void IndexSZArrayType(MosaType type)
	{
		var elementTypeName = type.ElementType.FullName;

		if (elementTypeName == null)
			return;

		if (!szArrayTypesByElementType.TryGetValue(elementTypeName, out var group))
		{
			group = new List<MosaType>();
			szArrayTypesByElementType.Add(elementTypeName, group);
		}

		if (!group.Contains(type))
			group.Add(type);
	}

	/// <summary>
	/// Resolves the type.
	/// </summary>
	/// <param name="type">The type.</param>
	private void ResolveType(MosaType type)
	{
		if (type.IsModule || type.HasOpenGenericParams)
			return;

		if (type.Modifier != null)   // For types having modifiers, resolve the element type instead.
		{
			ResolveType(type.ElementType);
			return;
		}

		if (resolvedTypes.Contains(type))
			return;

		resolvedTypes.Add(type);

		if (type.BaseType != null)
		{
			ResolveType(type.BaseType);

			AddChildren(type.BaseType, type);
		}

		if (type.IsInterface)
		{
			ResolveInterfaceType(type);
			CreateMethodTable(type);
			return;
		}

		foreach (var interfaceType in type.Interfaces)
		{
			ResolveInterfaceType(interfaceType);
		}

		CreateMethodTable(type);

		if (type.IsVoid)
			return;

		var layoutSize = type.IsExplicitLayout
			? ComputeExplicitLayout(type)
			: ComputeSequentialLayout(type);

		typeLayoutSize.Add(type, layoutSize);
	}

	private uint ComputeSequentialLayout(MosaType type)
	{
		var typeSize = 0u;

		if (type.BaseType != null && !type.IsValueType)
		{
			typeSize = GetTypeLayoutSize(type.BaseType);
		}

		var nonStaticFields = GetImmediateNonStaticFields(type);
		var packingSize = (uint?)type.PackingSize ?? NativePointerAlignment;

		foreach (var field in nonStaticFields)
		{
			// Set the field address
			fieldOffsets.Add(field, typeSize);

			var fieldSize = ComputeFieldSize(field);
			typeSize += fieldSize;

			// Pad the field in the type
			if (packingSize != 0)
			{
				var padding = (packingSize - typeSize % packingSize) % packingSize;
				typeSize += padding;
			}
		}

		return type.ClassSize is null or -1 ? typeSize : (uint)type.ClassSize;
	}

	private uint ComputeExplicitLayout(MosaType type)
	{
		var nonStaticFields = GetImmediateNonStaticFields(type);
		var size = 0u;

		foreach (var field in nonStaticFields)
		{
			var offset = field.Offset;

			if (offset == null)
				continue;

			fieldOffsets.Add(field, offset.Value);

			var fieldSize = ComputeFieldSize(field);

			size = Math.Max(size, fieldSize + offset.Value);
		}

		return type.ClassSize is null or -1 ? size : (uint)type.ClassSize;
	}

	private uint ComputeFieldSize(MosaField field)
	{
		if (fieldSizes.TryGetValue(field, out var size))
			return size;

		ResolveType(field.DeclaringType);
		ResolveType(field.FieldType);

		size = GetSize(field.FieldType);

		fieldSizes.Add(field, size);

		return size;
	}

	private uint GetSize(MosaType type)
	{
		var elementType = MethodCompiler.GetElementType(type, Is32BitPlatform);

		if (elementType == ElementType.ValueType)
		{
			return typeLayoutSize[type];
		}
		else
		{
			return MethodCompiler.GetSize(elementType, Is32BitPlatform);
		}
	}

	/// <summary>
	/// Resolves the method parameters.
	/// </summary>
	/// <param name="method">The method.</param>
	private MethodInfo ResolveMethodParameters(MosaMethod method)
	{
		if (method.HasOpenGenericParams)
			return null;

		if (methodData.ContainsKey(method))
			return null;

		var parameters = method.Signature.Parameters;
		var stacksize = 0u;

		var offsets = new List<uint>(parameters.Count + (method.HasThis ? 1 : 0));
		var sizes = new List<uint>(parameters.Count + (method.HasThis ? 1 : 0));

		if (method.HasThis)
		{
			offsets.Add(0);
			sizes.Add(NativePointerSize);

			stacksize = NativePointerSize;  // already aligned
		}

		foreach (var parameter in parameters)
		{
			var size = parameter.ParameterType.IsValueType ? GetTypeLayoutSize(parameter.ParameterType) : NativePointerAlignment;

			offsets.Add(stacksize);
			sizes.Add(size);

			stacksize += Alignment.AlignUp(size, NativePointerAlignment);
		}

		var returnType = method.Signature.ReturnType;
		var returnSize = 0u;

		if (!returnType.IsVoid)
		{
			ResolveType(returnType);

			typeLayoutSize.TryGetValue(returnType, out returnSize);
		}

		var methodInfo = new MethodInfo
		{
			ReturnSize = (int)returnSize,
			ParameterOffsets = offsets,
			ParameterSizes = sizes,
			ParameterStackSize = (int)stacksize,
			ReturnInRegister = !returnType.IsVoid && IsPrimitive(returnType),
			HasThis = method.HasThis
		};

		methodData.Add(method, methodInfo);

		return methodInfo;
	}

	/// <summary>
	/// Builds a list of interfaces and assigns interface a unique index number
	/// </summary>
	/// <param name="type">The type.</param>
	private void ResolveInterfaceType(MosaType type)
	{
		Debug.Assert(type.IsInterface);

		if (type.IsModule)
			return;

		if (type.HasOpenGenericParams)
			return;

		var definition = GenericVariance.GetOpenGenericDefinition(type);

		if (definition != null)
		{
			if (!interfacesByDefinition.TryGetValue(definition.FullName, out var group))
			{
				group = new List<MosaType>();
				interfacesByDefinition.Add(definition.FullName, group);
			}

			if (!group.Contains(type))
				group.Add(type);
		}

		if (interfaces.Contains(type))
			return;

		interfaces.Add(type);
		interfaceSlots.Add(type, (uint)interfaceSlots.Count);
	}

	#endregion Internal - Layout

	#region Internal - Interface

	private void ScanExplicitInterfaceImplementations(MosaType type, MosaType interfaceType, MosaMethod[] methodTable)
	{
		foreach (var method in type.Methods)
		{
			foreach (var overrideTarget in method.Overrides)
			{
				if (overrideTarget == null)
					continue;

				// Get clean name for overrideTarget
				var cleanOverrideTargetName = GetNonExplicitMethodName(overrideTarget);

				var slot = 0;
				foreach (var interfaceMethod in interfaceType.Methods)
				{
					// Get clean name for interfaceMethod
					var cleanInterfaceMethodName = GetNonExplicitMethodName(interfaceMethod);

					// Check that the signatures match, the types and the names. The override may
					// target the interface being built or any interface it inherits from; both map
					// onto the same dispatch slot.
					if (overrideTarget.SameSignature(interfaceMethod)
						&& IsInterfaceOrBaseInterface(interfaceType, overrideTarget.DeclaringType)
						&& cleanOverrideTargetName.Equals(cleanInterfaceMethodName))
					{
						methodTable[slot] = method;
					}
					slot++;
				}
			}
		}
	}

	/// <summary>
	/// Determines whether an interface method occupies a dispatch slot. Static members and
	/// constructors are never dispatched through the interface method table.
	/// </summary>
	private static bool IsDispatchableInterfaceMethod(MosaMethod method)
	{
		if (method.IsStatic)
			return false;

		if (method.IsConstructor || method.IsTypeConstructor)
			return false;

		return true;
	}

	private static bool IsInterfaceMethodMatch(MosaMethod candidate, MosaMethod interfaceMethod)
	{
		if (candidate.HasOpenGenericParams)
			return false;

		if (candidate.IsStatic != interfaceMethod.IsStatic || candidate.HasThis != interfaceMethod.HasThis)
			return false;

		if (candidate.IsConstructor || candidate.IsTypeConstructor)
			return false;

		// Arity is part of interface identity only when the interface method itself is generic.
		if (interfaceMethod.GenericArguments.Count > 0
			&& candidate.GenericArguments.Count != interfaceMethod.GenericArguments.Count)
			return false;

		return candidate.SameSignature(interfaceMethod);
	}

	private static bool HasGenericMethods(MosaType interfaceType)
	{
		foreach (var method in interfaceType.Methods)
		{
			if (method.GenericArguments.Count > 0)
				return true;
		}

		return false;
	}

	/// <summary>
	/// Finds the method on <paramref name="interfaceType" /> matching <paramref name="interfaceMethod" />.
	/// </summary>
	private static MosaMethod FindMatchingInterfaceMethod(MosaType interfaceType, MosaMethod interfaceMethod)
	{
		var cleanInterfaceMethodName = GetNonExplicitMethodName(interfaceMethod);

		foreach (var method in interfaceType.Methods)
		{
			if (method.HasOpenGenericParams)
				continue;

			if (!cleanInterfaceMethodName.Equals(GetNonExplicitMethodName(method)))
				continue;

			if (interfaceMethod.SameSignature(method))
				return method;
		}

		return null;
	}

	/// <summary>
	/// Finds a default implementation for <paramref name="interfaceMethod" />, searching the
	/// declared interface, the requested (possibly variance-closed) interface, and any interface
	/// they inherit from. Returns <c>null</c> when no default implementation exists.
	/// </summary>
	private static MosaMethod FindDefaultInterfaceMethod(MosaType declaredInterface, MosaType interfaceType, MosaMethod interfaceMethod)
	{
		// A default implementation on the declared interface itself.
		if (interfaceMethod.HasImplementation)
			return interfaceMethod;

		// A default implementation on the requested interface, which may be a variance-closed
		// form of the declared interface.
		var target = FindMatchingInterfaceMethod(interfaceType, interfaceMethod);

		if (target != null && target.HasImplementation)
			return target;

		// A default implementation inherited from a parent interface.
		foreach (var baseInterface in GetBaseInterfaces(declaredInterface))
		{
			var inherited = FindMatchingInterfaceMethod(baseInterface, interfaceMethod);

			if (inherited != null && inherited.HasImplementation)
				return inherited;
		}

		// An interface may reimplement a member it inherits from another interface.
		var reimplementation = FindInterfaceMethodImpl(declaredInterface, interfaceMethod);

		if (reimplementation != null)
			return reimplementation;

		return null;
	}

	/// <summary>
	/// Finds a method declared on <paramref name="interfaceType" /> that explicitly overrides
	/// <paramref name="interfaceMethod" /> through a MethodImpl entry.
	/// </summary>
	private static MosaMethod FindInterfaceMethodImpl(MosaType interfaceType, MosaMethod interfaceMethod)
	{
		foreach (var method in interfaceType.Methods)
		{
			if (method.HasOpenGenericParams)
				continue;

			foreach (var overrideTarget in method.Overrides)
			{
				if (overrideTarget == null)
					continue;

				if (!overrideTarget.SameSignature(interfaceMethod))
					continue;

				if (!GetNonExplicitMethodName(overrideTarget).Equals(GetNonExplicitMethodName(interfaceMethod)))
					continue;

				if (method.HasImplementation)
					return method;
			}
		}

		return null;
	}

	private MosaMethod FindInterfaceMethod(MosaType type, MosaMethod interfaceMethod)
	{
		MosaMethod methodFound = null;

		if (type.BaseType != null)
		{
			methodFound = FindImplicitInterfaceMethod(type.BaseType, interfaceMethod);
		}

		var cleanInterfaceMethodName = GetNonExplicitMethodName(interfaceMethod);

		foreach (var method in type.Methods)
		{
			if (method.HasOpenGenericParams)
				continue;

			if (IsExplicitInterfaceMethod(method) && methodFound != null)
				continue;

			var cleanMethodName = GetNonExplicitMethodName(method);

			if (cleanInterfaceMethodName.Equals(cleanMethodName))
			{
				if (IsInterfaceMethodMatch(method, interfaceMethod))
				{
					return method;
				}
			}
		}

		if (type.BaseType != null)
		{
			methodFound = FindInterfaceMethod(type.BaseType, interfaceMethod);
		}

		return methodFound;
	}

	private MosaMethod FindImplicitInterfaceMethod(MosaType type, MosaMethod interfaceMethod)
	{
		MosaMethod methodFound = null;

		var cleanInterfaceMethodName = GetNonExplicitMethodName(interfaceMethod);

		foreach (var method in type.Methods)
		{
			if (method.HasOpenGenericParams)
				continue;

			if (IsExplicitInterfaceMethod(method))
				continue;

			var cleanMethodName = GetNonExplicitMethodName(method);

			if (cleanInterfaceMethodName.Equals(cleanMethodName) && IsInterfaceMethodMatch(method, interfaceMethod))
			{
				return method;
			}
		}

		if (type.BaseType != null)
		{
			methodFound = FindImplicitInterfaceMethod(type.BaseType, interfaceMethod);
		}

		return methodFound;
	}

	private static string GetNonExplicitMethodName(MosaMethod method)
	{
		if (!IsExplicitInterfaceMethod(method))
			return method.Name;

		var pos = method.Name.LastIndexOf(".");

		var name = method.Name.Substring(pos + 1);

		return name;
	}

	private static bool IsExplicitInterfaceMethod(MosaMethod method)
	{
		if (method.IsConstructor || method.IsTypeConstructor)
			return false;

		return method.Name.Contains(".");
	}

	#endregion Internal - Interface

	#region Internal

	private List<MosaMethod> CreateMethodTable(MosaType type)
	{
		if (typeMethodTables.TryGetValue(type, out List<MosaMethod> methodTable))
		{
			return methodTable;
		}

		methodTable = GetMethodTableFromBaseType(type);

		foreach (var method in type.Methods)
		{
			var slot = methodTable.Count;

			if (method.IsVirtual && !method.IsNewSlot)
			{
				var newSlot = FindOverrideSlot(methodTable, method);
				if (newSlot != -1)
				{
					SetMethodOverridden(method, newSlot);
					slot = newSlot;
				}
			}
			else if (!method.IsInternal && !method.IsExternal)
			{
				// HACK
				if (methodSlots.ContainsKey(method))
					continue;
			}

			if (methodTable.Count > slot)
				methodTable[slot] = method;
			else
				methodTable.Add(method);

			methodSlots[method] = (uint)slot;
		}

		typeMethodTables.Add(type, methodTable);

		return methodTable;
	}

	private List<MosaMethod> GetMethodTableFromBaseType(MosaType type)
	{
		var methodTable = new List<MosaMethod>();

		if (type.BaseType != null)
		{
			if (!typeMethodTables.TryGetValue(type.BaseType, out List<MosaMethod> baseMethodTable))
			{
				// Method table for the base type has not been create yet, so create it now
				baseMethodTable = CreateMethodTable(type.BaseType);
			}

			methodTable = new List<MosaMethod>(baseMethodTable);
		}

		return methodTable;
	}

	private int FindOverrideSlot(List<MosaMethod> methodTable, MosaMethod method)
	{
		var slot = -1;

		foreach (var baseMethod in methodTable)
		{
			if (method.SameNameAndSignature(baseMethod))
			{
				if (baseMethod.GenericArguments.Count == 0)
					return (int)methodSlots[baseMethod];
				else
					slot = (int)methodSlots[baseMethod];
			}
		}

		if (slot >= 0) // non generic methods are more exact
			return slot;

		//throw new InvalidOperationException(@"Failed to find override method slot.");
		return -1;
	}

	private void SetMethodOverridden(MosaMethod method, int slot)
	{
		// this method is overridden (obviously)
		overriddenMethods.Add(method);

		// Note: this method does not update other parts of the inheritance chain
		// however, when trying to determine if a method was overridden a searched
		// up to the root method will be performed at that time

		// go up the inheritance chain
		var type = method.DeclaringType.BaseType;
		while (type != null)
		{
			var table = typeMethodTables[type];

			if (slot >= table.Count)
				return;

			method = table[slot];

			if (overriddenMethods.Contains(method))
				return;

			overriddenMethods.Add(method);

			type = type.BaseType;
		}
	}

	private void AddChildren(MosaType baseType, MosaType child)
	{
		if (!derivedTypes.TryGetValue(baseType, out List<MosaType> children))
		{
			children = new List<MosaType>();
			derivedTypes.Add(baseType, children);
		}

		children.Add(child);
	}

	#endregion Internal
}
