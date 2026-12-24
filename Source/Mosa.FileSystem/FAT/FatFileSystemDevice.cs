// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;

namespace Mosa.FileSystem.FAT;

/// <summary>
/// Fat File System Device
/// </summary>
public class FatFileSystemDevice : BaseDeviceDriver, IFileSystemDevice
{
	// TODO: Incomplete

	public override void Initialize()
	{
		Device.Name = Device.Parent.Name + "/FS/Fat"; // need to give it a unique name
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start()
	{
		Device.Status = DeviceStatus.Online;
	}

	[Mosa.Runtime.NoSafePoint]
	public override bool OnInterrupt() => true;
}
