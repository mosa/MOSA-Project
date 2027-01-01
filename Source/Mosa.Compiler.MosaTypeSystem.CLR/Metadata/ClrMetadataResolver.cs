// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.MosaTypeSystem.CLR.Dnlib;
using Mosa.Compiler.MosaTypeSystem.CLR.Utils;

namespace Mosa.Compiler.MosaTypeSystem.CLR.Metadata;

internal class ClrMetadataResolver
{
	private readonly ClrMetadata metadata;

	public ClrMetadataResolver(ClrMetadata metadata)
	{
		this.metadata = metadata;
	}

	private readonly Queue<MosaUnit?> resolveQueue = new();
	private readonly Queue<MosaType?> arrayResolveQueue = new();
	private readonly List<MosaMethod> genericInterfaceMethodInstances = new();

	public void EnqueueForResolve(MosaUnit? unit)
	{
		resolveQueue.Enqueue(unit);
	}

	public void EnqueueForArrayResolve(MosaType? type)
	{
		arrayResolveQueue.Enqueue(type);
	}

	public void Resolve()
	{
		foreach (var unit in metadata.Loader.LoadedUnits)
		{
			switch (unit)
			{
				case MosaType type:
					{
						using (var mosaType = metadata.Controller.MutateType(type))
						{
							var typeDef = type.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Definition;
							if (typeDef == null)
								throw new InvalidOperationCompilerException("Definition of type is null!");

							if (typeDef.BaseType != null)
							{
								mosaType.BaseType = metadata.Loader.GetType(typeDef.BaseType.ToTypeSig());
							}

							if (typeDef.DeclaringType != null)
							{
								mosaType.DeclaringType = metadata.Loader.GetType(typeDef.DeclaringType.ToTypeSig());
							}

							if (typeDef.IsEnum)
							{
								mosaType.ElementType = metadata.Loader.GetType(typeDef.GetEnumUnderlyingType());
							}

							foreach (var iface in typeDef.Interfaces)
							{
								var interfaceType = metadata.Loader.GetType(iface.Interface.ToTypeSig());
								mosaType.Interfaces.Add(interfaceType);
								mosaType.DeclaredInterfaces.Add(interfaceType);
							}

							if (typeDef.BaseType != null && type.BaseType != null)
							{
								ResolveInterfacesInBaseTypes(mosaType, type.BaseType);
							}
						}
						ResolveType(type);
						break;
					}
				case MosaField:
				case MosaMethod:
				case MosaModule:
				case MosaProperty:
					{
						resolveQueue.Enqueue(unit);
						break;
					}
			}
		}

		while (resolveQueue.Count > 0)
		{
			var unit = resolveQueue.Dequeue();
			switch (unit)
			{
				case MosaType type:
					{
						ResolveType(type);
						break;
					}
				case MosaField field:
					{
						ResolveField(field);
						break;
					}
				case MosaMethod method:
					{
						ResolveMethod(method);
						break;
					}
				case MosaProperty property:
					{
						ResolveProperty(property);
						break;
					}
				case MosaModule module:
					{
						using var mosaModule = metadata.Controller.MutateModule(module);

						var definition = module.GetUnderlyingObject<UnitDesc<ModuleDef, object>>()?.Definition;
						if (definition == null)
							throw new InvalidOperationCompilerException("Module's definition is null!");

						ResolveCustomAttributes(mosaModule, definition);
						break;
					}
			}
		}

		foreach (var module in metadata.Cache.Modules.Values)
		{
			var moduleDef = module.GetUnderlyingObject<UnitDesc<ModuleDef, object>>()?.Definition;
			if (moduleDef?.EntryPoint != null)
			{
				using var mosaModule = metadata.Controller.MutateModule(module);
				mosaModule.EntryPoint = metadata.Cache.GetMethodByToken(new ScopedToken(moduleDef, moduleDef.EntryPoint.MDToken));
			}
		}

		while (arrayResolveQueue.Count > 0)
		{
			var type = arrayResolveQueue.Dequeue();
			ResolveSZArray(type);
		}

		ResolveGenericInterfaceImplementations();
	}

