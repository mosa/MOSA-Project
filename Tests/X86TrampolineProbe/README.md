# x86 trampoline transition probe

Run from the repository root on Windows:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tests\X86TrampolineProbe\Run.ps1
```

The probe uses the repository's NASM and QEMU binaries to exercise a 16-bit-to-32-bit protected-mode transition on a single virtual CPU. It loads the same trampoline at two physical bases using SIPI-style `CS:IP` entry state, checks the handoff version, synthetic expected-APIC-ID field, page-directory address and stack bounds, enables a small identity-mapped page table, and rejects invalid version and stack inputs. The trampoline is constrained to one 512-byte test sector.

This is an isolated prototype, not kernel startup code. The boot sector itself performs the far jump on the BSP; it does not send INIT/SIPI, start or emulate an AP, or access the local APIC. The APIC-ID handoff value is synthetic and is not checked against hardware. The test memory layout is not evidence that any corresponding MOSA physical page is free. It does not validate AP-specific descriptor/interrupt state, firmware routing, startup delays, delivery timeouts, asynchronous acknowledgements, late AP responses, or hardware behavior. Do not integrate or run it as an AP trampoline until the low-memory ownership and interrupt-routing prerequisites are resolved.
