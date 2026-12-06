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
- **Automatic USB retries:** checks for your Arduino every two seconds and retries the same port if Windows is still preparing the device.
- **Smooth speedometer:** the speed number and needle share one animated value, with device timestamps driving the calculation.
- **Ready on first use:** an included reference profile initializes speed, distance, workout time, and estimated calories on a new Windows installation.
- **Your bike's calibration:** open **Calibrate** beside Settings to calculate factors from console measurements or edit them directly. Existing profiles are preserved.
- **Automatic pause:** inactivity pauses the workout clock; new motion resumes it without adding the stopped interval.
- **Workout controls:** pause, resume, reset, and finish your automatically started workout.
- **Local workout files:** saved sessions include the applied profile, totals, timestamps, and any acquisition gaps.
- **Responsive closing:** the X button and Alt+F4 show saving and USB cleanup progress; repeated requests share one operation, and a stalled USB driver has a two-second shutdown deadline.
- **Interrupted workout recovery:** automatic checkpoints preserve the last successful save if Windows forcibly terminates the process. Reopening restores the interrupted workout to saved sessions.
- **Clear source separation:** demonstration mode is explicitly labeled as simulation and stays separate from real bike data.
- **Independent Arduino setup:** the sensor program, installation scripts, assembly instructions, and wiring images live in [arduino-setup](arduino-setup/README.md).
- **Offline operation:** workout processing and storage run locally, with no account or cloud service required.
- **Restore to defaults:** a Windows confirmation dialog lets you restore the profile measured on the tested reference bike.

## Application Images

| Dashboard with the included reference | Explicitly labeled demonstration |
|---|---|
| ![NessBike dashboard with default metrics](images/screen_01.png?v=windows-capture) | ![NessBike demonstration mode](images/screen_02.png?v=windows-capture) |

| First-run calibration tip | Calibration panel |
|---|---|
| ![First-run tip beside the Calibrate button](images/screen_calibration_first_run.png?v=windows-capture) | ![Console calibration calculator and restore defaults action](images/screen_calibration.png?v=windows-capture) |

<p align="center">
  <img src="images/screen_settings.png?v=windows-capture" width="640" alt="NessBike settings with workout controls and demonstration mode">
</p>

These are screen captures of the actual application window running on Windows, saved as opaque PNG files. The dashboard initializes with the included reference; demonstration mode is labeled **SIMULATION**. Settings contains workout and demo controls; calibration has its own panel.

| Closing progress | Recovery after forced termination |
|---|---|
| ![Real NessBike window showing USB cleanup progress](images/screen_closing.png) | ![Real NessBike window reporting an interrupted workout recovered on startup](images/screen_recovery.png) |

The closing and recovery captures exercise the actual interface with isolated software fixtures, including a deliberately stalled USB cleanup. They do not require a connected Arduino.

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
| Calibration | Reference profile included; adjust it to match your bike's console |

## Build and Run

From the repository root:

```powershell
dotnet restore NessBike.slnx --locked-mode
dotnet build NessBike.slnx -c Release --no-restore
dotnet test NessBike.slnx -c Release --no-restore
dotnet run --project src/NessBike.App -c Release
```

To create the self-contained, single-file Windows x64 portable build with ReadyToRun:

```powershell
dotnet publish src/NessBike.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishReadyToRun=true -p:PublishTrimmed=false -p:NuGetLockFilePath=obj/packages.portable.lock.json -o dist/win-x64
Copy-Item LICENSE dist/win-x64/LICENSE
```

Run `NessBike.exe` from that folder. The .NET runtime and default calibration are included in the executable. Keep `LICENSE` with the package. Generated builds and local data are excluded from Git.

## Your First Workout

1. Assemble the adapter and upload its program using the [Arduino setup guide](arduino-setup/README.md).
2. Close Arduino Serial Monitor and any other application using the serial port.
3. Open NessBike and connect the adapter by USB, in either order. Discovery runs automatically every two seconds while disconnected. Windows must finish installing the USB serial driver before it can expose the port; the board's startup and firmware handshake then take a few more seconds.
4. On first use, NessBike creates a default calibration profile and shows a one-time tip pointing to **Calibrate** beside Settings. The main dashboard shows initialized metrics, not a pulse-only screen.
5. Once connected, the dashboard shows **Waiting for pedaling**. Pedal to start your workout automatically. You can use the default reference immediately or match your own console using **Calibrate**; no application restart is needed after saving there.
6. Use **Pause / Resume** for a manual break. The profile's inactivity threshold controls automatic pause.
7. Use **Reset workout** for a new session; it waits for the next pedal movement automatically. In **Settings**, choose **Finish and save workout** to keep the result. Closing an active workout also saves it.

