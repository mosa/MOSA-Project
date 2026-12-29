// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.UnitTests;

namespace Mosa.Utility.UnitTests;

public class Discovery
{
	private static readonly object TerminationDiscoveryLock = new();

	public static Type CombinationType = Assembly.Load("Mosa.Utility.UnitTests").GetTypes().First(t => t.Name == "Combinations");
	public static Type SeriesType = Assembly.Load("Mosa.Utility.UnitTests").GetTypes().First(t => t.Name == "Series2");

	public static List<UnitTestInfo> DiscoverUnitTests(string filter = null, bool includeFuzzy = false)
	{
		var unitTests = new List<UnitTestInfo>();

		var assemblies = new List<Assembly> { typeof(MosaUnitTestAttribute).Assembly };
		if (includeFuzzy)
		{
			var fuzzyAssemblyPath = Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.Fuzzy.dll");
			if (!File.Exists(fuzzyAssemblyPath))
				throw new FileNotFoundException("Fuzzy tests are not built. Build Source/Mosa.UnitTests.Fuzzy/Mosa.UnitTests.Fuzzy.csproj before using -fuzzy.", fuzzyAssemblyPath);

			assemblies.Add(Assembly.LoadFrom(fuzzyAssemblyPath));
		}

		var methods = assemblies.SelectMany(assembly => assembly.GetTypes())
			.SelectMany(t => t.GetMethods())
			.Where(method => method.CustomAttributes.Any(attributeData => attributeData.AttributeType.FullName == typeof(MosaUnitTestAttribute).FullName))
			.ToArray();

		foreach (var method in methods)
		{
			var fullMethodName = method.DeclaringType.FullName + "." + method.Name;

			if (filter != null && !fullMethodName.Contains(filter))
				continue;

			if (FaultFixtureGuard.RequiresValidation(method))
				FaultFixtureGuard.Validate();

			var attributes = GetUnitTestAttributes(method).ToArray();
			ValidateTerminationDeclaration(method, fullMethodName, attributes);
			foreach (var attribute in attributes)
			{
				foreach (var paramValues in GetParameters(attribute))
				{
					var unitTest = new UnitTestInfo
					{
						MethodInfo = method,
						FullMethodName = fullMethodName,
						Values = paramValues,
						UnitTestAttribute = attribute,
					};

					unitTests.Add(unitTest);

					if (attribute.ExpectTermination)
						GetExpectedTermination(unitTest);
					else
						GetExpectedResult(unitTest);
				}
			}
		}

		return unitTests;
	}

	private static void ValidateTerminationDeclaration(MethodInfo method, string fullMethodName, MosaUnitTestAttribute[] attributes)
	{
		var selected = attributes.Where(attribute => attribute.ExpectTermination).ToArray();
		if (selected.Length == 0)
			return;
		if (selected.Length != 1 || attributes.Length != 1 || !method.IsStatic || method.IsGenericMethodDefinition
			|| method.ReturnType != typeof(void) || method.GetParameters().Length != 0 || selected[0].Series != null
			|| selected[0].ParamCount != 0)
			throw new InvalidOperationException($"Expected-termination test {fullMethodName} must have one attribute and be static, non-generic, parameterless, and void.");
		if (selected[0].ExpectedTerminationTrace <= 0 || ((ulong)selected[0].ExpectedTerminationTrace & ~TerminationTrace.TraceMask) != 0)
			throw new InvalidOperationException($"Expected-termination test {fullMethodName} has an invalid cleanup trace.");
		TerminationTrace.ValidateDeclaredTrace((ulong)selected[0].ExpectedTerminationTrace);
	}

	private static void GetExpectedTermination(UnitTestInfo unitTest)
	{
		lock (TerminationDiscoveryLock)
		{
			var method = unitTest.MethodInfo;
			TerminationTrace.Reset();
			try
			{
				method.Invoke(null, null);
				throw new InvalidOperationException($"Expected-termination test {unitTest.FullMethodName} returned normally.");
			}
			catch (TargetInvocationException exception)
			{
				var actual = exception.InnerException;
				var expectedType = TerminationTrace.ExpectedException;
				if (expectedType == null || actual == null || actual.GetType() != expectedType || TerminationTrace.Overflow || !TerminationTrace.IsArmed)
					throw new InvalidOperationException($"Expected-termination test {unitTest.FullMethodName} did not produce its declared exception and valid cleanup trace.", actual);

				unitTest.ExpectedTerminationException = expectedType;
				unitTest.ExpectedTerminationTrace = TerminationTrace.Trace;
				if (unitTest.ExpectedTerminationTrace != unchecked((ulong)unitTest.UnitTestAttribute.ExpectedTerminationTrace))
					throw new InvalidOperationException($"Expected-termination test {unitTest.FullMethodName} cleanup trace does not match its declaration.");
			}
			finally
			{
				TerminationTrace.Reset();
			}
		}
	}

