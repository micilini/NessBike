# NessBike Arduino Setup

Build a USB adapter that connects a stationary bike's passive reed-switch sensor to NessBike for Windows. **NessBikeSensor** runs on an Arduino Uno R3 or a compatible ATmega328P board. The board counts contact closures and sends them over USB; NessBike displays the workout on your computer.

This is a standalone Arduino project. It does not require Visual Studio, .NET, or the Windows application's source code to build or upload the firmware.

```text
Bike's passive sensor
        │  3.5 mm mono male plug (P2 / TS)
        ▼
TRRS female breakout ── breadboard + 1 kΩ resistor ── Arduino Uno ── USB ── NessBike
```

The input supports an **isolated, normally open passive contact**, such as a reed switch, that alternately closes and opens as the bike moves. A matching plug alone does not establish electrical compatibility. Powered sensors and sensors that generate a voltage require a different input circuit.

## Bike compatibility

The project maintainer reports that NessBike has been **tested and approved on WTC FITNESS 13 KG and 20 KG bikes with mechanical resistance**.

The firmware is brand agnostic. Other bikes with a compatible isolated passive contact and a male P2 plug can use the same adapter after verifying their wiring and calibrating their pulse counts. The listed bikes do not establish universal distance or calorie factors.

## What you need

The quantities below are for **one complete adapter** using the four-pin TRRS breakout shown in this guide.

| Quantity | Item | What to look for |
|---|---|---|
| 1 | Arduino Uno R3 or compatible board | ATmega328P-compatible, 5 V, 16 MHz, with the normal Uno bootloader. A CH340 USB interface is supported; CH340 identifies the USB interface, not the main processor. |
| 1 | USB data cable | A cable that fits your board and computer. Most full-size Uno R3 boards use USB-B. A charging-only cable will not work. |
| 1 | Solderless breadboard | Standard 2.54 mm pitch, with at least 20 numbered rows. A full-size board is suitable. |
| 1 | 3.5 mm female TRRS breakout | Four labeled contacts: **TIP**, **RING1**, **RING2**, **SLEEVE**. The labels may be abbreviated. |
| 4 | Female-to-male jumper wires | The female sockets fit the breakout's header pins. The male ends go into the breadboard. |
| 2 | Male-to-male jumper wires | One connects Arduino **D2** to the breadboard; the other connects Arduino **GND**. |
| 1 | 1 kΩ resistor | A standard through-hole resistor, ¼ W is sufficient. Four-band colors: brown, black, red, gold. |
| 1 | Bike with a passive reed-switch sensor and male P2 plug | A 3.5 mm mono / TS plug has two metal contacts: tip and sleeve, separated by one insulating band. |
| 1, if needed | Four-pin 2.54 mm male header | Required only if your breakout has bare holes and no header installed. |

![Parts for one NessBike USB sensor adapter](images/parts-overview.png)

If the header is not soldered, also prepare a soldering iron, electronics solder, a stable iron stand, and eye protection. Flux, a solder sucker or desoldering braid, and heat-resistant tweezers can help. A basic multimeter is useful for the final continuity check.

No additional sensor Arduino, external power supply, Wi-Fi module, Bluetooth module, or connection to the board's **5V**, **3V3**, or **VIN** pin is needed for this circuit. The USB cable powers the Uno; the bike contact itself needs no power supply.

## Connection plan

The electrical path is simple:

```text
Arduino D2 ── 1 kΩ resistor ── TIP ── passive bike contact ── SLEEVE ── Arduino GND
```

The firmware enables D2's internal pull-up. An open contact reads HIGH; a closed contact completes the path to ground and reads LOW. The 1 kΩ resistor is **in series** with the contact. It is not an external pull-up and does not connect to 5V.

### Wire colors and exact holes

**Wire colors are identification aids, not an electrical requirement or a polarity rule.** Any color works if both ends reach the correct terminals. This guide uses the following colors so you can follow the figures consistently:

