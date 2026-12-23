// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.IO;
using Mosa.FileSystem.FAT;

namespace Mosa.Kernel.BareMetal;

public static class FileManager
{
	private static readonly object registryLock = new();
	private static List<FatFileSystem> fileSystems;
	private static int currentDrive;

	public static int CurrentDrive
	{
		get { lock (registryLock) return currentDrive; }
		set { lock (registryLock) currentDrive = value; }
	}

	public static void Register(FatFileSystem fat)
	{
		lock (registryLock)
		{
			fileSystems ??= new List<FatFileSystem>();

			if (fat.IsValid)
				fileSystems.Add(fat);
		}
	}

	private static FatFileSystem GetCurrentFileSystem()
	{
		lock (registryLock)
			return fileSystems[currentDrive];
	}

	public static byte[] ReadAllBytes(string path)
	{
		var fat = GetCurrentFileSystem();
		var entry = fat.FindEntry(path.ToUpper());

		if (!entry.IsValid)
			return null;

		using var stream = new FatFileStream(fat, entry);
		var bytes = new byte[stream.Length];

		var offset = 0;
		while (offset < bytes.Length)
		{
			var count = stream.Read(bytes, offset, bytes.Length - offset);
			if (count == 0)
				throw new IOException("Unable to read the entire FAT file.");
			offset += count;
		}

		return bytes;
	}

	public static void WriteAllBytes(string path, byte[] bytes)
	{
		var fat = GetCurrentFileSystem();

		if (fat.IsReadOnly)
			throw new NotSupportedException("The FAT file system is read-only.");

		var entry = fat.CreateFile(path.ToUpper(), FatFileAttributes.Unused);
		if (!entry.IsValid)
			throw new IOException("Unable to create FAT file.");
		using var stream = new FatFileStream(fat, entry);
		stream.Write(bytes, 0, bytes.Length);
	}

	public static void WriteAllLines(string path, string[] lines)
	{
		var list = new List<byte>();
		foreach (var str in lines)
		{
			foreach (var c in str)
				list.Add((byte)c);
			list.Add((byte)'\n');
		}

		WriteAllBytes(path, list.ToArray());
	}

	public static void WriteAllText(string path, string text)
	{
		var list = new List<byte>();
		foreach (var c in text)
			list.Add((byte)c);

		WriteAllBytes(path, list.ToArray());
	}

	public static bool Exists(string path) => GetCurrentFileSystem().FindEntry(path.ToUpper()).IsValid;

	public static void Create(string path)
	{
		var fat = GetCurrentFileSystem();

		if (fat.IsReadOnly)
			return;

		var upper = path.ToUpper();

		if (fat.FindEntry(upper).IsValid)
			return;

		fat.CreateFile(upper, FatFileAttributes.Unused);
	}
}
