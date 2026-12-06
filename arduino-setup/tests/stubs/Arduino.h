#pragma once
#include <stdint.h>

// Native regression tests compile the actual sketch. Only clock, GPIO, serial
// and interrupt registration are replaced; this is not a hardware simulation.
constexpr uint8_t LOW = 0, HIGH = 1, INPUT_PULLUP = 2, OUTPUT = 1, LED_BUILTIN = 13;
constexpr int CHANGE = 1;
struct __FlashStringHelper {};
#define F(value) reinterpret_cast<const __FlashStringHelper*>(value)

namespace ArduinoTest {
inline unsigned long nowUs = 0;
inline uint8_t inputLevel = HIGH;
}
inline unsigned long micros() { return ArduinoTest::nowUs; }
inline unsigned long millis() { return ArduinoTest::nowUs / 1000; }
inline uint8_t digitalRead(uint8_t) { return ArduinoTest::inputLevel; }
inline void pinMode(uint8_t, uint8_t) {}
inline void digitalWrite(uint8_t, uint8_t) {}
inline int digitalPinToInterrupt(uint8_t pin) { return pin; }
inline void attachInterrupt(int, void (*)(), int) {}
struct TestSerial {
    void begin(unsigned long) {}
    int available() { return 0; }
    int read() { return 0; }
    template<class T> void print(T) {}
    template<class T> void println(T) {}
};
inline TestSerial Serial;
