// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Common;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework;

public class MethodScanner
{
	private const string UnitTestAttributeName = "Mosa.UnitTests.MosaUnitTestAttribute";
	private const int TraceLevel = 5;

	public bool IsEnabled { get; set; }

	private Compiler Compiler { get; }

	private MosaTypeLayout TypeLayout { get; }

	private TypeSystem TypeSystem { get; }

	private readonly HashSet<MosaType> allocatedTypes = new HashSet<MosaType>();
	private readonly HashSet<MosaMethod> invokedMethods = new HashSet<MosaMethod>();
	private readonly HashSet<MosaMethod> scheduledMethods = new HashSet<MosaMethod>();
	private readonly HashSet<MosaField> accessedFields = new HashSet<MosaField>();

	private readonly HashSet<MosaType> invokedInteraceTypes = new HashSet<MosaType>();
	private readonly KeyedList<MosaType, uint> interfaceSlots = new KeyedList<MosaType, uint>();

	private MosaMethod lastSource;
	private bool reflectiveConstructorsScheduled;

	private readonly TraceLog Trace;

	private readonly object _lock = new object();

	public MethodScanner(Compiler compiler)
	{
		Compiler = compiler;
		TypeSystem = compiler.TypeSystem;
		TypeLayout = compiler.TypeLayout;
		IsEnabled = compiler.MosaSettings.MethodScanner;

		if (Compiler.IsTraceable(TraceLevel))
		{
			Trace = new TraceLog(TraceType.GlobalDebug, null, null, "MethodScanner");
		}

		Initialize();
	}

	public void Complete()
	{
		if (!IsEnabled)
			return;

		if (!Compiler.Statistics)
			return;

		MoreLogInfo();

		var totalTypes = 0;
		var totalMethods = 0;

		foreach (var type in TypeSystem.AllTypes)
		{
			if (type.IsModule)
				continue;

			totalTypes++;

			foreach (var method in type.Methods)
			{
				if (!(!method.HasImplementation && method.IsAbstract) && !method.HasOpenGenericParams && !method.DeclaringType.HasOpenGenericParams)
				{
					totalMethods++;
				}
			}
		}

		Compiler.GlobalCounters.Set("MethodScanner.TotalTypes", totalTypes);
		Compiler.GlobalCounters.Set("MethodScanner.TotalMethods", totalMethods);

		Compiler.GlobalCounters.Set("MethodScanner.AllocatedTypes", allocatedTypes.Count);
		Compiler.GlobalCounters.Set("MethodScanner.InvokedMethods", invokedMethods.Count);
		Compiler.GlobalCounters.Set("MethodScanner.ScheduledMethods", scheduledMethods.Count);
		Compiler.GlobalCounters.Set("MethodScanner.AccessedFields", accessedFields.Count);
		Compiler.GlobalCounters.Set("MethodScanner.InvokedInterfaceType", invokedInteraceTypes.Count);

		Compiler.PostTraceLog(Trace);
	}

	private void MarkMethodInvoked(MosaMethod method)
	{
		var methodData = Compiler.GetMethodData(method);

		var lockTimer = Stopwatch.StartNew();
		lock (invokedMethods)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer, invokedMethods);

