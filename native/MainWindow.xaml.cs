using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace SteamToolkitMRM;

public partial class MainWindow : Window
{
    private static readonly Color PanelBaseColor = Color.FromRgb(0x12, 0x1A, 0x28);

    private readonly BackupService _backupService = new();
    private readonly ObservableCollection<BackupEntry> _backups = [];
    private readonly DispatcherTimer _monitorTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _steamGameWasRunning;
    private bool _monitorCheckInProgress;
    private bool _operationInProgress;
    private bool _allowClose;
    private readonly Forms.NotifyIcon _trayIcon;

    public MainWindow()
    {
        WindowTheme.Apply(this);
        InitializeComponent();
        Localization.SetLanguage(_backupService.Settings.Language);
        Localization.Apply(this);
        BackupList.ItemsSource = _backups;
        LoadSettingsIntoForm();
        ApplyAccentColor(_backupService.Settings.PrimaryColor);
        _trayIcon = CreateTrayIcon();
        _monitorTimer.Tick += MonitorTimer_Tick;
        _monitorTimer.Start();
        Loaded += async (_, _) =>
        {
            await RefreshBackupsAsync();
            if (!string.Equals(_backupService.Settings.TeleDiscoMode, "local", StringComparison.OrdinalIgnoreCase))
                _ = RunSyncExistingBackupsAsync(silentIfNone: true);
            if (_backupService.Settings.AutoUpdateEnabled)
                _ = CheckForUpdatesSilentlyAsync();
        };
        UpdateSteamStatus();
        ApplyStartupRegistration();
        Loaded += (_, _) =>
        {
            if (((App)Application.Current).StartedMinimized &&
                _backupService.Settings.StartMinimizedToTray)
                HideToTray();
        };
        StateChanged += MainWindow_StateChanged;
        Closing += MainWindow_Closing;
    }

    public void BringToFront()
    {
        if (!IsVisible)
            Show();
        ShowInTaskbar = true;
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
    }

