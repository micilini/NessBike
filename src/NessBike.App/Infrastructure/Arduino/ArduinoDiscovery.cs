using System.IO.Ports;
using Microsoft.Win32;

namespace NessBike.App.Infrastructure.Arduino;

/// <summary>Finds USB serial candidates without assuming a COM number or opening other serial devices.</summary>
public static class ArduinoDiscovery
{
    public static string[] FindCandidates()
    {
        var available = SerialPort.GetPortNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
        if (usb is null) return [];
        foreach (string hardware in usb.GetSubKeyNames())
        {
            // This unit is CH340. Official Arduino USB IDs are also eligible;
            // hardware identity only selects candidates, never confirms NessBike firmware.
            if (!hardware.StartsWith("VID_1A86&PID_7523", StringComparison.OrdinalIgnoreCase) &&
                !hardware.StartsWith("VID_2341&", StringComparison.OrdinalIgnoreCase) &&
                !hardware.StartsWith("VID_2A03&", StringComparison.OrdinalIgnoreCase)) continue;
            using var device = usb.OpenSubKey(hardware);
            if (device is null) continue;
            foreach (string instance in device.GetSubKeyNames())
            {
                using var parameters = device.OpenSubKey(instance + @"\Device Parameters");
                if (parameters?.GetValue("PortName") is string port && available.Contains(port)) ports.Add(port);
            }
        }
        return ports.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
