// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Submits one request to an idle queue and waits for its bounded completion.
/// </summary>
public static class VirtIORequest
{
	public static VirtIOQueueCompletion SubmitAndWait(VirtIODevice device, VirtIODeviceQueue queue, VirtIOQueueBuffer[] buffers, IVirtIOInitializationWait wait, uint maximumIterations)
	{
		if (device == null)
			throw new ArgumentNullException(nameof(device));
		if (queue == null)
			throw new ArgumentNullException(nameof(queue));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (maximumIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(maximumIterations));
		if (!queue.BelongsTo(device) || !device.Owns(queue))
			throw new ArgumentException("VirtIO queue belongs to a different device", nameof(queue));
		if (queue.Queue.OutstandingCount != 0)
			throw new InvalidOperationException("Synchronous VirtIO requests require an idle queue");

		uint token;
		bool submitted;
		try
		{
			submitted = queue.Queue.TrySubmit(buffers, out token);
		}
		catch
		{
			device.Abort();
			throw;
		}
		if (!submitted)
			throw new InvalidOperationException("VirtIO queue cannot accept the request");

		try
		{
			device.Notify(queue.Index);
			VirtIOQueueCompletion completion = default;
			var completed = wait.WaitUntil(() =>
			{
				if (!queue.Queue.TryComplete(out completion))
					return false;
				if (completion.Token != token)
					throw new InvalidOperationException("VirtIO completion token does not match the submitted request");
				return true;
			}, maximumIterations);
			if (!completed)
				throw new InvalidOperationException("VirtIO request completion timed out; device reset is required before buffer reuse");
			return completion;
		}
		catch
		{
			// Submission may already be device-visible. Quarantine every queue and
			// retain ownership until a confirmed reset; never retry with these buffers.
			device.Abort();
			throw;
		}
	}
}
