# DX Voice Processor

**Real-Time Microphone Processing for Amateur Radio**

DX Voice Processor is a real-time audio processing application designed to significantly improve the sound quality of affordable microphones and headsets used in amateur radio.

Its goal is to make inexpensive microphones sound closer to high-quality professional broadcast and radio microphones through digital signal processing — without requiring expensive microphone hardware.

The application combines noise reduction, dynamic filtering, equalization and compression in a configurable audio processing chain. It also provides microphone calibration and integrated PTT control, making it a practical solution for everyday amateur radio operation.

## Features

### Real-Time Audio Processing

The audio signal passes through a carefully designed processing chain:

1. **High-Pass Filter** – Removes unwanted low-frequency noise, rumble and handling noise.
2. **Low-Pass Filter** – Attenuates unwanted high-frequency components and noise.
3. **RNNoise** – AI-based noise reduction for suppressing background noise.
4. **Noise Gate** – Reduces microphone noise during speech pauses.
5. **12-Band Equalizer** – Provides detailed control over the microphone frequency response.
6. **Per-Band Compressor** – Individual dynamic compression for each equalizer band, allowing precise control of the tonal balance and dynamics.

All processing takes place in real time.

### Microphone Calibration

DX Voice Processor includes a microphone measurement and calibration function.

The application analyzes the microphone's frequency response and determines a suitable equalization curve.

Based on the measurement, it can suggest an optimized signal response to compensate for the acoustic characteristics and limitations of inexpensive microphones and headsets.

This makes it easier to achieve a balanced, clear and consistent voice transmission without extensive manual adjustment.

### Microphone Sound Presets

The 12-band equalizer includes predefined presets designed to reproduce the characteristic sound profiles of various well-known microphone brands and models.

These presets provide a convenient starting point for achieving a particular microphone sound.

If the microphone has been calibrated first, the calibration result is used as the base curve. Selecting a built-in studio microphone preset adds the preset's characteristic curve (its deviation from a neutral response) on top of this base, so the calibrated microphone takes on the sound of the selected preset microphone. Selecting "Flat (Reset)" uses the plain calibration base. Custom profiles are stored as complete settings and are loaded unchanged.

Users can further adjust the equalizer and individual band compressors to fine-tune the result according to their personal preferences and operating conditions.

### PTT Control

The application includes integrated Push-to-Talk control with several operating options:

- **VOX** – Automatic transmission control based on voice activity.
- **COM RTS/DTR** – PTT control through serial port control lines.
- **rigctl** – PTT control through the Hamlib rigctl interface.

### Mini View for Radio Operation

For practical use during radio operation, DX Voice Processor provides a compact Mini View.

It displays the essential PTT controls and status information in a reduced interface, allowing the application to remain accessible without occupying unnecessary screen space.

This is particularly useful when operating alongside logging software, digital mode applications or other amateur radio tools.

## Intended Use

DX Voice Processor is intended for amateur radio operators who want to improve their transmitted voice quality without investing in expensive microphones and audio processing hardware.

It is suitable for:

- HF SSB operation
- VHF/UHF voice operation
- Desktop microphones
- Inexpensive USB microphones
- Headsets and headset microphones
- Home stations and portable radio setups

## Technology & Build Requirements

DX Voice Processor is developed entirely in **C#** and targets **Microsoft .NET Framework 4.8.1**.

The project is distributed as source code only. No precompiled binaries or ready-to-use executable packages are provided.

### Requirements

- Windows operating system (64 Bit)
- Microsoft .NET Framework 4.8.1
- Visual Studio Community Edition (free)
- .NET Framework 4.8.1 development tools
- Soundcard for in- and output

### Building from Source

The application can be built using the free **Visual Studio Community Edition**. No paid development tools or Visual Studio editions are required.

1. Clone or download this repository to your computer.
2. Open the solution file (`.sln`) in Visual Studio.
3. Make sure the **.NET Framework 4.8.1 Developer Pack** is installed.
4. Select the desired build configuration (`Debug` or `Release`).
5. Build the solution using **Build → Build Solution**.
6. After a successful build, the executable (`.exe`) can be found in the `bin\Debug` or `bin\Release` folder of the project, depending on the selected configuration.
7. To run the application, either start it directly from that folder or copy the executable and **all required DLL files** to another directory of your choice. Make sure that all required DLLs are kept in the same directory as the executable.

**Please note:** This repository provides source code only. No precompiled executable is distributed. Users must compile the application themselves before running it.

## Project Goal

The goal of DX Voice Processor is simple:

**Make affordable microphones sound professional.**

By combining microphone measurement, intelligent noise reduction, multi-band equalization and dynamic compression, the application provides the tools needed to achieve a clean, balanced and distinctive transmitted voice.

---

*DX Voice Processor – Better Audio. Better Signals. Better QSOs.*


## Copyright

Copyright © 2026 Jürgen Häfele.

All rights reserved except as expressly permitted under the
terms of the accompanying open-source license.
