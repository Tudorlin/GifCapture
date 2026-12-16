using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using GifCapture.Controls;
using GifCapture.Services;
using Microsoft.Win32;
using Res = GifCapture.Properties.Resources;

namespace GifCapture.Windows
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private readonly Dictionary<string, HotkeyTextBox> _hotkeyBoxes = new Dictionary<string, HotkeyTextBox>();

        public SettingsWindow(AppSettings settings)
        {
            InitializeComponent();
            _settings = settings;
            AutoStartCheckBox.IsChecked = settings.AutoStart;
            SaveToFileRadio.IsChecked = !settings.CopyToClipboard;
            CopyToClipboardRadio.IsChecked = settings.CopyToClipboard;
            SaveFolderTextBox.Text = settings.SaveDirectory;
            BuildHotkeyRows();
        }

        private void BuildHotkeyRows()
        {
            var labels = new Dictionary<string, string>
            {
                { AppSettings.CaptureWindow, Res.CaptureWindow },
                { AppSettings.CaptureRegion, Res.CaptureRegion },
                { AppSettings.CaptureScreen, Res.CaptureScreen },
                { AppSettings.RecordWindow, Res.RecordeWindow },
                { AppSettings.RecordRegion, Res.RecordeRegion },
                { AppSettings.RecordScreen, Res.RecordeScreen },
                { AppSettings.StopRecording, Res.StopRecording }
            };

            foreach (var action in AppSettings.HotkeyActions)
            {
                var rowIndex = HotkeyGrid.RowDefinitions.Count;
                HotkeyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                var label = new TextBlock
                {
                    Text = labels.TryGetValue(action, out var text) ? text : action,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 4)
                };
                Grid.SetRow(label, rowIndex);
                Grid.SetColumn(label, 0);
                HotkeyGrid.Children.Add(label);

                var box = new HotkeyTextBox
                {
                    Hotkey = _settings.Hotkeys.TryGetValue(action, out var hotkey) ? hotkey : string.Empty,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                Grid.SetRow(box, rowIndex);
                Grid.SetColumn(box, 1);
                HotkeyGrid.Children.Add(box);
                _hotkeyBoxes[action] = box;
            }
        }

        private void Browse_OnClick(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFolderDialog
            {
                Title = Res.SaveFolder
            };
            if (!string.IsNullOrWhiteSpace(SaveFolderTextBox.Text))
            {
                dialog.InitialDirectory = SaveFolderTextBox.Text;
            }
            if (dialog.ShowDialog() == true)
            {
                SaveFolderTextBox.Text = dialog.FolderName;
            }
        }

        private void Save_OnClick(object sender, RoutedEventArgs e)
        {
            _settings.AutoStart = AutoStartCheckBox.IsChecked == true;
            _settings.CopyToClipboard = CopyToClipboardRadio.IsChecked == true;
            _settings.SaveDirectory = SaveFolderTextBox.Text.Trim();
            foreach (var action in AppSettings.HotkeyActions)
            {
                if (_hotkeyBoxes.TryGetValue(action, out var box))
                {
                    _settings.Hotkeys[action] = box.Hotkey;
                }
            }
            DialogResult = true;
            Close();
        }

        private void Cancel_OnClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Reset_OnClick(object sender, RoutedEventArgs e)
        {
            var defaults = AppSettings.CreateDefault();
            foreach (var action in AppSettings.HotkeyActions)
            {
                if (_hotkeyBoxes.TryGetValue(action, out var box))
                {
                    box.Hotkey = defaults.Hotkeys[action];
                }
            }
            AutoStartCheckBox.IsChecked = false;
            SaveToFileRadio.IsChecked = true;
            SaveFolderTextBox.Text = string.Empty;
        }
    }
}
