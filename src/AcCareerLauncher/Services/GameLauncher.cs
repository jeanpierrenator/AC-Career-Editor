using System.Diagnostics;
using System.IO;

namespace AcCareerLauncher.Services;

/// <summary>
/// Starts Assetto Corsa so it picks up the race.ini written by RaceIniWriter.
/// With Content Manager + CSP installed, launching acs.exe (the SSE starter) from the
/// AC root with a race.ini present joins that session directly. The official starter
/// AssettoCorsa.exe is used as a fallback when acs.exe is missing.
/// </summary>
public class GameLauncher
{
    public string? ResolveStarterExe(string acRoot)
    {
        var sse = Path.Combine(acRoot, "acs.exe");
        if (File.Exists(sse))
        {
            return sse;
        }

        var official = Path.Combine(acRoot, "AssettoCorsa.exe");
        return File.Exists(official) ? official : null;
    }

    public Process Launch(string acRoot, string starterExe)
    {
        var psi = new ProcessStartInfo
        {
            FileName = starterExe,
            WorkingDirectory = acRoot,
            UseShellExecute = false
        };

        return Process.Start(psi)
               ?? throw new InvalidOperationException("Failed to start the game process.");
    }
}