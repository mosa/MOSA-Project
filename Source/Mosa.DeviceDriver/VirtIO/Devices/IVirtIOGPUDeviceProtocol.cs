// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Framework-adapter boundary for the transport-neutral VirtIO GPU protocol.
/// </summary>
internal interface IVirtIOGPUDeviceProtocol
{
	void Initialize();

	bool TryGetDisplaySize(out uint width, out uint height);

	void CreateResource(uint width, uint height, ulong backingAddress, uint backingSize);

	void Update(uint x, uint y, uint width, uint height, uint framebufferWidth, uint framebufferHeight);

	void DisableScanout();

	void DestroyResource();

	bool IsResourceDestroyed { get; }

	bool TryDispose(out string error);
}
