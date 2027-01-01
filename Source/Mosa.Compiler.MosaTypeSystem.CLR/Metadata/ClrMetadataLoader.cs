// Copyright (c) MOSA Project. Licensed under the New BSD License.

using dnlib.DotNet;

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.MosaTypeSystem.CLR.Dnlib;
using Mosa.Compiler.MosaTypeSystem.CLR.Utils;

namespace Mosa.Compiler.MosaTypeSystem.CLR.Metadata;

internal class ClrMetadataLoader
{
	private class TypeSigComparer : EqualityComparer<TypeSig>
	{
		public override bool Equals(TypeSig? x, TypeSig? y)
		{
			return new SigComparer().Equals(x, y);
		}

		public override int GetHashCode(TypeSig obj)
		{
			return new SigComparer().GetHashCode(obj);
		}
	}

	private readonly Dictionary<TypeSig, MosaType> typeCache = new(new TypeSigComparer());
	private readonly MosaType?[] mvar = new MosaType?[0x100];
	private readonly MosaType?[] var = new MosaType?[0x100];
	private ClassOrValueTypeSig? szHelperEnumeratorSig;
	private ClassOrValueTypeSig? iListSig;
	private UnitDesc<MethodDef, MethodSig>?[]? szHelperMethods;

	public IList<MosaUnit?> LoadedUnits { get; }

	public MosaModule? CorLib { get; private set; }

	private readonly ClrMetadata metadata;

	public ClrMetadataLoader(ClrMetadata metadata)
	{
		this.metadata = metadata;
		LoadedUnits = new List<MosaUnit?>();
	}

	public MosaModule Load(ModuleDef moduleDef)
	{
		var mosaModule = metadata.Controller.CreateModule();

		using (var module = metadata.Controller.MutateModule(mosaModule))
		{
			module.UnderlyingObject = new UnitDesc<ModuleDef, object>(moduleDef, moduleDef, null);
			module.Name = moduleDef.Name;
			module.Assembly = moduleDef.Assembly.Name;

			foreach (var typeDef in moduleDef.GetTypes())
			{
				Load(mosaModule, typeDef);
			}
		}
		metadata.Controller.AddModule(mosaModule);
		metadata.Cache.AddModule(mosaModule);
		LoadedUnits.Add(mosaModule);

		if (moduleDef.Assembly.IsCorLib())
			CorLib = mosaModule;

		return mosaModule;
	}

