// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.xUnit;

/// <summary>
/// Test fixtures: a deterministic synthetic kernel, and a temp folder
/// that deletes itself on dispose. Tests stay in memory unless the API
/// under test needs real files; those files are small, in temp.
/// </summary>
internal static class Fixtures
{
	/// <summary>
	/// Long random bytes from a known seed, at a configurable size — a
	/// stand-in kernel (a real one is currently around 12 to 17 MB).
	/// </summary>
	public static byte[] SeededKernel(int length, int seed = 20261231)
	{
		var bytes = new byte[length];
		new Random(seed).NextBytes(bytes);
		return bytes;
	}

	public static byte[] ElfKernel(int length, ushort machine, bool bigEndian = false)
	{
		if (length < 20)
			throw new ArgumentOutOfRangeException(nameof(length), "An ELF header must include the machine field.");

		var bytes = SeededKernel(length);
		bytes[0] = 0x7F;
		bytes[1] = (byte)'E';
		bytes[2] = (byte)'L';
		bytes[3] = (byte)'F';
		bytes[4] = machine is 3 or 40 ? (byte)1 : (byte)2;
		bytes[5] = bigEndian ? (byte)2 : (byte)1;
		bytes[6] = 1;

		if (bigEndian)
		{
			bytes[18] = (byte)(machine >> 8);
			bytes[19] = (byte)machine;
		}
		else
		{
			bytes[18] = (byte)machine;
			bytes[19] = (byte)(machine >> 8);
		}

		return bytes;
	}

	public static string ReadAllText(VirtualFile file)
	{
		using var stream = file.OpenRead();
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}

	public static byte[] ReadAllBytes(VirtualFile file)
	{
		using var stream = file.OpenRead();
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return memory.ToArray();
	}
}

internal sealed class TempFolder : IDisposable
{
	public TempFolder()
	{
		Path = global::System.IO.Path.Combine(global::System.IO.Path.GetTempPath(), "MosaComposerTests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path);
	}

	public string Path { get; }

	public string WriteFile(string name, byte[] content)
	{
		var path = global::System.IO.Path.Combine(Path, name);
		Directory.CreateDirectory(global::System.IO.Path.GetDirectoryName(path));
		File.WriteAllBytes(path, content);
		return path;
	}

	public string WriteText(string name, string text)
		=> WriteFile(name, global::System.Text.Encoding.UTF8.GetBytes(text));

	public void Dispose()
	{
		if (Directory.Exists(Path))
			Directory.Delete(Path, recursive: true);
	}
}
