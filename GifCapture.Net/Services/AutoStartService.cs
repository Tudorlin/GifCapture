using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace GifCapture.Services
{
    /// <summary>
    /// Manages the per-user Run registry entry used for launching at Windows startup.
    /// </summary>
    public static class AutoStartService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "GifCapture";

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
                return key?.GetValue(ValueName) is string;
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key == null)
            {
                throw new InvalidOperationException("Unable to open the startup registry key.");
            }

            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath))
                {
                    exePath = Process.GetCurrentProcess().MainModule?.FileName;
                }
                if (string.IsNullOrEmpty(exePath))
                {
                    throw new InvalidOperationException("Unable to determine the executable path.");
                }
                key.SetValue(ValueName, "\"" + exePath + "\"");
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
    }
}