	private void Load(MosaModule? module, TypeDef typeDef)
	{
		var typeSig = typeDef.ToTypeSig();

		// Check to see if its one of our classes we need for SZ Arrays
		if (typeDef.Name.Contains("SZGenericArrayEnumerator`1"))
			szHelperEnumeratorSig = typeSig as ClassOrValueTypeSig;
		else if (typeDef.Name.Contains("IList`1"))
			iListSig = typeSig as ClassOrValueTypeSig;

		var mosaType = metadata.Controller.CreateType();
		using (var type = metadata.Controller.MutateType(mosaType))
		{
			type.Module = module;
			type.UnderlyingObject = new UnitDesc<TypeDef, TypeSig?>(typeDef.Module, typeDef, typeSig);

			type.Namespace = typeDef.Namespace;
			type.Name = typeDef.Name;

			type.IsInterface = typeDef.IsInterface;
			type.IsEnum = typeDef.IsEnum;
			type.IsDelegate = typeDef.BaseType != null
							  && typeDef.BaseType.DefinitionAssembly.IsCorLib()
							  && typeDef.BaseType.FullName is "System.Delegate" or "System.MulticastDelegate";
			type.IsModule = typeDef.IsGlobalModuleType;

			type.IsExplicitLayout = typeDef.IsExplicitLayout;
			if (typeDef.IsValueType)
			{
				if (typeDef.PackingSize > 0 && typeDef.PackingSize != ushort.MaxValue)
					type.PackingSize = typeDef.PackingSize;
				if (typeDef.ClassSize > 0 && typeDef.ClassSize != uint.MaxValue)
					type.ClassSize = (int)typeDef.ClassSize;
			}
			type.TypeAttributes = (MosaTypeAttributes)typeDef.Attributes;
			type.TypeCode = (MosaTypeCode)typeSig.ElementType;

			LoadGenericParameters(type, typeDef);

			// Load members
			foreach (var fieldDef in typeDef.Fields)
			{
				var mosaField = metadata.Controller.CreateField();

				using (var field = metadata.Controller.MutateField(mosaField))
				{
					LoadField(mosaType, field, fieldDef);
				}

				type.Fields?.Add(mosaField);
				metadata.Cache?.AddField(mosaField);
				LoadedUnits.Add(mosaField);
			}

			foreach (var methodDef in typeDef.Methods)
			{
				var mosaMethod = metadata.Controller.CreateMethod();

				using (var method = metadata.Controller.MutateMethod(mosaMethod))
				{
					LoadMethod(mosaType, method, methodDef);
				}

				type.Methods?.Add(mosaMethod);
				metadata.Cache?.AddMethod(mosaMethod);
				LoadedUnits.Add(mosaMethod);
			}

			foreach (var propertyDef in typeDef.Properties)
			{
				var mosaProperty = metadata.Controller.CreateProperty();

				using (var property = metadata.Controller.MutateProperty(mosaProperty))
				{
					LoadProperty(mosaType, property, propertyDef);
				}

				type.Properties?.Add(mosaProperty);
				metadata.Cache?.AddProperty(mosaProperty);
				LoadedUnits.Add(mosaProperty);
			}
		}
		typeCache[typeSig] = mosaType;
		metadata.Controller.AddType(mosaType);
		metadata.Cache?.AddType(mosaType);
		LoadedUnits.Add(mosaType);

		if (typeDef.Name.Contains("SZArrayHelper"))
		{
			szHelperMethods = mosaType
				.Methods
				.Select(x => x.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>())
				.ToArray();
		}
	}

	/// <summary>
	/// Records the variance and constraints declared for each generic type parameter of the
	/// type definition.
	/// </summary>
	private void LoadGenericParameters(MosaType.Mutator type, TypeDef typeDef)
	{
		if (!typeDef.HasGenericParameters)
			return;

		foreach (var genericParam in typeDef.GenericParameters)
		{
			MosaGenericParameterVariance variance;

			if (genericParam.IsCovariant)
				variance = MosaGenericParameterVariance.Covariant;
			else if (genericParam.IsContravariant)
				variance = MosaGenericParameterVariance.Contravariant;
			else
				variance = MosaGenericParameterVariance.NonVariant;

			type.GenericParameterVariances.Add(variance);

			type.GenericParameterConstraints.Add(LoadGenericParameterConstraint(genericParam));
		}
	}

	/// <summary>
	/// Reads the special constraints declared for a generic parameter.
	/// </summary>
	/// <remarks>
	/// Type constraints are not resolved here. The loader runs before every referenced type has
	/// been created, so resolving them eagerly fails for types that have not been loaded yet.
	/// <see cref="ClrMetadataResolver" /> resolves them once all types exist.
	/// </remarks>
	private static MosaGenericParameterConstraint LoadGenericParameterConstraint(GenericParam genericParam)
	{
		var flags = MosaGenericParameterConstraints.None;

		if (genericParam.HasReferenceTypeConstraint)
			flags |= MosaGenericParameterConstraints.ReferenceType;

		if (genericParam.HasNotNullableValueTypeConstraint)
			flags |= MosaGenericParameterConstraints.NotNullableValueType;

		if (genericParam.HasDefaultConstructorConstraint)
			flags |= MosaGenericParameterConstraints.DefaultConstructor;

		return new MosaGenericParameterConstraint(flags);
	}

	private static void LoadField(MosaType? declType, MosaField.Mutator field, FieldDef fieldDef)
	{
		var fieldSig = fieldDef.FieldSig;
		field.UnderlyingObject = new UnitDesc<FieldDef, FieldSig>(fieldDef.Module, fieldDef, fieldSig);

		field.DeclaringType = declType;
		field.Name = fieldDef.Name;

		field.IsLiteral = fieldDef.IsLiteral;
		field.IsStatic = fieldDef.IsStatic;
		field.HasDefault = fieldDef.HasDefault;
		field.Offset = fieldDef.FieldOffset;
		field.Data = fieldDef.InitialValue;
		field.FieldAttributes = (MosaFieldAttributes)fieldDef.Attributes;
	}

