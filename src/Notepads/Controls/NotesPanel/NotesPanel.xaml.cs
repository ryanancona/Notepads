namespace Notepads.Controls.NotesPanel
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.Linq;
    using Notepads.Models;
    using Windows.ApplicationModel.Resources;
    using Windows.UI.Xaml;
    using Windows.UI.Xaml.Controls;

    /// <summary>
    /// The list of all notes, next to the editor
    /// </summary>
    public sealed partial class NotesPanel : UserControl
    {
        private readonly ResourceLoader _resourceLoader = ResourceLoader.GetForCurrentView();
        private IList<NoteItem> _notes = new List<NoteItem>();

        public event EventHandler NewNoteRequested;
        public event EventHandler TodayRequested;
        public event EventHandler<NoteActionEventArgs> NoteActionRequested;

        public ObservableCollection<NoteItem> PinnedNotes { get; } = new ObservableCollection<NoteItem>();

        public ObservableCollection<NoteItem> RecentNotes { get; } = new ObservableCollection<NoteItem>();

        public ObservableCollection<NoteItem> TrashedNotes { get; } = new ObservableCollection<NoteItem>();

        public NotesPanel()
        {
            InitializeComponent();
            UpdateList();
        }

        public void SetNotes(IList<NoteItem> notes)
        {
            _notes = notes;
            UpdateList();
        }

        public void SetCurrentPath(string path)
        {
            foreach (var note in _notes)
            {
                note.IsCurrent = path != null && string.Equals(note.Path, path, StringComparison.OrdinalIgnoreCase);
            }
        }

        public void FocusSearch()
        {
            SearchBox.Focus(FocusState.Programmatic);
            SearchBox.SelectAll();
        }

        private void UpdateList()
        {
            var search = SearchBox.Text.Trim();
            var matches = new List<NoteItem>();

            foreach (var note in _notes)
            {
                var lines = note.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var matchingLine = search.Length == 0 ? null : lines.FirstOrDefault(line => Contains(line, search));

                if (search.Length > 0 && matchingLine == null && !Contains(note.Name, search)) continue;

                note.Preview = (matchingLine ?? lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line)) ?? _resourceLoader.GetString("NotesPanel_EmptyNote")).Trim();
                matches.Add(note);
            }

            Synchronize(PinnedNotes, matches.Where(note => note.IsPinned && !note.IsTrashed).ToList());
            Synchronize(RecentNotes, matches.Where(note => !note.IsPinned && !note.IsTrashed).ToList());
            Synchronize(TrashedNotes, matches.Where(note => note.IsTrashed).ToList());

            PinnedTitle.Visibility = PinnedNotes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            RecentTitle.Visibility = RecentNotes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            TrashedTitle.Visibility = TrashedNotes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = _resourceLoader.GetString(search.Length > 0 ? "NotesPanel_NoMatches" : "NotesPanel_NoNotes");
        }

        private static bool Contains(string text, string search)
        {
            return text.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        // Changes only the rows that differ, so the list neither flickers nor scrolls on each auto save
        private static void Synchronize(ObservableCollection<NoteItem> shown, IList<NoteItem> wanted)
        {
            for (int i = shown.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(shown[i])) shown.RemoveAt(i);
            }

            for (int i = 0; i < wanted.Count; i++)
            {
                var index = shown.IndexOf(wanted[i]);
                if (index < 0) shown.Insert(i, wanted[i]);
                else if (index != i) shown.Move(index, i);
            }
        }

        private void SearchBox_OnTextChanged(object sender, TextChangedEventArgs e) => UpdateList();

        private void NewNoteButton_OnClick(object sender, RoutedEventArgs e) => NewNoteRequested?.Invoke(this, EventArgs.Empty);

        private void TodayButton_OnClick(object sender, RoutedEventArgs e) => TodayRequested?.Invoke(this, EventArgs.Empty);

        private void NoteListItem_OnActionRequested(object sender, NoteActionEventArgs e) => NoteActionRequested?.Invoke(this, e);
    }
}
