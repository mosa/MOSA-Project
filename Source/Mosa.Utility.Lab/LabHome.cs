// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The home directory as the registry (spec 5): every path in the
// layout, and the two files LabHome itself owns the format of
// (lab.txt, instance.txt). Device folders are scanned by the MAC
// prefix rule; there is no registry file.
public sealed class LabHome
{
	public LabHome(string root)
	{
		Root = root;
	}

	public string Root { get; }

	public string LabConfigPath => Path.Combine(Root, "lab.txt");

	public string LabScriptPath => Path.Combine(Root, "lab.script");

	public string InstanceRecordPath => Path.Combine(Root, "instance.txt");

	public string PxeFolder => Path.Combine(Root, "pxe");

	public string LogPath => Path.Combine(Root, "lab.log");

	public string DeviceFolder(string mac, string name) => Path.Combine(Root, MacAddress.FolderName(mac, name));

	public LabConfig LoadLabConfig()
	{
		if (!File.Exists(LabConfigPath))
			return new LabConfig();

		if (!KeyValues.TryParse(File.ReadAllText(LabConfigPath), out var values, out _))
			return new LabConfig();

		return LabConfig.FromValues(values);
	}

	public void SaveLabConfig(LabConfig config)
		=> WriteAtomic(LabConfigPath, KeyValues.Format(config.ToValues()));

	public InstanceRecord LoadInstanceRecord()
	{
		if (!File.Exists(InstanceRecordPath))
			return null;

		return InstanceRecord.TryParse(File.ReadAllText(InstanceRecordPath), out var record, out _) ? record : null;
	}

	public void SaveInstanceRecord(InstanceRecord record)
		=> WriteAtomic(InstanceRecordPath, record.ToText());

	public void ClearInstanceRecord()
	{
		if (File.Exists(InstanceRecordPath))
			File.Delete(InstanceRecordPath);
	}

	public IEnumerable<string> ScanDeviceFolders()
	{
		foreach (var folder in Directory.EnumerateDirectories(Root))
		{
			if (MacAddress.HasMacPrefix(Path.GetFileName(folder)))
				yield return folder;
		}
	}

	// The lab's own writes are atomic: temp file, then rename, so a
	// crash mid-write never leaves a torn config behind.
	internal static void WriteAtomic(string path, string text)
	{
		var temp = path + ".tmp";
		File.WriteAllText(temp, text);
		Retry(() => File.Move(temp, path, true));
	}

	internal static void ReplaceFolder(string staging, string folder)
	{
		if (Directory.Exists(folder))
			Retry(() => Directory.Delete(folder, true));

		Retry(() => Directory.Move(staging, folder));
	}

	// Windows refuses to rename or delete a file, or its folder, while a scanner,
	// indexer or reader briefly holds it just after it was written.
	internal static void Retry(Action action)
	{
		for (var attempt = 1; ; attempt++)
		{
			try
			{
				action();
				return;
			}
			catch (Exception exception) when (attempt < 50 && exception is IOException or UnauthorizedAccessException)
			{
				Thread.Sleep(40);
			}
		}
	}
}
