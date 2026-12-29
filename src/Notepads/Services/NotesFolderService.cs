namespace Notepads.Services
{
    using System;
    using System.Threading.Tasks;
    using Notepads.Utilities;
    using Windows.Storage;
    using Windows.Storage.AccessCache;

    /// <summary>
    /// The folder where new notes are saved: "Notes" in Documents, or one picked in Settings.
    /// </summary>
    public static class NotesFolderService
    {
        public const string FolderAccessToken = "Creed8NotesFolder";

        private const string DefaultFolderName = "Notes";
        private const string DefaultFileName = "Untitled.txt";

        // Throws if the folder cannot be reached. Do not fall back to another folder:
        // notes must never end up somewhere the user does not expect.
        public static async Task<StorageFolder> GetFolderAsync()
        {
            if (StorageApplicationPermissions.FutureAccessList.ContainsItem(FolderAccessToken))
            {
                return await StorageApplicationPermissions.FutureAccessList.GetFolderAsync(FolderAccessToken);
            }

            return await KnownFolders.DocumentsLibrary.CreateFolderAsync(DefaultFolderName, CreationCollisionOption.OpenIfExists);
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
    }
}
