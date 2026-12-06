# USB sensor protocol

The independent [NessBikeSensor program](../arduino-setup/README.md) reports passive
reed-switch contact events over USB serial. The supported bike connection uses a
male 3.5 mm (P2) plug with verified contacts and the documented Arduino circuit.
`NB1` identifies the wire format. The desktop app expects the contract below and
discovers the device without a manual COM selection. Scale factors belong to
each bike's calibration profile, not the sensor protocol.

## Transport and discovery

| Property | Value |
|---|---|
| Serial format | 115200 baud, 8 data bits, no parity, 1 stop bit |
| Encoding | Printable ASCII, comma-separated fields |
| Line endings | LF; CR is ignored, allowing CRLF |
| Nominal sample interval | 250 ms |
| Host line limit | 96 characters before the line ending |
| Command limit | 47 printable characters before the line ending |

Windows discovery selects connected serial ports with CH340 `VID_1A86&PID_7523`
or Arduino vendor IDs `VID_2341` and `VID_2A03`. These identifiers select candidates;
the firmware handshake confirms NessBike. Other USB bridges are not automatically
included by the current discovery filter.

While disconnected, the application scans every two seconds and retries even when
the eligible COM port list has not changed. This allows a temporarily unavailable
port to recover while Windows finishes preparing its driver. Discovery attempts do
not overlap. The Windows driver must expose a usable serial port before the app
can recognize it; installing a driver for the first time can add time outside the app.

The host opens one candidate with DTR enabled, allows 1.8 seconds for the board to boot, clears
buffered input, and sends a fresh `PING` challenge followed by `INFO`. Recognition
requires the matching PONG, exact INFO identity, and at least three ordered valid
SAMPLE messages. This identifies the protocol; it is not cryptographic authentication.

## Identity and commands

On boot:

```text
NB1,READY,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250
```

An `INFO` command returns:

```text
NB1,INFO,SENSOR_PROBE,D2,INPUT_PULLUP,5000,250
```

`D2` is the input pin, `INPUT_PULLUP` is its configuration, `5000` is the filtering
interval in microseconds, and `250` is the nominal publication interval in
milliseconds. `SENSOR_PROBE` is the exact identity token expected on the wire.

A nonempty challenge is echoed unchanged:

```text
PING 0123456789abcdef0123456789abcdef
NB1,PONG,0123456789abcdef0123456789abcdef
```

Empty lines are ignored. An unrecognized command returns
`NB1,ERROR,UNKNOWN_COMMAND`. Nonprintable or oversized command input is discarded
through the next LF and returns `NB1,ERROR,INVALID_COMMAND`.

## Samples

```text
NB1,SAMPLE,sequence,uptimeMs,totalPulses,inputLevel,lastPulseUs
```

| Field | Meaning |
|---|---|
| `sequence` | Publication counter; starts at 1 |
| `uptimeMs` | Snapshot time in milliseconds since boot |
| `totalPulses` | Cumulative accepted closing count; starts at 0 |
| `inputLevel` | Current D2 level: 1 open, 0 closed for the passive-contact circuit |
| `lastPulseUs` | Time of the last accepted closing in microseconds since boot; initially 0 |

Numeric fields use unsigned decimal notation without culture-specific separators.
Counters and device clocks wrap modulo `2^32`. Hosts must use modular differences
and distinguish wraparound from a restarted device.

The first received sample establishes a baseline; existing board totals are not
new workout events. The host requires sequence increments of exactly one and
uptime increments between 1 and 2000 ms. Count changes must fit the configured
5 ms edge window. A changed `lastPulseUs` without a count increment is invalid.

Several events may occur between publications. The cumulative count preserves
them, but the message contains only the last event's timestamp. It does not supply
timestamps for each intermediate event.

## Contact diagnostics

Every SAMPLE is followed by diagnostics from the same atomic snapshot:

```text
NB1,CONTACT,totalPulses,highBeforeClosingUs,lowBeforePreviousOpeningUs,rejectedFallingEdges
```

| Field | Meaning |
|---|---|
| `totalPulses` | Accepted count from the snapshot |
| `highBeforeClosingUs` | Open interval before the last accepted closing |
| `lowBeforePreviousOpeningUs` | Closed interval before that preceding opening |
| `rejectedFallingEdges` | Cumulative number of rejected closing edges |

All diagnostic fields are unsigned 32-bit values. A zero duration can mean the
preceding transition has not been observed since boot. CONTACT adds no events and
does not increment the desktop counter. When a snapshot covers several accepted
closings, only the last closing's durations are available.

## Contact filtering

The input interrupt observes both transitions and counts falling edges only.
A falling edge is accepted when:

- At least 5000 microseconds have elapsed since the preceding falling edge, if any.
- At least 5000 microseconds have elapsed since the last observed rising edge, if any.

Every falling edge, including a rejected one, restarts the edge-spacing interval.
There is no minimum required low duration. The interrupt handler updates counters
and timestamps without writing serial data; the main loop publishes atomic snapshots.

These rules reject brief reopen-and-close transitions. They do not establish a
universal event-to-revolution ratio. Validate the installed sensor before applying
a [calibration profile](calibration.md).

## Command boundaries and failures

For a calibrated workout in the Ready state, the first confirmed SAMPLE after
recognition establishes the baseline and arms automatic start. Only subsequent
valid pulse increments begin the workout clock and totals; no Start button or
additional firmware command is required.

Explicit workout commands synchronize through a new PING. The SAMPLE after its
matching PONG supplies a fresh device counter boundary. Reset clears the desktop
totals and rearms the workout to await motion; it does not erase the board counter
or reinstall the program. Manual pause still requires an explicit resume, even
while valid pulse increments continue arriving.

A READY after samples have already arrived, malformed input, sequence gap, invalid
counter change, or more than three seconds without samples ends the connection.
The host never substitutes another signal source or fills missed events. Reconnect
establishes a fresh baseline; an interrupted workout requires an explicit resume.
Failure and gap status remain available in local session data.
