using grzyClothTool.Constants;
using grzyClothTool.Helpers;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using static grzyClothTool.Controls.CustomMessageBox;

namespace grzyClothTool.Views
{
    /// <summary>
    /// Interaction logic for Home.xaml
    /// </summary>
    public partial class Home : UserControl, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        
        private List<string> _patreonList;
        public List<string> PatreonList
        {
            get => _patreonList;
            set
            {
                _patreonList = value;
                OnPropertyChanged(nameof(PatreonList));
            }
        }

        private string _latestVersion;
        public string LatestVersion
        {
            get => _latestVersion;
            set
            {
                _latestVersion = value;
                OnPropertyChanged(nameof(LatestVersion));
            }
        }

        private List<string> _changelogHighlights;
        public List<string> ChangelogHighlights
        {
            get => _changelogHighlights;
            set
            {
                _changelogHighlights = value;
                OnPropertyChanged(nameof(ChangelogHighlights));
            }
        }

        private List<ToolInfo> _otherTools;
        public List<ToolInfo> OtherTools
        {
            get => _otherTools;
            set
            {
                _otherTools = value;
                OnPropertyChanged(nameof(OtherTools));
            }
        }

        private ObservableCollection<RecentProject> _recentlyOpened;
        public ObservableCollection<RecentProject> RecentlyOpened
        {
            get => _recentlyOpened;
            set
            {
                _recentlyOpened = value;
                OnPropertyChanged(nameof(RecentlyOpened));
                OnPropertyChanged(nameof(ShowNoRecentProjects));
            }
        }

        public bool ShowNoRecentProjects => RecentlyOpened == null || RecentlyOpened.Count == 0;

        private static List<string> GetDidYouKnowStrings() => [
            Lang.T("DYK_1"),
            Lang.T("DYK_2"),
            Lang.T("DYK_3"),
            Lang.T("DYK_4"),
            Lang.T("DYK_5"),
            Lang.T("DYK_6"),
            Lang.T("DYK_7"),
            Lang.T("DYK_8"),
            Lang.T("DYK_9"),
        ];

        public string RandomDidYouKnow
        {
            get
            {
                var strings = GetDidYouKnowStrings();
                return strings[new Random().Next(0, strings.Count)];
            }
        }

        public Home()
        {
            InitializeComponent();
            DataContext = this;

            OtherTools = BuildOtherTools();

            //refresh code-driven strings when the user switches language
            LoadRecentProjects();

            //pair the subscription with Loaded/Unloaded: navigating away unloads the page
            //(NavigationHelper caches instances), so re-subscribe on every load and
            //refresh strings immediately to catch language switches made while unloaded
            Loaded += (_, _) => { Lang.LanguageChanged -= OnLanguageChanged; Lang.LanguageChanged += OnLanguageChanged; };
            Unloaded += (_, _) => Lang.LanguageChanged -= OnLanguageChanged;
            Loaded += (_, _) => OnLanguageChanged();

            Loaded += Home_Loaded;
        }

        private static List<ToolInfo> BuildOtherTools() => [
            new ToolInfo
            {
                Name = "grzyOptimizer",
                Description = Lang.T("Home_ToolOptimizeDesc"),
                Url = GlobalConstants.GRZY_TOOLS_URL
            },
            new ToolInfo
            {
                Name = "grzyTattooTool",
                Description = Lang.T("Home_ToolTattooDesc"),
                Url = GlobalConstants.GRZY_TOOLS_URL
            }
        ];

        private bool _patreonFailed;
        private bool _releaseFailed;

        private void OnLanguageChanged()
        {
            OnPropertyChanged(nameof(RandomDidYouKnow));
            OtherTools = BuildOtherTools();

            if (_patreonFailed)
            {
                PatreonList = [Lang.T("Home_FetchPatreonsFailed")];
            }

            if (_releaseFailed)
            {
                LatestVersion = Lang.T("Home_FetchVersionFailed");
                ChangelogHighlights = [Lang.T("Home_ChangelogFailed")];
            }
        }