	private void LoadMethod(MosaType? declType, MosaMethod.Mutator method, MethodDef methodDef)
	{
		var methodSig = methodDef.MethodSig;
		method.Module = declType?.Module;
		method.UnderlyingObject = new UnitDesc<MethodDef, MethodSig>(methodDef.Module, methodDef, methodSig);

		method.DeclaringType = declType;
		method.Name = methodDef.Name;

		method.MethodAttributes = (MosaMethodAttributes)methodDef.Attributes;
		method.IsAbstract = methodDef.IsAbstract;
		method.IsStatic = methodDef.IsStatic;
		method.HasThis = methodDef.HasThis;
		method.HasExplicitThis = methodDef.ExplicitThis;
		method.IsInternalCall = methodDef.IsInternalCall;
		method.IsNoInlining = methodDef.IsNoInlining;
		method.IsAggressiveInlining = methodDef.IsAggressiveInlining;
		method.IsSpecialName = methodDef.IsSpecialName;
		method.IsRTSpecialName = methodDef.IsRuntimeSpecialName;
		method.IsVirtual = methodDef.IsVirtual;
		method.IsNewSlot = methodDef.IsNewSlot;
		method.IsFinal = methodDef.IsFinal;
		method.IsSpecialName = methodDef.IsSpecialName;

		if (methodDef.HasImplMap)
		{
			method.IsExternal = true;
			method.ExternMethodModule = methodDef.ImplMap.Module.Name;
			method.ExternMethodName = methodDef.ImplMap.Name;
		}

		if (methodDef.HasGenericParameters)
		{
			foreach (var genericParam in methodDef.GenericParameters)
			{
				var genericArg = LoadGenericParam(new GenericMVar(genericParam.Number));
				method.GenericArguments.Add(genericArg);

				method.GenericParameterConstraints.Add(LoadGenericParameterConstraint(genericParam));
			}
		}

		// Special treatment for SZArrayHelper constructor
		if (methodDef.DeclaringType.Name == "SZArrayHelper" && methodDef.Name == ".ctor")
		{
			var genericArg = LoadGenericParam(new GenericMVar(0));
			method.GenericArguments.Add(genericArg);
		}
	}

	private static void LoadProperty(MosaType? declType, MosaProperty.Mutator property, PropertyDef propertyDef)
	{
		var propertySig = propertyDef.PropertySig;
		property.UnderlyingObject = new UnitDesc<PropertyDef, PropertySig>(propertyDef.Module, propertyDef, propertySig);

		property.DeclaringType = declType;
		property.Name = propertyDef.Name;

		property.PropertyAttributes = (MosaPropertyAttributes)propertyDef.Attributes;
	}

	public MosaType GetType(TypeSig typeSig)
	{
		if (typeCache.TryGetValue(typeSig, out var result))
			return result;

		result = Load(typeSig);
		typeCache[typeSig] = result;
		return result;
	}

	public MosaType GetTypeThrow(TypeSig typeSig)
	{
		if (typeCache.TryGetValue(typeSig, out var result))
			return result;

		throw new AssemblyLoadException();
	}