	/// <summary>
	/// Creates closed implementations for generic interface methods discovered while resolving
	/// method bodies. This runs before type layout is constructed so method lists and dispatch
	/// slots remain stable throughout compilation.
	/// </summary>
	private void ResolveGenericInterfaceImplementations()
	{
		var processedRequests = 0;

		while (true)
		{
			while (resolveQueue.Count > 0)
			{
				var unit = resolveQueue.Dequeue();

				switch (unit)
				{
					case MosaType type:
						ResolveType(type);
						break;
					case MosaField field:
						ResolveField(field);
						break;
					case MosaMethod method:
						ResolveMethod(method);
						break;
					case MosaProperty property:
						ResolveProperty(property);
						break;
				}
			}

			if (processedRequests == genericInterfaceMethodInstances.Count)
				return;

			var requests = genericInterfaceMethodInstances.Skip(processedRequests).ToArray();
			processedRequests = genericInterfaceMethodInstances.Count;

			foreach (var interfaceMethod in requests)
			{
				if (interfaceMethod.HasOpenGenericParams || interfaceMethod.GenericArguments.Count == 0)
					continue;

				// Closing a method appends it to a type's method list and can discover more types.
				// Snapshot the candidates so resolution never mutates an active enumeration.
				var candidateTypes = metadata.TypeSystem.AllTypes.ToArray();

				foreach (var type in candidateTypes)
				{
					if (type.IsInterface || type.IsModule || type.HasOpenGenericParams)
						continue;

					if (!ImplementsInterface(type, interfaceMethod.DeclaringType))
						continue;

					CloseGenericInterfaceImplementation(type, interfaceMethod);
				}
			}
		}
	}

