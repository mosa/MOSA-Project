// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// MAC addresses in the lab are lowercase hex with dashes
// (18-03-73-4b-8e-1f): folder names, device.txt, and selectors all
// use that one form. Input may use colons or dashes, any case.
public static class MacAddress
{
	public static string Normalize(string mac)
	{
		if (mac == null)
			return null;

		var hex = mac.Replace("-", "").Replace(":", "");

		if (hex.Length != 12)
			return null;

		foreach (var c in hex)
		{
			if (!Uri.IsHexDigit(c))
				return null;
		}

		hex = hex.ToLowerInvariant();

		return $"{hex[0..2]}-{hex[2..4]}-{hex[4..6]}-{hex[6..8]}-{hex[8..10]}-{hex[10..12]}";
	}

	public static bool IsValid(string mac) => Normalize(mac) != null;

	public static string Format(byte[] bytes)
		=> string.Join("-", bytes.Select(b => b.ToString("x2")));

	public static byte[] ParseBytes(string mac)
	{
		var parts = Normalize(mac)?.Split('-') ?? throw new ArgumentException($"Not a MAC address: {mac}");
		var bytes = new byte[6];

		for (var i = 0; i < 6; i++)
			bytes[i] = Convert.ToByte(parts[i], 16);

		return bytes;
	}

	// A home-root folder is a device folder when its name begins
	// with a MAC: the first 17 characters are the MAC, then the
	// name ends or continues with "-<name>" (spec 6.1).
	public static bool HasMacPrefix(string folderName)
	{
		if (folderName == null || folderName.Length < 17)
			return false;

		if (folderName.Length > 17 && folderName[17] != '-')
			return false;

		return Normalize(folderName[..17]) != null;
	}

	public static string FolderName(string mac, string name)
		=> name == null ? mac : $"{mac}-{name}";
}
