using System.Windows;

namespace AcCareerLauncher.Services;

/// <summary>
/// Simple in-memory log sink that raises an event the UI can subscribe to.
/// </summary>
public class LogService
{
    public event Action<string>? Logged;

    public void Info(string message) => Logged?.Invoke($"[INFO] {DateTime.Now:HH:mm:ss}  {message}");
    public void Error(string message) => Logged?.Invoke($"[ERR ] {DateTime.Now:HH:mm:ss}  {message}");
}