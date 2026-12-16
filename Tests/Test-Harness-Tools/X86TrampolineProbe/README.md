# x86 trampoline transition probe

Run from the repository root on Windows:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tests\Test-Harness-Tools\X86TrampolineProbe\Run.ps1
```

The probe uses the repository's NASM and QEMU binaries to exercise a 16-bit-to-32-bit protected-mode transition on a single virtual CPU. It loads the same trampoline at two physical bases using SIPI-style `CS:IP` entry state, checks the handoff version, synthetic expected-APIC-ID field, page-directory address and stack bounds, enables a small identity-mapped page table, and rejects invalid version and stack inputs. The trampoline is constrained to one 512-byte test sector.

This is an isolated prototype, not kernel startup code. The boot sector itself performs the far jump on the BSP; it does not send INIT/SIPI, start or emulate an AP, or access the local APIC. The APIC-ID handoff value is synthetic and is not checked against hardware. The test memory layout is not evidence that any corresponding MOSA physical page is free. It does not validate AP-specific descriptor/interrupt state, firmware routing, startup delays, delivery timeouts, asynchronous acknowledgements, late AP responses, or hardware behavior. Do not integrate or run it as an AP trampoline until the low-memory ownership and interrupt-routing prerequisites are resolved.

## Kernel trampoline image

The separate kernel trampoline is preassembled and checked in as `Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.bin`. The x86 compiler embeds that file and emits it into the OS image as a read-only linker symbol when referenced. At startup the BSP copies the symbol to the reserved SIPI page and patches the handoff address. The normal .NET build does not invoke NASM.

After changing `ApTrampoline.asm`, regenerate and verify the image from the repository root:

```powershell
Tools\nasm\nasm.exe -f bin Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.asm -o Source\Mosa.Kernel.BareMetal.x86\ApTrampoline.bin
powershell -NoProfile -ExecutionPolicy Bypass -File Tests\Test-Harness-Tools\X86TrampolineProbe\VerifyKernelImage.ps1
```

The verification checks the complete image and the handoff patch instruction. If its offset changes, update the checks in the compiler and kernel together. To check a compiled ELF and its map, run the launcher with `-output-map`, then:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tests\Test-Harness-Tools\X86TrampolineProbe\VerifyLinkedImage.ps1 -Image "$env:TEMP\MOSA\Mosa.BareMetal.TestWorld.x86.bin" -Map "$env:TEMP\MOSA\Mosa.BareMetal.TestWorld.x86-map.txt"
```

These image checks do not test actual AP startup. The separate `Tests\Test-Harness-Tools\X86SecondaryProcessorProbe` exercises the kernel trampoline on a QEMU secondary processor in a disposable environment, not within a MOSA kernel boot.
