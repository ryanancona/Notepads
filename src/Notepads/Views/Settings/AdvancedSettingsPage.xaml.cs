// ---------------------------------------------------------------------------------------------
//  Copyright (c) 2019-2024, Jiaqi (0x7c13) Liu. All rights reserved.
//  See LICENSE file in the project root for license information.
// ---------------------------------------------------------------------------------------------

namespace Notepads.Views.Settings
{
    using Notepads.Services;
    using Notepads.Utilities;
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Windows.Globalization;
    using Windows.Storage.Pickers;
    using Windows.System;
    using Windows.UI.Xaml;
    using Windows.UI.Xaml.Controls;

    public sealed partial class AdvancedSettingsPage : Page
    {
        private readonly IReadOnlyCollection<LanguageItem> SupportedLanguages = LanguageUtility.GetSupportedLanguageItems();

        public AdvancedSettingsPage()
        {
            InitializeComponent();

            ShowStatusBarToggleSwitch.IsOn = AppSettingsService.ShowStatusBar;
            EnableSmartCopyToggleSwitch.IsOn = AppSettingsService.IsSmartCopyEnabled;
            EnableAutoSaveToggleSwitch.IsOn = AppSettingsService.IsAutoSaveEnabled;

            // Disable session snapshot toggle for shadow windows
            if (!App.IsPrimaryInstance)
            {
                EnableSessionSnapshotToggleSwitch.IsOn = false;
                EnableSessionSnapshotToggleSwitch.IsEnabled = false;
            }
            else
            {
                EnableSessionSnapshotToggleSwitch.IsOn = AppSettingsService.IsSessionSnapshotEnabled;
            }

            ExitWhenLastTabClosedToggleSwitch.IsOn = AppSettingsService.ExitWhenLastTabClosed;
            AlwaysOpenNewWindowToggleSwitch.IsOn = AppSettingsService.AlwaysOpenNewWindow;

            if (App.IsGameBarWidget)
            {
                // these settings don't make sense for Game Bar, there can be only one
                AutoSaveSettingsPanel.Visibility = Visibility.Collapsed;
                SessionSnapshotSettingsTitle.Visibility = Visibility.Collapsed;
                SessionSnapshotSettingsControls.Visibility = Visibility.Collapsed;
                LaunchPreferenceSettingsTitle.Visibility = Visibility.Collapsed;
                LaunchPreferenceSettingsControls.Visibility = Visibility.Collapsed;
            }

            LanguagePicker.SelectedItem = SupportedLanguages.FirstOrDefault(language => language.ID == ApplicationLanguages.PrimaryLanguageOverride);
            RestartPrompt.Visibility = LanguageUtility.CurrentLanguageID == ApplicationLanguages.PrimaryLanguageOverride ? Visibility.Collapsed : Visibility.Visible;

            Loaded += AdvancedSettings_Loaded;
            Unloaded += AdvancedSettings_Unloaded;
        }

        private async void AdvancedSettings_Loaded(object sender, RoutedEventArgs e)
        {
            EnableAutoSaveToggleSwitch.Toggled += EnableAutoSaveToggleSwitch_Toggled;
            ShowStatusBarToggleSwitch.Toggled += ShowStatusBarToggleSwitch_Toggled;
            EnableSmartCopyToggleSwitch.Toggled += EnableSmartCopyToggleSwitch_Toggled;
            EnableSessionSnapshotToggleSwitch.Toggled += EnableSessionBackupAndRestoreToggleSwitch_Toggled;
            ExitWhenLastTabClosedToggleSwitch.Toggled += ExitWhenLastTabClosedToggleSwitch_Toggled;
            AlwaysOpenNewWindowToggleSwitch.Toggled += AlwaysOpenNewWindowToggleSwitch_Toggled;
            LanguagePicker.SelectionChanged += LanguagePicker_SelectionChanged;

            await ShowNotesFolderPathAsync();
        }

        private void AdvancedSettings_Unloaded(object sender, RoutedEventArgs e)
        {
            EnableAutoSaveToggleSwitch.Toggled -= EnableAutoSaveToggleSwitch_Toggled;
            ShowStatusBarToggleSwitch.Toggled -= ShowStatusBarToggleSwitch_Toggled;
            EnableSmartCopyToggleSwitch.Toggled -= EnableSmartCopyToggleSwitch_Toggled;
            EnableSessionSnapshotToggleSwitch.Toggled -= EnableSessionBackupAndRestoreToggleSwitch_Toggled;
            ExitWhenLastTabClosedToggleSwitch.Toggled -= ExitWhenLastTabClosedToggleSwitch_Toggled;
            AlwaysOpenNewWindowToggleSwitch.Toggled -= AlwaysOpenNewWindowToggleSwitch_Toggled;
            LanguagePicker.SelectionChanged -= LanguagePicker_SelectionChanged;
        }

        private void EnableSmartCopyToggleSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            AppSettingsService.IsSmartCopyEnabled = EnableSmartCopyToggleSwitch.IsOn;
        }

        private void EnableAutoSaveToggleSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            AppSettingsService.IsAutoSaveEnabled = EnableAutoSaveToggleSwitch.IsOn;
        }

        private async Task ShowNotesFolderPathAsync()
        {
            try
            {
                var folder = await NotesFolderService.GetFolderAsync();
                NotesFolderPath.Text = string.IsNullOrEmpty(folder.Path) ? folder.DisplayName : folder.Path;
            }
            catch (Exception ex)
            {
                NotesFolderPath.Text = ex.Message.Trim();
            }
        }

        private async void ChangeNotesFolderButton_OnClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
                picker.FileTypeFilter.Add("*");
                var folder = await picker.PickSingleFolderAsync();
                if (folder == null) return; // User cancelled
                NotesFolderService.SetFolder(folder);
                await ShowNotesFolderPathAsync();
            }
            catch (Exception ex)
            {
                NotesFolderPath.Text = ex.Message.Trim();
            }
        }

        private async void OpenNotesFolderButton_OnClick(object sender, RoutedEventArgs e)
        {
            try
            {
                await Launcher.LaunchFolderAsync(await NotesFolderService.GetFolderAsync());
            }
            catch (Exception ex)
            {
                NotesFolderPath.Text = ex.Message.Trim();
            }
        }

        private void EnableSessionBackupAndRestoreToggleSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            AppSettingsService.IsSessionSnapshotEnabled = EnableSessionSnapshotToggleSwitch.IsOn;
        }

        private void ShowStatusBarToggleSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            AppSettingsService.ShowStatusBar = ShowStatusBarToggleSwitch.IsOn;
        }

        private void ExitWhenLastTabClosedToggleSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            AppSettingsService.ExitWhenLastTabClosed = ExitWhenLastTabClosedToggleSwitch.IsOn;
        }

        private void AlwaysOpenNewWindowToggleSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            AppSettingsService.AlwaysOpenNewWindow = AlwaysOpenNewWindowToggleSwitch.IsOn;
        }

        private void LanguagePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var languageId = ((LanguageItem)e.AddedItems.First()).ID;

            RestartPrompt.Visibility = languageId == LanguageUtility.CurrentLanguageID ? Visibility.Collapsed : Visibility.Visible;

            ApplicationLanguages.PrimaryLanguageOverride = languageId;
        }
    }
}
