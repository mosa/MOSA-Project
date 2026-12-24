// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Services;

namespace Mosa.DeviceSystem.Framework;

/// <summary>
/// The base class for device drivers. See the Mosa.DeviceDriver project (and some classes in the Mosa.DeviceSystem project) for
/// implementations of this class.
/// </summary>
public abstract class BaseDeviceDriver
{
	public Device Device; // Future: Set to private

	protected DeviceService DeviceService => Device.DeviceService;

	protected readonly object DriverLock = new object();

	public virtual void Setup(Device device)
	{
		Device = device;
		Device.Status = DeviceStatus.Initializing;
	}

	public abstract void Initialize();

	public virtual void Probe() => Device.Status = DeviceStatus.NotFound;

	public virtual void Start() => Device.Status = DeviceStatus.Error;

	public virtual void Stop()
	{ }

	/// <summary>
	/// Called in normal context after an online device's interrupt handler is registered.
	/// Drivers that enable interrupts here must keep them masked until this callback and
	/// mask them again before stopping; removal does not wait for in-flight callbacks.
	/// This callback requires an IRQ within the framework's range; it does not guarantee
	/// that hardware interrupt routing is configured.
	/// </summary>
	public virtual void OnInterruptRegistered()
	{ }

	/// <summary>
	/// Acknowledges the device and captures transient state in hardware interrupt context.
	/// Implementations must be bounded and must not allocate managed memory, block, or perform GC work.
	/// Overrides and their callees must independently exclude compiler-inserted safepoints.
	/// Return true if the device reported an interrupt.
	/// </summary>
	[Mosa.Runtime.NoSafePoint]
	public virtual bool OnInterrupt() => false;

	/// <summary>
	/// Processes captured work in scheduler context. On x86 and x64 this may be called even when
	/// <see cref="OnInterrupt"/> returned false, or after several interrupts have been captured.
	/// Drivers must synchronize shared state and retain their own captured data until it is processed.
	/// </summary>
	public virtual void OnDeferredInterrupt()
	{ }
}
