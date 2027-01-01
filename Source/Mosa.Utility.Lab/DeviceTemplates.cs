// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

internal static class DeviceTemplates
{
	private static readonly string[] StandardNames = { "qemu-base-x86", "qemu-base-x64", "qemu-base-riscv64", "sdl-display", "gtk-display", "uefi" };

	public static void Seed(LabHome home, LabLog log)
	{
		var folder = Path.Combine(home.Root, "templates");

		try
		{
			Directory.CreateDirectory(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			log.Write("templates", $"could not create template directory: {exception.Message}");
			return;
		}

		foreach (var name in StandardNames)
		{
			var path = Path.Combine(folder, name + ".txt");

			if (File.Exists(path))
				continue;

			FileStream output;

			try
			{
				output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
			}
			catch (IOException) when (File.Exists(path))
			{
				continue;
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				log.Write("templates", $"could not seed {name}: {exception.Message}");
				continue;
			}

			try
			{
				using (output)
				using (var resource = typeof(DeviceTemplates).Assembly.GetManifestResourceStream($"LabTemplate.{name}.txt")
					?? throw new InvalidOperationException($"Missing embedded template {name}."))
					resource.CopyTo(output);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
			{
				log.Write("templates", $"could not seed {name}: {exception.Message}");

				try
				{
					File.Delete(path);
				}
				catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
				{
					log.Write("templates", $"could not remove incomplete {name}: {cleanupException.Message}");
				}
			}
		}
	}

	public static void Merge(string home, Dictionary<string, string> explicitValues)
	{
		if (!explicitValues.Remove("template", out var list))
			return;

		var merged = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var entry in list.Split(','))
		{
			var name = entry.Trim();

			if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
				throw new LabException("bad-value", $"Invalid template name \"{name}\".");

			var path = Path.Combine(home, "templates", name + ".txt");
			string text;

			try
			{
				text = File.ReadAllText(path);
			}
			catch (FileNotFoundException)
			{
				throw new LabException("unknown-template", name);
			}
			catch (DirectoryNotFoundException)
			{
				throw new LabException("unknown-template", name);
			}

			if (!KeyValues.TryParse(text, out var values, out var error))
				throw new LabException("bad-value", $"template {name}: {error}");

			foreach (var pair in values)
			{
				if (pair.Key is "name" or "mac")
					throw new LabException("bad-value", $"template {name}: identity key {pair.Key} is not allowed.");

				if (!DeviceConfig.KnownKeys.Contains(pair.Key))
					throw new LabException("unknown-key", $"template {name}: unknown key {pair.Key}.");

				merged[pair.Key] = pair.Value;
			}
		}

		foreach (var pair in explicitValues)
			merged[pair.Key] = pair.Value;

		explicitValues.Clear();

		foreach (var pair in merged)
			explicitValues.Add(pair.Key, pair.Value);
	}
}