	private MosaType Load(TypeSig typeSig)
	{
		if (typeSig is LeafSig)
		{
			switch (typeSig)
			{
				case TypeDefOrRefSig sig:
					{
						var typeDef = sig.TypeDefOrRef.ResolveTypeDef();
						if (typeDef?.Module != null && metadata.Cache.TryGetTypeByToken(new ScopedToken(typeDef.Module, typeDef.MDToken), out var mosaType))
							return mosaType;

						throw new AssemblyLoadException();
					}
				case GenericInstSig sig:
					return LoadGenericTypeInstanceSig(sig);

				case GenericSig sig:
					return LoadGenericParam(sig);

				case FnPtrSig sig:
					{
						var fnPtr = sig.MethodSig;
						var returnType = GetType(fnPtr.RetType);
						var pars = new List<MosaParameter>();
						for (var i = 0; i < fnPtr.Params.Count; i++)
						{
							var parameter = metadata.Controller.CreateParameter();

							using (var mosaParameter = metadata.Controller.MutateParameter(parameter))
							{
								mosaParameter.Name = "A_" + i;
								mosaParameter.ParameterAttributes = MosaParameterAttributes.In;
								mosaParameter.ParameterType = GetType(fnPtr.Params[i]);
							}

							pars.Add(parameter);
						}
						return metadata.TypeSystem.ToFnPtr(new MosaMethodSignature(returnType, pars));
					}
				default:
					throw new NotSupportedException();
			}
		}

		// Non-leaf signature
		var elementType = GetType(typeSig.Next);
		MosaType? result;

		switch (typeSig.ElementType)
		{
			case ElementType.Ptr:
				result = elementType?.ToUnmanagedPointer();
				if (result == null)
					throw new InvalidOperationCompilerException("Unmanaged pointer of element type is null!");

				using (var ptrType = metadata.Controller.MutateType(result))
					ptrType.UnderlyingObject = elementType?.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Clone(typeSig);
				break;

			case ElementType.ByRef:
				result = elementType?.ToManagedPointer();
				if (result == null)
					throw new InvalidOperationCompilerException("Unmanaged pointer of element type is null!");

				using (var ptrType = metadata.Controller.MutateType(result))
					ptrType.UnderlyingObject = elementType?.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Clone(typeSig);
				break;

			case ElementType.CModReqd:
			case ElementType.CModOpt:
				result = metadata.Controller.CreateType(elementType);
				using (var modType = metadata.Controller.MutateType(result))
				{
					modType.Modifier = GetType(((ModifierSig)typeSig).Modifier.ToTypeSig());
					modType.UnderlyingObject = elementType?.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Clone(typeSig);
					modType.ElementType = elementType;
				}
				break;

			case ElementType.Pinned:
				result = elementType;    // Pinned types are indicated in MosaLocal
				return result;           // Don't add again to controller

			case ElementType.SZArray:
				result = elementType?.ToSZArray();
				if (result == null)
					throw new InvalidOperationCompilerException("SZ array of element type is null!");

				using (var arrayType = metadata.Controller.MutateType(result))
				{
					arrayType.UnderlyingObject = elementType?.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Clone(typeSig);

					if (!typeSig.Next.HasOpenGenericParameter())
					{
						var typeDesc = elementType?.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>();
						GetType(new GenericInstSig(szHelperEnumeratorSig, typeSig.Next));
						GetType(new GenericInstSig(iListSig, typeSig.Next));

						if (szHelperMethods == null)
							throw new InvalidOperationCompilerException("szHelperMethods array is null!");

						foreach (var method in szHelperMethods)
						{
							var methodSpec = new MethodSpecUser(method?.Definition, new GenericInstMethodSig(typeDesc?.Signature));
							LoadGenericMethodInstance(methodSpec, new GenericArgumentResolver());
						}
					}
				}

				if (!typeSig.Next.HasOpenGenericParameter())
					metadata.Resolver.EnqueueForArrayResolve(result);
				return result;

			case ElementType.Array:
				var array = (ArraySig)typeSig;
				var arrayInfo = new MosaArrayInfo(array.LowerBounds, array.Rank, array.Sizes);
				result = elementType?.ToArray(arrayInfo);
				if (result == null)
					throw new InvalidOperationCompilerException("Array of element type is null!");

				using (var arrayType = metadata.Controller.MutateType(result))
					arrayType.UnderlyingObject = elementType?.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Clone(typeSig);
				break;

			default:
				throw new AssemblyLoadException();
		}

		metadata.Controller.AddType(result);
		return result;
	}

