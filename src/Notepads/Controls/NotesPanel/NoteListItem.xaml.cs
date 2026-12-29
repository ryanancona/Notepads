namespace Notepads.Controls.NotesPanel
{
    using System;
    using Notepads.Models;
    using Windows.ApplicationModel.Resources;
    using Windows.UI.Xaml;
    using Windows.UI.Xaml.Controls;
    using Windows.UI.Xaml.Input;

    public enum NoteAction
    {
        Open,
        TogglePin,
        Delete,
        Restore
    }

    public sealed class NoteActionEventArgs : EventArgs
    {
        public NoteActionEventArgs(NoteItem note, NoteAction action)
        {
            Note = note;
            Action = action;
        }

        public NoteItem Note { get; }

        public NoteAction Action { get; }
    }

    public sealed partial class NoteListItem : UserControl
    {
        private readonly ResourceLoader _resourceLoader = ResourceLoader.GetForCurrentView();

        public event EventHandler<NoteActionEventArgs> ActionRequested;

        public NoteItem Note
        {
            get => (NoteItem)GetValue(NoteProperty);
            set => SetValue(NoteProperty, value);
        }

        public static readonly DependencyProperty NoteProperty =
            DependencyProperty.Register(nameof(Note), typeof(NoteItem), typeof(NoteListItem), new PropertyMetadata(null, (d, e) => ((NoteListItem)d).UpdateActions(false)));

        public NoteListItem()
        {
            InitializeComponent();

            // The buttons are reachable by keyboard and touch through the context menu
            ContextRequested += OnContextRequested;
        }

        private string PinText => _resourceLoader.GetString(Note.IsPinned ? "NotesPanel_Unpin" : "NotesPanel_Pin");

        private void UpdateActions(bool isPointerOver)
        {
            if (Note == null) return;

            HoverBackground.Visibility = isPointerOver ? Visibility.Visible : Visibility.Collapsed;
            PinButton.Content = PinText;
            PinButton.Visibility = DeleteButton.Visibility = Note.IsTrashed ? Visibility.Collapsed : Visibility.Visible;
            RestoreButton.Visibility = Note.IsTrashed ? Visibility.Visible : Visibility.Collapsed;
            Actions.Visibility = isPointerOver || Note.IsTrashed ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnContextRequested(UIElement sender, ContextRequestedEventArgs args)
        {
            if (Note == null) return;

            var menu = new MenuFlyout();

            void Add(string text, NoteAction action)
            {
                var item = new MenuFlyoutItem { Text = text };
                item.Click += (s, e) => Request(action);
                menu.Items?.Add(item);
            }

            if (Note.IsTrashed)
            {
                Add(_resourceLoader.GetString("NotesPanel_Restore/Content"), NoteAction.Restore);
            }
            else
            {
                Add(PinText, NoteAction.TogglePin);
                Add(_resourceLoader.GetString("NotesPanel_Delete/Content"), NoteAction.Delete);
            }

            menu.ShowAt(this);
            args.Handled = true;
        }

        private void Request(NoteAction action)
        {
            if (Note != null) ActionRequested?.Invoke(this, new NoteActionEventArgs(Note, action));
        }

        private void Root_OnPointerEntered(object sender, PointerRoutedEventArgs e) => UpdateActions(true);

        private void Root_OnPointerExited(object sender, PointerRoutedEventArgs e) => UpdateActions(false);

        private void OpenButton_OnClick(object sender, RoutedEventArgs e) => Request(Note?.IsTrashed == true ? NoteAction.Restore : NoteAction.Open);

        private void PinButton_OnClick(object sender, RoutedEventArgs e) => Request(NoteAction.TogglePin);

        private void DeleteButton_OnClick(object sender, RoutedEventArgs e) => Request(NoteAction.Delete);

        private void RestoreButton_OnClick(object sender, RoutedEventArgs e) => Request(NoteAction.Restore);
    }
}
