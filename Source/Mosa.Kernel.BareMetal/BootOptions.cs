// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class BootOptions
{
	private static Pointer StaticOptions;
	private static Pointer RuntimeOptions;

	public static void SetupStaticOptions() => StaticOptions = Intrinsic.GetBootOptions();

	public static void Setup()
	{
		SetupStaticOptions();
		RuntimeOptions = Multiboot.CommandLinePointer;
		BootSettings.EnableExperimentalSecondaryProcessorStartup = IsValue("secondary-processors", "1") ||
			IsValue("experimental-secondary-processor-start", "1");
		BootSettings.EnableExperimentalSecondaryProcessorScheduling = IsValue("experimental-secondary-scheduler", "1");

		var debug = GetValue("Debug.Option");

		if (debug != null)
		{
			Debug.WriteLine("Debug.Option: ", debug);
		}
		else
		{
			Debug.WriteLine("Debug.Option: None");
		}
	}

	public static string GetValue(string key)
	{
		var result = GetValue(StaticOptions, key);

		if (string.IsNullOrEmpty(result))
		{
			result = GetValue(RuntimeOptions, key);
		}

		return result;
	}

	public static bool Contains(string value)
	{
		if (Contains(StaticOptions, value))
			return true;

		return Contains(RuntimeOptions, value);
	}

	public static bool IsValue(string key, string value)
	{
		return IsValue(StaticOptions, key, value) || IsValue(RuntimeOptions, key, value);
	}

	private static bool IsValue(Pointer options, string key, string value)
	{
		if (options.IsNull)
			return false;

		var keyLength = key.Length;
		var valueLength = value.Length;
		var hasValue = false;
		var matches = true;
		var keyIndex = 0;
		var valueIndex = 0;
		var at = 0;

		while (true)
		{
			var c = Intrinsic.Load8(options, at);
			at++;

			if (c == 0 || c == ',')
			{
				if (hasValue && matches && keyIndex == keyLength && valueIndex == valueLength)
					return true;

				if (c == 0)
					return false;

				hasValue = false;
				matches = true;
				keyIndex = 0;
				valueIndex = 0;
				continue;
			}

			if (!hasValue && c == '=')
			{
				hasValue = true;
				continue;
			}

			if (hasValue)
			{
				if (valueIndex >= valueLength || c != (byte)value[valueIndex])
					matches = false;
				valueIndex++;
			}
			else
			{
				if (keyIndex >= keyLength || c != (byte)key[keyIndex])
					matches = false;
				keyIndex++;
			}
		}
	}

	private static string GetValue(Pointer options, string key)
	{
		if (options.IsNull)
			return null;

		var keylen = key.Length;

		var parsekey = true;
		var parsematch = true;
		var parsevalue = false;
		var start = 0;
		var len = 0;
		var at = 0;

		while (true)
		{
			var c = Intrinsic.Load8(options, at);
			at++;

			if (c == 0)
				break;

			if (c == ',')
			{
				if (parsematch)
					break;

				parsekey = true;
				parsevalue = false;
				parsematch = true;
				start = 0;
				len = 0;
			}
			else if (c == '=')
			{
				parsematch = parsematch && (len == keylen);
				parsekey = false;
				parsevalue = true;
				start = at + 1;
				len = 0;
			}
			else if (parsekey)
			{
				if (len >= keylen || c != (byte)key[len])
					parsematch = false;

				len++;
			}
			else if (parsevalue)
			{
				len++;
			}
		}

		if (!parsematch || parsekey || len == 0)
			return null;

		unsafe
		{
			return new string((sbyte*)options, start, len);
		}
	}

	private static bool Contains(Pointer options, string value)
	{
		var valuelen = value.Length;

		var index = 0;
		var at = 0;

		while (true)
		{
			var c = Intrinsic.Load8(options, at);
			at++;

			if (c == 0)
				break;

			if (index == valuelen)
				return true;

			if (c == value[index])
				index++;
			else
				index = 0;
		}

		return index == valuelen;
	}
}
