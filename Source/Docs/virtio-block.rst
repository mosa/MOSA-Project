VirtIO block storage
====================

MOSA discovers modern VirtIO PCI block devices (vendor ``1AF4``, device
``1042``) on x86 and x64. The driver exposes the device through the normal
``IDiskControllerDevice`` and disk services, so detected disks are available to
filesystem and partition consumers.

The driver requires the VirtIO ``VERSION_1`` feature and a request queue with
at least three descriptors. It uses 512-byte sectors, sends at most 128 sectors
per request, honors the device's read-only feature, and flushes completed writes
when the device advertises flush support. Legacy/transitional VirtIO block PCI
devices are not supported.

Requests are synchronous and polled with a bounded completion wait. Request
headers, queue metadata, status, and a fixed-size data bounce buffer are
allocated from contiguous DMA memory; managed caller buffers are copied rather
than exposed to the device. Invalid completions, device errors, and timeouts
fail the operation and mark the controller unavailable for further I/O. Basic
read, write, read-only and restart persistence paths have been tested on x86
QEMU; physical hardware and x64 execution have not yet been validated.

For QEMU, attach a modern block device, for example::

   qemu-system-x86_64 -drive file=disk.img,if=none,id=drive0,format=raw -device virtio-blk-pci,drive=drive0,disable-legacy=on

The image must be configured with the MOSA launcher or boot environment in use.
