# Headless compiler tracing

`Mosa.Tool.TraceHarness` writes per-stage instruction traces and per-transform traces for selected methods without linking or executing an image. It uses the same compiler hooks as Explorer. Single-method compilation does not reproduce cross-method inlining in a complete image.

Build the harness, a bootable entry assembly, and the platform and common plug assemblies. Use an isolated output directory when other MOSA tools are running. For example:

```powershell
dotnet build Source\Mosa.Tool.TraceHarness\Mosa.Tool.TraceHarness.csproj
dotnet build Source\Mosa.BareMetal.Nova.x86\Mosa.BareMetal.Nova.x86.csproj
dotnet build Source\Mosa.Plug.Korlib\Mosa.Plug.Korlib.csproj
dotnet build Source\Mosa.Plug.Korlib.x86\Mosa.Plug.Korlib.x86.csproj
```

From `bin`, invoke the harness with standard compiler options and one or more case-sensitive full-name substrings:

```powershell
dotnet Mosa.Tool.TraceHarness.dll Mosa.BareMetal.Nova.x86.dll -x86 -o9 -trace-method 'HardwareDelay::Wait' -trace-dir C:\traces\run1
```

Each `-trace-method` must match at least one compilable method. `-trace-dir` must be empty or not yet exist; use a new directory for each run. Each traced method has uniquely numbered stage, transform, and optional debug files, with method names and stage order in `manifest.txt`. Large transform traces are possible. A compilation failure may leave partial output, so its exit status must be checked.

TinyCoreLib tracing remains limited: the compiler's SZ-array support currently expects a corlib `SZGenericArrayEnumerator` type that TinyCoreLib does not provide. This harness does not change array support.
