using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using Microsoft.Win32;

namespace ShaderCacheManager;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<AppCacheGroup> _groups = [];
    private ICollectionView _view;
    private string _targetFolder = string.Empty;

    public MainWindow()
    {
        InitializeComponent();

        _view = CollectionViewSource.GetDefaultView(_groups);
        _view.Filter = FilterGroup;
        CacheGrid.ItemsSource = _view;

        _targetFolder = DetectInitialFolder();
        FolderTextBox.Text = _targetFolder;

        Loaded += async (_, _) => await LoadCacheAsync();
    }

    private static string DetectInitialFolder()
    {
        var baseDir = AppContext.BaseDirectory;
        if (Directory.Exists(Path.Combine(baseDir, "DXCache")))
            return ShaderCacheService.ResolveTargetFolder(baseDir);

        const string defaultPath = @"F:\NVIDIAShaderCache";
        if (Directory.Exists(defaultPath))
            return ShaderCacheService.ResolveTargetFolder(defaultPath);

        var localNv = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NVIDIA",
            "DXCache");
        return Directory.Exists(localNv) ? localNv : defaultPath;
    }

    private bool FilterGroup(object obj)
    {
        if (obj is not AppCacheGroup group)
            return false;

        string query = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(query))
            return true;

        return group.AppName.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private async Task LoadCacheAsync()
    {
        SetBusy(true, "Сканирование кэша...");

        foreach (var g in _groups)
            g.PropertyChanged -= Group_PropertyChanged;
        _groups.Clear();

        try
        {
            var results = await ShaderCacheService.ScanAsync(_targetFolder);
            foreach (var group in results)
            {
                group.PropertyChanged += Group_PropertyChanged;
                _groups.Add(group);
            }

            UpdateSummary();
            StatusText.Text = Directory.Exists(_targetFolder)
                ? $"Просканировано приложений: {_groups.Count}"
                : $"Папка не найдена: {_targetFolder}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Ошибка: {ex.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Group_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppCacheGroup.IsSelected))
            UpdateSummary();
    }

    private void UpdateSummary()
    {
        int totalFiles = _groups.Sum(g => g.FileCount);
        long totalBytes = _groups.Sum(g => g.TotalBytes);
        TotalSummaryText.Text = $"{totalFiles} файлов • {AppCacheGroup.FormatBytes(totalBytes)}";

        var selected = _groups.Where(g => g.IsSelected).ToList();
        long selectedBytes = selected.Sum(g => g.TotalBytes);
        SelectedSummaryText.Text = $"{selected.Count} прилож. • {AppCacheGroup.FormatBytes(selectedBytes)}";
        DeleteButton.IsEnabled = selected.Count > 0;

        try
        {
            var root = Path.GetPathRoot(_targetFolder);
            if (!string.IsNullOrEmpty(root))
            {
                var drive = new DriveInfo(root);
                DriveFreeText.Text = $"{AppCacheGroup.FormatBytes(drive.AvailableFreeSpace)} из {AppCacheGroup.FormatBytes(drive.TotalSize)}";
            }
        }
        catch
        {
            DriveFreeText.Text = "—";
        }
    }

    private void SetBusy(bool busy, string? status = null)
    {
        RefreshButton.IsEnabled = !busy;
        DeleteButton.IsEnabled = !busy && _groups.Any(g => g.IsSelected);
        if (status is not null)
            StatusText.Text = status;
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        => await LoadCacheAsync();

    private async void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Выберите папку с кэшем шейдеров (например, F:\\NVIDIAShaderCache)",
            InitialDirectory = Directory.Exists(_targetFolder) ? _targetFolder : @"F:\"
        };

        if (dialog.ShowDialog() == true)
        {
            _targetFolder = ShaderCacheService.ResolveTargetFolder(dialog.FolderName);
            FolderTextBox.Text = _targetFolder;
            await LoadCacheAsync();
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_targetFolder))
            Process.Start("explorer.exe", _targetFolder);
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
        _view.Refresh();
    }

    private void SelectOlder7_Click(object sender, RoutedEventArgs e) => SelectOlderThanDays(7);
    private void SelectOlder14_Click(object sender, RoutedEventArgs e) => SelectOlderThanDays(14);

    private void SelectOlderThanDays(int days)
    {
        var cutoff = DateTime.Now.AddDays(-days);
        foreach (var group in _groups)
            group.IsSelected = group.NewestWriteTime < cutoff && group.LockedCount < group.FileCount;
        UpdateSummary();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var obj in _view)
        {
            if (obj is AppCacheGroup group)
                group.IsSelected = true;
        }
        UpdateSummary();
    }

    private void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        foreach (var group in _groups)
            group.IsSelected = false;
        UpdateSummary();
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = _groups.Where(g => g.IsSelected).ToList();
        if (selected.Count == 0)
            return;

        int fileCount = selected.Sum(g => g.FileCount);
        long bytes = selected.Sum(g => g.TotalBytes);

        var confirm = MessageBox.Show(
            $"Удалить кэш для {selected.Count} прилож. ({fileCount} файлов, {AppCacheGroup.FormatBytes(bytes)})?\n\nПри следующем запуске эти программы скомпилируют шейдеры заново.",
            "Подтверждение удаления",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
            return;

        SetBusy(true, "Удаление файлов...");
        var result = await ShaderCacheService.DeleteGroupsAsync(selected);
        await LoadCacheAsync();

        var msg = $"Удалено файлов: {result.DeletedFiles} (освобождено {AppCacheGroup.FormatBytes(result.FreedBytes)}).";
        if (result.FailedFiles > 0)
            msg += $"\nПропущено (заняты процессами): {result.FailedFiles}.";

        StatusText.Text = msg.Replace("\n", " ");
        MessageBox.Show(msg, "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
