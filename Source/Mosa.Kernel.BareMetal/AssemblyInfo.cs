// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Mosa.BareMetal.TestWorld.x64")]
[assembly: InternalsVisibleTo("Mosa.BareMetal.Nova.x86")]
[assembly: InternalsVisibleTo("Mosa.Kernel.BareMetal.x86")]
[assembly: InternalsVisibleTo("Mosa.Kernel.BareMetal.x64")]

namespace System.Runtime.CompilerServices
{
	[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
	internal sealed class InternalsVisibleToAttribute : Attribute
	{
		public InternalsVisibleToAttribute(string assemblyName)
		{ }
	}
}
