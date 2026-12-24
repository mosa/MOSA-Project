Experimental IPv4 networking
============================

``Mosa.Network`` contains an experimental, single-owner Ethernet, ARP, IPv4,
ICMP echo, UDP, DHCPv4 and DNS A-query core. It does not implement TCP or IPv6.
The separate ``Mosa.Network.API`` project supplies an opaque address type and
configuration snapshots. Neither project yet provides a production networking
service or public blocking socket API: callers must serialize all access, drive
receive polling and timers, and manage configuration. DHCP is not started
automatically during an ordinary Nova boot; static settings are not yet wired
to ordinary Nova startup.

The default stack allocates 32 packet buffers of 2048 bytes each, with 64 bytes
of initial headroom. The pool exposes capacity, free, in-use, high-water and
exhaustion counts. Sixteen UDP binding slots are preallocated, each supporting
up to sixteen queued datagrams; bind and unbind do not allocate, and stale
binding handles are rejected. The network core exposes layer packet and byte
counters and separate malformed, checksum, fragment, expired, no-route,
pool-exhaustion, pending, UDP-queue and device-transmit drop counters. Sent
counters represent device-accepted transmissions, not queued packets; IP and
higher-layer byte counts exclude Ethernet padding.

Each supported network device also exposes a synchronized lifetime statistics
snapshot through ``INetworkDevice.GetStatistics()``. Transmit packets and bytes
count frames accepted by the driver, not confirmed wire transmissions; rejected
transmit calls are counted separately. Receive packets and bytes count frames
delivered to callers. Receive errors count unusable consumed descriptors, not
necessarily complete packets. These software counters do not include frames lost
before polling or hardware-only errors, and are not reset when a device stops.
Byte counts are the frame lengths passed to or returned by the driver, not
wire-level overhead. They are separate from the protocol stack counters above.

The stack expects a monotonic millisecond clock from its owner. ``Tick`` must be
called even when no frames arrive. DHCP and DNS replies are dispatched during
``Poll``, and their deadlines use the stack's fixed-capacity timer list; timer
capacity exhaustion is reported explicitly by the clients. A future scheduled
service needs a reusable allocation-free timed wait that can be signaled from an
interrupt or another CPU without lost wakeups, as well as a bounded command
queue for application threads. Protocol
state must remain owned by the stack thread.

The launcher uses QEMU's modern-only VirtIO PCI device for ``virtio-net``;
legacy/transitional VirtIO-Net is not supported by this driver.