			methodData.IsInvoked = true;
			invokedMethods.Add(method);
		}
	}

	public void TypeAllocated(MosaType type, MosaMethod source)
	{
		if (!IsEnabled)
			return;

		var lockTimer1 = Stopwatch.StartNew();
		lock (allocatedTypes)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer1, allocatedTypes);

			if (allocatedTypes.Contains(type))
				return;

			allocatedTypes.Add(type);
		}

		if (Trace != null)
		{
			var lockTimer2 = Stopwatch.StartNew();
			lock (Trace)
			{
				Compiler.LockMonitor.RecordLockWait(lockTimer2, Trace);

				if ((lastSource == null && source != null) || lastSource != source)
				{
					Trace.Log($"> Method: {(source == null ? "[NULL]" : source.FullName)}");
					lastSource = source;
				}
				Trace.Log($" >>> Allocated: {type.FullName}");
			}
		}

		var lockTimer3 = Stopwatch.StartNew();
		lock (_lock)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer3, _lock);

			Compiler.CompilerData.GetTypeData(type).IsTypeAllocated = true;

			// find all invoked methods for this type
			ScheduleMethods(type);
			ScheduleInterfaces(type);
		}
	}

	private void ScheduleInterfaces(MosaType type)
	{
		foreach (var interfaceType in invokedInteraceTypes)
		{
			if (!MosaTypeLayout.ImplementsInterface(type, interfaceType))
				continue;

			var interfaceMethodTable = TypeLayout.GetInterfaceTable(type, interfaceType);

			if (interfaceMethodTable == null)
				continue;

			var list = interfaceSlots.Get(interfaceType);

			foreach (var slot in list)
			{
				if (slot >= interfaceMethodTable.Length)
					continue;

				var imethod = interfaceMethodTable[slot];

				// A null entry is a non-dispatchable interface slot (static or body-less member).
				if (imethod == null)
					continue;

				ScheduleMethod(imethod);
			}
		}
	}

	public void MethodInvoked(MosaMethod method, MosaMethod source)
	{
		if (!IsEnabled)
			return;

		MethodInvoked(method, source, false);
	}

	public void MethodDirectInvoked(MosaMethod method, MosaMethod source)
	{
		if (!IsEnabled)
			return;

		MethodInvoked(method, source, true);
	}

	public void InterfaceMethodInvoked(MosaMethod method, MosaMethod source)
	{
		if (!IsEnabled)
			return;

		MarkMethodInvoked(method);

		if (Trace != null)
		{
			var lockTimer1 = Stopwatch.StartNew();
			lock (Trace)
			{
				Compiler.LockMonitor.RecordLockWait(lockTimer1, Trace);

				if ((lastSource == null && source != null) || lastSource != source)
				{
					Trace.Log($"> Method: {(source == null ? "[NONE]" : source.FullName)}");
					lastSource = source;
				}

				Trace.Log($" >> Invoked: {method.FullName}{(method.IsStatic ? " [Static]" : " [Virtual]")}");
			}
		}

		var lockTimer2 = Stopwatch.StartNew();
		lock (_lock)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer2, _lock);

			invokedInteraceTypes.Add(method.DeclaringType);

			var slot = TypeLayout.GetMethodSlot(method);
			var interfaceType = method.DeclaringType;

			interfaceSlots.AddIfNew(interfaceType, slot);

			// For every allocated type that implements this interface method, schedule the type's interface method
			foreach (var type in TypeSystem.AllTypes)
			{
				if (type.IsInterface)
					continue;

				if (!MosaTypeLayout.ImplementsInterface(type, interfaceType))
					continue;

				var lockTimer3 = Stopwatch.StartNew();
				lock (allocatedTypes)
				{
					Compiler.LockMonitor.RecordLockWait(lockTimer3, allocatedTypes);

					if (!allocatedTypes.Contains(type))
						continue;
				}

				var interfaceMethodTable = TypeLayout.GetInterfaceTable(type, interfaceType); // this can be slow

				if (interfaceMethodTable == null || slot >= interfaceMethodTable.Length)
					continue;

				var imethod = interfaceMethodTable[slot];

				// A null entry is a non-dispatchable interface slot (static or body-less member).
				if (imethod == null)
					continue;

				// schedule this type's interface method implementation
				ScheduleMethod(imethod);
			}
		}
	}

	private void MethodInvoked(MosaMethod method, MosaMethod source, bool direct)
	{
		if (!IsEnabled)
			return;

		MarkMethodInvoked(method);

		if (Trace != null)
		{
			lock (Trace)
			{
				if ((lastSource == null && source != null) || lastSource != source)
				{
					Trace.Log($"> Method: {(source == null ? "[NONE]" : source.FullName)}");
					lastSource = source;
				}

				Trace.Log($" >> Invoked: {method.FullName}{(method.IsStatic ? " [Static]" : " [Virtual]")}");
			}
		}

		lock (_lock)
		{
			// A default interface implementation is dispatched directly from the interface method
			// table, so the interface method itself is the compilation target. Interface types are
			// never in allocatedTypes and have no derived types, so the virtual path below would
			// never schedule it.
			if (method.DeclaringType.IsInterface && method.HasImplementation)
			{
				ScheduleMethod(method);
				return;
			}

			if (method.IsStatic || method.IsConstructor || method.DeclaringType.IsValueType || direct)
			{
				ScheduleMethod(method);
			}
			else
			{
				bool contains;

				lock (allocatedTypes)
				{
					contains = allocatedTypes.Contains(method.DeclaringType);
				}

				if (contains)
				{
					ScheduleMethod(method);
				}

				var slot = TypeLayout.GetMethodSlot(method);

				ScheduleDerivedMethods(method.DeclaringType, slot);
			}
		}
	}

	private void ScheduleDerivedMethods(MosaType type, uint slot)
	{
		var children = TypeLayout.GetDerivedTypes(type);

		if (children == null)
			return;

		foreach (var derived in children)
		{
			bool contains;

			var lockTimer = Stopwatch.StartNew();
			lock (allocatedTypes)
			{
				Compiler.LockMonitor.RecordLockWait(lockTimer, allocatedTypes);

				contains = allocatedTypes.Contains(derived);
			}

			if (contains)
			{
				var derivedMethod = TypeLayout.GetMethodBySlot(derived, slot);

				MarkMethodInvoked(derivedMethod);

				ScheduleMethod(derivedMethod);
			}

			ScheduleDerivedMethods(derived, slot);
		}
	}

	private void ScheduleMethods(MosaType type)
	{
		var currentType = type;

		var slots = new bool[TypeLayout.GetMethodTable(type).Count];

		while (currentType != null)
		{
			foreach (var method in currentType.Methods)
			{
				bool contains;

				var lockTimer = Stopwatch.StartNew();
				lock (invokedMethods)
				{
					Compiler.LockMonitor.RecordLockWait(lockTimer, invokedMethods);

					contains = invokedMethods.Contains(method);
				}

				if (contains)
				{
					var slot = TypeLayout.GetMethodSlot(method);

					if (slots[slot])
						continue;

					slots[slot] = true;

					ScheduleMethod(TypeLayout.GetMethodBySlot(type, slot));
				}
			}

			currentType = currentType.BaseType;
		}
	}

	private void ScheduleMethod(MosaMethod method)
	{
		lock (scheduledMethods)
		{
			if (scheduledMethods.Contains(method))
				return;

			scheduledMethods.Add(method);

			if (Trace != null)
			{
				lock (Trace)
					Trace.Log($" ==> Scheduling: {method}{(method.IsStatic ? " [Static]" : " [Virtual]")}");
			}

			Compiler.MethodScheduler.Schedule(method);
		}
	}

	public void ScheduleReflectiveConstructors(MosaMethod source)
	{
		if (!IsEnabled)
			return;

		lock (_lock)
		{
			if (reflectiveConstructorsScheduled)
				return;

			reflectiveConstructorsScheduled = true;

			foreach (var type in TypeSystem.AllTypes)
			{
				if (type.IsModule || type.IsInterface || type.HasOpenGenericParams || type.IsPointer)
					continue;

				foreach (var method in type.Methods)
				{
					if (!method.IsConstructor || method.HasOpenGenericParams || method.Signature.Parameters.Count != 0)
						continue;

					TypeAllocated(type, source);
					MethodDirectInvoked(method, source);
				}
			}
		}
	}

	public void Initialize()
	{
		if (!IsEnabled)
			return;

		ScheduleEntryPoint();

		ScheduleRequiredMethods();

		ScheduleUnitTests();
	}

	private void ScheduleUnitTests()
	{
		// Collect all unit tests methods
		foreach (var type in TypeSystem.AllTypes)
		{
			var allocateType = false;

			foreach (var method in type.Methods)
			{
				if (!method.IsStatic)
					continue;

				var methodAttribute = method.FindCustomAttribute(UnitTestAttributeName);

				if (methodAttribute != null)
				{
					MarkMethodInvoked(method);

					ScheduleMethod(method);
					allocateType = true;
				}
			}

			if (allocateType)
			{
				TypeAllocated(type, null);
			}
		}
	}

	private void ScheduleEntryPoint()
	{
		var entryPoint = TypeSystem.EntryPoint;

		if (entryPoint != null)
		{
			MarkMethodInvoked(entryPoint);
			ScheduleMethod(entryPoint);
		}
	}

	private void ScheduleRequiredMethods()
	{
		if (!Compiler.Architecture.ScheduleRuntimeRootTypes)
			return;

		TypeAllocated(TypeSystem.GetType("System.Object"), null);
		TypeAllocated(TypeSystem.GetType("System.String"), null);
		TypeAllocated(TypeSystem.GetType("System.Type"), null);
		TypeAllocated(TypeSystem.GetType("System.Exception"), null);
		TypeAllocated(TypeSystem.GetType("System.Delegate"), null);

		//var arrayType = TypeSystem.GetTypeByName("System", "Array");
		//allocatedTypes.Add(arrayType);
	}

	public void AccessedField(MosaField field)
	{
		if (!IsEnabled)
			return;

		if (!field.IsStatic)
			return;

		var lockTimer = Stopwatch.StartNew();
		lock (accessedFields)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer, accessedFields);

			accessedFields.AddIfNew(field);
		}
	}

	public bool IsFieldAccessed(MosaField field)
	{
		if (!IsEnabled)
			return true; // always

		lock (accessedFields)
			return accessedFields.Contains(field);
	}

	public bool IsTypeAllocated(MosaType type)
	{
		if (!IsEnabled)
			return true; // always

		lock (allocatedTypes)
			return allocatedTypes.Contains(type);
	}

	public bool IsMethodInvoked(MosaMethod method)
	{
		if (!IsEnabled)
			return true; // always

		lock (invokedMethods)
			return invokedMethods.Contains(method);
	}

	public void MoreLogInfo()
	{
		foreach (var type in TypeSystem.AllTypes)
		{
			if (type.IsModule)
				continue;

			if (!IsTypeAllocated(type))
			{
				Trace?.Log($"Type Excluded: {type.FullName}");
			}

			foreach (var method in type.Methods)
			{
				if (!IsMethodInvoked(method))
				{
					Trace?.Log($"Method Excluded: {method.FullName}");
				}
			}
		}
	}
}
