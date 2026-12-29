namespace Notepads.Services
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Notepads.Models;
    using Notepads.Settings;
    using Notepads.Utilities;
    using Windows.ApplicationModel;
    using Windows.Storage;
    using Windows.Storage.AccessCache;

    /// <summary>
    /// The folder where new notes are saved: "Notes" in Documents, or one picked in Settings.
    /// </summary>
    public static class NotesFolderService
    {
        private const string FolderAccessToken = "Creed8NotesFolder"; // Picked in Settings
        private const string DefaultFolderAccessToken = "Creed8DefaultNotesFolder";

        private const string DefaultFolderName = "Notes";
        private const string DefaultFileName = "Untitled.txt";

        private const string TrashFolderName = "Trash";

        private static readonly string[] NoteExtensions = { ".txt", ".md", ".markdown" };

        // Unchanged files are not read again
        private static readonly Dictionary<string, NoteItem> NotesCache = new Dictionary<string, NoteItem>(StringComparer.OrdinalIgnoreCase);

        private static HashSet<string> _pinnedFileNames;

        public static bool IsNotesFolderToken(string token) => token == FolderAccessToken || token == DefaultFolderAccessToken;

        // Throws if the folder cannot be reached. Do not fall back to another folder:
        // notes must never end up somewhere the user does not expect.
        public static async Task<StorageFolder> GetFolderAsync()
        {
            if (StorageApplicationPermissions.FutureAccessList.ContainsItem(FolderAccessToken))
            {
                return await StorageApplicationPermissions.FutureAccessList.GetFolderAsync(FolderAccessToken);
            }

            if (StorageApplicationPermissions.FutureAccessList.ContainsItem(DefaultFolderAccessToken))
            {
                try
                {
                    return await StorageApplicationPermissions.FutureAccessList.GetFolderAsync(DefaultFolderAccessToken);
                }
                catch (FileNotFoundException)
                {
                    // Deleted by the user, so create it again below
                }
            }

            var folder = await CreateDefaultFolderAsync();
            StorageApplicationPermissions.FutureAccessList.AddOrReplace(DefaultFolderAccessToken, folder);
            return folder;
        }

        private static async Task<StorageFolder> CreateDefaultFolderAsync()
        {
            try
            {
                var library = await StorageLibrary.GetLibraryAsync(KnownLibraryId.Documents);
                var documentsPath = UserDataPaths.GetDefault().Documents;
                var documents = library.Folders.FirstOrDefault(item => string.Equals(item.Path, documentsPath, StringComparison.OrdinalIgnoreCase)) ?? library.Folders.First();
                var folder = await documents.CreateFolderAsync(DefaultFolderName, CreationCollisionOption.OpenIfExists);

                await MoveNotesFromRedirectedFolderAsync(documents, folder);
                return folder;
            }
            catch (Exception ex)
            {
                LoggingService.LogError($"[{nameof(NotesFolderService)}] Failed to create folder in Documents: {ex.Message}");

                // Still in Documents, but Windows redirects this one to a subfolder named after the app
                return await KnownFolders.DocumentsLibrary.CreateFolderAsync(DefaultFolderName, CreationCollisionOption.OpenIfExists);
            }
        }

        // The first version of this app saved its notes in the redirected folder
        private static async Task MoveNotesFromRedirectedFolderAsync(StorageFolder documents, StorageFolder folder)
        {
            try
            {
                if (!(await documents.TryGetItemAsync(Package.Current.Id.FamilyName + "!App") is StorageFolder appFolder)) return;
                if (!(await appFolder.TryGetItemAsync(DefaultFolderName) is StorageFolder redirectedFolder)) return;

                foreach (var file in await redirectedFolder.GetFilesAsync())
                {
                    await file.MoveAsync(folder, file.Name, NameCollisionOption.GenerateUniqueName);
                }
            }
            catch (Exception ex)
            {
                LoggingService.LogError($"[{nameof(NotesFolderService)}] Failed to move notes: {ex.Message}");
            }
        }

        public static void SetFolder(StorageFolder folder)
        {
            StorageApplicationPermissions.FutureAccessList.AddOrReplace(FolderAccessToken, folder);
        }

        public static async Task<StorageFile> CreateNoteFileAsync(string fileName)
        {
            if (!FileSystemUtility.IsFilenameValid(fileName, out _))
            {
                fileName = DefaultFileName;
            }

            var folder = await GetFolderAsync();
            return await folder.CreateFileAsync(fileName, CreationCollisionOption.GenerateUniqueName);
        }

        /// <summary>
        /// Notes and trashed notes, newest first
        /// </summary>
        public static async Task<IList<NoteItem>> GetNotesAsync()
        {
            var folder = await GetFolderAsync();
            var notes = new List<NoteItem>();

            await AddNotesAsync(folder, isTrashed: false, notes);

            if (await folder.TryGetItemAsync(TrashFolderName) is StorageFolder trashFolder)
            {
                await AddNotesAsync(trashFolder, isTrashed: true, notes);
            }

            NotesCache.Clear();
            foreach (var note in notes) NotesCache[note.Path] = note;

            return notes.OrderByDescending(note => note.Modified).ToList();
        }

        private static async Task AddNotesAsync(StorageFolder folder, bool isTrashed, List<NoteItem> notes)
        {
            foreach (var file in await folder.GetFilesAsync())
            {
                if (!NoteExtensions.Contains(file.FileType.ToLowerInvariant())) continue;

                try
                {
                    var modified = (await file.GetBasicPropertiesAsync()).DateModified;

                    if (!NotesCache.TryGetValue(file.Path, out var note) || note.Modified != modified)
                    {
                        note = new NoteItem(file, modified, await ReadTextAsync(file), isTrashed);
                    }

                    notes.Add(note);
                }
                catch (Exception ex)
                {
                    // Moved or deleted since the folder was listed
                    LoggingService.LogError($"[{nameof(NotesFolderService)}] Failed to list note: {ex.Message}");
                }
            }
        }

        private static async Task<string> ReadTextAsync(StorageFile file)
        {
            try
            {
                return (await FileSystemUtility.ReadFileAsync(file, ignoreFileSizeLimit: false)).Content;
            }
            catch (Exception)
            {
                return string.Empty; // Too large or in use. Still list it by name.
            }
        }

        public static async Task<StorageFile> FindNoteFileAsync(string fileName)
        {
            return await (await GetFolderAsync()).TryGetItemAsync(fileName) as StorageFile;
        }

        public static async Task MoveToTrashAsync(StorageFile file)
        {
            var trashFolder = await (await GetFolderAsync()).CreateFolderAsync(TrashFolderName, CreationCollisionOption.OpenIfExists);
            SetPinned(file.Name, false);
            await file.MoveAsync(trashFolder, file.Name, NameCollisionOption.GenerateUniqueName);
        }

        public static async Task RestoreFromTrashAsync(StorageFile file)
        {
            await file.MoveAsync(await GetFolderAsync(), file.Name, NameCollisionOption.GenerateUniqueName);
        }

        // Pins are kept by file name, one per line
        private static HashSet<string> PinnedFileNames => _pinnedFileNames ?? (_pinnedFileNames = new HashSet<string>(
            ((ApplicationSettingsStore.Read(SettingsKey.PinnedNotesStr) as string) ?? string.Empty).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase));

        public static bool IsPinned(string fileName) => PinnedFileNames.Contains(fileName);

        public static void SetPinned(string fileName, bool isPinned)
        {
            if (isPinned ? !PinnedFileNames.Add(fileName) : !PinnedFileNames.Remove(fileName)) return;
            ApplicationSettingsStore.Write(SettingsKey.PinnedNotesStr, string.Join("\n", PinnedFileNames));
        }
    }
}
