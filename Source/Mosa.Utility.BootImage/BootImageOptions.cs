// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;

namespace Mosa.Utility.BootImage;

public class BootImageOptions
{
	public Guid MediaGuid = Guid.NewGuid();
	public Guid MediaLastSnapGuid = Guid.NewGuid();
	public string VolumeLabel = string.Empty;
	public byte[] SerialID = [0x01, 0x02, 0x03, 0x04];
	public ImageFirmware ImageFirmware = ImageFirmware.Bios;
	public ImageFormat ImageFormat = ImageFormat.IMG;
	public uint BlockCount = 0;
	public FileSystem FileSystem = FileSystem.FAT32;
	public bool RootLongFileNames = false;
	public bool LimineV12Bios = false;
	public List<IncludeFile> IncludeFiles = new List<IncludeFile>();
	public string DiskImageFileName = null;
}
