using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.Browser;
using ImageViewer.DataModels.DownloadManager;
using ImageViewer.Repos;
using ImageViewer.Services.ScrapingEngine;

namespace ImageViewer.ViewModels.Workspaces.DownloadManager
{
    public class DownloadManagerViewModel : WorkspaceViewModel
    {
        private readonly ImportRepo _importRepo;
        private readonly ScrapingEngine _scrapingEngine;
        public ObservableCollection<DownloadManagerItem> Queued { get; } = [];

        public int QueuedCount => Queued.Count;

        public ObservableCollection<DownloadManagerItem> Downloads { get; } =
        [
            new()
            {
                Id = Guid.NewGuid(),
                SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "One Punch Man", Chapters = 50,
                Pages = 1250,
                Status = ImportStatus.Imported, Progress = 100, FileSize = "342 MB", FileType = FileTypes.CBZ,
                Timestamp = DateTime.Now.AddHours(-1)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "Attack on Titan",
                Chapters = 139, Pages = 3475,
                Status = ImportStatus.Imported, Progress = 100, FileSize = "1.2 GB", FileType = FileTypes.PDF,
                Timestamp = DateTime.Now.AddHours(-2)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/mangadex_logo.png", Filename = "Demon Slayer",
                Chapters = 100, Pages = 1020,
                Status = ImportStatus.Importing, Progress = 67, FileSize = "285 MB", FileType = FileTypes.CBZ,
                Timestamp = DateTime.Now.AddMinutes(-5)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/mangadex_logo.png",
                Filename = "My Hero Academia", Chapters = 25, Pages = 625,
                Status = ImportStatus.Importing, Progress = 34, FileSize = "178 MB",
                FileType = FileTypes.UnsupportedFileType,
                Timestamp = DateTime.Now.AddMinutes(-3)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "Jujutsu Kaisen",
                Chapters = 200, Pages = 1275,
                Status = ImportStatus.Importing, Progress = 0, FileSize = "356 MB", FileType = FileTypes.PDF,
                Timestamp = DateTime.Now.AddMinutes(-2)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/mangadex_logo.png", Filename = "One Piece",
                Chapters = 1050, Pages = 1020,
                Status = ImportStatus.Failed, Progress = 23, FileSize = "298 MB", FileType = FileTypes.PDF,
                Timestamp = DateTime.Now.AddMinutes(-10)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "Naruto",
                Chapters = 250, Pages = 1275,
                Status = ImportStatus.Imported, Progress = 100, FileSize = "412 MB", FileType = FileTypes.CBZ,
                Timestamp = DateTime.Now.AddDays(-1)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/hentai_girl_icon.png", Filename = "Bleach",
                Chapters = 350, Pages = 1325,
                Status = ImportStatus.Imported, Progress = 100, FileSize = "445 MB", FileType = FileTypes.CBZ,
                Timestamp = DateTime.Now.AddDays(-2)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/hentai_girl_icon.png", Filename = "Haikyuu!!",
                Chapters = 100, Pages = 2050,
                Status = ImportStatus.Imported, Progress = 100, FileSize = "567 MB", FileType = FileTypes.PDF,
                Timestamp = DateTime.Now.AddDays(-3)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/hentai_girl_icon.png",
                Filename = "Hunter x Hunter", Chapters = 200, Pages = 1285,
                Status = ImportStatus.Importing, Progress = 89, FileSize = "398 MB",
                FileType = FileTypes.UnsupportedFileType,
                Timestamp = DateTime.Now.AddMinutes(-8)
            }
        ];

        public int ActiveCount => Downloads.Count(d => d.Status == ImportStatus.Importing);

        public int CompletedCount =>
            Downloads.Count(d => d.Status == ImportStatus.Imported);

        public int FailedCount => Downloads.Count(d => d.Status == ImportStatus.Failed);
        public int TotalCount => Downloads.Count;

        public ICommand RemoveCommand { get; }
        public ICommand RetryCommand { get; }
        public ICommand OpenCommand { get; }

        public ICommand PlayCommand { get; }

        public DownloadManagerViewModel(ImportRepo importRepo, ScrapingEngine scrapingEngine)
        {
            DisplayName = "Downloads";
            _importRepo = importRepo;
            _scrapingEngine = scrapingEngine;
            RemoveCommand = new RelayCommand(p =>
            {
                if (p is DownloadManagerItem d) Downloads.Remove(d);
            });
            RetryCommand = new RelayCommand(p =>
            {
                if (p is DownloadManagerItem d) d.Progress = 0;
            });
            OpenCommand = new RelayCommand(_ => { });
            PlayCommand = new RelayCommand(dmi => OnPlayCommand((DownloadManagerItem?)dmi));
        }

        private async void OnPlayCommand(DownloadManagerItem? downloadManagerItem)
        {
            if (downloadManagerItem is null) return;
            if (_importRepo.ByIntentId.TryGetValue(downloadManagerItem.Id, out var importIntent))
                await TryImport(importIntent);
        }

        public async Task ReadImports()
        {
            try
            {
                var importIntents = await _importRepo.GetAllImports();
                foreach (var import in importIntents)
                {
                    var downloadItem = new DownloadManagerItem
                    {
                        Id = import.IntentId,
                        SourceIcon = "/View/Resources/Icons/nhentai.png",
                        Filename = import.FileName,
                        Chapters = 0,
                        Pages = 0,
                        Status = import.Status,
                        Progress = import.BytesReceived,
                        FileSize = import.TotalBytesToReceive > 0
                            ? import.TotalBytesToReceive.ToString()
                            : "Unknown",
                        FileType = import.FileType,
                        Timestamp = DateTime.Now.AddHours(-1)
                    };

                    switch (import.FileType)
                    {
                        case FileTypes.UnsupportedFileType:
                        case FileTypes.Torrent:
                            Queued.Add(downloadItem);
                            OnPropertyChanged(nameof(Queued));
                            break;
                        case FileTypes.PDF:
                        case FileTypes.ZIP:
                        case FileTypes.CBZ:
                        default:
                            Downloads.Add(downloadItem);
                            OnPropertyChanged(nameof(Downloads));
                            break;
                    }
                }
            }
            catch (Exception e)
            {
                await Console.Error.WriteLineAsync(
                    $"DownloadManagerViewModel.cs > ReadImports() Exception :: {e.Message}");
            }
        }

        private async Task TryImport(ImportIntent ii)
        {
            string[] args = [];
            // Usage: ScrapingEngine <url> [username] [password] [output_dir]
            var url = ii.SourceUrl?.Length > 0 ? ii.SourceUrl : throw new Exception(nameof(ii.SourceUrl));
            var username = args.Length > 1 ? args[1] : null;
            var password = args.Length > 2 ? args[2] : null;

            try
            {
                await _scrapingEngine.Run(url, username ?? "", password ?? "");
                Console.WriteLine("\nDone.");
            }
            catch (Exception ex)
            {
                await Console.Error.WriteLineAsync($"DownloadManagerViewModel.cs > TryImport(): {ex.Message}");
            }
        }
    }
}