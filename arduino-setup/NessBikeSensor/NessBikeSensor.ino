#include <Arduino.h>
#include <string.h>
#include <util/atomic.h>

// For an isolated passive contact only, after checking the external wiring.
namespace {
constexpr uint8_t SensorPin = 2;
constexpr unsigned long SerialBaud = 115200;
constexpr unsigned long SampleIntervalMs = 250;
constexpr unsigned long EdgeQuietTimeUs = 5000;
constexpr unsigned long LedPulseDurationMs = 40;

volatile unsigned long pulseCount = 0;
volatile unsigned long lastPulseUs = 0;
volatile unsigned long lastFallingEdgeUs = 0;
volatile bool fallingEdgeSeen = false;
volatile bool risingEdgeSeen = false;
volatile unsigned long lastRisingEdgeUs = 0;
volatile unsigned long precedingLowDurationUs = 0;
volatile unsigned long acceptedHighDurationUs = 0;
volatile unsigned long acceptedLowDurationUs = 0;
volatile unsigned long rejectedFallingEdges = 0;

unsigned long sampleSequence = 0;
unsigned long lastSampleMs = 0;
unsigned long displayedPulseCount = 0;
unsigned long ledStartedMs = 0;
bool ledOn = false;
char command[48];
uint8_t commandLength = 0;
bool commandInvalid = false;

void onSensorChange() {
  const unsigned long nowUs = micros();
  if (digitalRead(SensorPin) == HIGH) {
    precedingLowDurationUs = fallingEdgeSeen ? nowUs - lastFallingEdgeUs : 0;
    lastRisingEdgeUs = nowUs;
    risingEdgeSeen = true;
    return;
  }
  const unsigned long elapsedUs = nowUs - lastFallingEdgeUs;
  const unsigned long highDurationUs = risingEdgeSeen ? nowUs - lastRisingEdgeUs : 0;
  const bool hadFallingEdge = fallingEdgeSeen;
  lastFallingEdgeUs = nowUs;
  fallingEdgeSeen = true;
  // Opening bounce can occur long after the accepted closing. Require a
  // stable open interval as well as spacing between falling edges.
  if ((hadFallingEdge && elapsedUs < EdgeQuietTimeUs) ||
      (risingEdgeSeen && highDurationUs < EdgeQuietTimeUs)) {
    ++rejectedFallingEdges;
    return;
  }
  ++pulseCount;
  lastPulseUs = nowUs;
  acceptedHighDurationUs = highDurationUs;
  acceptedLowDurationUs = precedingLowDurationUs;
}

void sendIdentity(const __FlashStringHelper* messageType) {
  Serial.print(F("NB1,"));
  Serial.print(messageType);
  // Keep this wire identifier in sync with the Windows application's NB1 handshake.
  Serial.print(F(",SENSOR_PROBE,D"));
  Serial.print(SensorPin);
  Serial.print(F(",INPUT_PULLUP,"));
  Serial.print(EdgeQuietTimeUs);
  Serial.print(',');
  Serial.println(SampleIntervalMs);
}

void updatePulseLed(unsigned long nowMs) {
  unsigned long currentCount;
  ATOMIC_BLOCK(ATOMIC_RESTORESTATE) { currentCount = pulseCount; }
  if (currentCount != displayedPulseCount) {
    displayedPulseCount = currentCount;
    ledStartedMs = nowMs;
    ledOn = true;
    digitalWrite(LED_BUILTIN, HIGH);
  }
  if (!ledOn || nowMs - ledStartedMs < LedPulseDurationMs) return;
  ledOn = false;
  digitalWrite(LED_BUILTIN, LOW);
}

void sendSample(unsigned long nowMs) {
  if (nowMs - lastSampleMs < SampleIntervalMs) return;
  lastSampleMs = nowMs;
  unsigned long currentCount;
  unsigned long currentLastPulseUs;
  unsigned long currentHighDurationUs;
  unsigned long currentLowDurationUs;
  unsigned long currentRejectedEdges;
  uint8_t inputLevel;
  ATOMIC_BLOCK(ATOMIC_RESTORESTATE) {
    currentCount = pulseCount;
    currentLastPulseUs = lastPulseUs;
    currentHighDurationUs = acceptedHighDurationUs;
    currentLowDurationUs = acceptedLowDurationUs;
    currentRejectedEdges = rejectedFallingEdges;
    inputLevel = digitalRead(SensorPin);
  }
  Serial.print(F("NB1,SAMPLE,"));
  Serial.print(++sampleSequence);
  Serial.print(',');
  Serial.print(nowMs);
  Serial.print(',');
  Serial.print(currentCount);
  Serial.print(',');
  Serial.print(inputLevel);
  Serial.print(',');
  Serial.println(currentLastPulseUs);
  Serial.print(F("NB1,CONTACT,"));
  Serial.print(currentCount);
  Serial.print(',');
  Serial.print(currentHighDurationUs);
  Serial.print(',');
  Serial.print(currentLowDurationUs);
  Serial.print(',');
  Serial.println(currentRejectedEdges);
}

void handleCommand() {
  command[commandLength] = '\0';
  if (commandLength == 0) return;
  if (strncmp(command, "PING ", 5) == 0 && commandLength > 5) {
    Serial.print(F("NB1,PONG,"));
    Serial.println(command + 5);
    return;
  }
  if (strcmp(command, "INFO") == 0) {
    sendIdentity(F("INFO"));
    return;
  }
  Serial.println(F("NB1,ERROR,UNKNOWN_COMMAND"));
}

void receiveCommands() {
  for (uint8_t received = 0; received < 64 && Serial.available() > 0; ++received) {
    const char next = static_cast<char>(Serial.read());
    if (next == '\r') continue;
    if (next == '\n') {
      if (commandInvalid) Serial.println(F("NB1,ERROR,INVALID_COMMAND"));
      else handleCommand();
      commandLength = 0;
      commandInvalid = false;
      continue;
    }
    if (next < 32 || next > 126 || commandLength >= sizeof(command) - 1) {
      commandInvalid = true;
      continue;
    }
    command[commandLength++] = next;
  }
}
}  // namespace

void setup() {
  pinMode(LED_BUILTIN, OUTPUT);
  digitalWrite(LED_BUILTIN, LOW);
  pinMode(SensorPin, INPUT_PULLUP);
  attachInterrupt(digitalPinToInterrupt(SensorPin), onSensorChange, CHANGE);
  Serial.begin(SerialBaud);
  sendIdentity(F("READY"));
}

void loop() {
  const unsigned long nowMs = millis();
  updatePulseLed(nowMs);
  receiveCommands();
  sendSample(nowMs);
}
