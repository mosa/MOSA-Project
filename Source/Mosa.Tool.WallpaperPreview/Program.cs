// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.IO;
using System.IO.Compression;
using Mosa.Windows;

namespace Mosa.Tool.WallpaperPreview;

internal static class Program
{
	private static int Main(string[] args)
	{
		if (args.Length != 1 && args.Length != 3)
		{
			Console.Error.WriteLine("Usage: Mosa.Tool.WallpaperPreview <output-directory> [width height]");
			return 2;
		}
		if (args.Length == 3 && (!int.TryParse(args[1], out _) || !int.TryParse(args[2], out _)))
		{
			Console.Error.WriteLine("Width and height must be integers.");
			return 2;
		}
		Directory.CreateDirectory(args[0]);
		if (args.Length == 3)
		{
			var width = int.Parse(args[1]);
			var height = int.Parse(args[2]);
			if (width < 320 || height < 240 || width > 8192 || height > 8192)
			{
				Console.Error.WriteLine("Supported preview dimensions are 320x240 through 8192x8192.");
				return 2;
			}
			Render(args[0], width, height);
		}
		else
		{
			Render(args[0], 1920, 1080);
			Render(args[0], 2560, 1440);
			Render(args[0], 3840, 2160);
		}
		return 0;
	}

	private static void Render(string directory, int width, int height)
	{
		Console.WriteLine($"Rendering {width}x{height}...");
		var surface = new Surface(width, height, width);
		MosaWallpaperRenderer.Render(surface);
		var filename = Path.Combine(directory, $"mosa-{width}x{height}.png");
		using var output = File.Create(filename);
		WritePng(output, surface);
		Console.WriteLine(filename);
	}

	private static void WritePng(Stream output, Surface surface)
	{
		output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
		var header = new byte[13];
		Put32(header, 0, (uint)surface.Width);
		Put32(header, 4, (uint)surface.Height);
		header[8] = 8;
		header[9] = 2;
		WriteChunk(output, "IHDR", header);
		using var compressed = new MemoryStream();
		using (var encoder = new ZLibStream(compressed, CompressionLevel.Optimal, true))
		{
			var row = new byte[checked(surface.Width * 3 + 1)];
			for (var y = 0; y < surface.Height; y++)
			{
				for (var x = 0; x < surface.Width; x++)
				{
					var pixel = surface.GetPixel(x, y);
					row[x * 3 + 1] = (byte)(pixel >> 16);
					row[x * 3 + 2] = (byte)(pixel >> 8);
					row[x * 3 + 3] = (byte)pixel;
				}
				encoder.Write(row, 0, row.Length);
			}
		}
		WriteChunk(output, "IDAT", compressed.ToArray());
		WriteChunk(output, "IEND", Array.Empty<byte>());
	}

	private static void WriteChunk(Stream output, string name, byte[] data)
	{
		var size = new byte[4];
		Put32(size, 0, (uint)data.Length);
		output.Write(size, 0, size.Length);
		var crc = 0xFFFFFFFFu;
		for (var i = 0; i < name.Length; i++)
		{
			var value = (byte)name[i];
			output.WriteByte(value);
			crc = UpdateCrc(crc, value);
		}
		output.Write(data, 0, data.Length);
		for (var i = 0; i < data.Length; i++) crc = UpdateCrc(crc, data[i]);
		Put32(size, 0, ~crc);
		output.Write(size, 0, size.Length);
	}

	private static uint UpdateCrc(uint crc, byte value)
	{
		crc ^= value;
		for (var bit = 0; bit < 8; bit++)
			crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0);
		return crc;
	}

	private static void Put32(byte[] buffer, int offset, uint value)
	{
		buffer[offset] = (byte)(value >> 24);
		buffer[offset + 1] = (byte)(value >> 16);
		buffer[offset + 2] = (byte)(value >> 8);
		buffer[offset + 3] = (byte)value;
	}
}