    private async void CreateBackup_Click(object sender, RoutedEventArgs e)
    {
        await RunOperationAsync(Localization.Get("A criar backup..."), async () =>
        {
            await _backupService.CreateBackupAsync("manual");
            await RefreshBackupsAsync();
            FooterText.Text = Localization.Get("Backup criado com sucesso.");
        });
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshBackupsAsync();

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _backupService.OpenBackupFolder();
        }
        catch (Exception ex)
        {
            ShowError(Localization.Get("Não foi possível abrir a pasta de backups."), ex);
        }
    }

    private void OpenLudusavi_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _backupService.OpenLudusavi();
        }
        catch (Exception ex)
        {
            ShowError(Localization.Get("Não foi possível abrir o Ludusavi."), ex);
        }
    }

    private void BackupsNav_Click(object sender, RoutedEventArgs e)
    {
        BackupsView.Visibility = Visibility.Visible;
        SyncView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Collapsed;
    }

    private void SyncNav_Click(object sender, RoutedEventArgs e)
    {
        LoadSettingsIntoForm();
        BackupsView.Visibility = Visibility.Collapsed;
        SyncView.Visibility = Visibility.Visible;
        SettingsView.Visibility = Visibility.Collapsed;
    }

    private void SettingsNav_Click(object sender, RoutedEventArgs e)
    {
        LoadSettingsIntoForm();
        BackupsView.Visibility = Visibility.Collapsed;
        SyncView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Visible;
    }

    private void BrowseBackupPath_Click(object sender, RoutedEventArgs e)
    {
        string current = BackupPathTextBox.Text.Trim();
        string initialDirectory = Directory.Exists(current) ? current : _backupService.BackupRoot;
        var dialog = new OpenFolderDialog
        {
            Title = Localization.Get("Escolher pasta para backups"),
            InitialDirectory = Directory.Exists(initialDirectory)
                ? initialDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
            BackupPathTextBox.Text = dialog.FolderName;
    }

    private void DefaultBackupPath_Click(object sender, RoutedEventArgs e) => BackupPathTextBox.Clear();

    private void AccentPicker_Click(object sender, RoutedEventArgs e)
    {
        var picker = new ColorPickerDialog(PrimaryColorTextBox.Text) { Owner = this };
        if (picker.ShowDialog() == true)
        {
            PrimaryColorTextBox.Text = picker.SelectedColor;
            if (TryParseAccentColor(picker.SelectedColor, out Color accentColor))
                ApplyAccentColor(accentColor);
        }
    }

    private async void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(BackupLimitTextBox.Text.Trim(), out int limit) || limit < 1)
        {
            MessageBox.Show(this, Localization.Get("O limite de backups precisa ser um número igual ou superior a 1."),
                Localization.Get("Valor inválido"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!TryParseAccentColor(PrimaryColorTextBox.Text, out Color accentColor))
        {
            MessageBox.Show(this, Localization.Get("Indica uma cor hexadecimal válida no formato #RRGGBB."),
                Localization.Get("Cor inválida"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string? path;
        try
        {
            path = string.IsNullOrWhiteSpace(BackupPathTextBox.Text)
                ? null
                : Path.GetFullPath(Environment.ExpandEnvironmentVariables(BackupPathTextBox.Text.Trim()));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            MessageBox.Show(this, Localization.Format("O caminho indicado não é válido.\n\n{0}", ex.Message),
                Localization.Get("Caminho inválido"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string currentRoot = Path.GetFullPath(_backupService.BackupRoot);
        string requestedRoot = Path.GetFullPath(path ?? Path.Combine(_backupService.DataDirectory, "backups"));
        bool changingPath = !string.Equals(
            Path.TrimEndingDirectorySeparator(currentRoot),
            Path.TrimEndingDirectorySeparator(requestedRoot),
            StringComparison.OrdinalIgnoreCase);
        bool moveExistingBackups = false;
        bool hasExistingBackups;
        try
        {
            hasExistingBackups = changingPath && Directory.Exists(currentRoot) &&
                                 Directory.EnumerateDirectories(currentRoot, "BackupSteamMRM*").Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError(Localization.Get("Não foi possível verificar os backups existentes no local atual."), ex);
            return;
        }

        if (hasExistingBackups)
        {
            MessageBoxResult answer = MessageBox.Show(this,
                Localization.Get("O novo caminho será usado para backups futuros. Queres também mover para lá os backups existentes?\n\nSim: move os backups e passa a mostrá-los no novo caminho.\nNão: mantém os backups antigos no local atual."),
                Localization.Get("Alterar local dos backups"), MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question, MessageBoxResult.Yes);
            if (answer == MessageBoxResult.Cancel)
                return;
            moveExistingBackups = answer == MessageBoxResult.Yes;
        }

        string language = Localization.GetLanguageCode(LanguageComboBox.SelectedIndex);
        string compressionFormat = (CompressionFormatComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "zip";
        string teleDiscoMode = (TeleDiscoModeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "local";
        string teleDiscoRemoteDir = string.IsNullOrWhiteSpace(TeleDiscoRemoteDirTextBox.Text)
            ? "/SteamBackups"
            : TeleDiscoRemoteDirTextBox.Text.Trim();
        bool teleDiscoSyncCleanup = TeleDiscoSyncCleanupCheckBox.IsChecked == true;
        await RunOperationAsync(Localization.Get("A guardar definições..."), async () =>
        {
            await _backupService.SaveSettingsAsync(limit, path, AutoBackupOnCloseCheckBox.IsChecked == true,
                AutoBackupOnStartCheckBox.IsChecked == true, FormatAccentColor(accentColor), moveExistingBackups,
                StartWithWindowsCheckBox.IsChecked == true, StartMinimizedToTrayCheckBox.IsChecked == true,
                language: language,
                compressionEnabled: CompressionEnabledCheckBox.IsChecked == true,
                compressionFormat: compressionFormat,
                teleDiscoMode: teleDiscoMode,
                teleDiscoRemoteDir: teleDiscoRemoteDir,
                teleDiscoSyncCleanup: teleDiscoSyncCleanup,
                autoUpdateEnabled: AutoUpdateCheckBox?.IsChecked != false);
            Localization.SetLanguage(language);
            Localization.Apply(this);
            UpdateTrayLanguage();
            ApplyAccentColor(accentColor);
            ApplyStartupRegistration();
            BackupPathDescription.Text = Localization.Format("Os backups novos serão guardados em: {0}",
                _backupService.BackupRoot);
            await RefreshBackupsAsync();
            FooterText.Text = Localization.Get("Definições guardadas.");
            UpdateSteamStatus();
            if (!string.Equals(teleDiscoMode, "local", StringComparison.OrdinalIgnoreCase))
                _ = RunSyncExistingBackupsAsync(silentIfNone: true);
            MessageBox.Show(this, Localization.Get("As definições foram guardadas."), "Steam Toolkit MRM",
                MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    private async void PinBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BackupEntry backup })
            return;

        await RunOperationAsync(Localization.Get("A atualizar backup..."), async () =>
        {
            await _backupService.UpdateBackupAsync(backup.Folder, customName: null, pinned: !backup.Pinned);
            await RefreshBackupsAsync();
        });
    }

    private async void RenameBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BackupEntry backup })
            return;

        var dialog = new RenameDialog(backup.Name) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        await RunOperationAsync(Localization.Get("A atualizar nome..."), async () =>
        {
            await _backupService.UpdateBackupAsync(backup.Folder, dialog.BackupName, pinned: null);
            await RefreshBackupsAsync();
        });
    }

    private async void RestoreBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BackupEntry backup })
            return;

        MessageBoxResult answer = MessageBox.Show(this,
            Localization.Format("A Steam será fechada para restaurar este backup:\n\n{0}\n\nOs ficheiros existentes serão atualizados pelos ficheiros do backup. Continuar?",
                backup.Name),
            Localization.Get("Confirmar restauro"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
            return;

        await RunOperationAsync(Localization.Get("A restaurar backup. A Steam poderá ser reiniciada..."), async () =>
        {
            await _backupService.RestoreBackupAsync(backup.Folder);
            FooterText.Text = Localization.Get("Backup restaurado. A Steam foi iniciada.");
            MessageBox.Show(this, Localization.Get("O backup foi restaurado com sucesso."),
                Localization.Get("Restauro concluído"),
                MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    private async void DeleteBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BackupEntry backup })
            return;

        MessageBoxResult answer = MessageBox.Show(this,
            Localization.Format("Queres apagar permanentemente este backup?\n\n{0}", backup.Name),
            Localization.Get("Apagar backup"), MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
            return;

        await RunOperationAsync(Localization.Get("A apagar backup..."), async () =>
        {
            await _backupService.DeleteBackupAsync(backup.Folder);
            await RefreshBackupsAsync();
            FooterText.Text = Localization.Get("Backup apagado.");
        });
    }

    private async void CompressBackup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: BackupEntry backup })
            return;

        string format = "zip";
        MessageBoxResult choice = MessageBox.Show(this,
            Localization.Get("Escolhe o formato de compressão:\n\nSim = ZIP (.zip) - compatível com Windows\nNão = 7Z (.7z) - melhor compressão, requer 7-Zip instalado"),
            Localization.Get("Comprimir backup"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Cancel)
            return;
        format = choice == MessageBoxResult.Yes ? "zip" : "7z";

        await RunOperationAsync(Localization.Get("A comprimir backup..."), async () =>
        {
            await _backupService.CompressBackupManualAsync(backup.Folder, format);
            await RefreshBackupsAsync();
            FooterText.Text = Localization.Format("Backup comprimido como {0}.", format.ToUpperInvariant());
            MessageBox.Show(this, Localization.Format("O backup foi comprimido com sucesso como {0}.\n\nEste backup está agora protegido contra eliminação.", format.ToUpperInvariant()),
                Localization.Get("Compressão concluída"), MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    private async void MonitorTimer_Tick(object? sender, EventArgs e)
    {
        if (_monitorCheckInProgress)
            return;
        _monitorCheckInProgress = true;
        try
        {
            bool running = _backupService.IsSteamGameRunning();
            if (running)
            {
                bool gameJustStarted = !_steamGameWasRunning;
                _steamGameWasRunning = true;
                SetSteamStatus(Localization.Get("Jogo em execução"), isActive: true);
                if (gameJustStarted && _backupService.Settings.AutoBackupOnGameStart)
                {
                    await RunOperationAsync(Localization.Get("Jogo iniciado. A criar backup automático..."), async () =>
                    {
                        await _backupService.CreateBackupAsync("auto");
                        await RefreshBackupsAsync();
                        FooterText.Text = Localization.Get("Backup automático criado ao iniciar o jogo.");
                    });
                }
            }
            else
            {
                if (_steamGameWasRunning)
                {
                    _steamGameWasRunning = false;
                    await Task.Delay(TimeSpan.FromSeconds(5));
                    if (!_backupService.IsSteamGameRunning() && _backupService.Settings.AutoBackupEnabled)
                    {
                        await RunOperationAsync(Localization.Get("Jogo fechado. A criar backup automático..."), async () =>
                        {
                            await _backupService.CreateBackupAsync("auto");
                            await RefreshBackupsAsync();
                            FooterText.Text = Localization.Get("Backup automático criado após o fecho do jogo.");
                        });
                    }
                }
                SetSteamStatus(Localization.Get("A monitorizar Steam"), isActive: false);
            }

            if ((DateTime.UtcNow - _lastTeleDiscoAutoCheck).TotalSeconds >= 15)
            {
                _lastTeleDiscoAutoCheck = DateTime.UtcNow;
                _backupService.ReloadTeleDiscoSettingsFromDiskIfChanged();
                if (!string.Equals(_backupService.Settings.TeleDiscoMode, "local", StringComparison.OrdinalIgnoreCase))
                {
                    var td = await TeleDiscoBridge.CheckStatusAsync();
                    bool nowConn = td.Online && td.Connected;
                    if (nowConn && !_teleDiscoWasConnected)
                    {
                        _teleDiscoWasConnected = true;
                        await RefreshTeleDiscoStatusAsync();
                        _ = RunSyncExistingBackupsAsync(silentIfNone: true);
                    }
                    else if (!nowConn)
                    {
                        _teleDiscoWasConnected = false;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            SetSteamStatus(Localization.Get("Monitorização indisponível"), isActive: false);
            FooterText.Text = ex.Message;
        }
        finally
        {
            _monitorCheckInProgress = false;
        }
    }

    private List<BackupEntry> _allBackups = [];

    private void ApplyBackupFilter()
    {
        string q = (BackupSearchTextBox?.Text ?? "").Trim();
        _backups.Clear();
        foreach (BackupEntry b in _allBackups)
        {
            if (string.IsNullOrEmpty(q) ||
                b.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                b.DateLabel.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                _backups.Add(b);
            }
        }
        BackupCountText.Text = _backups.Count.ToString();
        EmptyState.Visibility = _backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Localization.Apply(BackupList);
    }

    private void BackupSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyBackupFilter();
    }

    private static string FormatBytesBrief(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1) { val /= 1024; idx++; }
        return $"{val:0.#} {units[idx]}";
    }

    private async Task RefreshBackupsAsync()
    {
        try
        {
            if (!_operationInProgress)
                FooterText.Text = Localization.Get("A carregar backups...");
            IReadOnlyList<BackupEntry> backups = await _backupService.ListBackupsAsync();
            _allBackups = [.. backups];
            if (StatTotalText is not null) StatTotalText.Text = backups.Count.ToString();
            if (StatPinnedText is not null) StatPinnedText.Text = backups.Count(b => b.Pinned).ToString();
            if (StatSizeText is not null)
            {
                long totalBytes = backups.Sum(b => long.TryParse(b.SizeSortKey, out long v) ? v : 0L);
                StatSizeText.Text = FormatBytesBrief(totalBytes);
            }
            ApplyBackupFilter();
            FooterText.Text = Localization.Format("Local: {0}", _backupService.BackupRoot);
        }
        catch (Exception ex)
        {
            ShowError(Localization.Get("Não foi possível carregar os backups."), ex);
        }
    }

    private async Task RunOperationAsync(string status, Func<Task> operation)
    {
        if (_operationInProgress)
            return;

        _operationInProgress = true;
        FooterText.Text = status;
        try
        {
            await operation();
        }
        catch (Exception ex)
        {
            ShowError(Localization.Get("A operação não foi concluída."), ex);
        }
        finally
        {
            _operationInProgress = false;
        }
    }

    private void LoadSettingsIntoForm()
    {
        BackupLimitTextBox.Text = _backupService.Settings.BackupLimit.ToString();
        BackupPathTextBox.Text = _backupService.Settings.BackupPath ?? "";
        BackupPathDescription.Text = Localization.Format("Local ativo: {0}", _backupService.BackupRoot);
        AutoBackupOnCloseCheckBox.IsChecked = _backupService.Settings.AutoBackupEnabled;
        AutoBackupOnStartCheckBox.IsChecked = _backupService.Settings.AutoBackupOnGameStart;
        PrimaryColorTextBox.Text = _backupService.Settings.PrimaryColor;
        StartWithWindowsCheckBox.IsChecked = _backupService.Settings.StartWithWindows;
        StartMinimizedToTrayCheckBox.IsChecked = _backupService.Settings.StartMinimizedToTray;
        if (AutoUpdateCheckBox is not null) AutoUpdateCheckBox.IsChecked = _backupService.Settings.AutoUpdateEnabled;
        LanguageComboBox.SelectedIndex = Localization.GetLanguageIndex(_backupService.Settings.Language);
        CompressionEnabledCheckBox.IsChecked = _backupService.Settings.CompressionEnabled;
        if (CompressionFormatComboBox.Items.Cast<ComboBoxItem>().Any(item => item.Tag?.ToString() == _backupService.Settings.CompressionFormat))
            CompressionFormatComboBox.SelectedIndex = CompressionFormatComboBox.Items.IndexOf(CompressionFormatComboBox.Items.Cast<ComboBoxItem>().First(item => item.Tag?.ToString() == _backupService.Settings.CompressionFormat));
        else
            CompressionFormatComboBox.SelectedIndex = 0;

        string tdMode = _backupService.Settings.TeleDiscoMode ?? "local";
        var tdItem = TeleDiscoModeComboBox.Items.Cast<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), tdMode, StringComparison.OrdinalIgnoreCase));
        TeleDiscoModeComboBox.SelectedIndex = tdItem is not null ? TeleDiscoModeComboBox.Items.IndexOf(tdItem) : 0;
        TeleDiscoRemoteDirTextBox.Text = string.IsNullOrWhiteSpace(_backupService.Settings.TeleDiscoRemoteDir)
            ? "/SteamBackups"
            : _backupService.Settings.TeleDiscoRemoteDir;
        TeleDiscoSyncCleanupCheckBox.IsChecked = _backupService.Settings.TeleDiscoSyncCleanup;
        _ = RefreshTeleDiscoStatusAsync();
        UpdateAccentPreview();
    }

    private async Task RefreshTeleDiscoStatusAsync()
    {
        try
        {
            if (!TeleDiscoBridge.IsTeleDiscoInstalled())
            {
                TeleDiscoStatusText.Text = "TeleDisco MRM não encontrado neste PC. Clique em \"Baixar TeleDisco MRM\" para abrir o GitHub.";
                SyncTeleDiscoButton.Content = "Baixar TeleDisco MRM";
                if (TeleDiscoStatusDot is not null) TeleDiscoStatusDot.Fill = new SolidColorBrush(Color.FromRgb(111, 104, 138));
                UpdateSyncChecklistUi(null, offline: true);
                return;
            }
            var st = await TeleDiscoBridge.CheckStatusAsync();
            SyncTeleDiscoButton.Content = "Sincronizar com TeleDisco";
            if (st.Online && st.Connected)
            {
                TeleDiscoStatusText.Text = $"Conectado ao TeleDisco MRM ({st.User ?? "Telegram"}). Backups fixados nunca são apagados.";
                if (TeleDiscoStatusDot is not null) TeleDiscoStatusDot.Fill = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                var remoteItems = await TeleDiscoBridge.ListRemoteBackupsAsync(_backupService.Settings.TeleDiscoRemoteDir);
                UpdateSyncChecklistUi(remoteItems, offline: false);
            }
            else if (st.Online)
            {
                TeleDiscoStatusText.Text = "TeleDisco MRM aberto, mas aguardando login no Telegram.";
                if (TeleDiscoStatusDot is not null) TeleDiscoStatusDot.Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                UpdateSyncChecklistUi(null, offline: true);
            }
            else
            {
                TeleDiscoStatusText.Text = "TeleDisco MRM instalado (abra o TeleDisco para sincronizar os backups).";
                if (TeleDiscoStatusDot is not null) TeleDiscoStatusDot.Fill = new SolidColorBrush(Color.FromRgb(111, 104, 138));
                UpdateSyncChecklistUi(null, offline: true);
            }
        }
        catch { }
    }

    private void UpdateSyncChecklistUi(HashSet<string>? remoteItems, bool offline)
    {
        if (TeleDiscoSyncChecklistPanel is null || SyncSummaryBadgeText is null) return;
        TeleDiscoSyncChecklistPanel.Children.Clear();

        if (offline || remoteItems is null)
        {
            SyncSummaryBadgeText.Text = "⚪ TeleDisco offline";
            TeleDiscoSyncChecklistPanel.Children.Add(new TextBlock
            {
                Text = "Abre o TeleDisco MRM para ver o estado de sincronização de cada backup.",
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11.5,
                Margin = new Thickness(6, 8, 6, 8)
            });
            return;
        }

        if (_allBackups.Count == 0)
        {
            SyncSummaryBadgeText.Text = "✅ Sem backups locais";
            TeleDiscoSyncChecklistPanel.Children.Add(new TextBlock
            {
                Text = "Ainda não há backups no PC (ou todos já estão apenas no TeleDisco).",
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11.5,
                Margin = new Thickness(6, 8, 6, 8)
            });
            return;
        }

        int synced = 0;
        foreach (var b in _allBackups)
        {
            bool isSynced = remoteItems.Contains(b.Folder)
                || remoteItems.Contains(b.Folder + ".zip")
                || remoteItems.Contains(b.Folder + ".7z");
            if (isSynced) synced++;

            var row = new Grid { Margin = new Thickness(4, 3, 4, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var namePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            namePanel.Children.Add(new TextBlock
            {
                Text = b.Name,
                Foreground = (Brush)FindResource("TextBrush"),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 420,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (b.Pinned)
            {
                namePanel.Children.Add(new TextBlock
                {
                    Text = "  ◆ Fixado",
                    Foreground = new SolidColorBrush(Color.FromRgb(216, 180, 254)),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            Grid.SetColumn(namePanel, 0);

            var pill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2, 8, 2),
                Background = isSynced
                    ? new SolidColorBrush(Color.FromRgb(17, 56, 42))
                    : new SolidColorBrush(Color.FromRgb(64, 45, 18)),
                BorderBrush = isSynced
                    ? new SolidColorBrush(Color.FromRgb(52, 211, 153))
                    : new SolidColorBrush(Color.FromRgb(251, 191, 36)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = isSynced ? "✓ No TeleDisco" : "⏳ Pendente",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isSynced
                        ? new SolidColorBrush(Color.FromRgb(110, 231, 183))
                        : new SolidColorBrush(Color.FromRgb(253, 230, 138))
                }
            };
            Grid.SetColumn(pill, 1);

            row.Children.Add(namePanel);
            row.Children.Add(pill);
            TeleDiscoSyncChecklistPanel.Children.Add(row);
        }

        if (_syncingExistingTeleDisco)
            SyncSummaryBadgeText.Text = $"🔄 A sincronizar ({synced}/{_allBackups.Count})...";
        else if (synced == _allBackups.Count)
            SyncSummaryBadgeText.Text = $"✅ Tudo sincronizado ({synced}/{_allBackups.Count})";
        else
            SyncSummaryBadgeText.Text = $"⏳ {_allBackups.Count - synced} pendente(s) ({synced}/{_allBackups.Count})";
    }

    private async void SyncTeleDiscoButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TeleDiscoBridge.IsTeleDiscoInstalled())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = TeleDiscoBridge.GetGithubUrl(),
                UseShellExecute = true
            });
            return;
        }

        var st = await TeleDiscoBridge.CheckStatusAsync();
        string targetMode = (TeleDiscoModeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "local";
        if (string.Equals(targetMode, "local", StringComparison.OrdinalIgnoreCase))
        {
            TeleDiscoModeComboBox.SelectedIndex = 1; // "both" (PC + TeleDisco)
            targetMode = "both";
        }
        string targetDir = string.IsNullOrWhiteSpace(TeleDiscoRemoteDirTextBox.Text)
            ? "/SteamBackups"
            : TeleDiscoRemoteDirTextBox.Text.Trim();
        bool syncCleanup = TeleDiscoSyncCleanupCheckBox.IsChecked == true;

        var cur = _backupService.Settings;
        await _backupService.SaveSettingsAsync(
            cur.BackupLimit, cur.BackupPath, cur.AutoBackupEnabled, cur.AutoBackupOnGameStart,
            cur.PrimaryColor, moveExistingBackups: false, cur.StartWithWindows, cur.StartMinimizedToTray,
            language: cur.Language, compressionEnabled: cur.CompressionEnabled, compressionFormat: cur.CompressionFormat,
            teleDiscoMode: targetMode, teleDiscoRemoteDir: targetDir, teleDiscoSyncCleanup: syncCleanup);

        await RefreshTeleDiscoStatusAsync();
        if (st.Online && st.Connected)
        {
            _teleDiscoWasConnected = true;
            _ = RunSyncExistingBackupsAsync(silentIfNone: false);
        }
        else
        {
            MessageBox.Show(this,
                "Sincronização ativada automaticamente! Assim que o TeleDisco MRM abrir e conectar ao Telegram, os backups serão sincronizados sozinhos.",
                "TeleDisco MRM", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private DateTime _lastTeleDiscoAutoCheck = DateTime.MinValue;
    private bool _teleDiscoWasConnected;
    private bool _syncingExistingTeleDisco;

    private async Task RunSyncExistingBackupsAsync(bool silentIfNone)
    {
        if (_syncingExistingTeleDisco) return;
        _syncingExistingTeleDisco = true;
        try
        {
            if (SyncExistingBackupsButton is not null) SyncExistingBackupsButton.IsEnabled = false;
            if (TeleDiscoSyncProgressBar is not null) TeleDiscoSyncProgressBar.Visibility = Visibility.Visible;
            if (SyncSummaryBadgeText is not null) SyncSummaryBadgeText.Text = "🔄 A sincronizar...";
            var progress = new Progress<string>(msg =>
            {
                TeleDiscoStatusText.Text = msg;
                FooterText.Text = msg;
            });
            var (uploaded, skipped, failed) = await _backupService.SyncExistingBackupsToTeleDiscoAsync(progress);
            await RefreshBackupsAsync();
            await RefreshTeleDiscoStatusAsync();
            if (uploaded > 0 || failed > 0 || !silentIfNone)
            {
                string resumo = $"Sincronização concluída: {uploaded} enviado(s), {skipped} já existia(m) no TeleDisco" +
                    (failed > 0 ? $", {failed} falha(s)." : ".");
                FooterText.Text = resumo;
                if (!silentIfNone)
                    MessageBox.Show(this, resumo, "TeleDisco MRM", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            if (!silentIfNone)
                MessageBox.Show(this, ex.Message, "TeleDisco MRM", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _syncingExistingTeleDisco = false;
            if (TeleDiscoSyncProgressBar is not null) TeleDiscoSyncProgressBar.Visibility = Visibility.Collapsed;
            if (SyncExistingBackupsButton is not null) SyncExistingBackupsButton.IsEnabled = true;
            _ = RefreshTeleDiscoStatusAsync();
        }
    }

    private async Task CheckForUpdatesSilentlyAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            var info = await AutoUpdater.CheckAsync();
            if (info.HasUpdate && !info.IsPortable && !string.IsNullOrWhiteSpace(info.SetupUrl))
            {
                FooterText.Text = $"Nova versão {info.LatestTag} encontrada. A atualizar automaticamente...";
                if (await AutoUpdater.DownloadAndLaunchInstallerAsync(info))
                {
                    _allowClose = true;
                    Application.Current.Shutdown();
                }
            }
        }
        catch { }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (CheckUpdatesButton is not null) CheckUpdatesButton.IsEnabled = false;
        try
        {
            var info = await AutoUpdater.CheckAsync();
            if (!info.HasUpdate)
            {
                MessageBox.Show(this,
                    $"O Steam Toolkit MRM já está atualizado (v{info.CurrentVersion}).",
                    "Atualizações", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string prompt = info.IsPortable
                ? $"Nova versão {info.LatestTag} disponível! Abrir o GitHub para transferir a versão portátil?"
                : $"Nova versão {info.LatestTag} disponível! Deseja transferir e instalar automaticamente agora?";
            if (MessageBox.Show(this, prompt, "Atualização disponível", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            if (!info.IsPortable && !string.IsNullOrWhiteSpace(info.SetupUrl))
            {
                FooterText.Text = $"A transferir atualização {info.LatestTag}...";
                if (await AutoUpdater.DownloadAndLaunchInstallerAsync(info))
                {
                    _allowClose = true;
                    Application.Current.Shutdown();
                }
            }
            else
            {
                Process.Start(new ProcessStartInfo { FileName = info.ReleaseUrl, UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Não foi possível verificar atualizações: {ex.Message}",
                "Atualizações", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (CheckUpdatesButton is not null) CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async void SyncExistingBackups_Click(object sender, RoutedEventArgs e)
    {
        if (string.Equals(_backupService.Settings.TeleDiscoMode, "local", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this,
                "Escolhe primeiro \"PC + TeleDisco\" ou \"Só no TeleDisco\" e clica em \"Guardar sincronização\".",
                "TeleDisco MRM", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var st = await TeleDiscoBridge.CheckStatusAsync();
        if (!st.Online || !st.Connected)
        {
            MessageBox.Show(this,
                "O TeleDisco MRM precisa estar aberto e conectado ao Telegram para enviar os backups.",
                "TeleDisco MRM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        await RunSyncExistingBackupsAsync(silentIfNone: false);
    }

    private void UpdateSteamStatus()
    {
        try
        {
            bool running = _backupService.IsSteamGameRunning();
            _steamGameWasRunning = running;
            SetSteamStatus(Localization.Get(running ? "Jogo em execução" : "A monitorizar Steam"), running);
        }
        catch (Exception ex)
        {
            SetSteamStatus(Localization.Get("Steam não detetada"), isActive: false);
            FooterText.Text = ex.Message;
        }
    }

    private void SetSteamStatus(string text, bool isActive)
    {
        SteamStatusText.Text = text;
        StatusDot.Fill = isActive
            ? (Brush)Application.Current.Resources["GreenBrush"]
            : (Brush)Application.Current.Resources["AccentBrush"];
    }

    private void PrimaryColorTextChanged(object sender, TextChangedEventArgs e) => UpdateAccentPreview();

    private void UpdateAccentPreview()
    {
        if (AccentPreview is null || PrimaryColorTextBox is null ||
            !TryParseAccentColor(PrimaryColorTextBox.Text, out Color color))
            return;
        AccentPreview.Background = new SolidColorBrush(color);
    }

    private void ApplyAccentColor(string color)
    {
        if (TryParseAccentColor(color, out Color accentColor))
            ApplyAccentColor(accentColor);
    }

    private void ApplyAccentColor(Color accentColor)
    {
        var resources = Application.Current.Resources;

        // Base dark colors with visible accent tint
        resources["WindowBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x0A, 0x0F, 0x19), 0.22));
        resources["SidebarBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x0D, 0x14, 0x21), 0.20));
        resources["PanelBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x12, 0x1A, 0x28), 0.18));
        resources["PanelAltBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x17, 0x22, 0x33), 0.16));
        resources["CardBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x15, 0x1F, 0x2F), 0.14));
        resources["BorderBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x22, 0x30, 0x47), 0.25));
        resources["BorderStrongBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x2E, 0x40, 0x5B), 0.28));
        resources["BannerBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x14, 0x1C, 0x2A), 0.30));
        resources["BannerBorderBrush"] = new SolidColorBrush(Blend(accentColor, Color.FromRgb(0x2A, 0x3A, 0x52), 0.42));

        // Accent palette
        resources["AccentBrush"] = new SolidColorBrush(accentColor);
        resources["AccentSoftBrush"] = new SolidColorBrush(Blend(accentColor, PanelBaseColor, 0.16));
        resources["AccentBorderBrush"] = new SolidColorBrush(Blend(accentColor, PanelBaseColor, 0.46));
        resources["AccentContrastBrush"] = new SolidColorBrush(
            RelativeLuminance(accentColor) > 0.32 ? Color.FromRgb(0x0B, 0x10, 0x1A) : Colors.White);

        // Keep the native title bar in sync with the window background
        if (resources["WindowBrush"] is SolidColorBrush windowBrush)
            WindowTheme.UpdateCaption(this, windowBrush.Color);

        if (AccentPreview is not null)
            AccentPreview.Background = new SolidColorBrush(accentColor);
    }

    private static Color Blend(Color foreground, Color background, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(foreground.R * amount + background.R * (1 - amount)),
            (byte)Math.Round(foreground.G * amount + background.G * (1 - amount)),
            (byte)Math.Round(foreground.B * amount + background.B * (1 - amount)));
    }

    private static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            double normalized = value / 255.0;
            return normalized <= 0.03928
                ? normalized / 12.92
                : Math.Pow((normalized + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private static string FormatAccentColor(Color color) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static bool TryParseAccentColor(string? value, out Color color)
    {
        color = Colors.Transparent;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string hex = value.Trim();
        if (!hex.StartsWith('#'))
            hex = $"#{hex}";
        if (hex.Length != 7 || hex.Skip(1).Any(character => !Uri.IsHexDigit(character)))
            return false;

        color = Color.FromRgb(
            Convert.ToByte(hex.Substring(1, 2), 16),
            Convert.ToByte(hex.Substring(3, 2), 16),
            Convert.ToByte(hex.Substring(5, 2), 16));
        return true;
    }

    private void ShowError(string message, Exception ex)
    {
        message = Localization.Get(message);
        FooterText.Text = $"{message} {ex.Message}";
        MessageBox.Show(this, $"{message}\n\n{ex.Message}", "Steam Toolkit MRM",
            MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private Forms.NotifyIcon CreateTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Localization.Get("Abrir Steam Toolkit MRM"), null, (_, _) => Dispatcher.Invoke(ShowFromTray));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Localization.Get("Sair"), null, (_, _) => Dispatcher.Invoke(ExitApplication));

        var icon = new Forms.NotifyIcon
        {
            Text = "Steam Toolkit MRM",
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(
                Environment.ProcessPath ??
                throw new InvalidOperationException(Localization.Get("Não foi possível detetar o caminho do executável.")))
                ?? System.Drawing.SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };
        icon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
        return icon;
    }

    private void UpdateTrayLanguage()
    {
        Forms.ContextMenuStrip? menu = _trayIcon.ContextMenuStrip;
        if (menu is null || menu.Items.Count < 3)
            return;

        menu.Items[0].Text = Localization.Get("Abrir Steam Toolkit MRM");
        menu.Items[2].Text = Localization.Get("Sair");
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && _backupService.Settings.StartMinimizedToTray)
            HideToTray();
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            return;
        }

        e.Cancel = true;
        HideToTray();
    }

    private void HideToTray()
    {
        ShowInTaskbar = false;
        Hide();
        _trayIcon.Visible = true;
        _trayIcon.ShowBalloonTip(2000, "Steam Toolkit MRM",
            Localization.Get("A aplicação continua em execução na bandeja do sistema."), Forms.ToolTipIcon.Info);
    }

    private void ShowFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        _allowClose = true;
        Close();
    }

    private void ApplyStartupRegistration()
    {
        try
        {
            const string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
            using RegistryKey? runKey = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true);
            if (runKey is null)
                throw new InvalidOperationException("Não foi possível aceder às opções de arranque do utilizador atual.");

            const string valueName = "SteamToolkitMRM";
            if (_backupService.Settings.StartWithWindows)
            {
                string executable = Environment.ProcessPath
                    ?? throw new InvalidOperationException("Não foi possível detetar o caminho do executável.");
                string arguments = _backupService.Settings.StartMinimizedToTray ? " --minimized" : "";
                runKey.SetValue(valueName, $"\"{executable}\"{arguments}");
            }
            else
            {
                runKey.DeleteValue(valueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException)
        {
            ShowError(Localization.Get("Não foi possível atualizar o arranque automático do Windows."), ex);
        }
    }
}