        private void LoadRecentProjects()
        {
            var recentProjects = PersistentSettingsHelper.Instance.RecentlyOpenedProjects;
            var validProjects = recentProjects.Where(p => File.Exists(p.FilePath)).ToList();
            
            if (validProjects.Count != recentProjects.Count)
            {
                PersistentSettingsHelper.Instance.RecentlyOpenedProjects = validProjects;
            }
            
            RecentlyOpened = new ObservableCollection<RecentProject>(validProjects);
        }

        private async void Home_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                await FetchPatreons();
            } 
            catch
            {
                _patreonFailed = true;
                PatreonList = [Lang.T("Home_FetchPatreonsFailed")];
            }

            try
            {
                await FetchLatestRelease();
            }
            catch
            {
                _releaseFailed = true;
                LatestVersion = Lang.T("Home_FetchVersionFailed");
                ChangelogHighlights = [Lang.T("Home_ChangelogFailed")];
            }
        }

        private async Task FetchPatreons()
        {
            var url = $"{GlobalConstants.GRZY_TOOLS_URL}/grzyClothTool/patreons";

            var response = await App.httpClient.GetAsync(url).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                PatreonList = JsonSerializer.Deserialize<List<string>>(content);
            }
        }

        private async Task FetchLatestRelease()
        {
            var url = "https://api.github.com/repos/grzybeek/grzyClothTool/releases/latest";

            App.httpClient.DefaultRequestHeaders.UserAgent.Clear();
            App.httpClient.DefaultRequestHeaders.Add("User-Agent", "grzyClothTool");

            var response = await App.httpClient.GetAsync(url).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                var release = JsonSerializer.Deserialize<JsonElement>(content);
                
                await Dispatcher.InvokeAsync(() =>
                {
                    if (release.TryGetProperty("tag_name", out var tagName))
                    {
                        LatestVersion = tagName.GetString();
                    }

                    if (release.TryGetProperty("body", out var body))
                    {
                        ChangelogHighlights = ParseChangelogHighlights(body.GetString());
                    }
                });
            }
        }

        private static List<string> ParseChangelogHighlights(string changelogBody)
        {
            if (string.IsNullOrWhiteSpace(changelogBody))
                return ["No changelog available"];

            var highlights = new List<string>();
            var lines = changelogBody.Split(['\r', '\n'], StringSplitOptions.None);
            var inChangelogSection = false;

            foreach (var line in lines)
            {
                var trimmedLine = line.Trim();

                if (trimmedLine.Contains("Changelog", StringComparison.OrdinalIgnoreCase))
                {
                    inChangelogSection = true;
                    continue;
                }

                if (inChangelogSection && string.IsNullOrWhiteSpace(trimmedLine))
                {
                    continue;
                }

                if (inChangelogSection && trimmedLine.StartsWith("##"))
                {
                    break;
                }

                if (inChangelogSection &&
                    (trimmedLine.StartsWith("-") || trimmedLine.StartsWith("*") || trimmedLine.StartsWith("•")))
                {
                    var cleanLine = trimmedLine.TrimStart('-', '*', '•', ' ').Trim();
                    if (!string.IsNullOrWhiteSpace(cleanLine))
                    {
                        highlights.Add(cleanLine);

                        if (highlights.Count >= 10)
                            break;
                    }
                }
            }

            return highlights.Count > 0 ? highlights : ["See full changelog for details"];
        }

        private void ViewChangelog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/grzybeek/grzyClothTool/releases",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open changelog: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenAllTools_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = GlobalConstants.GRZY_TOOLS_URL,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open website: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OpenToolUrl_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.CommandParameter is string url)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to open URL: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void CreateNew_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var mainProjectsFolder = PersistentSettingsHelper.Instance.MainProjectsFolder;
                if (string.IsNullOrEmpty(mainProjectsFolder))
                {
                    Show(Lang.T("Home_ConfigureFolder"),
                         Lang.T("Title_ConfigRequired"), 
                         CustomMessageBoxButtons.OKOnly, 
                         CustomMessageBoxIcon.Warning);
                    return;
                }

                if (!Directory.Exists(mainProjectsFolder))
                {
                    Show(string.Format(Lang.T("Home_FolderMissing"), mainProjectsFolder),
                         Lang.T("Title_FolderNotFound"), 
                         CustomMessageBoxButtons.OKOnly, 
                         CustomMessageBoxIcon.Warning);
                    return;
                }

                var dialog = ProjectSetupDialog.ShowForNewProject(Window.GetWindow(this));
                if (!dialog.Confirmed)
                {
                    return;
                }

                var projectName = dialog.ProjectName.Trim();
                var isExternal = !dialog.IsSelfContained;

                if (projectName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    Show(Lang.T("Home_InvalidName"),
                         Lang.T("Title_InvalidName"), 
                         CustomMessageBoxButtons.OKOnly, 
                         CustomMessageBoxIcon.Warning);
                    return;
                }

                var projectFolder = Path.Combine(mainProjectsFolder, projectName);

                if (Directory.Exists(projectFolder))
                {
                    ClearProjectFolder(projectFolder);
                }

                Directory.CreateDirectory(projectFolder);
                if (!isExternal)
                {
                    var assetsFolder = Path.Combine(projectFolder, GlobalConstants.ASSETS_FOLDER_NAME);
                    Directory.CreateDirectory(assetsFolder);
                }

                MainWindow.AddonManager.Addons.Clear();
                MainWindow.AddonManager.Groups.Clear();
                MainWindow.AddonManager.Tags.Clear();
                
                MainWindow.AddonManager.ProjectName = projectName;
                MainWindow.AddonManager.IsExternalProject = isExternal;
                MainWindow.AddonManager.CreateAddon();

                SaveHelper.SetUnsavedChanges(true);
                await SaveHelper.SaveAsync();

                var saveFileName = SaveHelper.GetSaveFileName(isExternal);
                var newProjectAutoSavePath = Path.Combine(projectFolder, saveFileName);
                PersistentSettingsHelper.Instance.AddRecentProject(
                    newProjectAutoSavePath,
                    projectName,
                    drawableCount: 0,
                    addonCount: 1,
                    isExternal: isExternal
                );
                
                LoadRecentProjects();

                var projectType = isExternal ? "External" : "Self-contained";
                LogHelper.Log($"Created new {projectType} project: {projectName} at {projectFolder}");
                MainWindow.NavigationHelper.Navigate("Project");
            }
            catch (Exception ex)
            {
                LogHelper.Log($"Failed to create new project: {ex.Message}", Views.LogType.Error);
                Show($"Failed to create new project: {ex.Message}", 
                     "Error", 
                     CustomMessageBoxButtons.OKOnly, 
                     CustomMessageBoxIcon.Error);
            }
        }

        private async void OpenAddon_Click(object sender, RoutedEventArgs e)
        {
            var success = await MainWindow.Instance.OpenAddonAsync(true);
            if (success)
            {
                MainWindow.NavigationHelper.Navigate("Project");
            }
        }

        private async void ImportProject_Click(object sender, RoutedEventArgs e)
        {
            var success = await MainWindow.Instance.ImportProjectAsync(true);
            if (success)
            {
                MainWindow.NavigationHelper.Navigate("Project");
            }
        }

        private async void OpenSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                OpenFileDialog openFileDialog = new()
                {
                    Title = Lang.T("Title_OpenSave"),
                    Filter = "Save files (*.json)|*.json|All files (*.*)|*.*",
                    Multiselect = false
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    if (!SaveHelper.CheckUnsavedChangesMessage())
                    {
                        return;
                    }

                    await SaveHelper.LoadSaveFileAsync(openFileDialog.FileName);
                    LoadRecentProjects();
                    MainWindow.NavigationHelper.Navigate("Project");
                }
            }
            catch (Exception ex)
            {
                Show($"Failed to load save: {ex.Message}", 
                     "Error", 
                     CustomMessageBoxButtons.OKOnly, 
                     CustomMessageBoxIcon.Error);
            }
        }

        private async void RecentProject_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string filePath)
            {
                try
                {
                    if (!File.Exists(filePath))
                    {
                        Show(Lang.T("Home_SaveGone"),
                             Lang.T("Title_SaveNotFound"), 
                             CustomMessageBoxButtons.OKOnly, 
                             CustomMessageBoxIcon.Warning);
                        
                        var recentProjects = PersistentSettingsHelper.Instance.RecentlyOpenedProjects;
                        recentProjects.RemoveAll(p => p.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
                        PersistentSettingsHelper.Instance.RecentlyOpenedProjects = recentProjects;
                        LoadRecentProjects();
                        return;
                    }

                    if (!SaveHelper.CheckUnsavedChangesMessage())
                    {
                        return;
                    }

                    await SaveHelper.LoadSaveFileAsync(filePath);
                    LoadRecentProjects();
                    MainWindow.NavigationHelper.Navigate("Project");
                }
                catch (Exception ex)
                {
                    Show($"Failed to load save: {ex.Message}", 
                         "Error", 
                         CustomMessageBoxButtons.OKOnly, 
                         CustomMessageBoxIcon.Error);
                }
            }
        }

        private void RemoveRecentProject_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            
            if (sender is Button button && button.Tag is string filePath)
            {
                try
                {
                    var project = PersistentSettingsHelper.Instance.RecentlyOpenedProjects
                        .FirstOrDefault(p => p.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
                    
                    var projectName = project?.ProjectName ?? "";
                    
                    var recentProjects = PersistentSettingsHelper.Instance.RecentlyOpenedProjects;
                    recentProjects.RemoveAll(p => p.FilePath.Equals(filePath, StringComparison.OrdinalIgnoreCase));
                    PersistentSettingsHelper.Instance.RecentlyOpenedProjects = recentProjects;
                    
                    LoadRecentProjects();
                    
                    LogHelper.Log($"Removed project from recent list: {projectName}");
                }
                catch (Exception ex)
                {
                    LogHelper.Log($"Failed to remove recent project: {ex.Message}", Views.LogType.Error);
                }
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.MainWindow.Close();
        }


        private static void ClearProjectFolder(string projectFolder)
        {
            try
            {
                var saveFiles = new[] 
                { 
                    Path.Combine(projectFolder, SaveHelper.AutoSaveFileName),
                    Path.Combine(projectFolder, SaveHelper.AutoSaveExternalFileName)
                };

                foreach (var saveFile in saveFiles)
                {
                    if (File.Exists(saveFile))
                    {
                        File.Delete(saveFile);
                        LogHelper.Log($"Deleted old save file: {saveFile}");
                    }
                }

                var backupFolder = Path.Combine(projectFolder, "save-backups");
                if (Directory.Exists(backupFolder))
                {
                    Directory.Delete(backupFolder, recursive: true);
                    LogHelper.Log($"Deleted old save backups folder: {backupFolder}");
                }

                var assetsFolder = Path.Combine(projectFolder, GlobalConstants.ASSETS_FOLDER_NAME);
                if (Directory.Exists(assetsFolder))
                {
                    Directory.Delete(assetsFolder, recursive: true);
                    LogHelper.Log($"Deleted old assets folder: {assetsFolder}");
                }

                LogHelper.Log($"Cleared project folder for overwrite: {projectFolder}");
            }
            catch (Exception ex)
            {
                LogHelper.Log($"Warning: Could not fully clear project folder: {ex.Message}", LogType.Warning);
            }
        }

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public class ToolInfo
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Url { get; set; }
    }
}
