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

### Building from Source

The application can be compiled using the free **Visual Studio Community Edition**.

1. Clone or download this repository.
2. Open the solution file (`.sln`) in Visual Studio.
3. Make sure the .NET Framework 4.8.1 development tools are installed.
4. Build the solution using the desired configuration (Debug or Release).

No paid development tools or Visual Studio editions are required.

**Please note:** Users are responsible for compiling the source code themselves. No precompiled application is distributed through this repository.

## Project Goal

The goal of DX Voice Processor is simple:

**Make affordable microphones sound professional.**

By combining microphone measurement, intelligent noise reduction, multi-band equalization and dynamic compression, the application provides the tools needed to achieve a clean, balanced and distinctive transmitted voice.

---

*DX Voice Processor – Better Audio. Better Signals. Better QSOs.*
