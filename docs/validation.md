# Developer validation

NessBike has automated Core tests, Windows application checks, and separate
Arduino checks. A software-only result does not establish electrical compatibility
or validate a bike's calibration.

## Build and Core tests

Run from the repository root with the .NET 10 SDK:

```powershell
dotnet restore NessBike.slnx --locked-mode
dotnet build NessBike.slnx -c Release --no-restore
$testResults = Join-Path $env:TEMP ('NessBike-tests-' + [Guid]::NewGuid().ToString('N'))
dotnet test NessBike.slnx -c Release --no-restore --logger trx --results-directory $testResults
```

The test command reports the current case count, failures, and skips. Core coverage
includes:

- Exact protocol parsing, culture-independent numeric fields, identity challenges,
  malformed frames, and restart detection.
- Counter baselines, sequence gaps, aggregate increments, and unsigned clock wrap.
- Calibration validation, independent scale factors, and unavailable metrics.
- Workout start, manual and automatic pause, resume, reset, capture failure, and
  rejection of stale events.
- Automatic arming from a confirmed device baseline, starting on the first valid
  pulse, rearming after reset, and preserving manual pause.
- Fresh command boundaries, multi-event reports, device timestamps, and USB jitter.
- Deceleration without artificial speed increases, while preserving real acceleration.
- Audio sample decoding and channel preservation for explicit diagnostics.

The Windows `NessBike.App.Tests` suite additionally covers first-use installation
of the embedded reference, preservation of existing and invalid profile files,
atomic validation before saving, real-pulse metrics with the default factors,
decimal-comma input, console-derived factors, restore confirmation and cancellation,
automatic calculation on save, two-second retries of an unchanged COM port,
hot-plug discovery, non-overlapping attempts, and bounded shutdown for a stalled
USB driver. These tests use isolated files and injected discovery operations;
they do not open a serial device or microphone.

Storage and closing regressions also cover atomic checkpoint replacement, recovery
of totals and the original profile, preservation of unreadable files, idempotent
recovery when a final file already exists, removal on reset, retry after a failed
final save, pending calibration writes, shared close operations, and synchronous
driver cleanup running in the background.

## Windows software check

After building on Windows, run:

```powershell
$softwareResults = Join-Path $env:TEMP ('NessBike-software-' + [Guid]::NewGuid().ToString('N'))
& .\src\NessBike.App\bin\Release\net10.0-windows\NessBike.exe --verify-software $softwareResults
```

This check exercises demonstration mode, pause/reset, synthetic WAV recording and
replay, invalid input rejection, calibration readback, and normal/compact dashboard
rendering. It writes screenshots and JSON results. It enumerates audio endpoints
but does not open a real microphone or USB sensor. A graphical Windows session
with audio endpoints is required.

## First-run and calibration interface check

After building on Windows, use a new output directory:

```powershell
$onboardingResults = Join-Path $env:TEMP ('NessBike-onboarding-' + [Guid]::NewGuid().ToString('N'))
& .\src\NessBike.App\bin\Release\net10.0-windows\NessBike.exe --verify-onboarding $onboardingResults
```

This runs the actual WPF dashboard with an isolated first-use calibration file.
It verifies default metrics, the one-time tip, Settings without audio diagnostics,
the separate Calibration overlay, console calculations, profile save and apply,
preservation across reload, demo mode, and visible save/restore actions in a compact
window. It writes screenshots and `onboarding-verification.json`. The normal user
profile is not modified, and no USB device or audio input is opened.

The screenshots include `dashboard-default.png`, `dashboard-demo.png`,
`calibration-first-run.png`, `calibration.png`, `settings.png`, and
`calibration-compact.png`. README screenshots are copied from this verification.
Captures read the actual window's client area from the Windows screen after
bringing the window to the front and allowing a frame to present. Images use an
opaque RGB format so the dark window background is preserved on GitHub. An
unlocked graphical session is required; keep other windows clear during capture.
Check the native Restore defaults confirmation interactively: **No** must preserve
the current edits; **Yes** must save and apply the bundled tested-bike reference.

## Single-instance startup

NessBike uses the named mutex `Local\MICILINI.NessBike` to allow one instance per
Windows session. The name stays the same across executable locations and versions.
The mutex is acquired before startup events, diagnostics, calibration loading, or
USB discovery, and is released on exit. An abandoned mutex can be acquired after an
unexpected termination.

Verify on Windows:

1. Open NessBike, then launch it again. The second process must exit successfully
   without creating another dashboard or USB connection.
2. Launch a copy from another folder while the first remains open. It must also exit.
3. Close the first instance and open it again. The dashboard must open normally.
4. With no active workout, terminate the verification instance and launch it again.
   The application must not remain locked after that process exits unexpectedly.

