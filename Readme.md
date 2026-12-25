[![Source Code][source-image]][source-target] [![License][github-license]][github-license-link] [![Discord Chat][discord-image]][discord-chat]

[![Build status][build-status-image]][build-status] [![Issues][github-issues]][github-issues-link] [![Stars][github-stars]][github-stars-link] [![Forks][github-forks]][github-forks-link]

# MOSA Project

MOSA is an open-source .NET system that compiles managed applications to native code and runs them on bare metal or in a virtual machine.

<p align="center">
  <img src="Source/Docs/images/nova-desktop.png" alt="Nova graphical desktop running on MOSA in QEMU" width="720">
</p>

## What is included

- A cross-platform, optimizing CIL-to-native compiler
- A small bare-metal kernel and runtime
- A modular device and driver framework
- Nova, with a supported x64 graphical desktop and an experimental x86 desktop
- QEMU launchers and debugger tools

MOSA supports x86 and x64, with ARM32 and ARM64 under development. It currently requires the .NET 10 SDK or later.

### x64 status

Nova's supported x64 desktop and multicore scheduler run in QEMU and on physical hardware through Limine BIOS or UEFI boot. Physical BIOS PXE testing confirmed a 1680x1050 desktop, four logical processors across two physical cores, working CPU graphs, mouse input, and responsive stress workloads. Older processors without BMI2 shifts may need `-s Compiler.x64.LegacySupport=true`.

Hardware compatibility still depends on available drivers and firmware support; multicore GC remains unsupported. See the [demo documentation](Source/Docs/demos.rst) for launch instructions and requirements.

## Get started

See the [documentation](Source/Docs/) and [getting started guide](Source/Docs/getting-started.rst) to build MOSA and launch Nova.

### Join the discussion

Join us on [Discord][discord-chat].

### License

MOSA is licensed under the [New BSD License](LICENSE.txt).

[build-status-image]: https://github.com/mosa/MOSA-Project/workflows/Builds/badge.svg?branch=master
[build-status]: https://github.com/mosa/MOSA-Project/actions
[github-issues]: https://img.shields.io/github/issues/mosa/MOSA-Project.svg
[github-forks]: https://img.shields.io/github/forks/mosa/MOSA-Project.svg
[github-stars]: https://img.shields.io/github/stars/mosa/MOSA-Project.svg
[github-license]: https://img.shields.io/badge/License-New%20BSD-blue.svg
[source-image]: https://img.shields.io/badge/Source%20Code-GitHub%20Repository-yellow.svg
[source-target]: https://github.com/mosa/MOSA-Project
[github-stars-link]: https://github.com/mosa/MOSA-Project/stargazers
[github-forks-link]: https://github.com/mosa/MOSA-Project/network
[github-issues-link]: https://github.com/mosa/MOSA-Project/issues
[github-license-link]: https://raw.githubusercontent.com/mosa/MOSA-Project/master/LICENSE.txt
[discord-image]: https://img.shields.io/badge/Chat-On%20Discord-blue.svg
[discord-chat]: https://discord.gg/tRNMn3npsv