	private MosaType LoadGenericParam(GenericSig sig)
	{
		//Debug.Assert(false, sig.FullName);
		var pars = sig.IsTypeVar ? var : mvar;
		var type = pars[sig.Number];

		if (type == null)
		{
			type = metadata.Controller.CreateType();
			using (var genericParam = metadata.Controller.MutateType(type))
			{
				genericParam.Module = metadata.TypeSystem?.LinkerModule;
				genericParam.Namespace = "";
				genericParam.Name = (sig.IsTypeVar ? "!" : "!!") + sig.Number;
				genericParam.TypeCode = (MosaTypeCode)sig.ElementType;
				genericParam.GenericParamIndex = (int)sig.Number;
				genericParam.HasOpenGenericParams = true;
				genericParam.UnderlyingObject = new UnitDesc<TypeDef, TypeSig>(null, null, sig);
			}
			pars[sig.Number] = type;
			metadata.Controller.AddType(type);
		}

		return type;
	}

	private MosaType LoadGenericTypeInstanceSig(GenericInstSig typeSig)
	{
		//Debug.Assert(false, typeSig.FullName);
		var origin = GetType(typeSig.GenericType);
		var result = metadata.Controller.CreateType(origin);
		var desc = result.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>();

		using (var resultType = metadata.Controller.MutateType(result))
		{
			resultType.UnderlyingObject = desc?.Clone(typeSig);
			resultType.ElementType = origin;

			foreach (var genericArg in typeSig.GenericArguments)
			{
				resultType.GenericArguments.Add(GetType(genericArg));
			}

			metadata.Resolver.EnqueueForResolve(result);

			var resolver = new GenericArgumentResolver();
			resolver.PushTypeGenericArguments(typeSig.GenericArguments);

			for (var i = 0; i < result.Methods.Count; i++)
			{
				var method = metadata.Controller.CreateMethod(result.Methods[i]);

				using (var mosaMethod = metadata.Controller.MutateMethod(method))
				{
					mosaMethod.DeclaringType = result;
					mosaMethod.UnderlyingObject = method.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>();
				}

				resultType.Methods[i] = method;
				metadata.Resolver.EnqueueForResolve(method);
			}

			for (var i = 0; i < result.Fields.Count; i++)
			{
				var field = metadata.Controller.CreateField(result.Fields[i]);

				using (var mosaField = metadata.Controller.MutateField(field))
				{
					mosaField.DeclaringType = result;
					mosaField.UnderlyingObject = field.GetUnderlyingObject<UnitDesc<FieldDef, FieldSig>>();
				}

				resultType.Fields[i] = field;
				metadata.Resolver.EnqueueForResolve(field);
			}

			for (int i = 0; i < result.Properties.Count; i++)
			{
				var property = metadata.Controller.CreateProperty(result.Properties[i]);
				var propertySig = property.GetPropertySig();

				if (propertySig == null)
					throw new InvalidOperationCompilerException("Property signature is null!");

				var newSig = propertySig.Clone();
				newSig.RetType = resolver.Resolve(newSig.RetType);
				using (var mosaProperty = metadata.Controller.MutateProperty(property))
				{
					mosaProperty.DeclaringType = result;
					mosaProperty.UnderlyingObject = property.GetUnderlyingObject<UnitDesc<PropertyDef, PropertySig>>();
				}

				resultType.Properties[i] = property;
				metadata.Resolver.EnqueueForResolve(property);
			}

			resultType.HasOpenGenericParams = typeSig.HasOpenGenericParameter();
		}

		metadata.Controller.AddType(result);

		return result;
	}

	public MosaMethod LoadGenericMethodInstance(MethodSpec methodSpec, GenericArgumentResolver resolver)
	{
		return LoadGenericMethodInstance(methodSpec.Method, methodSpec.GenericInstMethodSig.GenericArguments, resolver);
	}

	public MosaMethod LoadGenericMethodInstance(IMethodDefOrRef method, IList<TypeSig> genericArguments, GenericArgumentResolver resolver)
	{
		return LoadGenericMethodInstance(method, null, genericArguments, resolver);
	}

