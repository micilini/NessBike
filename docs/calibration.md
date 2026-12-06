# Calibration

NessBike converts accepted sensor events into workout metrics using an explicit
profile. Each bike and sensor arrangement needs a verified event count and its own
scale factors. The supported circuit reads a passive reed-switch rotation sensor
with a male 3.5 mm (P2) plug. Verify the contacts before connecting it: the plug
alone does not identify a sensor's technology or calibration.

## Included reference profile

NessBike embeds a profile measured on the tested reference bike and creates
`%LOCALAPPDATA%\NessBike\calibration.json` automatically when that file is missing.
An existing profile is never replaced on startup. A new Windows installation can
show speed, distance, time, and estimated calories immediately after real sensor
events arrive. The dashboard identifies the included profile as **Default reference**.

Open **Calibrate** beside the settings gear to match another bike's console.
The calculator is pre-filled with the tested reference run: 100 pedal revolutions,
100 accepted pulses, 0.36 km, and 8.9 console calories. These are example inputs;
replace them with your own readings for a new calibration. Opening and saving the
panel without editing those inputs preserves the currently loaded profile.
The first-use tip appears when the calibration file has not yet been created;
subsequent launches read the saved file without showing the tip again.

**Restore to defaults** asks for confirmation using a native Windows message box.
Confirming saves and applies the included reference: 3.6 metres per pulse,
0.089 kcal per pulse, one pulse per pedal revolution, and an eight-second automatic
pause. Canceling preserves the profile and the current edits.

## Reference measurements and file format

The [example console profile](calibration/example-console.json) illustrates the
file format using real measurements from one passive-contact exercise bike.
The included default uses these measured factors as a starter reference. They
are not universal properties of a P2 sensor; measure and adjust them for another bike.

| Setting | Example value | Meaning |
|---|---:|---|
| `MetresPerEvent` | 3.6 | Virtual distance assigned by the original console per accepted event |
| `KilocaloriesPerEvent` | 0.089 | Original-console calorie estimate per accepted event |
| `EventsPerCrankRevolution` | 1 | Observed event count per complete pedal revolution |
| `CrankMotionConfirmed` | `true` | The event-to-pedal relationship was checked |
| `AutoPauseAfterSeconds` | 8 | Inactivity tolerance before automatic pause |

The example's console displays distance in increments of 0.01 km and calories in
increments of 0.1 CAL. Display quantization, counted-turn accuracy, and mechanical
repeatability limit the profile's precision. More decimal places on the dashboard
do not increase the accuracy of the reference measurement.

Distance and speed follow the console's virtual scale; they do not measure travel
on the road. Calories reproduce the console estimate, not individual metabolic
energy expenditure. The rotation input does not measure resistance or power.

## Calibrating your bike

1. Complete the electrical identification and installation in
   [Arduino setup](../arduino-setup/README.md). Keep the original console and Arduino
   connected to the sensor separately.
2. Choose a repeatable crank position outside the switching region. Count complete
   pedal revolutions in a single direction and compare them with the pulse counter
   inside **Calibrate**. Use **Reset count** before the sensor run. Repeat at
   another rate and check that the count remains stable at rest.
   For example, use the left pedal as the reference and count counterclockwise
   when viewed from the left side, starting and ending at six o'clock, if that
   position is outside your sensor's switching region.
3. If using the original console as the scale reference, note its starting DIST and
   CAL values, count enough complete revolutions to exceed its display resolution,
   and record the differences. The lifetime odometer does not need to be reset.
4. For the in-app calculator, use the same counted number of pedal revolutions in
   each run. Enter those revolutions, accepted pulses, console distance change in
   kilometres, and optional console calorie change. Select **Calculate factors**.
   Do not assume one flywheel revolution equals one crank revolution.
5. Select **Save and apply**. The profile is written automatically and applied
   without restarting. A current workout is finished and saved with its original
   profile first. Check another counted run before using the new factors for workouts.

Expand **Reference factors** to enter scale factors directly, change the profile
name, or choose an inactivity delay from 1 to 60 seconds. Decimal commas and decimal
points are accepted for distances and factors; pulse and revolution counts must be
positive whole numbers without separators. Missing console calorie readings leave that factor unavailable
instead of reusing an unrelated calorie estimate. Manual JSON editing remains
possible; external file edits are read on the next application startup.

If a metric cannot be calibrated, leave its field blank or its JSON factor `null`. Non-null factors must
be finite and positive. `CrankMotionConfirmed` should be `false` unless the crank
relationship has been checked. When no file exists, the labeled default reference
is created. Invalid saved profiles are preserved for recovery; the application uses
the default reference in memory and asks you to save a valid profile in Calibration.

## Starting a calibrated workout

Open NessBike before or after connecting the programmed Arduino. USB discovery
retries every two seconds while disconnected. With the included or custom profile,
the first confirmed sample arms the
workout and establishes its counter baseline. Begin pedaling: the first valid
pulse after that baseline starts the clock and totals. No Start action is required,
and connected time before motion is not workout time. Speed requires a subsequent
pulse to establish a period.

Reset clears the totals and rearms the workout to wait for new motion. After an
automatic pause, a new valid pulse resumes the workout. A manual pause stays in
effect until Resume is selected, even if the sensor continues sending pulses.
An interrupted USB workout likewise requires an explicit resume after reconnection.

## Formulas

For separate measurements, let `sensorTurns` be the counted crank revolutions in
the sensor run and `consoleTurns` the counted crank revolutions in the console run:

```text
eventsPerCrankRevolution = acceptedEvents / sensorTurns
metresPerEvent = consoleDistanceKm * 1000 / consoleTurns / eventsPerCrankRevolution
kilocaloriesPerEvent = consoleCalorieChange / consoleTurns / eventsPerCrankRevolution
```

For a workout with `N` accepted events, scale `d` metres per event, calorie factor
`c`, and frequency `f` events per second:

```text
distanceKm = N * d / 1000
speedKmh = f * d * 3.6
estimatedKilocalories = N * c
cadenceRpm = f * 60 / eventsPerCrankRevolution
```

Cadence is available only with confirmed crank motion. In the example profile,
one event per crank revolution and 3.6 metres per event give 12.96 km/h at 60 rpm.
That relationship must be measured separately for another installation.

## Speed and inactivity

The first event establishes a timestamp but no period. Subsequent events determine
speed from device timestamps. With last measured period `T` and last-event age `A`,
the frequency estimate is `1 / max(T, A)`. Age advances only through the latest
confirmed sensor sample, bounded by the present. USB arrival jitter is not treated
as a change in rotation speed.

A slower event therefore continues a decreasing estimate without an artificial
upward correction. A genuinely shorter measured period can still increase speed.
For multiple events in one report, the available interval supplies a mean period.
Distance and calories always use the complete count, independently of this estimate.

Automatic pause uses the profile's inactivity tolerance, which must be between
1 and 60 seconds. Choose it above the longest valid event interval expected during
slow pedaling. No additional distance or calories accumulate while waiting for
another event.

## Profile compatibility

The profile's signal definition must match the installed program exactly:

```text
D2/INPUT_PULLUP/FALLING/open>=5000us/fallGap>=5000us
```

Changing magnets, switching positions, sensor location, or filtering can change
events per revolution. Recheck counts and scale factors after any such change.
Higher pulse density can improve update resolution only when events remain
separate and compatible with the contact filter.

NessBike reads the profile at startup and keeps it fixed throughout a workout.
Saving from Calibration finishes the previous workout before applying the new
profile. Saved workout files include the exact profile that produced their metrics.