To explore the interface without hardware, open **Settings -> View demo**. The dashboard displays **SIMULATION** while using artificial values.
That same button changes to **Use my bike** during the demo. Select it to stop the simulation and restart automatic USB discovery; it then returns to **View demo**.

Updating NessBike does not require reinstalling the Arduino program. Replace the Windows executable; your saved calibration and workouts stay in your Windows user profile.

## Closing and Recovery

Use the window's **X** or **Alt+F4** to save the active workout and close. NessBike displays **Closing NessBike** while saving and releasing USB; the window continues responding. Repeated close requests wait for the same operation. USB cleanup runs in the background and waits at most two seconds for a stalled driver after saving. If the final workout save fails, the app stays open with an explanation and **Retry closing**, so you can restore disk space or folder access before trying again.

During a workout, NessBike writes recovery checkpoints approximately once per second as sensor readings arrive. Each write replaces the previous checkpoint atomically and retains the session's original calibration. On the next launch after an unexpected termination, the last successfully completed checkpoint is saved as an interrupted workout, with `Recovered: true` and an acquisition gap. A notice offers **Open saved workouts**. Recovery does not resume an interrupted workout or invent missing pulses.

**End task**, `Stop-Process -Force`, and `taskkill /F` can terminate a process without running its closing code. Recovery protects the last completed checkpoint; activity since that checkpoint can be lost, especially if storage is slow or unavailable. A successful normal close saves the final totals. Reset intentionally discards that workout's recovery checkpoint. Existing completed workouts and calibration files are preserved.

## Calibrating Your Bike

Select **Calibrate** next to the settings gear. The panel includes a pulse counter for your sensor run, a calculator, and editable reference factors.

The calculator opens with the tested bike's reference run already filled in: **100 pedal revolutions, 100 pulses, 0.36 km, and 8.9 console calories**. Replace those example readings when measuring another bike. Opening and saving the panel without changing the example inputs preserves your current calibration profile.

1. Use the Arduino and the original console in **separate runs**, with the same counted number of complete pedal revolutions in each run.
2. Record the accepted pulse count from the sensor run and the console's distance change in kilometres. Optionally record its calorie change. Use changes in the readings, not the lifetime odometer.
3. Enter **Pedal revolutions**, **Accepted pulses**, **Console distance change**, and optional **Console calories**. Select **Calculate factors**, then **Save and apply**. Saving can also calculate pending console inputs directly.
4. If needed, expand **Reference factors** to edit the profile name, metres per pulse, kcal per pulse, pulses per pedal revolution, or auto-pause delay.

Saving finishes and saves the current workout before applying the new profile to the next workout. The profile is stored automatically in `%LOCALAPPDATA%\NessBike\calibration.json`; no manual JSON editing or restart is required.

**Restore to defaults** opens a native Windows confirmation dialog. **Yes** saves and applies the tested reference bike's profile; **No** keeps the current settings and edits.

| Included reference factor | Value |
|---|---:|
| Distance per accepted pulse | 3.6 m |
| Console calorie estimate per pulse | 0.089 kcal |
| Accepted pulses per pedal revolution | 1 |
| Automatic pause after inactivity | 8 seconds |

The reference comes from measurements on the tested bike. A different bike may need different factors. Your sensor supplies real pulse counts; distance, speed, and calorie estimates depend on the selected profile. See the [full calibration guide](docs/calibration.md) for measurement details and formulas.

## Workout Data

Data stays under `%LOCALAPPDATA%\NessBike`:

| Location | Contents |
|---|---|
| `calibration.json` | Automatically created reference profile, or your saved custom calibration |
| `sessions/` | Saved workout results with the profile used for each session |
| `pending-workouts/` | Atomic recovery checkpoints for workouts that have not finished saving |
| `usb-captures/` | Serial messages, connection information, and command boundaries |

A missing calibration factor stays unavailable. Distances and estimated calories grow only from accepted sensor events; display animation does not add workout data.

## Project Structure

```text
NessBike/
|-- arduino-setup/       Independent Arduino program, assembly guide, and upload scripts
|-- docs/                Architecture, calibration, protocol, and developer checks
|-- images/              Product logo and application screenshots
|-- src/
|   |-- NessBike.App/    Windows WPF application
|   |-- NessBike.App.Tests/ Windows calibration, restore, and USB discovery regression tests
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
