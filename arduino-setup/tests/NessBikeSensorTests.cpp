#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>
#include "../NessBikeSensor/NessBikeSensor.ino"

static_assert(sizeof(unsigned long) == 4, "Use MSVC: AVR timestamps are 32-bit unsigned long.");

void Reset(uint8_t initialLevel = HIGH) {
    pulseCount = lastPulseUs = lastFallingEdgeUs = lastRisingEdgeUs = 0;
    precedingLowDurationUs = acceptedHighDurationUs = acceptedLowDurationUs = rejectedFallingEdges = 0;
    fallingEdgeSeen = risingEdgeSeen = false;
    sampleSequence = lastSampleMs = displayedPulseCount = ledStartedMs = 0;
    ledOn = false;
    commandLength = 0;
    commandInvalid = false;
    ArduinoTest::nowUs = 0;
    ArduinoTest::inputLevel = initialLevel;
    setup();
}

void Edge(unsigned long at, uint8_t level) {
    ArduinoTest::nowUs = at;
    ArduinoTest::inputLevel = level;
    onSensorChange();
}

void Check(bool condition) {
    if (!condition) throw std::runtime_error("Firmware assertion failed.");
}

int main() {
    std::vector<std::string> passed;
    const auto run = [&passed](const char* name, void (*test)()) {
        Reset();
        try { test(); }
        catch (...) { std::cerr << name << '\n'; throw; }
        passed.emplace_back(name);
    };
    try {
        run("First closing after startup", [] {
            Edge(100000, LOW);
            Check(pulseCount == 1 && lastPulseUs == 100000);
        });
        run("Closing bounce does not multiply pulses", [] {
            Edge(100000, LOW); Edge(100060, HIGH); Edge(100120, LOW);
            Edge(100180, HIGH); Edge(100240, LOW);
            Check(pulseCount == 1 && rejectedFallingEdges == 2);
        });
        run("Captured 60us opening after 170-second closure is rejected", [] {
            Edge(100000, LOW); Edge(170264840, HIGH); Edge(170264900, LOW);
            Check(pulseCount == 1 && rejectedFallingEdges == 1);
        });
        run("Stable reopening accepts the next genuine pulse", [] {
            Edge(100000, LOW); Edge(200000, HIGH); Edge(210000, LOW);
            Check(pulseCount == 2 && acceptedHighDurationUs == 10000 && acceptedLowDurationUs == 100000);
        });
        run("Narrow valid low pulse is still counted", [] {
            Edge(100000, LOW); Edge(100040, HIGH); Edge(200000, LOW);
            Check(pulseCount == 2 && acceptedLowDurationUs == 40);
        });
        run("Opening one microsecond below threshold is rejected", [] {
            Edge(100000, LOW); Edge(200000, HIGH); Edge(204999, LOW);
            Check(pulseCount == 1);
        });
        run("Exact 5000us opening threshold is accepted", [] {
            Edge(100000, LOW); Edge(200000, HIGH); Edge(205000, LOW);
            Check(pulseCount == 2 && acceptedHighDurationUs == 5000);
        });
        run("Stationary contact cannot increment from loop or publication", [] {
            Edge(100000, LOW);
            for (int i = 0; i < 100; ++i) { ArduinoTest::nowUs += 100000; loop(); }
            Check(pulseCount == 1);
        });
        run("Stable opening across micros wrap is accepted", [] {
            Edge(0xFFFF0000UL, LOW); Edge(0xFFFFFF00UL, HIGH); Edge(0x00002000UL, LOW);
            Check(pulseCount == 2 && acceptedHighDurationUs == 8448);
        });
        run("Opening bounce across micros wrap is rejected", [] {
            Edge(0xFFFFF000UL, LOW); Edge(0xFFFFF030UL, HIGH); Edge(0xFFFFF060UL, LOW);
            Edge(0xFFFFFF00UL, HIGH); Edge(0x00000020UL, LOW);
            Check(pulseCount == 1 && rejectedFallingEdges == 2);
        });
        run("Initially closed contact must reopen stably", [] {
            Reset(LOW);
            Edge(100000, HIGH); Edge(100060, LOW); Edge(100120, HIGH); Edge(110120, LOW);
            Check(pulseCount == 1 && rejectedFallingEdges == 1);
        });
        run("Measured long opening is preserved rather than merged", [] {
            Edge(67208288, LOW); Edge(68152964, HIGH); Edge(74965356, LOW);
            Check(pulseCount == 2 && acceptedHighDurationUs == 6812392 && acceptedLowDurationUs == 944676);
        });
        std::cout << "{\"Status\":\"PASS_FIRMWARE_LOGIC\",\"Source\":\"ACTUAL_SKETCH_WITH_STUBBED_CLOCK_AND_GPIO\",\"HardwareTest\":false,\"Cases\":[";
        for (size_t i = 0; i < passed.size(); ++i) {
            if (i != 0) std::cout << ',';
            std::cout << '"' << passed[i] << '"';
        }
        std::cout << "]}\n";
        return 0;
    }
    catch (const std::exception& error) { std::cerr << error.what() << '\n'; return 1; }
}
