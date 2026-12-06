# Architecture

NessBike is a Windows desktop application with a separate Arduino sensor program.
The Arduino reports contact events; the .NET application owns calibration,
workout state, presentation, and local storage.

The supported input is a bike's passive reed-switch rotation sensor with a male
3.5 mm (P2) plug, connected through the documented Arduino circuit. Verify the
sensor contacts and calibrate each bike independently; the connector alone does
not establish electrical compatibility or scale factors.

## Components

| Component | Responsibility |
|---|---|
| [NessBike.Core](../src/NessBike.Core) | Framework-independent .NET 10 models, USB protocol parsing, counter validation, calibration, and workout calculations |
| [NessBike.App](../src/NessBike.App) | .NET 10 WPF interface, MVVM commands, USB discovery, serial I/O, animation, and file storage |
| [NessBike.Tests](../src/NessBike.Tests) | xUnit coverage of Core behavior without a Windows UI or physical device |
| [NessBike.App.Tests](../src/NessBike.App.Tests) | Windows tests of calibration, discovery, asynchronous closing, durable checkpoints, and recovery |
| [Arduino setup](../arduino-setup/README.md) | Independent C++ sensor program, board installation, wiring, and Arduino-specific checks |

Core has no dependency on WPF, NAudio, or `System.IO.Ports`. The application
composes its dependencies through constructors. No server or database is needed
for a workout.

## Data flow

```text
Passive contact -> Arduino D2 -> USB serial -> validated sensor samples
    -> calibrated workout -> telemetry snapshot -> dashboard and session file
```

The Arduino uses an internal pull-up and counts accepted falling edges. Its
interrupt handler updates counters and timestamps; the main loop publishes atomic
snapshots. It does not calculate distance, speed, or calories. See the
[USB protocol](usb-protocol.md) for the message contract.

The Windows application discovers eligible USB serial devices and verifies the
running program through its exact identity, a fresh challenge, and ordered samples.
A hardware identifier alone never establishes a NessBike connection.
Discovery retries every two seconds while disconnected, including unchanged COM
ports after a transient failure. Attempts cannot overlap. Audio diagnostics are
not constructed or enumerated during normal application startup.

One background worker owns the serial port. A bounded queue holds up to 64 samples
for a single workout consumer on the UI thread. Queue overflow is a data gap and
interrupts the workout instead of silently losing events.

## Workout calculations

`SensorWorkoutSession` maps wrapping device counters and pulse timestamps onto a
monotonic host timebase. `WorkoutSession` handles start, pause, resume, reset,
finish, and acquisition failure. A confirmed device counter boundary separates
motion before and after a workout command.

With a valid calibration profile, USB discovery automatically arms a `Ready`
workout using the first confirmed sample after recognition. That sample establishes
the baseline; existing board counts do not become workout events. The workout
waits for motion with zero elapsed time. The first valid pulse after the baseline
starts the workout clock and event totals without a Start button.

Reset clears the workout and rearms it from a confirmed baseline, waiting for new
motion. Automatic pause resumes on the next valid pulse. Manual pause remains in
effect until an explicit Resume; neither incoming pulses nor automatic arming
override it. An acquisition failure also requires an explicit resume after
reconnection.

Distance and estimated calories come exclusively from accepted event counts.
Speed comes from device event periods, independently of USB delivery intervals.
When a report contains several events, all increments are preserved and the
available interval supplies a mean period; individual event times are not invented.

Motion estimates age only through confirmed acquisition time. Automatic pause
closes the active segment at the last event plus the configured inactivity
tolerance. Manual pause takes priority, and capture failure freezes metrics,
marks a gap, and requires an explicit resume.

The calibration profile remains fixed for the workout. Missing factors leave the
corresponding metrics unavailable. Cadence additionally requires confirmation
that the measured rotation corresponds to crank motion. See
[calibration](calibration.md) for formulas and an example profile.

The default reference is embedded in the executable and installed only if the
user's calibration file does not exist. The first-run hint points to a dedicated
Calibration overlay. Saving a new profile finishes and saves an active workout,
detaches its sample subscriptions, and starts a new workout with the new factors.
Profile writes use a temporary file and an atomic move; startup preserves existing
custom files. Restore defaults requires a native Windows confirmation.

## Presentation and source isolation

The dashboard refreshes at 10 Hz. The speed number and needle share a 700 ms
animation; distance and calories interpolate toward acquired totals over 320 ms.
Animation never feeds back into counts, stored totals, average speed, or maximum
speed.

Demonstration mode uses a separate synthetic profile and is visibly labeled as
simulation. It closes the USB reader before presenting simulated motion. Audio
diagnostics are available only through explicit developer verification commands;
the Settings audio panel has been removed. Opening the app does not enumerate audio
inputs, start a microphone stream, or substitute microphone noise for sensor data.

## Local storage

Files are stored under `%LOCALAPPDATA%\NessBike`:

| Location | Contents |
|---|---|
| `calibration.json` | Profile, signal definition, measurement metadata, and inactivity tolerance |
| `sessions` | Completed workout JSON files with the applied profile, source, totals, timestamps, and gap status |
| `pending-workouts` | Atomic checkpoints with a stable session ID, used for recovery after unexpected termination |
| `usb-captures` | Raw serial messages, workout command boundaries, and connection summaries |
| `captures` | Explicitly requested audio diagnostic recordings and reports |

Raw connection logs describe acquisition; a saved workout contains its own applied
calibration. A connection failure never fills in missed events or silently resumes
the workout. No workout data is uploaded by the application.

`UsbWorkoutRide` owns a `WorkoutJournal` for each workout. Incoming sensor samples
schedule at most one background checkpoint per second, with no overlapping writes.
Final save and reset await the pending write before saving or discarding the journal.
`WorkoutStore` serializes immutable snapshots off the UI thread and atomically
renames a temporary file. The stable session ID is shared by checkpoint and final
filenames. Startup recovery never overwrites an existing final session, including
when the previous process died between the final rename and checkpoint removal.
Unrecoverable checkpoints remain on disk. Recovered sessions keep their totals and
calibration, become `Finished`, and explicitly record `Recovered` and `HasGaps`.

Window closing coalesces repeated X/Alt+F4 requests. It displays a progress overlay
without disabling the native window or blocking the dispatcher, waits for active
workout/calibration commands, and saves before USB cleanup. A save failure keeps the
window open and permits retry. USB cancellation runs off the UI thread and has a
two-second deadline. Forced process termination cannot run closing handlers; startup
recovery preserves the last completed checkpoint instead. The OS releases process
handles, and an abandoned single-instance mutex is accepted on the next launch.
