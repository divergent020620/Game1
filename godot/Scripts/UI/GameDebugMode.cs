using System;
using System.Linq;
using Godot;

/// <summary>
/// Runtime mode switch separating clean Player Mode (default) from Developer Debug Mode.
/// Pass `--dev` / `--debug-ui` on the command line or press F12 anytime to toggle modes live.
/// </summary>
public static class GameDebugMode
{
    private static bool _initialized;
    private static bool _isEnabled;

    public static event Action<bool>? Changed;

    public static bool IsEnabled
    {
        get
        {
            EnsureInitialized();
            return _isEnabled;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        EnsureInitialized();
        if (_isEnabled == enabled) return;
        _isEnabled = enabled;
        Changed?.Invoke(_isEnabled);
    }

    public static bool Toggle()
    {
        SetEnabled(!IsEnabled);
        return _isEnabled;
    }

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;
        string[] args = OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()).ToArray();
        _isEnabled = args.Any(a =>
            string.Equals(a, "--dev", StringComparison.OrdinalIgnoreCase)
            || string.Equals(a, "--debug-ui", StringComparison.OrdinalIgnoreCase));
    }
}
