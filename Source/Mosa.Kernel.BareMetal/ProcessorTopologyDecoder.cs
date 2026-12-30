// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public struct ProcessorTopologyDecoder
{
	private uint smtShift;
	private uint packageShift;
	private uint logicalPerCore;
	private uint previousLevelType;
	private uint previousLogicalCount;
	private bool hasSmtLevel;
	private bool hasCoreLevel;
	private bool hasLevel;

	public uint SmtShift => smtShift;

	public uint PackageShift => packageShift;

	public bool AddLevel(uint levelType, uint shift, uint logicalCount)
	{
		if (levelType is < 1 or > 5 || shift > 31 || logicalCount == 0 ||
			logicalCount > (1u << (int)shift) ||
			(hasLevel && (shift < packageShift || levelType <= previousLevelType ||
				logicalCount < previousLogicalCount || logicalCount % previousLogicalCount != 0)))
			return false;

		hasLevel = true;
		packageShift = shift;
		previousLevelType = levelType;
		previousLogicalCount = logicalCount;
		if (levelType == 1)
		{
			smtShift = shift;
			logicalPerCore = logicalCount;
			hasSmtLevel = true;
		}
		else if (levelType == 2)
		{
			hasCoreLevel = true;
		}

		return true;
	}

	public bool TryGetTopology(uint apicId, out uint packageId, out uint coreId,
		out uint siblingGroup, out uint siblingIndex, out uint placementRank, out uint threadsPerCore)
	{
		packageId = coreId = siblingGroup = siblingIndex = placementRank = threadsPerCore = 0;
		if (!hasSmtLevel || !hasCoreLevel || packageShift < smtShift)
			return false;

		var coreBits = packageShift - smtShift;
		var coreMask = coreBits == 0 ? 0 : (1u << (int)coreBits) - 1;
		var siblingMask = smtShift == 0 ? 0 : (1u << (int)smtShift) - 1;

		packageId = packageShift == 0 ? apicId : apicId >> (int)packageShift;
		coreId = (apicId >> (int)smtShift) & coreMask;
		siblingIndex = apicId & siblingMask;
		siblingGroup = apicId >> (int)smtShift;
		placementRank = siblingIndex;
		threadsPerCore = logicalPerCore;
		return true;
	}
}
