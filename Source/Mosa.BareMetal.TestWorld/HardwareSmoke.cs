// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.TestWorld;

public static class HardwareSmoke
{
	public static bool RunIfRequested(string architecture)
	{
		var runId = BootOptions.GetValue("hardware-run");
		if (string.IsNullOrEmpty(runId))
			return false;

		Debug.WriteLine("MOSA-HW-START ", runId);
		Debug.WriteLine("MOSA-HW-ARCH ", architecture);
		var values = new int[4];
		values[0] = 17;
		values[1] = 25;
		values[2] = values[0] + values[1];
		values[3] = values[2] * 2;
		if (values[2] != 42 || values[3] != 84)
		{
			Debug.WriteLine("MOSA-HW-FAIL arithmetic-memory");
			return true;
		}

		Debug.WriteLine("MOSA-HW-PASS arithmetic-memory");
		Debug.WriteLine("MOSA-HW-END ", runId);
		return true;
	}
}
