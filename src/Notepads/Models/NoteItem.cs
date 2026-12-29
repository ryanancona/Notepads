namespace Notepads.Models
{
    using System;
    using System.ComponentModel;
    using System.IO;
    using System.Runtime.CompilerServices;
    using Windows.Storage;

    /// <summary>
    /// One file of the notes folder, as shown in the notes list
    /// </summary>
    public sealed class NoteItem : INotifyPropertyChanged
    {
        private string _preview = string.Empty;
        private bool _isCurrent;
        private bool _isPinned;

        public NoteItem(StorageFile file, DateTimeOffset modified, string text, bool isTrashed)
        {
            File = file;
            FileName = file.Name;
            Path = file.Path;
            Name = System.IO.Path.GetFileNameWithoutExtension(file.Name);
            Modified = modified;
            Text = text;
            IsTrashed = isTrashed;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public StorageFile File { get; }

        public string FileName { get; }

        public string Path { get; }

        public string Name { get; }

        public DateTimeOffset Modified { get; }

        public string Text { get; }

        public bool IsTrashed { get; }

        public string Preview
        {
            get => _preview;
            set => Set(ref _preview, value);
        }

        public bool IsCurrent
        {
            get => _isCurrent;
            set => Set(ref _isCurrent, value);
        }

        public bool IsPinned
        {
            get => _isPinned;
            set => Set(ref _isPinned, value);
        }

        private void Set<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
