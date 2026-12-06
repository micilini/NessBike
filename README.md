<p align="center">
  <img width="128" align="center" src="images/logo-nessbike.png" alt="NessBike logo">
</p>

<h1 align="center">
  NessBike For Windows (1.0.0)
</h1>

<p align="center">
  Turn your exercise bike into a connected workout dashboard :)
</p>

<p align="center">
  <a href="https://github.com/micilini/NessBike/releases/download/1.0.0/NessBike-1.0.0-Win-x64-Portable.zip">
    <img src="images/buttonDownload.png" width="300" alt="Download NessBike 1.0.0 for Windows x64 (portable ZIP)" />
  </a>
</p>

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4?style=flat-square&logo=windows)](https://www.microsoft.com/windows)
[![WPF](https://img.shields.io/badge/UI-WPF-68217A?style=flat-square)](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/)
[![Arduino](https://img.shields.io/badge/adapter-Arduino%20Uno-00979D?style=flat-square&logo=arduino)](arduino-setup/README.md)
[![Sensor](https://img.shields.io/badge/sensor-passive%20reed%20switch-orange?style=flat-square)](arduino-setup/README.md#connection-plan)
[![License](https://img.shields.io/badge/license-MIT-green?style=flat-square)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.0.0-blue?style=flat-square)](https://github.com/micilini/NessBike/releases)

---

# NessBike

**NessBike** is a Windows-native workout application by **MICILINI**, designed for stationary bikes with a **passive reed-switch sensor and a male 3.5 mm mono plug**, commonly called P2.

An Arduino adapter reads the bike's contact closures and sends them over USB. NessBike presents speed, distance, workout time, and estimated calories in a simple dashboard inspired by a car's instrument panel.

## Highlights

- **Connect and pedal:** NessBike finds the adapter, verifies its program, and starts the workout on the first new pulse. No Start button or COM-port selection is required.
- **Single instance:** opening NessBike again keeps the existing application running without opening another window or USB connection.
- **Smooth speedometer:** the speed number and needle share one animated value, with device timestamps driving the calculation.
- **Calibrated metrics:** distance and estimated calories use explicit factors for your bike, with unavailable metrics left unscaled.
- **Automatic pause:** inactivity pauses the workout clock; new motion resumes it without adding the stopped interval.
- **Workout controls:** pause, resume, reset, and finish your automatically started workout.
- **Local workout files:** saved sessions include the applied profile, totals, timestamps, and any acquisition gaps.
- **Clear source separation:** demonstration mode is explicitly labeled as simulation and stays separate from real bike data.
- **Independent Arduino setup:** the sensor program, installation scripts, assembly instructions, and wiring images live in [arduino-setup](arduino-setup/README.md).
- **Offline operation:** workout processing and storage run locally, with no account or cloud service required.
- **Optional diagnostics:** inspect serial events or use the separate audio diagnostics when troubleshooting.

## Application Images

<div style="display:flex;flex-wrap:wrap;gap:10px;justify-content:center;">
  <div style="flex:1 1 320px;max-width:48%;overflow:hidden;border-radius:8px;">
    <img src="./images/screen_01.png" alt="NessBike main dashboard" style="width:100%;height:auto;display:block;">
  </div>
  <div style="flex:1 1 320px;max-width:48%;overflow:hidden;border-radius:8px;">
    <img src="./images/screen_02.png" alt="NessBike dashboard in explicitly labeled simulation mode" style="width:100%;height:auto;display:block;">
  </div>
</div>

The first image shows the main dashboard at rest. The second shows demonstration mode with simulated values.

## Compatible Bikes

NessBike targets bikes with an **isolated, normally open passive reed contact** connected to a **male P2 / 3.5 mm mono plug**. The adapter connects that plug to the Arduino, which connects to your PC over USB.

The project maintainer reports these configurations as **tested and approved**:

| Bike | Resistance | Status |
|---|---|---|
| WCT FITNESS 13 KG | Mechanical | Tested and approved |
| WCT FITNESS 20 KG | Mechanical | Tested and approved |

Other compatible reed-switch bikes can use the same approach after checking their contacts and calibrating their event counts. A matching plug alone does not identify the sensor's electrical behavior. Powered Hall sensors and voltage-generating sensors require a different input interface.

Distance follows the bike console's virtual scale. Calories are estimates from the selected reference profile, not a measurement of personal metabolic energy or pedal power.

## Arduino Adapter

**Start with the [complete Arduino setup and assembly guide](arduino-setup/README.md).**

It explains the finished adapter from the parts list through the upload:

- One Uno R3-compatible board, breadboard, TRRS breakout, 1 kOhm resistor, and USB data cable.
- **Four female-to-male jumpers** and **two male-to-male jumpers**, with clear connector illustrations.
- The chosen yellow, orange, red, and brown wire colors, plus the exact breadboard holes.
- Header soldering, the passive-contact circuit, and connection to your bike.
- Arduino IDE 2 installation, board selection, USB connection, and firmware upload.
- An optional PowerShell route for reproducible CLI builds and verified uploads.

The Arduino program is a separate C++ project. Installing it does not require Visual Studio, .NET, or WPF.

## Requirements

| Component | Requirement |
|---|---|
| Windows application | 64-bit Windows 10/11 supported by .NET 10 |
| Source build | .NET SDK 10.0.403, as pinned in `global.json` |
| Adapter | Uno R3-compatible ATmega328P board with the NessBike sensor program |
| Bike input | Isolated passive reed contact through a male 3.5 mm mono plug |
| Calibration | Per-bike event count and scale factors |

## Build and Run

From the repository root:

```powershell
dotnet restore NessBike.slnx --locked-mode
dotnet build NessBike.slnx -c Release --no-restore
dotnet test src/NessBike.Tests -c Release --no-restore
dotnet run --project src/NessBike.App -c Release
```

To create a self-contained Windows x64 folder:

```powershell
dotnet publish src/NessBike.App -c Release -r win-x64 --self-contained true -o dist/win-x64
```

Run `NessBike.exe` from that folder and keep the other published files beside it. A self-contained publication includes the .NET runtime. Generated builds and local data are excluded from Git.

## Your First Workout

1. Assemble the adapter and upload its program using the [Arduino setup guide](arduino-setup/README.md).
2. Close Arduino Serial Monitor and any other application using the serial port.
3. Connect the adapter by USB and open NessBike. It detects the device automatically.
4. Without a calibration profile, use the pulse counter to verify the sensor and counted revolutions. Follow [Calibration](docs/calibration.md) to create your bike's profile.
5. Restart NessBike after saving the profile. Once connected, the dashboard shows **Waiting for pedaling**. The first new pulse starts your workout automatically.
6. Use **Pause / Resume** for a manual break. The profile's inactivity threshold controls automatic pause.
7. Use **Reset workout** for a new session; it waits for the next pedal movement automatically. In **Settings**, choose **Finish and save workout** to keep the result. Closing an active workout also saves it.

To explore the interface without hardware, open **Settings -> View demo**. The dashboard displays **SIMULATION** while using artificial values.

## Workout Data

Data stays under `%LOCALAPPDATA%\NessBike`:

| Location | Contents |
|---|---|
| `calibration.json` | Your bike's scale factors, event definition, and inactivity threshold |
| `sessions/` | Saved workout results with the profile used for each session |
| `usb-captures/` | Serial messages, connection information, and command boundaries |
| `captures/` | Explicitly requested audio diagnostic recordings and reports |

A missing calibration factor stays unavailable. Distances and estimated calories grow only from accepted sensor events; display animation does not add workout data.

## Project Structure

```text
NessBike/
|-- arduino-setup/       Independent Arduino program, assembly guide, and upload scripts
|-- docs/                Architecture, calibration, protocol, and developer checks
|-- images/              Product logo and application screenshots
|-- src/
|   |-- NessBike.App/    Windows WPF application
|   |-- NessBike.Core/   Protocol, calibration, and workout logic
|   `-- NessBike.Tests/  Core regression tests
|-- LICENSE
`-- README.md
```

## Documentation

- [Arduino assembly, installation, and upload](arduino-setup/README.md)
- [Calibration](docs/calibration.md)
- [Architecture](docs/architecture.md)
- [USB protocol](docs/usb-protocol.md)
- [Developer validation](docs/validation.md)

## License

NessBike is released under the [MIT License](LICENSE).

Developed by [MICILINI](https://micilini.com/).
