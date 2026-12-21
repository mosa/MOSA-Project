// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Keyboard;
using Mosa.FileSystem.FAT;
using Mosa.Windows;
#if !EXPLORER_TESTS
using Mosa.DeviceSystem.Services;
#endif

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Read-only FAT short-name browser. Input coordinates are client-relative.</summary>
internal sealed class FileExplorerApp
{
	private readonly List<FatFileSystem> volumes = new List<FatFileSystem>();
	private readonly List<string> volumeNames = new List<string>();
	private readonly List<uint> parents = new List<uint>();
	private readonly List<string> path = new List<string>();
	private FatDirectoryEntry[] entries = new FatDirectoryEntry[0];
	private int volume;
	private uint cluster;
	private int page;
	private int pageSize = 2;
	private int selected;
	private bool hasMore;
	private bool loaded;
	private int width = 280;
	private int height = 128;
	private string error;
	private string status = "Enter: open  Backspace: up";

	public FileExplorerApp()
	{
		Discover();
	}

	internal FileExplorerApp(FatFileSystem fileSystem)
	{
		volumes.Add(fileSystem);
		volumeNames.Add("Test volume");
	}

	private void Discover()
	{
		volumes.Clear();
		volumeNames.Clear();
		Reset();
		var failed = false;
#if !EXPLORER_TESTS
		try
		{
			var service = Mosa.Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
			if (service == null)
			{
				error = "Device service unavailable.";
				return;
			}
			var partitions = service.GetDevices<IPartitionDevice>();
			foreach (var partition in partitions)
			{
				try
				{
					var device = partition.DeviceDriver as IPartitionDevice;
					if (device == null)
						continue;
					var fat = new FatFileSystem(device);
					if (!fat.IsValid)
						continue;
					volumes.Add(fat);
					volumeNames.Add(partition.Name);
				}
				catch (Exception)
				{
					failed = true;
				}
			}
		}
		catch (Exception)
		{
			failed = true;
		}
#endif
		if (volumes.Count == 0)
			error = failed ? "Unable to read FAT partitions." : "No supported FAT volume found.";
		else if (failed)
			status = "Some partitions could not be read.";
	}

	private void Reset()
	{
		volume = 0;
		cluster = 0;
		page = 0;
		selected = 0;
		parents.Clear();
		path.Clear();
		entries = new FatDirectoryEntry[0];
		hasMore = false;
		loaded = false;
		error = null;
	}

	private void Load()
	{
		loaded = true;
		entries = new FatDirectoryEntry[0];
		hasMore = false;
		selected = 0;
		if (volumes.Count == 0)
			return;
		error = null;
		status = "Enter: open  Backspace: up";
		try
		{
			entries = volumes[volume].ReadDirectory(cluster, page * pageSize, pageSize, out hasMore);
			if (entries.Length == 0 && page > 0)
			{
				page = 0;
				entries = volumes[volume].ReadDirectory(cluster, 0, pageSize, out hasMore);
			}
		}
		catch (InvalidOperationException exception)
		{
			error = exception.Message;
			status = "F5: retry  Backspace: up";
		}
	}

	public void Render(Surface surface, GlyphCache glyphs)
	{
		width = surface.Width;
		height = surface.Height;
		var rows = Math.Min(256, Math.Max(1, (height - 88) / 16));
		if (rows != pageSize)
		{
			pageSize = rows;
			page = 0;
			loaded = false;
		}
		if (!loaded)
			Load();
		surface.Fill(0, 0, width, height, 0xFF102030);
		surface.Fill(0, 0, width, 24, 0xFF304860);
		Text(surface, glyphs, 8, 4, "Up", 0xFFFFFFFF);
		Text(surface, glyphs, 56, 4, "Refresh", 0xFFFFFFFF);
		Text(surface, glyphs, 136, 4, "Volume", 0xFFFFFFFF);
		var location = volumes.Count == 0 ? "FAT: unavailable" : volumeNames[volume] + ":/";
		for (var i = 0; i < path.Count; i++)
			location += path[i] + "/";
		var pathCapacity = Math.Max(4, (width - 8) / 8);
		if (location.Length > pathCapacity)
			location = "..." + location.Substring(location.Length - pathCapacity + 3);
		Text(surface, glyphs, 8, 24, location, 0xFF80D0FF);
		if (error != null)
			Text(surface, glyphs, 8, 40, error, 0xFFFFB080);
		else if (entries.Length == 0)
			Text(surface, glyphs, 8, 40, "(Empty directory)", 0xFFB0B8C0);
		for (var i = 0; i < entries.Length; i++)
		{
			var y = 40 + i * 16;
			if (i == selected)
				surface.Fill(0, y, width, 16, 0xFF385878);
			Text(surface, glyphs, 8, y, (entries[i].IsDirectory ? "[DIR] " : "      ") + entries[i].Name, 0xFFFFFFFF);
		}
		if (entries.Length != 0)
		{
			var entry = entries[selected];
			Text(surface, glyphs, 8, height - 48, (entry.IsDirectory ? "Directory" : entry.Size + " bytes") + "  attr:" + (byte)entry.Attributes + " cl:" + entry.FirstCluster, 0xFFB0D8F0);
		}
		Text(surface, glyphs, 8, height - 32, status, 0xFFB0B8C0);
		surface.Fill(0, height - 16, width, 16, 0xFF304860);
		Text(surface, glyphs, 8, height - 16, "Prev", page > 0 ? 0xFFFFFFFF : 0xFF708090);
		Text(surface, glyphs, 64, height - 16, "Page " + (page + 1), 0xFFFFFFFF);
		Text(surface, glyphs, width - 48, height - 16, "Next", hasMore ? 0xFFFFFFFF : 0xFF708090);
	}

