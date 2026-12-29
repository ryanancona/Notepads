namespace Notepads.Views.MainPage
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Windows.System;
    using Windows.UI.ViewManagement;
    using Windows.UI.Xaml;
    using Windows.UI.Xaml.Controls;
    using Windows.UI.Xaml.Input;
    using Notepads.Controls.NotesPanel;
    using Notepads.Controls.TextEditor;
    using Notepads.Models;
    using Notepads.Services;
    using Notepads.Settings;
    using Notepads.Utilities;

    // The notes list on the left and the note name above the text
    public sealed partial class NotepadsMainPage
    {
        private const double NotesPanelWidth = 248;
        private const double NarrowWindowWidth = 720;

        private bool _showNotesPanel = true;
        private bool _isNarrow;
        private bool _isRefreshingNotes;
        private bool _refreshNotesAgain;
        private ITextEditor _titleTextEditor; // The tab whose name is being edited

        private void InitializeNotes()
        {
            _showNotesPanel = !App.IsGameBarWidget && !(ApplicationSettingsStore.Read(SettingsKey.ShowNotesPanelBool) is false);
            NotesPanelButton.Visibility = App.IsGameBarWidget ? Visibility.Collapsed : Visibility.Visible;

            NotesPanelButton.Click += (sender, args) =>
            {
                _showNotesPanel = !_showNotesPanel;
                if (!_isNarrow) ApplicationSettingsStore.Write(SettingsKey.ShowNotesPanelBool, _showNotesPanel);
                UpdateNotesLayout();
            };

            NotesPanel.NewNoteRequested += (sender, args) =>
            {
                NotepadsCore.OpenNewTextEditor(_defaultNewFileName);
                HideNotesPanelIfNarrow();
            };
            NotesPanel.TodayRequested += async (sender, args) => await OpenTodayNoteAsync();
            NotesPanel.NoteActionRequested += async (sender, args) => await OnNoteActionAsync(args.Note, args.Action);

            NoteHeader.SizeChanged += (sender, args) => UpdateNotesLayout();
            NotesLayer.SizeChanged += (sender, args) =>
            {
                var isNarrow = args.NewSize.Width < NarrowWindowWidth;
                if (isNarrow != _isNarrow)
                {
                    _isNarrow = isNarrow;
                    // In a narrow window the list covers the text, so only show it when asked for
                    _showNotesPanel = !isNarrow && !App.IsGameBarWidget && !(ApplicationSettingsStore.Read(SettingsKey.ShowNotesPanelBool) is false);
                }
                UpdateNotesLayout();
            };

            NoteTitleBox.GotFocus += (sender, args) => _titleTextEditor = NotepadsCore.GetSelectedTextEditor();
            NoteTitleBox.LostFocus += async (sender, args) => await CommitNoteTitleAsync();
            NoteTitleBox.KeyDown += (sender, args) =>
            {
                if (args.Key == VirtualKey.Enter)
                {
                    args.Handled = true;
                    NotepadsCore.FocusOnSelectedTextEditor();
                }
                else if (args.Key == VirtualKey.Escape)
                {
                    args.Handled = true;
                    _titleTextEditor = null;
                    NotepadsCore.FocusOnSelectedTextEditor();
                    UpdateNoteHeader(NotepadsCore.GetSelectedTextEditor());
                }
            };

            RootSplitView.PaneClosed += async (sender, args) => await RefreshNotesAsync(); // The folder may have changed
        }

        private static async Task PrepareNotesFolderAsync()
        {
            if (App.IsGameBarWidget) return;

            try
            {
                await NotesFolderService.GetFolderAsync();
            }
            catch (Exception ex)
            {
                // Shown as a failed save once there is something to save
                LoggingService.LogError($"[{nameof(NotepadsMainPage)}] Failed to open notes folder: {ex.Message}");
            }
        }

        private void UpdateNotesLayout()
        {
            var isCompact = !App.IsGameBarWidget && ApplicationView.GetForCurrentView().ViewMode == ApplicationViewMode.CompactOverlay;
            var showPanel = _showNotesPanel && !isCompact;
            var left = showPanel && !_isNarrow ? NotesPanelWidth : 0;

            NotesPanel.Visibility = showPanel ? Visibility.Visible : Visibility.Collapsed;
            NoteHeader.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
            NoteHeader.Margin = new Thickness(left, 0, 0, 0);

            var margin = new Thickness(left, isCompact ? 0 : NoteHeader.ActualHeight, 0, 0);
            if (Sets.ContentMargin != margin) Sets.ContentMargin = margin;
        }

        private void HideNotesPanelIfNarrow()
        {
            if (!_isNarrow) return;
            _showNotesPanel = false;
            UpdateNotesLayout();
        }

        private void UpdateNoteHeader(ITextEditor textEditor)
        {
            if (textEditor == null) return;

            if (_titleTextEditor == null)
            {
                NoteTitleBox.Text = Path.GetFileNameWithoutExtension(textEditor.EditingFileName ?? textEditor.FileNamePlaceholder);
            }

            var savedTime = textEditor.LastSavedSnapshot.DateModifiedFileTime;
            var date = textEditor.EditingFile != null && savedTime > 0 ? DateTimeOffset.FromFileTime(savedTime) : DateTimeOffset.Now;
            NoteDateText.Text = date.ToString(date.Year == DateTimeOffset.Now.Year ? "dddd, MMMM d" : "dddd, MMMM d, yyyy");

            NotesPanel.SetCurrentPath(textEditor.EditingFilePath);
        }

        private async Task CommitNoteTitleAsync()
        {
            var textEditor = _titleTextEditor;
            _titleTextEditor = null;
            if (textEditor == null || !NotepadsCore.GetAllTextEditors().Contains(textEditor)) return;

            var oldFileName = textEditor.EditingFileName ?? textEditor.FileNamePlaceholder;
            var name = NoteTitleBox.Text.Trim();

            if (name.Length > 0 && name != Path.GetFileNameWithoutExtension(oldFileName))
            {
                var extension = Path.GetExtension(oldFileName);
                var newFileName = name + (string.IsNullOrEmpty(extension) ? ".txt" : extension);

                if (!FileSystemUtility.IsFilenameValid(newFileName, out var error))
                {
                    NotificationCenter.Instance.PostNotification(_resourceLoader.GetString($"InvalidFilenameError_{error}"), 3500);
                }
                else
                {
                    await RenameNoteAsync(textEditor, oldFileName, newFileName);
                }
            }

            UpdateNoteHeader(NotepadsCore.GetSelectedTextEditor());
        }

        private async Task RenameNoteAsync(ITextEditor textEditor, string oldFileName, string newFileName)
        {
            await _saveSemaphoreSlim.WaitAsync(); // Do not rename the file while it is being written

            try
            {
                await textEditor.RenameAsync(newFileName);

                if (NotesFolderService.IsPinned(oldFileName))
                {
                    NotesFolderService.SetPinned(oldFileName, false);
                    NotesFolderService.SetPinned(newFileName, true);
                }
            }
            catch (Exception ex)
            {
                NotificationCenter.Instance.PostNotification(ex.Message.Trim(), 3500);
            }
            finally
            {
                _saveSemaphoreSlim.Release();
            }
        }

        private async Task RefreshNotesAsync()
        {
            if (App.IsGameBarWidget) return;

            if (_isRefreshingNotes)
            {
                _refreshNotesAgain = true;
                return;
            }

            _isRefreshingNotes = true;

            try
            {
                do
                {
                    _refreshNotesAgain = false;
                    var notes = await NotesFolderService.GetNotesAsync();
                    foreach (var note in notes) note.IsPinned = NotesFolderService.IsPinned(note.FileName);
                    NotesPanel.SetNotes(notes);
                    NotesPanel.SetCurrentPath(NotepadsCore.GetSelectedTextEditor()?.EditingFilePath);
                }
                while (_refreshNotesAgain);
            }
            catch (Exception ex)
            {
                LoggingService.LogError($"[{nameof(NotepadsMainPage)}] Failed to list notes: {ex.Message}");
            }
            finally
            {
                _isRefreshingNotes = false;
            }
        }

        private async Task OpenTodayNoteAsync()
        {
            var fileName = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".txt";

            try
            {
                var file = await NotesFolderService.FindNoteFileAsync(fileName);

                if (file != null)
                {
                    await OpenOrSwitchToAsync(file);
                }
                else
                {
                    // Opened before, but nothing was typed yet
                    var textEditor = NotepadsCore.GetAllTextEditors().FirstOrDefault(editor => editor.EditingFile == null && editor.FileNamePlaceholder == fileName);
                    if (textEditor != null) NotepadsCore.SwitchTo(textEditor);
                    else NotepadsCore.OpenNewTextEditor(fileName);
                }
            }
            catch (Exception ex)
            {
                NotificationCenter.Instance.PostNotification(ex.Message.Trim(), 3500);
            }

            HideNotesPanelIfNarrow();
        }

        private async Task OpenOrSwitchToAsync(Windows.Storage.StorageFile file)
        {
            var textEditor = NotepadsCore.GetTextEditor(file);
            if (textEditor != null) NotepadsCore.SwitchTo(textEditor);
            else await OpenFileAsync(file);
        }

        private async Task OnNoteActionAsync(NoteItem note, NoteAction action)
        {
            try
            {
                switch (action)
                {
                    case NoteAction.Open:
                        await OpenOrSwitchToAsync(note.File);
                        HideNotesPanelIfNarrow();
                        return;
                    case NoteAction.TogglePin:
                        NotesFolderService.SetPinned(note.FileName, !note.IsPinned);
                        break;
                    case NoteAction.Delete:
                        await MoveNoteToTrashAsync(note);
                        break;
                    case NoteAction.Restore:
                        await NotesFolderService.RestoreFromTrashAsync(note.File);
                        break;
                }
            }
            catch (Exception ex)
            {
                NotificationCenter.Instance.PostNotification(ex.Message.Trim(), 3500);
            }

            await RefreshNotesAsync();
        }

        private async Task MoveNoteToTrashAsync(NoteItem note)
        {
            var textEditor = NotepadsCore.GetTextEditor(note.File);

            if (textEditor != null)
            {
                // The trash must hold what is on screen, so save first and stop if that fails
                if (textEditor.IsModified && !await AutoSaveAsync(textEditor, isClosing: true))
                {
                    if (!await SaveAsync(textEditor, saveAs: false)) return;
                }

                CancelAutoSave(textEditor);
                _autoSaveErrors.Remove(textEditor);
            }

            await _saveSemaphoreSlim.WaitAsync();
            try
            {
                await NotesFolderService.MoveToTrashAsync(note.File);
            }
            finally
            {
                _saveSemaphoreSlim.Release();
            }

            if (textEditor != null) NotepadsCore.DeleteTextEditor(textEditor);
            NotificationCenter.Instance.PostNotification(_resourceLoader.GetString("NotesPanel_NotificationMsg_Trashed"), 2500);
        }
    }
}