	private static IEnumerable<MosaUnitTestAttribute> GetUnitTestAttributes(MethodInfo method)
	{
		foreach (var attributeData in method.CustomAttributes)
		{
			if (attributeData.AttributeType.FullName != typeof(MosaUnitTestAttribute).FullName)
				continue;

			var parameterTypes = attributeData.Constructor.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
			var constructor = typeof(MosaUnitTestAttribute).GetConstructor(parameterTypes);
			if (constructor == null)
				throw new InvalidOperationException($"No matching {nameof(MosaUnitTestAttribute)} constructor was found.");

			var arguments = attributeData.ConstructorArguments.Select(argument => argument.Value).ToArray();
			var attribute = (MosaUnitTestAttribute)constructor.Invoke(arguments);

			foreach (var namedArgument in attributeData.NamedArguments)
			{
				var property = typeof(MosaUnitTestAttribute).GetProperty(namedArgument.MemberName);
				if (property == null)
					throw new InvalidOperationException($"No matching {nameof(MosaUnitTestAttribute)} property was found for '{namedArgument.MemberName}'.");

				property.SetValue(attribute, namedArgument.TypedValue.Value);
			}

			yield return attribute;
		}
	}

	private static List<object[]> GetParameters(MosaUnitTestAttribute unitTest)
	{
		var list = new List<object[]>();

		if (unitTest.Series != null)
		{
			var property = CombinationType.GetProperty(unitTest.Series);

			var value = property.GetValue("Value");

			foreach (var param in (IEnumerable<object[]>)value)
			{
				list.Add(param);
			}
		}
		else if (unitTest.ParamCount == 0)
		{
			list.Add(new object[] { });
		}
		else if (unitTest.ParamCount == 1)
		{
			foreach (var p1 in GetParamList(unitTest, 1))
			{
				list.Add(new object[] { p1 });
			}
		}
		else if (unitTest.ParamCount == 2)
		{
			foreach (var p1 in GetParamList(unitTest, 1))
			{
				foreach (var p2 in GetParamList(unitTest, 2))
				{
					list.Add(new object[] { p1, p2 });
				}
			}
		}
		else if (unitTest.ParamCount == 3)
		{
			foreach (var p1 in GetParamList(unitTest, 1))
			{
				foreach (var p2 in GetParamList(unitTest, 2))
				{
					foreach (var p3 in GetParamList(unitTest, 3))
					{
						list.Add(new object[] { p1, p2, p3 });
					}
				}
			}
		}
		else if (unitTest.ParamCount == 4)
		{
			foreach (var p1 in GetParamList(unitTest, 1))
			{
				foreach (var p2 in GetParamList(unitTest, 2))
				{
					foreach (var p3 in GetParamList(unitTest, 3))
					{
						foreach (var p4 in GetParamList(unitTest, 4))
						{
							list.Add(new object[] { p1, p2, p3, p4 });
						}
					}
				}
			}
		}
		else if (unitTest.ParamCount == 5)
		{
			foreach (var p1 in GetParamList(unitTest, 1))
			{
				foreach (var p2 in GetParamList(unitTest, 2))
				{
					foreach (var p3 in GetParamList(unitTest, 3))
					{
						foreach (var p4 in GetParamList(unitTest, 4))
						{
							foreach (var p5 in GetParamList(unitTest, 5))
							{
								list.Add(new object[] { p1, p2, p3, p4, p5 });
							}
						}
					}
				}
			}
		}

		return list;
	}

	private static IEnumerable<object> GetParamList(MosaUnitTestAttribute unitTest, int index)
	{
		var param = GetParam(unitTest, index);

		if (param is string)
		{
			var s = param as string;

			var property = SeriesType.GetProperty(s);

			var values = property.GetValue("Value");

			var val = (IEnumerable<object>)values;

			foreach (var p in val)
			{
				yield return p;
			}
		}
		else
		{
			yield return param;
		}
	}

	private static object GetParam(MosaUnitTestAttribute unitTest, int index)
	{
		return index switch
		{
			1 => unitTest.Param1 ?? unitTest.ParamSeries1,
			2 => unitTest.Param2 ?? unitTest.ParamSeries2,
			3 => unitTest.Param3 ?? unitTest.ParamSeries3,
			4 => unitTest.Param4 ?? unitTest.ParamSeries4,
			5 => unitTest.Param5 ?? unitTest.ParamSeries5,
			_ => null
		};
	}

	private static void GetExpectedResult(UnitTestInfo unitTest)
	{
		try
		{
			unitTest.Expected = unitTest.MethodInfo.Invoke(null, unitTest.Values);
		}
		catch (Exception e)
		{
			if (e.InnerException is DivideByZeroException or OverflowException)
			{
				unitTest.Skip = true;
			}
			else
			{
				unitTest.Skip = true;
			}
		}
	}
}