	private static bool ImplementsInterface(MosaType type, MosaType interfaceType)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			foreach (var declared in current.Interfaces)
			{
				if (new SigComparer().Equals(declared.GetTypeSig(), interfaceType.GetTypeSig()))
					return true;
			}
		}

		return false;
	}

	private void CloseGenericInterfaceImplementation(MosaType type, MosaMethod interfaceMethod)
	{
		var interfaceDefinition = FindOpenGenericDefinition(interfaceMethod);

		if (interfaceDefinition == null)
			return;

		for (var current = type; current != null; current = current.BaseType)
		{
			foreach (var candidate in current.Methods.ToArray())
			{
				if (candidate.HasOpenGenericParams && candidate.GenericArguments.Count == 0)
					continue;

				if (!IsGenericMethodMatch(interfaceDefinition, candidate, current))
					continue;

				var definition = FindOpenGenericDefinition(candidate) ?? candidate;
				var resolver = CreateTypeResolver(current);
				var genericArguments = interfaceMethod.GenericArguments.GetGenericArguments();

				// Interface dispatch is built for the concrete type. Attach an inherited closure to
				// that type as well, so its class method table contains the closed target.
				metadata.Loader.LoadGenericMethodInstance(definition.GetMethodDef(), type, genericArguments, resolver);
				return;
			}
		}
	}

	private static MosaMethod? FindOpenGenericDefinition(MosaMethod method)
	{
		var definition = method.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>()?.Definition;

		if (definition == null)
			return null;

		foreach (var candidate in method.DeclaringType.Methods)
		{
			var candidateDefinition = candidate.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>()?.Definition;

			if (candidateDefinition == definition && candidate.GenericArguments.Count > 0 && candidate.HasOpenGenericParams)
				return candidate;
		}

		return method.HasOpenGenericParams ? method : null;
	}

	private GenericArgumentResolver CreateTypeResolver(MosaType type)
	{
		var resolver = new GenericArgumentResolver();

		if (type.GenericArguments.Count > 0)
			resolver.PushTypeGenericArguments(type.GenericArguments.GetGenericArguments());

		return resolver;
	}

	private bool IsGenericMethodMatch(MosaMethod interfaceMethod, MosaMethod candidate, MosaType candidateType)
	{
		if (candidate.IsStatic || candidate.IsConstructor || candidate.IsTypeConstructor)
			return false;

		if (candidate.GenericArguments.Count != interfaceMethod.GenericArguments.Count)
			return false;

		if (GetNonExplicitMethodName(candidate) != GetNonExplicitMethodName(interfaceMethod))
			return false;

		var interfaceResolver = CreateTypeResolver(interfaceMethod.DeclaringType);
		var candidateResolver = CreateTypeResolver(candidateType);
		var comparer = new SigComparer();

		var interfaceSignature = interfaceResolver.Resolve(interfaceMethod.GetMethodSig());
		var candidateSignature = candidateResolver.Resolve(candidate.GetMethodSig());

		return interfaceSignature != null
			&& candidateSignature != null
			&& comparer.Equals(interfaceSignature, candidateSignature);
	}

	private static string GetNonExplicitMethodName(MosaMethod method)
	{
		var position = method.Name.LastIndexOf('.');
		return position < 0 ? method.Name : method.Name.Substring(position + 1);
	}

	private void ResolveInterfacesInBaseTypes(MosaType.Mutator mosaType, MosaType baseType)
	{
		foreach (var iface in baseType.Interfaces)
		{
			if (mosaType.Interfaces.Contains(iface))
				continue;

			mosaType.Interfaces.Add(iface);
		}

		if (baseType.BaseType != null)
		{
			ResolveInterfacesInBaseTypes(mosaType, baseType.BaseType);
		}
	}

	private MosaCustomAttribute.Argument ToMosaCAArgument(CAArgument arg)
	{
		var value = arg.Value;

		switch (value)
		{
			case UTF8String utf8String:
				{
					value = utf8String.String;
					break;
				}
			case TypeSig sig:
				{
					value = metadata.Loader.GetType(sig);
					break;
				}
			case List<CAArgument> values:
				{
					var resultArray = new MosaCustomAttribute.Argument[values.Count];
					for (var i = 0; i < resultArray.Length; i++)
					{
						resultArray[i] = ToMosaCAArgument(values[i]);
					}
					value = resultArray;
					break;
				}
		}

		return new MosaCustomAttribute.Argument(metadata.Loader.GetType(arg.Type), value);
	}

	private void ResolveCustomAttributes(MosaUnit.MutatorBase unit, IHasCustomAttribute obj)
	{
		foreach (var attr in obj.CustomAttributes)
		{
			var type = metadata.Loader.GetType(attr.AttributeType.ToTypeSig());
			var ctor = ((IMethodDefOrRef)attr.Constructor).ResolveMethod();
			MosaMethod? mosaCtor = null;
			foreach (var method in type.Methods)
			{
				var desc = method.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>();
				if (desc?.Token.Token == ctor.MDToken)
				{
					mosaCtor = method;
					break;
				}
			}
			if (mosaCtor == null)
				throw new AssemblyLoadException();

			var values = new MosaCustomAttribute.Argument[attr.ConstructorArguments.Count];
			for (var i = 0; i < values.Length; i++)
			{
				values[i] = ToMosaCAArgument(attr.ConstructorArguments[i]);
			}

			var namedArgs = new MosaCustomAttribute.NamedArgument[attr.NamedArguments.Count];
			for (var i = 0; i < namedArgs.Length; i++)
			{
				var namedArg = attr.NamedArguments[i];
				namedArgs[i] = new MosaCustomAttribute.NamedArgument(namedArg.Name, namedArg.IsField, ToMosaCAArgument(namedArg.Argument));
			}

			unit?.CustomAttributes?.Add(new MosaCustomAttribute(mosaCtor, values, namedArgs));
		}
	}

	private void ResolveType(MosaType type)
	{
		var resolver = new GenericArgumentResolver();

		var srcType = type;
		if (type.GenericArguments.Count > 0)
		{
			resolver.PushTypeGenericArguments(type.GenericArguments.GetGenericArguments());
			srcType = type.ElementType;
			Debug.Assert(srcType != null);
		}

		using (var mosaType = metadata.Controller.MutateType(type))
		{
			if (srcType.BaseType != null)
			{
				mosaType.BaseType = metadata.Loader.GetType(resolver.Resolve(srcType.BaseType.GetTypeSig()));
			}

			if (srcType.DeclaringType != null)
			{
				mosaType.DeclaringType = metadata.Loader.GetType(resolver.Resolve(srcType.DeclaringType.GetTypeSig()));
				mosaType.Namespace = srcType.DeclaringType.Namespace;
			}

			var ifaces = new List<MosaType>(srcType.Interfaces);
			mosaType.Interfaces.Clear();
			for (var i = 0; i < ifaces.Count; i++)
			{
				mosaType.Interfaces.Add(metadata.Loader.GetType(resolver.Resolve(ifaces[i].GetTypeSig())));
			}

			var declaredIfaces = new List<MosaType>(srcType.DeclaredInterfaces);
			mosaType.DeclaredInterfaces.Clear();
			foreach (var iface in declaredIfaces)
			{
				mosaType.DeclaredInterfaces.Add(metadata.Loader.GetType(resolver.Resolve(iface.GetTypeSig())));
			}

			mosaType.HasOpenGenericParams = type.GetTypeSig().HasOpenGenericParameter();

			var definition = srcType.GetUnderlyingObject<UnitDesc<TypeDef, TypeSig>>()?.Definition;
			if (definition == null)
				throw new InvalidOperationCompilerException("Source type definition is null!");

			ResolveGenericParameterConstraints(mosaType, definition, resolver);

			ResolveCustomAttributes(mosaType, definition);
		}

		// Add type again to make it easier to find
		metadata.Controller.AddType(type);
	}

	private void ResolveField(MosaField field)
	{
		var resolver = new GenericArgumentResolver();

		if (field.DeclaringType?.GenericArguments.Count > 0)
		{
			resolver.PushTypeGenericArguments(field.DeclaringType.GenericArguments.GetGenericArguments());
		}

		using var mosaField = metadata.Controller.MutateField(field);
		mosaField.FieldType = metadata.Loader.GetType(resolver.Resolve(field.GetFieldSig().Type));

		mosaField.HasOpenGenericParams = field.DeclaringType?.HasOpenGenericParams == true
										 || field.FieldType?.GetTypeSig().HasOpenGenericParameter() == true;

		var definition = field.GetUnderlyingObject<UnitDesc<FieldDef, FieldSig>>()?.Definition;
		if (definition == null)
			throw new InvalidOperationCompilerException("Field definition is null!");

		ResolveCustomAttributes(mosaField, definition);
	}

	private void ResolveProperty(MosaProperty property)
	{
		var resolver = new GenericArgumentResolver();

		if (property.DeclaringType?.GenericArguments.Count > 0)
		{
			resolver.PushTypeGenericArguments(property.DeclaringType.GenericArguments.GetGenericArguments());
		}

		using var mosaProperty = metadata.Controller.MutateProperty(property);
		mosaProperty.PropertyType = metadata.Loader.GetType(resolver.Resolve(property.GetPropertySig().RetType));

		var definition = property.GetUnderlyingObject<UnitDesc<PropertyDef, PropertySig>>()?.Definition;
		if (definition == null)
			throw new InvalidOperationCompilerException("Property definition is null!");

		ResolveCustomAttributes(mosaProperty, definition);
	}

	private void ResolveMethod(MosaMethod method)
	{
		if (method.DeclaringType == null)
			throw new InvalidOperationCompilerException("Method's declaring type is null!");

		var resolver = new GenericArgumentResolver();
		var hasOpening = method.DeclaringType.HasOpenGenericParams;

		if (method.DeclaringType.GenericArguments.Count > 0)
		{
			foreach (var i in method.DeclaringType.GenericArguments.GetGenericArguments())
			{
				hasOpening |= i.HasOpenGenericParameter();
			}

			resolver.PushTypeGenericArguments(method.DeclaringType.GenericArguments.GetGenericArguments());
		}

		if (method.GenericArguments.Count > 0)
		{
			foreach (var i in method.GenericArguments.GetGenericArguments())
			{
				hasOpening |= i.HasOpenGenericParameter();
			}

			resolver.PushMethodGenericArguments(method.GenericArguments.GetGenericArguments());
		}

		using var mosaMethod = metadata.Controller.MutateMethod(method);
		mosaMethod.Overrides.Clear();
		var desc = method.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>();

		if (desc == null)
			throw new InvalidOperationCompilerException("Underlying object for method is null!");

		if (desc.Signature == null)
			throw new InvalidOperationCompilerException("Signature for unit description is null!");

		var returnType = metadata.Loader.GetType(resolver.Resolve(desc.Signature.RetType));
		hasOpening |= returnType.HasOpenGenericParams;
		var pars = new List<MosaParameter>();

		Debug.Assert(desc.Signature.GetParamCount() + (desc.Signature.HasThis ? 1 : 0) == desc.Definition?.Parameters.Count);
		foreach (var param in desc.Definition.Parameters)
		{
			if (!param.IsNormalMethodParameter)
				continue;
			var paramType = metadata.Loader.GetType(resolver.Resolve(desc.Signature.Params[param.MethodSigIndex]));
			var parameter = metadata.Controller.CreateParameter();

			using (var mosaParameter = metadata.Controller.MutateParameter(parameter))
			{
				mosaParameter.Name = param.Name;
				mosaParameter.ParameterType = paramType;
				mosaParameter.DeclaringMethod = method;

				if (param.ParamDef != null)
				{
					mosaParameter.ParameterAttributes = (MosaParameterAttributes)param.ParamDef.Attributes;
					ResolveCustomAttributes(mosaParameter, param.ParamDef);
				}
			}

			pars.Add(parameter);
			hasOpening |= paramType.HasOpenGenericParams;
		}

		mosaMethod.Signature = new MosaMethodSignature(returnType, pars);

		ResolveGenericParameterConstraints(mosaMethod, desc.Definition, resolver);

		foreach (var methodImpl in desc.Definition.Overrides)
		{
			Debug.Assert(methodImpl.MethodBody == desc.Definition);
			mosaMethod.Overrides.Add(ResolveMethodOperand(methodImpl.MethodDeclaration, resolver));
		}

		if (desc.Definition.HasBody)
		{
			ResolveBody(desc.Definition, mosaMethod, desc.Definition.Body, resolver);
		}

		mosaMethod.HasOpenGenericParams = hasOpening;

		ResolveCustomAttributes(mosaMethod, desc.Definition);
	}

	/// <summary>
	/// Resolves the type constraints declared for each generic parameter of a type.
	/// </summary>
	private void ResolveGenericParameterConstraints(MosaType.Mutator mosaType, TypeDef definition, GenericArgumentResolver resolver)
	{
		if (!definition.HasGenericParameters)
			return;

		var genericParameters = definition.GenericParameters;

		for (var i = 0; i < genericParameters.Count && i < mosaType.GenericParameterConstraints.Count; i++)
		{
			ResolveConstraintTypes(mosaType.GenericParameterConstraints[i], genericParameters[i], resolver);
		}
	}

	/// <summary>
	/// Resolves the type constraints declared for each generic parameter of a method.
	/// </summary>
	private void ResolveGenericParameterConstraints(MosaMethod.Mutator mosaMethod, MethodDef definition, GenericArgumentResolver resolver)
	{
		if (!definition.HasGenericParameters)
			return;

		var genericParameters = definition.GenericParameters;

		for (var i = 0; i < genericParameters.Count && i < mosaMethod.GenericParameterConstraints.Count; i++)
		{
			ResolveConstraintTypes(mosaMethod.GenericParameterConstraints[i], genericParameters[i], resolver);
		}
	}

	/// <summary>
	/// Resolves the type constraints of a single generic parameter, substituting any generic
	/// arguments from the enclosing context.
	/// </summary>
	private void ResolveConstraintTypes(MosaGenericParameterConstraint constraint, GenericParam genericParam, GenericArgumentResolver resolver)
	{
		constraint.MutableTypes.Clear();

		foreach (var genericParamConstraint in genericParam.GenericParamConstraints)
		{
			var typeDefOrRef = genericParamConstraint.Constraint;

			if (typeDefOrRef == null)
				continue;

			var typeSig = resolver.Resolve(typeDefOrRef.ToTypeSig());

			if (typeSig == null)
				continue;

			var mosaType = metadata.Loader.GetType(typeSig);

			if (mosaType != null)
				constraint.MutableTypes.Add(mosaType);
		}
	}

	private static int ResolveOffset(CilBody body, Instruction? instruction)
	{
		if (instruction == null)
		{
			instruction = body.Instructions[^1];
			return (int)(instruction.Offset + instruction.GetSize());
		}

		return (int)instruction.Offset;
	}

	private void ResolveBody(MethodDef methodDef, MosaMethod.Mutator method, CilBody body, GenericArgumentResolver resolver)
	{
		method.LocalVariables.Clear();
		var index = 0;
		foreach (var variable in body.Variables)
		{
			method.LocalVariables.Add(new MosaLocal(
				variable.Name ?? "V_" + index,
				metadata.Loader.GetType(resolver.Resolve(variable.Type)),
				variable.Type.IsPinned));
			index++;
		}

		method.ExceptionBlocks.Clear();
		foreach (var eh in body.ExceptionHandlers)
		{
			method.ExceptionBlocks.Add(new MosaExceptionHandler(
				(ExceptionHandlerType)eh.HandlerType,
				ResolveOffset(body, eh.TryStart),
				ResolveOffset(body, eh.TryEnd),
				ResolveOffset(body, eh.HandlerStart),
				ResolveOffset(body, eh.HandlerEnd),
				eh.CatchType == null ? null : metadata.Loader.GetType(resolver.Resolve(eh.CatchType.ToTypeSig())),
				eh.FilterStart == null ? null : (int?)eh.FilterStart.Offset
			));
		}

		for (var clauseIndex = 0; clauseIndex < method.ExceptionBlocks.Count; clauseIndex++)
		{
			var clause = method.ExceptionBlocks[clauseIndex];
			var parentSpan = long.MaxValue;
			var funcletParentSpan = long.MaxValue;
			for (var candidateIndex = 0; candidateIndex < method.ExceptionBlocks.Count; candidateIndex++)
			{
				if (candidateIndex == clauseIndex)
					continue;

				var candidate = method.ExceptionBlocks[candidateIndex];
				if (candidate.TryStart <= clause.TryStart && candidate.TryEnd >= clause.TryEnd
					&& (candidate.TryStart != clause.TryStart || candidate.TryEnd != clause.TryEnd || candidateIndex < clauseIndex))
				{
					var span = (long)candidate.TryEnd - candidate.TryStart;
					if (span < parentSpan)
					{
						parentSpan = span;
						clause.ParentClauseIndex = candidateIndex;
					}
				}

				var handlerStart = clause.ExceptionHandlerType == ExceptionHandlerType.Filter && clause.FilterStart.HasValue
					? clause.FilterStart.Value
					: clause.HandlerStart;
				var candidateHandlerStart = candidate.ExceptionHandlerType == ExceptionHandlerType.Filter && candidate.FilterStart.HasValue
					? candidate.FilterStart.Value
					: candidate.HandlerStart;
				if (candidateHandlerStart <= handlerStart && candidate.HandlerEnd >= clause.HandlerEnd
					&& (candidateHandlerStart != handlerStart || candidate.HandlerEnd != clause.HandlerEnd || candidateIndex < clauseIndex))
				{
					var span = (long)candidate.HandlerEnd - candidateHandlerStart;
					if (span < funcletParentSpan)
					{
						funcletParentSpan = span;
						clause.FuncletParentClauseIndex = candidateIndex;
					}
				}
			}
		}

		for (var clauseIndex = 0; clauseIndex < method.ExceptionBlocks.Count; clauseIndex++)
		{
			var parentIndex = method.ExceptionBlocks[clauseIndex].FuncletParentClauseIndex;
			for (var depth = 0; parentIndex >= 0 && depth < method.ExceptionBlocks.Count; depth++)
			{
				if (parentIndex == clauseIndex)
					throw new InvalidDataException($"Cyclic exception funclet ownership in {methodDef.FullName}");

				parentIndex = method.ExceptionBlocks[parentIndex].FuncletParentClauseIndex;
			}

			if (parentIndex >= 0)
				throw new InvalidDataException($"Cyclic exception funclet ownership in {methodDef.FullName}");
		}

		method.MaxStack = methodDef.Body.MaxStack;

		method.Code.Clear();
		for (var i = 0; i < body.Instructions.Count; i++)
		{
			method.Code.Add(ResolveInstruction(body, i, resolver));
		}
	}

	private MosaInstruction ResolveInstruction(CilBody body, int index, GenericArgumentResolver resolver)
	{
		var instruction = body.Instructions[index];
		var prev = index == 0 ? null : (int?)body.Instructions[index - 1].Offset;
		var next = index == body.Instructions.Count - 1 ? null : (int?)body.Instructions[index + 1].Offset;

		var operand = instruction.Operand;

		// Special case: newarr instructions need to have their operand changed now so that the type is a SZArray
		if (instruction.OpCode == OpCodes.Newarr)
		{
			var typeSig = resolver.Resolve(((ITypeDefOrRef)instruction.Operand).ToTypeSig());
			var szArraySig = new SZArraySig(typeSig);
			operand = metadata.Loader.GetType(szArraySig);
		}
		else switch (instruction.Operand)
			{
				case ITypeDefOrRef @ref:
					{
						operand = ResolveTypeOperand(@ref, resolver);
						break;
					}
				case MemberRef { IsFieldRef: true } memberRef:
					{
						operand = ResolveFieldOperand(memberRef, resolver);
						break;
					}
				case MemberRef memberRef:
					{
						operand = ResolveMethodOperand(memberRef, resolver);
						break;
					}
				case IField field:
					{
						operand = ResolveFieldOperand(field, resolver);
						break;
					}
				case IMethod method:
					{
						operand = ResolveMethodOperand(method, resolver);
						break;
					}
				case Local local:
					{
						operand = local.Index;
						break;
					}
				case Parameter parameter:
					{
						operand = parameter.Index;
						break;
					}
				case Instruction instructionOperand:
					{
						operand = (int)instructionOperand.Offset;
						break;
					}
				case Instruction[] targets:
					{
						var offsets = new int[targets.Length];
						for (var i = 0; i < offsets.Length; i++)
						{
							offsets[i] = (int)targets[i].Offset;
						}

						operand = offsets;
						break;
					}
				case string s:
					{
						operand = metadata.Cache.GetStringId(s);
						break;
					}
			}

		var code = (ushort)instruction.OpCode.Code;
		if (code > 0xff)    // To match compiler's opcode values
		{
			code = (ushort)(0x100 + (code & 0xff));
		}

		var sequencePoint = body.GetSequencePoint(instruction);

		return new MosaInstruction
		{
			Offset = (int)instruction.Offset,
			OpCode = code,
			Operand = operand,
			Previous = prev,
			Next = next,
			Document = sequencePoint?.Document.Url,
			StartLine = sequencePoint?.StartLine ?? 0,
			StartColumn = sequencePoint?.StartColumn ?? 0,
			EndLine = sequencePoint?.EndLine ?? 0,
			EndColumn = sequencePoint?.EndColumn ?? 0,
		};
	}

	private MosaField ResolveFieldOperand(IField operand, GenericArgumentResolver resolver)
	{
		TypeSig declType;
		if (operand is not FieldDef fieldDef)
		{
			var memberRef = (MemberRef)operand;
			fieldDef = memberRef.ResolveFieldOrThrow();
			declType = memberRef.DeclaringType.ToTypeSig();
		}
		else
		{
			declType = fieldDef.DeclaringType.ToTypeSig();
		}

		var fieldToken = fieldDef.MDToken;

		var type = metadata.Loader.GetType(resolver.Resolve(declType));
		foreach (var field in type.Fields)
		{
			var desc = field.GetUnderlyingObject<UnitDesc<FieldDef, FieldSig>>();
			if (desc?.Token.Token == fieldToken)
			{
				return field;
			}
		}
		throw new AssemblyLoadException();
	}

	private MosaMethod? ResolveArrayMethod(IMethod method, GenericArgumentResolver resolver)
	{
		var type = metadata.Loader.GetType(resolver.Resolve(method.DeclaringType.ToTypeSig()));

		if (method.Name == "Get")
			return type.FindMethodByName("Get");
		if (method.Name == "Set")
			return type.FindMethodByName("Set");
		if (method.Name == "AddressOf")
			return type.FindMethodByName("AddressOf");
		if (method.Name == ".ctor")
			return type.FindMethodByName(".ctor");

		throw new AssemblyLoadException();
	}

	private MosaMethod? ResolveMethodOperand(IMethod operand, GenericArgumentResolver? resolver)
	{
		if (resolver != null)
		{
			if (operand is MethodSpec spec)
			{
				var instance = metadata.Loader.LoadGenericMethodInstance(spec, resolver);

				if (instance.DeclaringType.IsInterface && !instance.HasOpenGenericParams && instance.GenericArguments.Count > 0)
					genericInterfaceMethodInstances.Add(instance);

				return instance;
			}

			if (operand.DeclaringType.TryGetArraySig() != null || operand.DeclaringType.TryGetSZArraySig() != null)
				return ResolveArrayMethod(operand, resolver);
		}

		TypeSig? declType;
		if (operand is not MethodDef methodDef)
		{
			var memberRef = (MemberRef)operand;
			methodDef = memberRef.ResolveMethodOrThrow();
			declType = memberRef.DeclaringType.ToTypeSig();
		}
		else
		{
			declType = methodDef.DeclaringType.ToTypeSig();
		}

		if (resolver != null)
			declType = resolver.Resolve(declType);

		var methodToken = methodDef.MDToken;

		var type = metadata.Loader.GetType(declType);
		foreach (var method in type.Methods)
		{
			var desc = method.GetUnderlyingObject<UnitDesc<MethodDef, MethodSig>>();
			if (desc?.Token.Token == methodToken)
			{
				return method;
			}
		}

		throw new AssemblyLoadException();
	}

	private MosaType ResolveTypeOperand(ITypeDefOrRef operand, GenericArgumentResolver resolver)
	{
		return metadata.Loader.GetType(resolver.Resolve(operand.ToTypeSig()));
	}

	private void ResolveSZArray(MosaType? arrayType)
	{
		if (arrayType?.ArrayInfo != MosaArrayInfo.Vector)
			throw new CompilerException("Type must be a SZ Array.");

		var typeSystem = arrayType.TypeSystem;
		var szHelper = typeSystem.GetType(typeSystem.CorLib, "System.Array+SZArrayHelper");

		if (szHelper == null)
			throw new InvalidOperationCompilerException("Type is null or does not exist");

		using var type = typeSystem.Controller.MutateType(arrayType);
		using var szHelperType = typeSystem.Controller.MutateType(szHelper);
		// Add the methods to the mutable type
		var methods = szHelper
			.Methods
			.Where(x => x.GenericArguments.Count > 0 && x.GenericArguments[0] == arrayType.ElementType)
			.ToList();

		foreach (var method in methods)
		{
			// HACK: the normal Equals for methods only compares signatures which causes issues with wrong methods being removed from the list
			(szHelperType.Methods as List<MosaMethod>)?.RemoveAll(x => ReferenceEquals(x, method));

			using (var mMethod = typeSystem.Controller.MutateMethod(method))
			{
				mMethod.DeclaringType = arrayType;
			}

			type.Methods?.Add(method);
		}

		// Add interfaces to the type and copy properties from interfaces into type so we can expose them
		var list = new LinkedList<MosaType?>();
		list.AddLast(typeSystem.GetType(typeSystem.CorLib, "System.Collections.Generic.IList`1<" + arrayType.ElementType?.FullName + ">"));
		list.AddLast(typeSystem.GetType(typeSystem.CorLib, "System.Collections.Generic.ICollection`1<" + arrayType.ElementType?.FullName + ">"));
		list.AddLast(typeSystem.GetType(typeSystem.CorLib, "System.Collections.Generic.IEnumerable`1<" + arrayType.ElementType?.FullName + ">"));
		foreach (var iface in list)
		{
			if (iface == null)
				throw new InvalidOperationCompilerException("Interface is null or does not exist");

			type.Interfaces.Add(iface);
			type.DeclaredInterfaces.Add(iface);
			foreach (var property in iface.Properties)
			{
				var newProperty = typeSystem.Controller.CreateProperty(property);
				using (var mProperty = typeSystem.Controller.MutateProperty(newProperty))
				{
					mProperty.DeclaringType = arrayType;
				}
				type.Properties?.Add(newProperty);
			}
		}
	}
}
