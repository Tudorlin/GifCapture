using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GifCapture.Services;

namespace GifCapture.Controls
{
    /// <summary>
    /// A read-only TextBox that captures a key combination on PreviewKeyDown.
    /// </summary>
    public class HotkeyTextBox : TextBox
    {
        public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
            nameof(Hotkey), typeof(string), typeof(HotkeyTextBox),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnHotkeyChanged));

        public string Hotkey
        {
            get => (string)GetValue(HotkeyProperty);
            set => SetValue(HotkeyProperty, value);
        }

        public HotkeyTextBox()
        {
            IsReadOnly = true;
            IsReadOnlyCaretVisible = false;
            VerticalContentAlignment = VerticalAlignment.Center;
            Loaded += (_, __) => UpdateText();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            if (e.Key == Key.Escape)
            {
                Hotkey = string.Empty;
                UpdateText();
                return;
            }
            if (HotkeyParser.IsModifierKey(e.Key))
            {
                return;
            }

            var modifiers = Keyboard.Modifiers
                            & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows);
            if (modifiers == ModifierKeys.None && !HotkeyParser.IsFunctionKey(e.Key))
            {
                return;
            }

            Hotkey = HotkeyParser.Format(modifiers, e.Key);
            UpdateText();
        }

        private static void OnHotkeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((HotkeyTextBox)d).UpdateText();
        }

        private void UpdateText()
        {
            Text = HotkeyParser.ToDisplay(Hotkey);
        }
    }
}
