// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

// Lab integration tests allocate process-wide TCP/UDP endpoints, launch QEMU,
// and modify the current user's registry. Run them sequentially so independent
// fixtures cannot claim each other's ports or delete files still in use.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
