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
- Nova, MOSA's reference operating system
- Compiler and runtime targets for x86, x64, ARM32, and ARM64
- QEMU launchers, debugger tools, and a serial remote-debug console
- Fuzzy unit-test suite with thousands of unit tests

## Nova highlights

The screenshot shows Nova's x64 desktop.

- 64-bit support for AMD and Intel processors
- Multithreading and symmetric multiprocessing (SMP), with thread priorities
- Responsive windows with anti-aliased 2D drawing and blending
- Graphical framebuffer support on x86 and x64
- FAT32 filesystem support
- ARM32 and ARM64 unit-test suites
- Runs on real Intel and ARM hardware

## Get started

Visit the [MOSA Project website](https://www.mosa-project.org/) for documentation and getting started guides.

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

