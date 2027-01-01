// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Device-specific validation of feature bits requested from the common core.
/// </summary>
public interface IVirtIOFeaturePolicy
{
	void Validate(VirtIOFeatureSet requested);

	void ValidateNegotiated(VirtIOFeatureSet requested, VirtIOFeatureSet negotiated);
}