| Wire or component | First end | Second end | Purpose |
|---|---|---|---|
| Yellow, female-to-male | Breakout **TIP** header pin | Breadboard **A5** | Sensor contact input |
| Orange, female-to-male | Breakout **RING1** header pin | Breadboard **A10** | Parked contact; no additional connection |
| Red, female-to-male | Breakout **RING2** header pin | Breadboard **A15** | Parked contact; no additional connection |
| Brown, female-to-male | Breakout **SLEEVE** header pin | Breadboard **A20** | Sensor return |
| 1 kΩ resistor | Breadboard **E1** | Breadboard **E5** | Series resistor between D2 and TIP |
| Blue, male-to-male, example color | Arduino **D2**, marked `2` | Breadboard **B1** | Digital input |
| Black, male-to-male, example color | Arduino **GND** | Breadboard **B20** | Ground return |

Yellow, orange, red, and brown identify the four breakout wires throughout this guide. Blue and black are example colors for the two Arduino wires; use the colors you have and label them by function.

**Read the labels printed on your breakout. Do not assume the physical pin order matches a picture or another manufacturer's board.** In particular, do not infer SLEEVE from wire color or from the position of a pin at the edge of the board.

## Build the adapter

### 1. Disconnect everything

1. Stop the bike and keep it stationary while assembling the circuit.
2. Unplug the Uno's USB cable and any other supply.
3. Disconnect the bike's sensor plug from its original console. The sensor must be isolated from the console when connected to this adapter.
4. Leave the bike plug out of the breakout until the wiring is complete.
5. Put the Uno, breakout, breadboard, resistor, four female-to-male wires, and two male-to-male wires on your table.

This circuit connects to the **Arduino**, not the computer's microphone or headphone jack.

### 2. Install the breakout header, if needed

Skip this section if all four header pins are already soldered firmly to the breakout.

1. Identify the four plated header holes and their printed labels.
2. Fit one four-pin male header through those holes. The short ends are soldered to the pads; the long ends remain exposed for the jumper sockets.
3. Hold the header straight. A spare area of breadboard can hold the long ends while you position the board. Keep the four pins in **separate numbered rows**, so the breadboard does not join them together.
4. Heat the metal pad and pin together, then apply a small amount of solder to that joint. Remove the solder wire and then the iron. Let the joint cool without moving it.
5. Repeat for all four pins. Each joint should connect its pin to its own pad. It should not form a bridge to a neighboring pad.
6. Check that the pins are firm and that no loose solder fragments remain. Remove the breakout from the temporary holder.

![Installing the four-pin header on the TRRS breakout](images/trrs-header-soldering.png)

Do not rely on a loose pin pushed through an unsoldered hole for a permanent electrical connection. A female jumper fits over the **soldered header pin**, not directly into an empty board hole.

### 3. Understand the breadboard

Find the printed letters **A B C D E**, the center gap, and **F G H I J**, together with the row numbers.

- Within one numbered row, **A through E are electrically connected**. For example, A5, B5, C5, D5, and E5 share one connection.
- The F-through-J group of that same row is a **separate connection**. The center gap isolates it from A through E.
- Different numbered rows are separate. **A1 and A5 are not connected** until you add a component or wire between their rows.
- The long outer power rails are not used in this build.

![Breadboard connections and the numbered rows used by this adapter](images/step-breadboard-layout.png)

This is why the resistor can enter E5 and still connect electrically to the yellow wire in A5. The same applies to the brown wire in A20 and the ground wire in B20.

### 4. Connect the four breakout wires

With USB still disconnected:

1. Put the **female end of the yellow wire** on the breakout pin labeled **TIP**. Insert its male end into **A5**.
2. Put the **female end of the orange wire** on **RING1**. Insert its male end into **A10**.
3. Put the **female end of the red wire** on **RING2**. Insert its male end into **A15**.
4. Put the **female end of the brown wire** on **SLEEVE**. Insert its male end into **A20**.

![Four female-to-male wires from the labeled TRRS pins to A5, A10, A15, and A20](images/step-trrs-wires.png)

The orange and red wires are **parked**. Do not add a connection from their rows to D2, GND, 5V, or another breadboard row. A mono plug's metal sleeve may touch more than one contact inside a TRRS socket; these parked wires are not additional signal inputs.

If a jumper is loose, try a sound hole in the **same connected row**, or replace the jumper or breadboard contact. Do not move it to a different numbered row merely to obtain a tighter fit. For the illustrated layout, keep the listed holes wherever they hold the pins properly.

