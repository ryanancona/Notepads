namespace Notepads.Views.MainPage
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Windows.Storage;
    using Windows.UI.Xaml;
    using Windows.UI.Xaml.Controls;
    using Notepads.Controls.TextEditor;
    using Notepads.Extensions;
    using Notepads.Services;
    using Notepads.Utilities;

    // Saves every tab to its file shortly after typing stops
    public sealed partial class NotepadsMainPage
    {
        private static readonly TimeSpan AutoSaveDelay = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan AutoSaveMaxDelay = TimeSpan.FromSeconds(10); // While typing without a pause
        private static readonly TimeSpan AutoSaveRetryDelay = TimeSpan.FromSeconds(10);

        private sealed class PendingAutoSave
        {
            public DispatcherTimer Timer;
            public DateTimeOffset RequestedAt;
        }

        private readonly Dictionary<ITextEditor, PendingAutoSave> _pendingAutoSaves = new Dictionary<ITextEditor, PendingAutoSave>();
        private readonly Dictionary<ITextEditor, string> _autoSaveErrors = new Dictionary<ITextEditor, string>();
        private readonly Stack<StorageFile> _closedFiles = new Stack<StorageFile>();
        private readonly SemaphoreSlim _saveSemaphoreSlim = new SemaphoreSlim(1, 1);
        private ITextEditor _autoSavingTextEditor;

        private void BindAutoSave(ITextEditor textEditor)
        {
            // Called each time the tab is shown
            textEditor.TextChanging -= OnTextEditorContentChanged;
            textEditor.TextChanging += OnTextEditorContentChanged;
            textEditor.EncodingChanged -= OnTextEditorContentChanged;
            textEditor.EncodingChanged += OnTextEditorContentChanged;
            textEditor.LineEndingChanged -= OnTextEditorContentChanged;
            textEditor.LineEndingChanged += OnTextEditorContentChanged;
        }

        private void OnTextEditorContentChanged(object sender, EventArgs e)
        {
            if (!(sender is ITextEditor textEditor)) return;
            ScheduleAutoSave(textEditor, AutoSaveDelay);
        }

        private async void OnAutoSaveOptionChanged(object sender, bool isAutoSaveEnabled)
        {
            await Dispatcher.CallOnUIThreadAsync(() =>
            {
                if (isAutoSaveEnabled)
                {
                    ScheduleAutoSaveForAll();
                }
                else
                {
                    foreach (var textEditor in _pendingAutoSaves.Keys.ToArray()) CancelAutoSave(textEditor);
                    _autoSaveErrors.Clear();
                }
                SetupStatusBar(NotepadsCore.GetSelectedTextEditor());
            });
        }

        private void ScheduleAutoSaveForAll()
        {
            foreach (var textEditor in NotepadsCore.GetAllTextEditors())
            {
                if (textEditor.IsModified) ScheduleAutoSave(textEditor, AutoSaveDelay);
            }
        }

        private void ScheduleAutoSave(ITextEditor textEditor, TimeSpan delay)
        {
            if (!AppSettingsService.IsAutoSaveEnabled) return;

            if (_pendingAutoSaves.TryGetValue(textEditor, out var pending))
            {
                if (DateTimeOffset.UtcNow - pending.RequestedAt > AutoSaveMaxDelay) return; // Let it run now
                pending.Timer.Stop();
            }
            else
            {
                pending = new PendingAutoSave { Timer = new DispatcherTimer(), RequestedAt = DateTimeOffset.UtcNow };
                pending.Timer.Tick += async (sender, args) => await AutoSaveAsync(textEditor);
                _pendingAutoSaves[textEditor] = pending;
            }

            pending.Timer.Interval = delay;
            pending.Timer.Start();
        }

        private void CancelAutoSave(ITextEditor textEditor)
        {
            if (!_pendingAutoSaves.TryGetValue(textEditor, out var pending)) return;
            pending.Timer.Stop();
            _pendingAutoSaves.Remove(textEditor);
        }

        private async Task AutoSaveAllAsync()
        {
            if (!AppSettingsService.IsAutoSaveEnabled) return;

            foreach (var textEditor in NotepadsCore.GetAllTextEditors())
            {
                if (textEditor.IsModified) await AutoSaveAsync(textEditor, isClosing: true);
            }
        }

        /// <summary>
        /// Never throws and never shows a dialog. A failed save is shown in the status bar and on the tab.
        /// </summary>
        /// <returns>True if there is nothing left to save</returns>
        private async Task<bool> AutoSaveAsync(ITextEditor textEditor, bool isClosing = false)
        {
            if (textEditor == null || !AppSettingsService.IsAutoSaveEnabled) return false;

            CancelAutoSave(textEditor);

            string error = null;
            bool retry = false;

            await _saveSemaphoreSlim.WaitAsync();

            try
            {
                if (!NotepadsCore.GetAllTextEditors().Contains(textEditor)) return true; // Closed in the meantime

                if (!textEditor.IsModified)
                {
                    _autoSaveErrors.Remove(textEditor);
                    return true;
                }

                if (textEditor.Mode == TextEditorMode.DiffPreview && !isClosing)
                {
                    // Saving would close the diff view
                    ScheduleAutoSave(textEditor, AutoSaveRetryDelay);
                    return false;
                }

                if (textEditor.EditingFile == null)
                {
                    if (IsBlankNewNote(textEditor)) return true; // Not worth a file yet
                    await AutoSaveNewNoteAsync(textEditor);
                }
                else
                {
                    error = await GetExternalChangeErrorAsync(textEditor);
                    if (error == null) await AutoSaveToFileAsync(textEditor, textEditor.EditingFile);
                }
            }
            catch (Exception ex)
            {
                LoggingService.LogError($"[{nameof(NotepadsMainPage)}] Auto save failed: {ex.Message}");
                error = string.Format(_resourceLoader.GetString("AutoSave_Error_Failed"), ex.Message.Trim());
                retry = true;
            }
            finally
            {
                _saveSemaphoreSlim.Release();
            }

            if (error != null)
            {
                _autoSaveErrors[textEditor] = error;
                NotepadsCore.MarkTextEditorSaveFailed(textEditor);
                if (retry) ScheduleAutoSave(textEditor, AutoSaveRetryDelay);
            }

            if (NotepadsCore.GetSelectedTextEditor() == textEditor) UpdateSaveStateIndicator(textEditor);

            return !textEditor.IsModified;
        }

        private static bool IsBlankNewNote(ITextEditor textEditor)
        {
            return textEditor.EditingFile == null && string.IsNullOrWhiteSpace(textEditor.GetText());
        }

        private async Task AutoSaveNewNoteAsync(ITextEditor textEditor)
        {
            var file = await NotesFolderService.CreateNoteFileAsync(textEditor.FileNamePlaceholder);

            try
            {
                await AutoSaveToFileAsync(textEditor, file);
            }
            catch (Exception)
            {
                // The text is still in the editor. Do not leave an empty file behind for each attempt.
                await FileSystemUtility.DeleteFileAsync(file.Path);
                throw;
            }

            if (MRUService.TryAdd(file)) await BuildOpenRecentButtonSubItemsAsync();
        }

        private async Task AutoSaveToFileAsync(ITextEditor textEditor, StorageFile file)
        {
            UseUtf8IfTextDoesNotFitEncoding(textEditor);

            _autoSavingTextEditor = textEditor;
            try
            {
                await NotepadsCore.SaveContentToFileAndUpdateEditorStateAsync(textEditor, file);
            }
            finally
            {
                _autoSavingTextEditor = null;
            }
        }

        // An older encoding would silently replace characters it does not have, such as emoji, with "?"
        private static void UseUtf8IfTextDoesNotFitEncoding(ITextEditor textEditor)
        {
            var encoding = textEditor.GetEncoding();
            if (encoding is UTF8Encoding || encoding is UnicodeEncoding || encoding is UTF32Encoding) return;

            var text = textEditor.GetText();
            if (!string.Equals(encoding.GetString(encoding.GetBytes(text)), text, StringComparison.Ordinal))
            {
                textEditor.TryChangeEncoding(new UTF8Encoding(false));
            }
        }

        // Another app may have changed the file since it was last read or saved here. Never overwrite that silently.
        private async Task<string> GetExternalChangeErrorAsync(ITextEditor textEditor)
        {
            if (!await FileSystemUtility.FileExistsAsync(textEditor.EditingFile))
            {
                return _resourceLoader.GetString("AutoSave_Error_FileMissing");
            }

            if (await FileSystemUtility.GetDateModifiedAsync(textEditor.EditingFile) != textEditor.LastSavedSnapshot.DateModifiedFileTime)
            {
                return _resourceLoader.GetString("AutoSave_Error_FileChanged");
            }

            return null;
        }

        private void ForgetTextEditor(ITextEditor textEditor)
        {
            CancelAutoSave(textEditor);
            _autoSaveErrors.Remove(textEditor);

            if (textEditor.EditingFile != null)
            {
                _closedFiles.Push(textEditor.EditingFile);
                NotificationCenter.Instance.PostNotification(_resourceLoader.GetString("AutoSave_NotificationMsg_TabClosed"), 2500);
            }
        }

        private async Task ReopenLastClosedFileAsync()
        {
            if (_closedFiles.Count > 0) await OpenFileAsync(_closedFiles.Pop());
        }

        private void UpdateSaveStateIndicator(ITextEditor textEditor)
        {
            if (StatusBar == null || textEditor == null) return;

            if (!textEditor.IsModified) _autoSaveErrors.Remove(textEditor);

            _autoSaveErrors.TryGetValue(textEditor, out var error);

            bool isVisible = AppSettingsService.IsAutoSaveEnabled && !IsBlankNewNote(textEditor);
            bool isFailed = error != null;
            bool isSaving = !isFailed && textEditor.IsModified;

            SaveStateIndicator.Visibility = isVisible ? Visibility.Visible : Visibility.Collapsed;
            SaveStateSavedIcon.Visibility = !isFailed && !isSaving ? Visibility.Visible : Visibility.Collapsed;
            SaveStateSavingIcon.Visibility = isSaving ? Visibility.Visible : Visibility.Collapsed;
            SaveStateFailedIcon.Visibility = isFailed ? Visibility.Visible : Visibility.Collapsed;
            SaveStateText.Text = _resourceLoader.GetString(isFailed ? "AutoSave_State_Failed" : isSaving ? "AutoSave_State_Saving" : "AutoSave_State_Saved");
            ToolTipService.SetToolTip(SaveStateIndicator, error ?? SaveStateText.Text);
        }

        private async void SaveStateIndicator_OnTapped(object sender, Windows.UI.Xaml.Input.TappedRoutedEventArgs e)
        {
            var textEditor = NotepadsCore.GetSelectedTextEditor();
            if (textEditor == null || !textEditor.IsModified) return;

            await AutoSaveAsync(textEditor);

            if (_autoSaveErrors.TryGetValue(textEditor, out var error))
            {
                NotificationCenter.Instance.PostNotification(error, 6000);
            }
        }
    }
}