	public void Click(int x, int y)
	{
		if (x < 0 || y < 0 || x >= width || y >= height)
			return;
		if (y < 24)
		{
			if (x < 48) Up();
			else if (x < 128) Refresh();
			else if (x < 200) NextVolume();
		}
		else if (y >= height - 16)
		{
			if (x < 56) ChangePage(-1);
			else if (x >= width - 56) ChangePage(1);
		}
		else if (y >= 40 && y < height - 48)
		{
			var index = (y - 40) / 16;
			if (index < entries.Length)
			{
				if (selected == index) Open();
				else selected = index;
			}
		}
	}

	public void KeyPressed(Key key)
	{
		if (key == null) return;
		if (key.KeyType == KeyType.PageDown) ChangePage(1);
		else if (key.KeyType == KeyType.PageUp) ChangePage(-1);
		else if (key.KeyType == KeyType.UpArrow && selected > 0) selected--;
		else if (key.KeyType == KeyType.DownArrow && selected + 1 < entries.Length) selected++;
		else if (key.KeyType == KeyType.Home) selected = 0;
		else if (key.KeyType == KeyType.End && entries.Length > 0) selected = entries.Length - 1;
		else if (key.KeyType == KeyType.F5) Refresh();
		else if (key.Character == '\n' || key.Character == '\r') Open();
		else if (key.Character == '\b') Up();
	}

	private void ChangePage(int delta)
	{
		if ((delta > 0 && !hasMore) || (delta < 0 && page == 0)) return;
		page += delta;
		Load();
	}

	private void Refresh()
	{
		if (volumes.Count == 0) Discover();
		Load();
	}

	private void NextVolume()
	{
		if (volumes.Count == 0) { Refresh(); return; }
		var next = (volume + 1) % volumes.Count;
		Reset();
		volume = next;
		Load();
	}

	private void Up()
	{
		if (parents.Count == 0) return;
		cluster = parents[parents.Count - 1];
		parents.RemoveAt(parents.Count - 1);
		path.RemoveAt(path.Count - 1);
		page = 0;
		Load();
	}

	private void Open()
	{
		if (entries.Length == 0) return;
		var entry = entries[selected];
		if (!entry.IsDirectory)
		{
			status = "Read-only; info only (no open).";
			return;
		}
		if (entry.FirstCluster < 2 || parents.Contains(entry.FirstCluster) || entry.FirstCluster == cluster || parents.Count >= 64)
		{
			status = "Invalid or cyclic directory.";
			return;
		}
		parents.Add(cluster);
		path.Add(entry.Name);
		cluster = entry.FirstCluster;
		page = 0;
		Load();
	}

	private static void Text(Surface surface, GlyphCache glyphs, int x, int y, string text, uint color)
	{
		var capacity = Math.Max(0, (surface.Width - x) / 8);
		var length = Math.Min(text.Length, capacity);
		for (var i = 0; i < length; i++, x += 8)
			for (var row = 0; row < 16; row++)
			{
				var character = text.Length > capacity && i >= capacity - 3 ? '.' : text[i];
				var bits = glyphs.GetRow(character, row);
				for (var column = 0; column < 8; column++)
					if ((bits & (0x80 >> column)) != 0)
						surface.SetPixel(x + column, y + row, color);
			}
	}
}