### 5. Add the 1 kΩ resistor

1. Identify the resistor. A common four-band 1 kΩ resistor is **brown–black–red–gold**; the gold tolerance band is usually separated from the others.
2. Bend the two metal leads gently so they reach rows 1 and 5. Do not pull on the resistor body.
3. Insert one lead into **E1** and the other into **E5**.
4. Make sure the leads do not touch each other or any unintended contact.

![The 1 kΩ resistor connects E1 to E5](images/step-resistor.png)

The resistor has **no polarity**. Either lead can go into E1. The gold or brown end does not determine a positive or negative side. E5 now connects through the row to TIP at A5; E1 will receive the Arduino input wire.

### 6. Connect D2 and GND

1. Find Arduino digital pin **2**. It may be labeled only `2` in the digital pin header. Do not use analog pin A2.
2. Insert one end of the **blue male-to-male wire** into digital pin **2** and the other into breadboard **B1**.
3. Find an Arduino pin labeled **GND**. Insert one end of the **black male-to-male wire** into GND and the other into **B20**.
4. Leave **5V**, **3V3**, and **VIN** unconnected. You do not need a wire to a power rail.

![Two male-to-male wires connect digital pin 2 to B1 and GND to B20](images/step-arduino-wires.png)

B1 and E1 share row 1. B20 and A20 share row 20. The complete path is therefore:

```text
D2 → B1 → E1 → resistor → E5 → A5 → TIP
                                      │
                                bike's reed contact
                                      │
GND ← B20 ← A20 ← SLEEVE ──────────────┘
```

### 7. Check the finished wiring

Compare the assembly with the table and figure before inserting USB:

![Finished adapter with every jumper and resistor endpoint labeled](images/step-complete-wiring.png)

- Four breakout wires end at **A5, A10, A15, A20**, in the labeled TIP, RING1, RING2, SLEEVE order.
- The only resistor connects **E1 to E5**.
- The two Uno wires are **D2 to B1** and **GND to B20**.
- Rows 10 and 15 have no additional jumpers. No power pin or power rail is connected.
- All four solder joints are separate, and all jumper pins are held securely.

For a short optional multimeter check, keep USB and all other power disconnected. Check continuity from each breakout header pin to its own connected row. With the bike plug inserted, an isolated passive reed contact should stay closed in one wheel position and open in another. Across a loose, disconnected 1 kΩ resistor, resistance should be near 1,000 Ω. Do not use resistance or continuity mode on a powered circuit.

Insert the bike's P2 sensor plug **fully into the breakout socket**. Secure the adapter so wires and the breadboard cannot fall into the crank, belt, or flywheel. The original console remains disconnected from this sensor cable.

## Install the firmware with Arduino IDE 2

This is the recommended route for a first build. The command-line route below uploads the same sketch.

### Install the IDE and Uno board package