	public MosaMethod LoadGenericMethodInstance(IMethodDefOrRef method, MosaType? declaringType, IList<TypeSig> genericArguments, GenericArgumentResolver resolver)
	{
		var resolvedType = resolver.Resolve(method.DeclaringType.ToTypeSig());
		if (resolvedType == null)
			throw new InvalidOperationCompilerException("Resolved type of method's declaring type signature is null!");

		var declType = declaringType ?? GetType(resolvedType);

		MethodDef methodDefinition;
		if (method is MethodDef def)
			methodDefinition = def;
		else
			methodDefinition = ((MemberRef)method).ResolveMethodOrThrow();

		var token = methodDefinition.MDToken;
		var templateType = declaringType == null ? declType : GetType(methodDefinition.DeclaringType.ToTypeSig());

		MosaMethod? mosaMethod = null;
		UnitDesc<MethodDef, MethodSig>? desc = null;

		foreach (var m in templateType.Methods)
		{
			var candidateDesc = m.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>();
			if (candidateDesc?.Token.Token != token)
				continue;

			// Clones share their metadata token. Prefer the open definition as the template so a
			// previously created closed instance cannot become the source of another instance.
			if (mosaMethod == null || m.HasOpenGenericParams && !mosaMethod.HasOpenGenericParams)
			{
				mosaMethod = m;
				desc = candidateDesc;
			}
		}

		if (mosaMethod == null)
			throw new AssemblyLoadException();

		var resolvedGenericArguments = new List<TypeSig>();
		foreach (var genericArg in genericArguments)
		{
			var resolvedGenericArg = resolver.Resolve(genericArg);
			if (resolvedGenericArg == null)
				throw new InvalidOperationCompilerException("Resolved generic argument is null!");

			resolvedGenericArguments.Add(resolvedGenericArg);
		}

		// Resolve method arguments in the caller context, then resolve the callee signature in
		// its own declaring-type context. Reusing the caller's type-argument stack would interpret
		// the callee's !n parameters as unrelated caller type parameters.
		var calleeGenericArguments = new List<TypeSig>();
		var signatureResolver = new GenericArgumentResolver();

		if (declType.GenericArguments.Count > 0)
			signatureResolver.PushTypeGenericArguments(declType.GenericArguments.GetGenericArguments());

		foreach (var resolvedGenericArg in resolvedGenericArguments)
		{
			var calleeGenericArg = signatureResolver.Resolve(resolvedGenericArg);

			if (calleeGenericArg == null)
				throw new InvalidOperationCompilerException("Resolved generic argument is null!");

			calleeGenericArguments.Add(calleeGenericArg);
		}

		signatureResolver.PushMethodGenericArguments(calleeGenericArguments);

		// Check for existing generic method instance
		var newSig = signatureResolver.Resolve(methodDefinition.MethodSig);

		// Need to make sure we pop otherwise it will cause bugs
		signatureResolver.PopMethodGenericArguments();

		var comparer = new SigComparer();
		foreach (var m in declType.Methods)
		{
			var mDesc = m.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>();
			if (mDesc?.Definition != desc?.Definition || !comparer.Equals(mDesc?.Signature, newSig))
				continue;

			if (m.GenericArguments.Count != calleeGenericArguments.Count)
				continue;

			if (m.GenericArguments.Count > 0)
			{
				var failedGenericArgumentMatch = false;
				for (var i = 0; i < m.GenericArguments.Count; i++)
				{
					if (comparer.Equals(calleeGenericArguments[i], m.GenericArguments[i]?.GetTypeSig()))
						continue;

					failedGenericArgumentMatch = true;
					break;
				}

				if (failedGenericArgumentMatch)
					continue;
			}

			return m;
		}

		mosaMethod = metadata.Controller.CreateMethod(mosaMethod);

		using (var _mosaMethod = metadata.Controller.MutateMethod(mosaMethod))
		{
			var hasOpening = declType.HasOpenGenericParams;
			_mosaMethod.GenericArguments.Clear();
			foreach (var calleeGenericArg in calleeGenericArguments)
			{
				hasOpening |= calleeGenericArg.HasOpenGenericParameter();
				_mosaMethod.GenericArguments.Add(GetType(calleeGenericArg));
			}

			_mosaMethod.UnderlyingObject = desc?.Clone(newSig);
			_mosaMethod.DeclaringType = declType;

			_mosaMethod.HasOpenGenericParams = hasOpening;
		}

		using (var decl = metadata.Controller.MutateType(declType))
			decl.Methods.Add(mosaMethod);

		metadata.Resolver.EnqueueForResolve(mosaMethod);

		return mosaMethod;
	}
}