Diagnostic command-line modes use the same mutex. Close the running application
before starting a diagnostic check; a rejected second process produces no report.

## Responsive closing and forced termination

With no NessBike instance running, use an unlocked graphical Windows session:

```powershell
.\scripts\Verify-Shutdown.ps1 -Executable .\src\NessBike.App\bin\Release\net10.0-windows\NessBike.exe
```

The same script accepts the published portable executable. It runs the real WPF
window, closes it using both `Window.Close()` and an actual Alt+F4 key sequence,
and verifies dispatcher responsiveness, visible closing progress, repeated close
requests sharing one cleanup, and the two-second deadline for a synchronously
blocked driver. Screenshots come from the visible Windows client area.

Next it launches isolated checkpoint fixtures and forcibly terminates only those
owned subprocesses, first with `Stop-Process -Force`, then with `taskkill /F`.
An observer keeps the named mutex alive across each termination to exercise the
abandoned-owner path. Reopening must recover the last durable totals and calibration,
show the recovery notice, and avoid duplicate final files. The script requires
actual success reports; a second process rejected by the mutex cannot pass silently.

All workout files are inside a new temporary output directory. No real serial or
audio device is opened, and the user's calibration or workouts are not modified.
Outputs include `shutdown-verification.json`, `closing/closing-verification.json`,
and separate `recovery-verification.json` reports for both termination methods.
Task Manager's forced termination cannot run application cleanup either; the
external termination checks validate the same recovery path. They do not claim
that unsaved activity after the last completed checkpoint can be recovered.

## Real USB check

Install the sensor program and verify the circuit using
[Arduino setup](../arduino-setup/README.md). Close other applications that own the
serial port, leave the bike stationary, and run:

```powershell
$usbResults = Join-Path $env:TEMP ('NessBike-usb-' + [Guid]::NewGuid().ToString('N'))
& .\src\NessBike.App\bin\Release\net10.0-windows\NessBike.exe --verify-usb $usbResults
```

This check opens the physical USB device. It verifies automatic discovery,
handshake, live ordered samples, the visible counter, a fresh command boundary,
local reset logging, and serial release/reopen. It closes the connection at the
end. No manual COM argument is supplied.

The check deliberately runs without workout scale factors. It does not measure
physical revolutions or certify distance and calorie accuracy.

## Arduino checks

The Arduino setup directory documents compilation, upload verification, synthetic
serial-parser checks, and the native contact-filter regression runner. The filter
runner compiles the actual sketch with substituted clock and GPIO functions.
Its 12 cases cover edge spacing, stable-open filtering, narrow low pulses, and
unsigned wraparound. The separate serial-parser suite has 16 cases.

These tests validate logic without opening a physical serial port. A successful
upload verifies the transferred program; counted turns and electrical checks are
still required for a new installation.

## Product checks and limits

Automatic USB recognition, counted passive-contact events, calibrated dashboard
metrics, manual controls, automatic pause, session saving, and smooth deceleration
have been exercised on the supported Uno-compatible contact circuit. This is not
a claim of compatibility with every exercise bike or USB serial adapter.

The maintainer reports **WTC FITNESS 13 kg and 20 kg bikes with mechanical
resistance** as tested and approved with the documented Arduino USB setup.
Each installation still requires verified sensor contacts and its own calibration;
the example profile is not a shared preset for these models.

For a new installation, verify stable counts at rest, counted revolutions at more
than one rate, acceleration/coasting, pause/resume/reset boundaries, and a saved
workout containing the intended profile. Display animation must not change totals.

With a valid profile, verify the automatic workout flow:

- USB discovery arms the initial workout from a confirmed sample with zero elapsed
  time and no carried-over board counts.
- The first subsequent valid pulse starts the clock and totals without a Start
  button; another pulse establishes a speed period.
- Reset clears the totals and waits for new motion to begin counting again.
- Automatic pause resumes on motion; manual pause ignores motion until Resume.
- A failed USB acquisition remains interrupted until explicitly resumed after
  reconnection.

The following remain outside the completed physical validation:

- Ten minutes of uninterrupted pedaling and extended endurance testing.
- Physical USB removal during a workout and Windows sleep/resume recovery.
- A broad hardware, display scaling, and long-duration memory test matrix.
- Operation with the computer's network explicitly disabled.
- Alternative sensors, additional switching positions, and active voltage outputs.

The app stores workouts locally and has no cloud dependency. The
[example profile](calibration/example-console.json) illustrates a console's virtual
distance and calorie scale, not a laboratory or metabolic measurement. Its factors
are not defaults for another bike. Verify each passive reed-switch sensor with a
male P2 plug and calibrate its installation as described in
[calibration](calibration.md).
