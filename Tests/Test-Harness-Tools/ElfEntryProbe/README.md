# ELF entry probe

Build `Mosa.Tool.Launcher.Console`, `Mosa.BareMetal.TestWorld.x86`, and
`Mosa.BareMetal.TestWorld.x64`, then run:

```powershell
.\Tests\Test-Harness-Tools\ElfEntryProbe\Run.ps1
```

The probe compiles x86 ELF32, legacy x64 ELF32, and higher-half x64 ELF64
images. It checks the ELF machine type, entry point and zero-filled BSS
segment, and verifies a managed string's type pointer in the higher-half
image. It does not boot the x64 image or establish Limine compatibility.
