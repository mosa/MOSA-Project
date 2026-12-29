// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Mosa.BareMetal.TestWorld.x64")]
[assembly: InternalsVisibleTo("Mosa.BareMetal.Nova.x86")]

namespace System.Runtime.CompilerServices
{
	[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
	internal sealed class InternalsVisibleToAttribute : Attribute
	{
		public InternalsVisibleToAttribute(string assemblyName) { }
	}
}
