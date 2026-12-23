Experimental IPv4 networking
============================

``Mosa.Network`` contains an experimental, single-owner Ethernet, ARP, IPv4,
ICMP echo, UDP, DHCPv4 and DNS A-query core. It does not implement TCP or IPv6.
The separate ``Mosa.Network.API`` project supplies an opaque address type and
configuration snapshots. Neither project yet provides a production networking
service or public blocking socket API: callers must serialize all access, drive
receive polling and timers, and manage configuration. DHCP is not started
automatically during an ordinary Nova boot; static boot settings are currently
used only by the opt-in diagnostic below.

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

QEMU diagnostic
---------------

Nova's ``network-probe=1`` boot option is an opt-in diagnostic, not the normal
network service. On x86 it runs as a dedicated scheduler thread while Nova
continues starting the desktop; the protocol stack remains private to that
thread. It passively logs validated ARP requests and replies, starts DHCP, and
reports the acquired address, subnet mask, gateway, and DNS server. It then
pings the gateway, resolves ``example.com``, and sends echo datagrams, including
an eight-packet burst, to gateway port 23001. A UDP echo server must be
listening on that port on the host. Output is written to the serial debug log;
ARP observation and protocol processing run in the network thread, not in the
hardware interrupt handler. With QEMU user networking, host-to-guest ICMP
echo is not available; a TAP configuration is needed to test inbound ping from
the host.

Build a Nova x86 image with ``-video -video-width 640 -video-height 480``
and ``-bootoptions serialdebug,network-probe=1,ui=gui,wallpaper=none,wallpaper-only=1``.
This lightweight framebuffer setup avoids procedural wallpaper rendering while
running the probe. Then run the diagnostic with Python, QEMU, and the raw image::

    python Diagnostics\Test-Harness-Tools\DeveloperValidation\X86NovaNetworkSmoke.py QEMU IMAGE both

The harness starts the host echo server, checks all probe results, and tests
both e1000 and modern VirtIO-Net. Use ``e1000`` or ``virtio`` instead of
``both`` to test one adapter. It requires host UDP port 23001 and working DNS.

For static-only diagnostic configuration, add the following comma-separated
boot settings to the image and pass ``--static`` to the harness::

    network-dhcp=0,network-ip=10.0.2.15,network-mask=255.255.255.0,network-gateway=10.0.2.2,network-dns=10.0.2.3

With ``network-dhcp=1`` or no ``network-dhcp`` setting, the same address options
provide fallback if DHCP acquisition fails. The IP and mask are required when
any static setting is present; gateway and DNS may be omitted, though this
particular diagnostic needs both. Invalid settings are reported on the serial
log. These settings are not yet wired to ordinary Nova startup.

The launcher uses QEMU's modern-only VirtIO PCI device for ``virtio-net``;
legacy/transitional VirtIO-Net is not supported by this driver.
