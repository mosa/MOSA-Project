// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowFS : IApp
{
	public string Name => "ShowFS";

	public string Description => "Shows information about partitions and file systems.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		output.Write("> Finding partitions...");
		var partitions = ConsoleMode.DeviceService.GetDevices<IPartitionDevice>();
		output.WriteLine("[Completed: " + partitions.Count + " found]");

		foreach (var partition in partitions)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");
			output.InBrackets(partition.Name, ConsoleColor.White, ConsoleColor.Green);
			output.Write(" " + (partition.DeviceDriver as IPartitionDevice).BlockCount + " blocks");
			output.WriteLine();
		}

		output.Write("> Finding file systems...");

		foreach (var partition in partitions)
		{
			var fat = new FatFileSystem(partition.DeviceDriver as IPartitionDevice);
			if (!fat.IsValid) continue;

			output.WriteLine("Found a FAT file system!");

			var location = fat.FindEntry("TEST.TXT");
			if (!location.IsValid) continue;

			output.Write("Found test file!");

			var testStream = new FatFileStream(fat, location);
			try
			{
				output.WriteLine(" - Length: " + (uint)testStream.Length + " bytes");
				output.Write("Reading File: ");

				for (; ; )
				{
					var i = testStream.ReadByte();

					if (i < 0)
						break;

					output.Write((char)i);
				}

				output.WriteLine();
			}
			finally
			{
				testStream.Dispose();
			}
		}
	}
}
