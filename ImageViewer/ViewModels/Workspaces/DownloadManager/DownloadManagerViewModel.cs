using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using ImageViewer.Commands;
using ImageViewer.Data.Enums;
using ImageViewer.DataModels.DownloadManager;

namespace ImageViewer.ViewModels.Workspaces.DownloadManager
{
    public class DownloadManagerViewModel : WorkspaceViewModel
    {
        public int ActiveCount => Downloads.Count(d => d.Status == DownloadStatus.DownloadActive);
        public int CompletedCount => Downloads.Count(d => d.Status == DownloadStatus.DownloadCompleted);
        public int FailedCount => Downloads.Count(d => d.Status == DownloadStatus.Failed);
        public int TotalCount => Downloads.Count;

        public ICommand RemoveCommand { get; }
        public ICommand RetryCommand { get; }
        public ICommand OpenCommand { get; }

        public DownloadManagerViewModel()
        {
            DisplayName = "Downloads";

            RemoveCommand = new RelayCommand(p =>
            {
                if (p is DownloadManagerItem d) Downloads.Remove(d);
            });
            RetryCommand = new RelayCommand(p =>
            {
                if (p is DownloadManagerItem d) d.Progress = 0;
            });
            OpenCommand = new RelayCommand(_ => { });
        }

        public ObservableCollection<DownloadManagerItem> Downloads { get; } =
        [
            new()
            {
                Id = Guid.NewGuid(),
                SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "One Punch Man", Chapters = 50,
                Pages = 1250,
                Status = DownloadStatus.DownloadCompleted, Progress = 100, FileSize = "342 MB", FileType = "CBZ",
                Timestamp = DateTime.Now.AddHours(-1)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "Attack on Titan",
                Chapters = 139, Pages = 3475,
                Status = DownloadStatus.DownloadCompleted, Progress = 100, FileSize = "1.2 GB", FileType = "PDF",
                Timestamp = DateTime.Now.AddHours(-2)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/mangadex_logo.png", Filename = "Demon Slayer",
                Chapters = 100, Pages = 1020,
                Status = DownloadStatus.DownloadActive, Progress = 67, FileSize = "285 MB", FileType = "CBZ",
                Timestamp = DateTime.Now.AddMinutes(-5)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/mangadex_logo.png",
                Filename = "My Hero Academia", Chapters = 25, Pages = 625,
                Status = DownloadStatus.DownloadActive, Progress = 34, FileSize = "178 MB", FileType = "EPUB",
                Timestamp = DateTime.Now.AddMinutes(-3)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "Jujutsu Kaisen",
                Chapters = 200, Pages = 1275,
                Status = DownloadStatus.Pending, Progress = 0, FileSize = "356 MB", FileType = "CBR",
                Timestamp = DateTime.Now.AddMinutes(-2)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/mangadex_logo.png", Filename = "One Piece",
                Chapters = 1050, Pages = 1020,
                Status = DownloadStatus.Failed, Progress = 23, FileSize = "298 MB", FileType = "PDF",
                Timestamp = DateTime.Now.AddMinutes(-10)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/nhentai.png", Filename = "Naruto",
                Chapters = 250, Pages = 1275,
                Status = DownloadStatus.DownloadCompleted, Progress = 100, FileSize = "412 MB", FileType = "CBZ",
                Timestamp = DateTime.Now.AddDays(-1)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/hentai_girl_icon.png", Filename = "Bleach",
                Chapters = 350, Pages = 1325,
                Status = DownloadStatus.DownloadCompleted, Progress = 100, FileSize = "445 MB", FileType = "CBZ",
                Timestamp = DateTime.Now.AddDays(-2)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/hentai_girl_icon.png", Filename = "Haikyuu!!",
                Chapters = 100, Pages = 2050,
                Status = DownloadStatus.DownloadCompleted, Progress = 100, FileSize = "567 MB", FileType = "PDF",
                Timestamp = DateTime.Now.AddDays(-3)
            },

            new()
            {
                Id = Guid.NewGuid(), SourceIcon = "/View/Resources/Icons/hentai_girl_icon.png",
                Filename = "Hunter x Hunter", Chapters = 200, Pages = 1285,
                Status = DownloadStatus.DownloadActive, Progress = 89, FileSize = "398 MB", FileType = "EPUB",
                Timestamp = DateTime.Now.AddMinutes(-8)
            }
        ];
    }
}