using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace GifCapture.Services
{
    /// <summary>
    /// Registers global hotkeys on a window handle and dispatches WM_HOTKEY to actions.
    /// </summary>
    public sealed class HotkeyManager : IDisposable
    {
        private const int WmHotkey = 0x0312;
        private const uint ModNoRepeat = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly Window _window;
        private HwndSource? _source;
        private readonly Dictionary<int, string> _idToAction = new Dictionary<int, string>();
        private Dictionary<string, Action> _handlers = new Dictionary<string, Action>();
        private AppSettings? _settings;
        private int _nextId = 1;
        private bool _disposed;

        public HotkeyManager(Window window)
        {
            _window = window;
        }

        public IReadOnlyList<string> Conflicts { get; private set; } = new List<string>();

        /// <summary>
        /// Hooks the window and applies the current settings. Safe to call after SourceInitialized.
        /// </summary>
        public void Initialize(AppSettings settings, Dictionary<string, Action> handlers)
        {
            if (_disposed) return;
            var handle = new WindowInteropHelper(_window).Handle;
            if (handle == IntPtr.Zero) return;

            _source = HwndSource.FromHwnd(handle);
            _source?.AddHook(WndProc);
            Apply(settings, handlers);
        }

        public void Apply(AppSettings settings, Dictionary<string, Action> handlers)
        {
            if (_disposed) return;

            UnregisterAll();
            _settings = settings;
            _handlers = handlers;
            var conflicts = new List<string>();

            if (_source == null || _source.Handle == IntPtr.Zero)
            {
                Conflicts = conflicts;
                return;
            }

            foreach (var action in AppSettings.HotkeyActions)
            {
                if (!settings.Hotkeys.TryGetValue(action, out var text) || string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }
                if (!HotkeyParser.TryParse(text, out var modifiers, out var key))
                {
                    conflicts.Add(action);
                    continue;
                }

                var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                var mods = HotkeyParser.ToNativeModifiers(modifiers) | ModNoRepeat;
                var id = _nextId++;
                if (RegisterHotKey(_source.Handle, id, mods, vk))
                {
                    _idToAction[id] = action;
                }
                else
                {
                    conflicts.Add(action);
                }
            }

            Conflicts = conflicts;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WmHotkey)
            {
                return IntPtr.Zero;
            }

            var id = wParam.ToInt32();
            if (_idToAction.TryGetValue(id, out var action) && _handlers.TryGetValue(action, out var handler))
            {
                handled = true;
                // Global hotkeys may fire on any thread context; dispatch to the UI thread.
                _window.Dispatcher.Invoke(handler);
            }
            return IntPtr.Zero;
        }

        private void UnregisterAll()
        {
            if (_source != null && _source.Handle != IntPtr.Zero)
            {
                foreach (var id in _idToAction.Keys)
                {
                    UnregisterHotKey(_source.Handle, id);
                }
            }
            _idToAction.Clear();
        }

        public void Dispose()
        {
            if (_disposed) return;
            UnregisterAll();
            _source?.RemoveHook(WndProc);
            _source = null;
            _disposed = true;
        }
    }
}
