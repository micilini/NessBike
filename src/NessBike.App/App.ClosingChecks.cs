using System.IO;
using System.Windows;
using NessBike.App.Diagnostics;

namespace NessBike.App;

public partial class App
{
    private async Task<bool> TryRunClosingChecksAsync(string[] arguments)
    {
        if (arguments.Length != 2 || arguments[0] is not ("--verify-closing" or "--checkpoint-fixture" or "--verify-recovery")) return false;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            switch (arguments[0])
            {
                case "--verify-closing": await ClosingVerification.RunAsync(arguments[1]); break;
                case "--checkpoint-fixture": await InterruptedWorkoutVerification.WaitForForcedTerminationAsync(arguments[1]); break;
                case "--verify-recovery": await InterruptedWorkoutVerification.RecoverAsync(arguments[1]); break;
            }
            Shutdown(0);
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(arguments[1]);
            await File.WriteAllTextAsync(Path.Combine(arguments[1], "failure.txt"), ex.ToString());
            Shutdown(1);
        }
        return true;
    }
}