1. Install **Arduino IDE 2** using the [official installation guide](https://support.arduino.cc/hc/en-us/articles/360019833020-Download-and-install-Arduino-IDE).
2. Open the IDE. Open **Tools → Board → Boards Manager**, or use the Boards Manager icon in the sidebar.
3. Search for **Arduino AVR Boards** by Arduino. Select **1.8.6** in its version selector and install that version. It is the package used for this project's verified Uno build. See Arduino's [Boards Manager instructions](https://support.arduino.cc/hc/en-us/articles/360016119519-Add-boards-to-Arduino-IDE).
4. No third-party sketch library is required.

### Open NessBikeSensor and select the board

1. Use **File → Open** and open [`NessBikeSensor/NessBikeSensor.ino`](NessBikeSensor/NessBikeSensor.ino).
2. Keep the file inside the folder named **NessBikeSensor**. Arduino requires the main sketch and its containing folder to have the same name.
3. Connect the Uno to the computer with the **USB data cable**.
4. Select **Arduino Uno** from the installed Arduino AVR Boards package. Its command-line board identifier is `arduino:avr:uno`.
5. Select the **COM port detected for your board**. If several ports are listed, unplug USB, note which port disappears, then reconnect and select that port. An Uno-compatible board may appear as an unknown board or a USB serial device; select Arduino Uno manually when the main processor and bootloader are Uno-compatible.

Do not select Uno R4 or a Nano profile for this Uno R3 build. If no port appears, first check that the cable supports data, try another USB port, and inspect Windows Device Manager. Some compatible boards need their manufacturer's signed USB serial driver.

### Verify and upload

1. Close NessBike and any program using the board's serial port.
2. Click **Verify** (the check mark). This compiles the sketch and does not replace the board's program.
3. After compilation succeeds, click **Upload** (the arrow). Uploading replaces the sketch on the selected board.
4. Wait for the upload to complete successfully. Do not unplug the cable during the upload.
5. If you open Serial Monitor to inspect the output, set it to **115200 baud**. Opening the port may reset the Uno. `SAMPLE` and `CONTACT` messages should appear even while the bike is stationary.
6. **Close Serial Monitor before opening NessBike.** Only one program can own the serial port at a time. Close any command-line capture tool as well.

Use normal sketch upload. This project does not require burning the bootloader, writing fuse settings, or overriding a processor signature.

## Connect to NessBike for Windows

1. Leave the assembled adapter connected to the bike and to USB.
2. Open NessBike. The Windows application discovers a compatible adapter automatically and checks its identity and live serial messages; there is no COM-port selector in the workout screen.
3. Confirm the bike is connected. The connection automatically arms the workout and waits for movement. **There is no Start button to press:** the next valid sensor pulse begins the workout.
4. Move the pedals slowly in the bike's normal forward direction. Check that the workout begins and the pulse counter increases only during sensor activity. The board's built-in L LED briefly lights when the main loop observes a new pulse count.
5. Stop and check that the pulse count remains stable. Workout speed, distance, and estimates depend on the calibration selected for your bike.

Resetting a workout clears its totals and **rearms it to wait for movement**; the next valid pulse begins the new workout. If you **pause manually**, you must explicitly select **Resume** before pedaling can continue the workout. A manual pause does not resume automatically when pulses arrive.

**Do not assume one pulse per flywheel revolution or one pulse per pedal revolution.** Check a known number of complete revolutions and calibrate the app accordingly. Distance and console-calorie factors from another bike are not universal. Changing the number of magnets or reed switches also requires a new pulse-count check and calibration.

## Command-line setup on Windows

Run the examples from the repository root in PowerShell. These scripts are an alternative to Arduino IDE, not an additional required installation.

### Install the pinned toolchain

```powershell
.\arduino-setup\scripts\Setup-Arduino.ps1
```

The setup downloads **Arduino CLI 1.6.0**, verifies its pinned release ZIP checksum, and installs **Arduino AVR Boards 1.8.6**, including avrdude **6.3.0-arduino17**. Setup does not upload firmware or install a USB driver.

All downloaded tools, indexes, build files, captures, and test results default to:

```text
%LOCALAPPDATA%\NessBike\arduino-setup
```

The repository contains source only. To choose another location, pass the same `-CacheDirectory` to subsequent commands. The directory must be outside the source repository:

```powershell
$cache = Join-Path $env:LOCALAPPDATA 'NessBike-custom-arduino-cache'
.\arduino-setup\scripts\Setup-Arduino.ps1 -CacheDirectory $cache
.\arduino-setup\scripts\Build-Firmware.ps1 -CacheDirectory $cache
```

### Build without opening a serial port

```powershell
.\arduino-setup\scripts\Build-Firmware.ps1
```

The compiled HEX and a build manifest are written under `build\NessBikeSensor` in the cache. The manifest records the source and firmware SHA-256 hashes. Compilation does not upload anything.

### Upload to an explicitly selected port

Find your board's port in Arduino IDE or Windows Device Manager. The following only lists Windows serial port names; it does not open them:

```powershell
[IO.Ports.SerialPort]::GetPortNames() | Sort-Object
```

Close NessBike and all serial monitors. Enter the actual port when prompted:

```powershell
$port = Read-Host 'Enter the COM port shown for your Uno'
.\arduino-setup\scripts\Upload-Firmware.ps1 -Port $port
```

`-Port` is mandatory; no port is assumed. Upload uses `--verify` to verify the uploaded flash. The script requires a successful build whose hashes still match the current source. Rebuild if you edit the sketch. With a custom cache, also pass `-CacheDirectory $cache`.

The scripts do not burn a bootloader, modify fuses, or force an upload past a signature mismatch.

## Optional serial capture

Close NessBike and Serial Monitor before capture. This command opens **only the port you supply**. DTR is enabled, which may reset the Uno.

```powershell
$port = Read-Host 'Enter the COM port shown for your Uno'
.\arduino-setup\scripts\Capture-SensorSerial.ps1 -Port $port -DurationSeconds 60 -CaptureLabel Stationary
```

The tool checks a fresh PING challenge, the exact firmware identity, and ordered samples. It writes `serial-messages.jsonl`, `samples.csv`, `summary.json`, and `status.json` into a new timestamped folder under `captures` in the cache, then closes the port. `-CaptureLabel` describes the physical test condition; it does not detect or verify that condition.

For a manually timed capture, use `-WaitForStart` and an explicit new directory outside the repository:

```powershell
$capture = Join-Path $env:LOCALAPPDATA ('NessBike/arduino-setup/captures/' + [Guid]::NewGuid().ToString('N'))
.\arduino-setup\scripts\Capture-SensorSerial.ps1 -Port $port -DurationSeconds 60 -CaptureLabel Pedaling -WaitForStart -OutputDirectory $capture
```

In a second PowerShell window, set `$capture` to that same displayed path. Wait for `WAITING_FOR_START` in `status.json`, then create `start.request`. Begin movement after the status becomes `RECORDING`:

```powershell
New-Item -ItemType File -Path (Join-Path $capture 'start.request')
```

The initial wait is limited to 120 seconds. Creating `stop.request` in that directory stops recording early. Each capture needs a new output directory. `RECORDED` means serial data was captured; it does not validate a physical revolution count or calibration.

## Firmware behavior and NB1 protocol

The **NessBikeSensor** sketch identifies itself as **`SENSOR_PROBE`** in the **NB1** message contract. The Windows app checks this device identity when connecting.

| Setting | Value |
|---|---|
| Target | Uno-compatible ATmega328P, `arduino:avr:uno` |
| Input | Digital pin D2, `INPUT_PULLUP` |
| Interrupt | `CHANGE`; count accepted falling edges / contact closures |
| Serial | 115200 baud, 8 data bits, no parity, 1 stop bit; ASCII lines |
| Publication interval | 250 ms |
| Falling-edge quiet time | At least 5000 µs since the previous falling edge, including rejected edges |
| Rearm condition | At least 5000 µs HIGH since the last observed rising edge |
| Minimum LOW duration | None; a narrow valid closure can still count |
| Built-in LED | Approximately 40 ms when the loop observes a changed pulse count |

The interrupt updates counters and timestamps only; it does not write serial messages. The main loop takes atomic snapshots of the 32-bit values. The LED is an activity indication, not a substitute for the pulse counter.

Identity messages:

```text
NB1,READY,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250
NB1,INFO,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250
```

Each publication contains a sample and contact diagnostics from the same snapshot:

```text
NB1,SAMPLE,sequence,uptimeMs,totalPulses,inputLevel,lastPulseUs
NB1,CONTACT,totalPulses,highBeforeClosingUs,lowBeforePreviousOpeningUs,rejectedFallingEdges
```

- `sequence` starts at 1. Counts start at 0. `inputLevel` is 0 or 1.
- `uptimeMs` and `lastPulseUs` are board times since boot, in milliseconds and microseconds. `lastPulseUs` is 0 before the first accepted event.
- Contact durations describe the last accepted closure. A duration can be 0 if its preceding transition was not observed after boot.
- All counters and times are unsigned 32-bit integers. Use modular differences for wraparound. A new `READY` requires a new acquisition baseline.
- `CONTACT` is diagnostic metadata, not another pulse. If several closures occur between publications, the cumulative count includes them; only the latest accepted closure's timestamp and contact durations are published.

Commands use LF or CRLF:

| Command | Response |
|---|---|
| `PING <nonce>` | `NB1,PONG,<nonce>` |
| `INFO` | The `INFO` identity above |
| An unrecognized command | `NB1,ERROR,UNKNOWN_COMMAND` |
| An invalid or overlong command line | `NB1,ERROR,INVALID_COMMAND` |

Empty lines are ignored. The command buffer accepts up to 47 printable characters, including the command and its argument. Invalid lines are discarded through the next newline. The firmware reports accepted contact closures; it does not calculate speed, distance, RPM, or calories.

## Offline regression tests

Neither command below opens a serial port or uploads firmware:

```powershell
.\arduino-setup\tests\Test-SerialProtocol.ps1
.\arduino-setup\tests\Test-FirmwareFilter.ps1
```

- **Protocol tests:** 16 cases covering frame parsing, counter rollover, sequence errors, impossible pulse rates, and contact diagnostics. Requires PowerShell.
- **Firmware tests:** 12 cases compile the actual sketch with clock, GPIO, serial, and interrupt stubs. They cover contact bounce, stable reopening, exact 4999/5000 µs boundaries, narrow valid closures, a stationary contact, and timestamp wraparound. Requires Visual Studio or Build Tools with **Desktop development with C++ / MSVC x64**. `-VisualStudioPath` can select an existing installation.

Both accept `-CacheDirectory`. Results are stored in `test-results\protocol` and `test-results\firmware` in the cache. These are software regression tests, not physical sensor or electrical certification tests.

## Troubleshooting

| Symptom | What to check |
|---|---|
| No COM port appears | USB data cable, USB port, Device Manager, and the board manufacturer's signed driver. |
| Upload reports access denied or port busy | Close NessBike, Serial Monitor, and capture tools; select the board's current port. |
| Upload reports a signature or synchronization error | Confirm the board is an Uno R3-compatible target, select Arduino Uno and the correct port, and check the cable. Do not bypass signature checking. |
| NessBike does not connect | Upload this sketch, close every serial monitor, and keep the Uno on USB. A generic blink sketch does not implement the required identity. |
| Serial messages are unreadable | Select 115200 baud. |
| Samples arrive but pulses stay at zero | Check TIP and SLEEVE labels, D2 → B1, resistor E1 ↔ E5, GND → B20, full plug insertion, and sensor compatibility. |
| Pulses appear while the bike is stationary | Check for loose breadboard contacts, solder bridges, damaged cables, or movement of a reed near its switching point. |
| Distance or speed is scaled incorrectly | Check pulses per measured revolution and the app's calibration. Do not apply another bike's factors unchanged. |
| Two near-simultaneous contacts merge | The input must reopen for at least 5 ms between accepted closures. Multiple sensors in parallel must have distinct, non-overlapping activation windows. |

## Source layout

```text
arduino-setup/
├── README.md
├── images/                         Realistic component illustrations and wiring diagrams
├── NessBikeSensor/
│   └── NessBikeSensor.ino           The operational firmware
├── scripts/
│   ├── ArduinoWorkspace.psm1        External cache and output paths
│   ├── Setup-Arduino.ps1            Pinned CLI and AVR core installation
│   ├── Build-Firmware.ps1           Compile without uploading
│   ├── Upload-Firmware.ps1          Upload and verify on an explicit port
│   ├── Capture-SensorSerial.ps1     Capture and validate live NB1 messages
│   └── NessBikeSerialProtocol.psm1  NB1 sample and contact parsing
└── tests/
    ├── Test-SerialProtocol.ps1
    ├── Test-FirmwareFilter.ps1
    ├── NessBikeSensorTests.cpp
    └── stubs/                      Native-test replacements for Arduino APIs
```

## References

- [Arduino IDE installation](https://support.arduino.cc/hc/en-us/articles/360019833020-Download-and-install-Arduino-IDE)
- [Arduino Boards Manager](https://support.arduino.cc/hc/en-us/articles/360016119519-Add-boards-to-Arduino-IDE)
- [Arduino CLI 1.6.0 release and checksums](https://github.com/arduino/arduino-cli/releases/tag/v1.6.0)
- [Arduino CLI compile options](https://docs.arduino.cc/arduino-cli/commands-reference/arduino-cli_compile)
- [Arduino CLI upload verification](https://docs.arduino.cc/arduino-cli/platform-specification/#upload-verification)

Return to [NessBike for Windows](../README.md).
