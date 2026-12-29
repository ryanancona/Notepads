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
    using Windows.Foundation.Metadata;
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

        private static StorageFolder _perAppFolder;

        private static string PerAppFolderName => Package.Current.Id.FamilyName + "!App";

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

            return _perAppFolder ?? await CreateDefaultFolderAsync();
        }

        // Call this from the UI thread, as Windows may ask the user for permission
        private static async Task<StorageFolder> CreateDefaultFolderAsync()
        {
            // Without permission, Windows quietly redirects Documents to a subfolder named after the app
            if (ApiInformation.IsMethodPresent("Windows.Storage.KnownFolders", "RequestAccessAsync"))
            {
                await KnownFolders.RequestAccessAsync(KnownFolderId.DocumentsLibrary);
            }

            var documents = KnownFolders.DocumentsLibrary;
            var folder = await documents.CreateFolderAsync(DefaultFolderName, CreationCollisionOption.OpenIfExists);

            if (folder.Path.IndexOf(PerAppFolderName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // Not allowed. Use it, but do not remember it, so that this is tried again at the next launch.
                return _perAppFolder = folder;
            }

            await MoveNotesFromPerAppFolderAsync(documents, folder);
            StorageApplicationPermissions.FutureAccessList.AddOrReplace(DefaultFolderAccessToken, folder);
            return folder;
        }

        // Notes saved before the permission was given
        private static async Task MoveNotesFromPerAppFolderAsync(StorageFolder documents, StorageFolder folder)
        {
            try
            {
                if (!(await documents.TryGetItemAsync(PerAppFolderName) is StorageFolder perAppFolder)) return;
                if (!(await perAppFolder.TryGetItemAsync(DefaultFolderName) is StorageFolder oldFolder)) return;

                await MoveFilesAsync(oldFolder, folder);

                if (await oldFolder.TryGetItemAsync(TrashFolderName) is StorageFolder oldTrashFolder)
                {
                    await MoveFilesAsync(oldTrashFolder, await folder.CreateFolderAsync(TrashFolderName, CreationCollisionOption.OpenIfExists));
                }
            }
            catch (Exception ex)
            {
                LoggingService.LogError($"[{nameof(NotesFolderService)}] Failed to move notes: {ex.Message}");
            }
        }

        private static async Task MoveFilesAsync(StorageFolder from, StorageFolder to)
        {
            foreach (var file in await from.GetFilesAsync())
            {
                await file.MoveAsync(to, file.Name, NameCollisionOption.GenerateUniqueName);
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
