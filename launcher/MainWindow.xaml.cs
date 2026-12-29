using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ZoneLauncher;

public partial class MainWindow : Window
{
    private readonly string _rootDir;
    private readonly string _envPath;
    private readonly string _optionsPath;
    private readonly string _settingsPath;
    private readonly string _exePath;
    private readonly string _logsDir;

    private Dictionary<string, string> _envVars = new(StringComparer.OrdinalIgnoreCase);
    private Process? _gameProcess;
    private bool _is16GbMode;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public MainWindow()
    {
        InitializeComponent();

        _rootDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _envPath = Path.Combine(_rootDir, "user.env");
        _optionsPath = Path.Combine(_rootDir, "options.ini");
        _settingsPath = Path.Combine(_rootDir, "data", "7952987A", "settings.ini");
        _exePath = Path.Combine(_rootDir, "bin", "larp.exe");
        _logsDir = Path.Combine(_rootDir, "logs");

        SetActiveNav("Dashboard");
        LoadState();
        _ = DetectHardwareAsync();
    }

    private void LoadState()
    {
        LoadEnvVars();
        _is16GbMode = _envVars.TryGetValue("LARP_KEEP_DRAWN_PIPELINES", out var p) && p == "0";
        UpdateRamButtons();
        ChkSkipIntro.IsChecked = _envVars.TryGetValue("LARP_SKIP_INTRO", out var si) && si == "1";

        // Game folder & cache
        _envVars.TryGetValue("LARP_GAME_DIR", out var gameDir);
        TxtGameDirInput.Text = gameDir ?? "";
        if (!string.IsNullOrWhiteSpace(gameDir) && Directory.Exists(gameDir))
        {
            TxtGameName.Text = Path.GetFileName(gameDir.TrimEnd('\\', '/')).ToUpperInvariant();
            var hasExe = File.Exists(Path.Combine(gameDir, "game_scarlett_master.exe"));
            TxtGameSub.Text = hasExe ? "CURRENT GAME • VERIFIED" : "CURRENT GAME • EXE NOT FOUND";
        }
        else
        {
            TxtGameName.Text = "SELECT GAME FOLDER";
            TxtGameSub.Text = "NOT CONFIGURED";
        }

        UpdateCacheProgress();
        LoadPresetsUi();
        UpdateRuntimeStatus();
        UpdateAutoPreloadThreads();
    }

    private void UpdateAutoPreloadThreads()
    {
        var cacheDir = _envVars.TryGetValue("LARP_CACHE_DIR", out var cd) && !string.IsNullOrWhiteSpace(cd)
            ? cd
            : Path.Combine(_rootDir, "cache");
        var pipeDir = Path.Combine(cacheDir, "pipelines");

        bool isWarm = false;
        try
        {
            var cp = Path.Combine(pipeDir, "created-pipelines.bin");
            var cs = Path.Combine(pipeDir, "created-shaders.bin");
            if (File.Exists(cp) && File.Exists(cs))
            {
                isWarm = new FileInfo(cp).Length >= 10L * 1024 * 1024 &&
                         new FileInfo(cs).Length >= 20L * 1024 * 1024;
            }
        }
        catch { }

        string desired = isWarm ? "2" : "5";
        if (!_envVars.TryGetValue("LARP_PRELOAD_THREADS", out var cur) || cur != desired)
        {
            _envVars["LARP_PRELOAD_THREADS"] = desired;
            SaveEnvVars();
        }
    }

    private void LoadEnvVars()
    {
        _envVars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(_envPath))
        {
            _envVars["LARP_KEPT_MIPS_MB"] = "128";
            _envVars["LARP_DSTORAGE_WORKERS"] = "3";
            _envVars["LARP_PRELOAD_THREADS"] = "2";
            _envVars["LARP_KEEP_SRV_LAYOUT"] = "1";
            _envVars["LARP_MIP_BIAS"] = "-0.25";
            _envVars["LARP_JOIN_WAKE"] = "1";
            _envVars["LARP_WAIT_SPIN_US"] = "10";
            _envVars["LARP_OPT_RECORD_PRIORITY"] = "1";
            _envVars["LARP_SUBMIT_AHEAD"] = "1";
            _envVars["LARP_HOST_FLOAT"] = "5";
            _envVars["LARP_XESS_FG"] = "2";
            _envVars["LARP_CACHE_DIR"] = Path.Combine(_rootDir, "cache");
            _envVars["LARP_DATA_DIR"] = Path.Combine(_rootDir, "data");
            return;
        }

        foreach (var raw in File.ReadAllLines(_envPath))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
            var idx = line.IndexOf('=');
            if (idx <= 0) continue;
            var k = line[..idx].Trim();
            var v = line[(idx + 1)..].Trim().Trim('"');
            _envVars[k] = v;
        }
    }

    private void SaveEnvVars()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Custom RDNA2 (8 GB) + Ryzen 5 5500 (6c/12t) tuning (LARPZONE)");
        foreach (var kv in _envVars)
        {
            if (string.IsNullOrWhiteSpace(kv.Key)) continue;
            sb.AppendLine($"{kv.Key}={kv.Value}");
        }
        File.WriteAllText(_envPath, sb.ToString(), new UTF8Encoding(false));
    }

    private string ReadStreamBudget()
    {
        if (File.Exists(_optionsPath))
        {
            foreach (var raw in File.ReadAllLines(_optionsPath))
            {
                var line = raw.Trim();
                if (line.StartsWith(";")) continue;
                var m = Regex.Match(line, @"^stream_budget\s*=\s*(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value;
            }
        }
        return "2720";
    }

    private void UpdateCacheProgress()
    {
        var drawnFile = Path.Combine(_rootDir, "cache", "pipelines", "drawn-pipelines.txt");
        var shadersDir = Path.Combine(_rootDir, "cache", "shaders");
        int pipelines = File.Exists(drawnFile) ? File.ReadAllLines(drawnFile).Length : 0;
        int shaders = Directory.Exists(shadersDir) ? Directory.GetFiles(shadersDir).Length : 0;

        if (pipelines > 0 || shaders > 0)
        {
            TxtCacheInfo.Text = $"Pipeline Cache Ready • {pipelines:N0} drawn • {shaders:N0} shaders";
            CacheProgressFill.Width = 360;
        }
        else
        {
            TxtCacheInfo.Text = "Pipeline Cache Empty • Compiles on first launch";
            CacheProgressFill.Width = 35;
        }
    }

    private bool _isLoadingUi;

    private void LoadPresetsUi()
    {
        _isLoadingUi = true;
        try
        {
            var budget = ReadStreamBudget();
            TxtBudgetInput.Text = budget;

            string upscaler = ReadIniValue(_settingsPath, "upscaler") ?? "fsr";
            string mode = ReadIniValue(_settingsPath, "upscaler_mode") ?? "balanced";
            string fg = ReadIniValue(_settingsPath, "frame_generation") ?? "2x";
            string fgen = ReadIniValue(_settingsPath, "frame_generator") ?? "xess";

            SelectComboByPrefix(CmbUpscaler, upscaler);
            SelectComboByPrefix(CmbUpscalerMode, mode);
            if (fg == "off") SelectComboByPrefix(CmbFrameGen, "off");
            else SelectComboByPrefix(CmbFrameGen, fgen);

            ChkFrameGen.IsChecked = !string.Equals(fg, "off", StringComparison.OrdinalIgnoreCase);

            _envVars.TryGetValue("LARP_HOST_FLOAT", out var hf);
            CmbHostFloat.SelectedIndex = (hf == "0") ? 0 : 1;
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void UpdateRuntimeStatus()
    {
        var binDir = Path.Combine(_rootDir, "bin");
        var fsrDir = Path.Combine(binDir, "fsr");
        var xessDir = Path.Combine(binDir, "xess");
        var d3dDir = Path.Combine(binDir, "D3D12");

        bool hasFsr = File.Exists(Path.Combine(fsrDir, "amd_fidelityfx_loader_dx12.dll")) &&
                      File.Exists(Path.Combine(fsrDir, "amd_fidelityfx_upscaler_dx12.dll")) &&
                      File.Exists(Path.Combine(fsrDir, "amd_fidelityfx_framegeneration_dx12.dll"));

        bool hasXess = File.Exists(Path.Combine(xessDir, "libxess.dll")) ||
                       File.Exists(Path.Combine(binDir, "libxess.dll"));

        bool hasXefg = (File.Exists(Path.Combine(xessDir, "libxess_fg.dll")) || File.Exists(Path.Combine(binDir, "libxess_fg.dll"))) &&
                       (File.Exists(Path.Combine(xessDir, "libxell.dll")) || File.Exists(Path.Combine(binDir, "libxell.dll")));

        bool hasD3d = File.Exists(Path.Combine(d3dDir, "D3D12Core.dll")) &&
                      File.Exists(Path.Combine(d3dDir, "d3d12SDKLayers.dll"));

        var checks = new (string label, bool present)[]
        {
            ("AMD FSR", hasFsr),
            ("Intel XeSS", hasXess),
            ("Intel XeFG", hasXefg),
            ("D3D12 SDK", hasD3d)
        };

        var missing = checks.Where(c => !c.present).Select(c => c.label).ToList();
        var ok = checks.Where(c => c.present).Select(c => c.label).ToList();

        if (missing.Count == 0)
        {
            TxtRuntimeDetails.Text = "Todas as DLLs encontradas em bin\\: " + string.Join(", ", ok) + ".";
            BtnDownloadRuntimes.Content = "Verificar / Rebaixar";
        }
        else
        {
            TxtRuntimeDetails.Text = $"Faltando em bin\\: {string.Join(", ", missing)}. Presentes: {(ok.Count > 0 ? string.Join(", ", ok) : "nenhuma")}.";
            BtnDownloadRuntimes.Content = "Baixar Faltantes";
        }
    }

    private void UpdateRamButtons()
    {
        var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5192B"));
        var inactiveBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#151820"));
        var white = Brushes.White;
        var muted = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8C94A4"));

        BtnRam16.Background = _is16GbMode ? activeBg : inactiveBg;
        BtnRam16.Foreground = _is16GbMode ? white : muted;
        BtnRam32.Background = !_is16GbMode ? activeBg : inactiveBg;
        BtnRam32.Foreground = !_is16GbMode ? white : muted;

        TxtRamProfile.Text = _is16GbMode ? "16GB Profile (Low Commit)" : "32GB Profile Active";
    }

    private async Task DetectHardwareAsync()
    {
        var info = await Task.Run(() =>
        {
            string cpu = "AMD Ryzen Processor";
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                var name = k?.GetValue("ProcessorNameString")?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(name)) cpu = Regex.Replace(name, @"\s+6-Core Processor|\s+8-Core Processor", "", RegexOptions.IgnoreCase).Trim();
            }
            catch { }

            string gpu = "AMD Radeon RX Series";
            string vramText = "8 GB VRAM";
            try
            {
                using var baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
                if (baseKey != null)
                {
                    foreach (var sub in baseKey.GetSubKeyNames())
                    {
                        if (!int.TryParse(sub, out _)) continue;
                        using var sk = baseKey.OpenSubKey(sub);
                        var desc = sk?.GetValue("DriverDesc")?.ToString();
                        if (string.IsNullOrWhiteSpace(desc) || desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)) continue;
                        gpu = desc.Trim();
                        var qw = sk?.GetValue("HardwareInformation.qwMemorySize");
                        if (qw is byte[] bytes && bytes.Length >= 8)
                        {
                            ulong vramBytes = BitConverter.ToUInt64(bytes, 0);
                            vramText = $"{Math.Round(vramBytes / (1024.0 * 1024 * 1024))} GB VRAM";
                        }
                        else if (qw is long l && l > 0)
                        {
                            vramText = $"{Math.Round(l / (1024.0 * 1024 * 1024))} GB VRAM";
                        }
                        if (gpu.Contains("AMD", StringComparison.OrdinalIgnoreCase) || gpu.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
                            break;
                    }
                }
            }
            catch { }

            string os = "Windows 64-bit";
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                var prod = k?.GetValue("ProductName")?.ToString() ?? "Windows";
                var buildStr = k?.GetValue("CurrentBuildNumber")?.ToString() ?? "0";
                if (int.TryParse(buildStr, out int build) && build >= 22000)
                    prod = prod.Replace("Windows 10", "Windows 11");
                os = $"{prod} (Build {buildStr})";
            }
            catch { }

            ulong ramGb = 32;
            try
            {
                var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref mem))
                    ramGb = (ulong)Math.Round(mem.ullTotalPhys / (1024.0 * 1024 * 1024));
            }
            catch { }

            return (cpu, gpu, vramText, os, ramGb);
        });

        TxtCpuName.Text = info.cpu;
        TxtCpuSub.Text = $"{Environment.ProcessorCount} Threads";
        TxtGpuName.Text = info.gpu;
        TxtGpuSub.Text = info.vramText;
        TxtOsName.Text = info.os;
        TxtRamTotal.Text = $"{info.ramGb} GB RAM";
    }

    private void SetActiveNav(string page)
    {
        ViewDashboard.Visibility = page == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
        ViewPresets.Visibility = page == "Presets" ? Visibility.Visible : Visibility.Collapsed;
        ViewSaves.Visibility = page == "Saves" ? Visibility.Visible : Visibility.Collapsed;
        ViewSettings.Visibility = page == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        ViewMods.Visibility = page == "Mods" ? Visibility.Visible : Visibility.Collapsed;

        TxtPageTitle.Text = page switch
        {
            "Presets" => "PRE-SETS & RUNTIMES",
            "Saves" => "SAVES & DIAGNOSTICS",
            "Settings" => "SETTINGS",
            "Mods" => "MODS & MOD MENUS",
            _ => "LARPZONE DASHBOARD"
        };

        var activeBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D212B"));
        var activeFg = Brushes.White;
        var normalBg = Brushes.Transparent;
        var normalFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9EA6B5"));

        BtnNavDashboard.Background = page == "Dashboard" ? activeBg : normalBg;
        BtnNavDashboard.Foreground = page == "Dashboard" ? activeFg : normalFg;
        BtnNavPresets.Background = page == "Presets" ? activeBg : normalBg;
        BtnNavPresets.Foreground = page == "Presets" ? activeFg : normalFg;
        BtnNavSaves.Background = page == "Saves" ? activeBg : normalBg;
        BtnNavSaves.Foreground = page == "Saves" ? activeFg : normalFg;
        BtnNavSettings.Background = page == "Settings" ? activeBg : normalBg;
        BtnNavSettings.Foreground = page == "Settings" ? activeFg : normalFg;
        BtnNavMods.Background = page == "Mods" ? activeBg : normalBg;
        BtnNavMods.Foreground = page == "Mods" ? activeFg : normalFg;
    }

    private void OnDashboardClick(object sender, RoutedEventArgs e) => SetActiveNav("Dashboard");
    private void OnPresetsClick(object sender, RoutedEventArgs e) => SetActiveNav("Presets");
    private void OnSavesClick(object sender, RoutedEventArgs e)
    {
        SetActiveNav("Saves");
        RefreshLogViewer();
    }
    private void OnSettingsClick(object sender, RoutedEventArgs e) => SetActiveNav("Settings");
    private void OnModsClick(object sender, RoutedEventArgs e)
    {
        SetActiveNav("Mods");
        RefreshModsList();
    }

    private void OnFrameGenToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;

        bool enabled = ChkFrameGen.IsChecked == true;
        if (enabled)
        {
            WriteIniValue(_settingsPath, "frame_generation", "2x");
            var curGen = ReadIniValue(_settingsPath, "frame_generator");
            if (string.IsNullOrWhiteSpace(curGen) || curGen == "default" || curGen == "off")
            {
                curGen = "xess";
                WriteIniValue(_settingsPath, "frame_generator", curGen);
            }
            _envVars["LARP_XESS_FG"] = string.Equals(curGen, "fsr", StringComparison.OrdinalIgnoreCase) ? "0" : "2";
        }
        else
        {
            WriteIniValue(_settingsPath, "frame_generation", "off");
            _envVars["LARP_XESS_FG"] = "0";
        }

        SaveEnvVars();
        LoadPresetsUi();
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnRam16Click(object sender, RoutedEventArgs e)
    {
        _is16GbMode = true;
        _envVars["LARP_KEEP_DRAWN_PIPELINES"] = "0";
        _envVars["LARP_KEEP_WORLD_LOAD"] = "0";
        _envVars["LARP_DSTORAGE_QUEUE_MB"] = "64";
        _envVars.Remove("LARP_DSTORAGE_PRIORITY");
        SaveEnvVars();
        UpdateRamButtons();
    }

    private void OnRam32Click(object sender, RoutedEventArgs e)
    {
        _is16GbMode = false;
        _envVars.Remove("LARP_KEEP_DRAWN_PIPELINES");
        _envVars.Remove("LARP_KEEP_WORLD_LOAD");
        _envVars["LARP_DSTORAGE_QUEUE_MB"] = "128";
        _envVars.Remove("LARP_DSTORAGE_PRIORITY");
        SaveEnvVars();
        UpdateRamButtons();
    }

    private void OnSkipIntroChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (ChkSkipIntro.IsChecked == true)
            _envVars["LARP_SKIP_INTRO"] = "1";
        else
            _envVars.Remove("LARP_SKIP_INTRO");
        SaveEnvVars();
    }

    private void OnBrowseGameClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Selecione a pasta do jogo (onde fica game_scarlett_master.exe)"
        };
        if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            _envVars["LARP_GAME_DIR"] = dlg.FolderName;
            _envVars["LARP_CACHE_DIR"] = Path.Combine(_rootDir, "cache");
            _envVars["LARP_DATA_DIR"] = Path.Combine(_rootDir, "data");
            SaveEnvVars();
            LoadState();
        }
    }

    private async void OnPlayClick(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_exePath))
        {
            MessageBox.Show(this, $"Executável não encontrado:\n{_exePath}", "LARPZONE", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (!_envVars.TryGetValue("LARP_GAME_DIR", out var gameDir) || string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
        {
            OnBrowseGameClick(sender, e);
            if (!_envVars.TryGetValue("LARP_GAME_DIR", out gameDir) || !Directory.Exists(gameDir))
                return;
        }

        var gameExe = Path.Combine(gameDir, "game_scarlett_master.exe");
        if (!File.Exists(gameExe))
        {
            MessageBox.Show(this, $"game_scarlett_master.exe não encontrado em:\n{gameDir}", "LARPZONE", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (HasMissingRuntimes())
        {
            var choice = ShowMissingRuntimesPrompt();
            if (choice == "cancel") return;
            if (choice == "download")
            {
                SetActiveNav("Presets");
                await DownloadMissingRuntimesAsync();
                if (HasMissingRuntimes()) return;
                SetActiveNav("Dashboard");
            }
        }

        BtnPlay.IsEnabled = false;
        BtnPlay.Content = "RUNNING...";
        UpdateAutoPreloadThreads();
        Directory.CreateDirectory(_logsDir);
        var playLogPath = Path.Combine(_logsDir, "play.log");

        var budget = ReadStreamBudget();
        var psi = new ProcessStartInfo
        {
            FileName = _exePath,
            Arguments = $"run --console series-s --execute --stream-budget {budget} \"{gameExe}\"",
            WorkingDirectory = _rootDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        foreach (var kv in _envVars)
            psi.Environment[kv.Key] = kv.Value;

        try
        {
            using var logWriter = new StreamWriter(playLogPath, append: false, encoding: new UTF8Encoding(false)) { AutoFlush = true };
            logWriter.WriteLine($"[LARPZONE] Start {DateTime.UtcNow:O} | budget={budget} | 16GB={_is16GbMode}");

            _gameProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var writeLock = new object();

            _gameProcess.OutputDataReceived += (_, ev) =>
            {
                if (ev.Data != null) lock (writeLock) logWriter.WriteLine(ev.Data);
            };
            _gameProcess.ErrorDataReceived += (_, ev) =>
            {
                if (ev.Data != null) lock (writeLock) logWriter.WriteLine(ev.Data);
            };

            _gameProcess.Start();
            _gameProcess.BeginOutputReadLine();
            _gameProcess.BeginErrorReadLine();

            await _gameProcess.WaitForExitAsync();
            int code = _gameProcess.ExitCode;
            lock (writeLock) logWriter.WriteLine($"[LARPZONE] Exit code={code}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Erro ao iniciar larp.exe:\n{ex.Message}", "LARPZONE", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _gameProcess = null;
            BtnPlay.IsEnabled = true;
            BtnPlay.Content = "PLAY";
            UpdateAutoPreloadThreads();
            UpdateCacheProgress();
        }
    }

    private void OnSavePresetsClick(object sender, RoutedEventArgs e)
    {
        var upscaler = (CmbUpscaler.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "fsr";
        var mode = (CmbUpscalerMode.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "balanced";
        var fgSel = (CmbFrameGen.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "xess (2x)";
        var hfSel = (CmbHostFloat.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "5";

        WriteIniValue(_settingsPath, "upscaler", upscaler);
        WriteIniValue(_settingsPath, "upscaler_mode", mode);
        if (fgSel == "off")
        {
            WriteIniValue(_settingsPath, "frame_generation", "off");
            _envVars["LARP_XESS_FG"] = "0";
        }
        else if (fgSel.StartsWith("xess"))
        {
            WriteIniValue(_settingsPath, "frame_generation", "2x");
            WriteIniValue(_settingsPath, "frame_generator", "xess");
            _envVars["LARP_XESS_FG"] = "2";
        }
        else
        {
            WriteIniValue(_settingsPath, "frame_generation", "2x");
            WriteIniValue(_settingsPath, "frame_generator", "fsr");
            _envVars["LARP_XESS_FG"] = "0";
        }

        _envVars["LARP_HOST_FLOAT"] = hfSel.StartsWith("0") ? "0" : "5";
        SaveEnvVars();

        if (int.TryParse(TxtBudgetInput.Text.Trim(), out int b) && b >= 1024 && b <= 8192)
            WriteIniValue(_optionsPath, "stream_budget", b.ToString());

        LoadState();
        MessageBox.Show(this, "Configurações salvas em settings.ini, options.ini e user.env.", "LARPZONE", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private bool HasMissingRuntimes()
    {
        var binDir = Path.Combine(_rootDir, "bin");
        var fsrDir = Path.Combine(binDir, "fsr");
        var xessDir = Path.Combine(binDir, "xess");
        var d3dDir = Path.Combine(binDir, "D3D12");

        bool hasFsr = File.Exists(Path.Combine(fsrDir, "amd_fidelityfx_loader_dx12.dll")) &&
                      File.Exists(Path.Combine(fsrDir, "amd_fidelityfx_upscaler_dx12.dll")) &&
                      File.Exists(Path.Combine(fsrDir, "amd_fidelityfx_framegeneration_dx12.dll"));
        bool hasXess = File.Exists(Path.Combine(xessDir, "libxess.dll")) || File.Exists(Path.Combine(binDir, "libxess.dll"));
        bool hasXefg = (File.Exists(Path.Combine(xessDir, "libxess_fg.dll")) || File.Exists(Path.Combine(binDir, "libxess_fg.dll"))) &&
                       (File.Exists(Path.Combine(xessDir, "libxell.dll")) || File.Exists(Path.Combine(binDir, "libxell.dll")));
        bool hasD3d = File.Exists(Path.Combine(d3dDir, "D3D12Core.dll")) &&
                      File.Exists(Path.Combine(d3dDir, "d3d12SDKLayers.dll"));

        return !(hasFsr && hasXess && hasXefg && hasD3d);
    }

    private string ShowMissingRuntimesPrompt()
    {
        string result = "cancel";
        var win = new Window
        {
            Title = "Runtimes não encontrados",
            Width = 500,
            Height = 220,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#12141A")),
            Foreground = Brushes.White
        };

        var root = new Grid { Margin = new Thickness(20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var title = new TextBlock
        {
            Text = "RUNTIMES FALTANDO EM BIN\\",
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5192B")),
            Margin = new Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(title, 0);

        var msg = new TextBlock
        {
            Text = "Para usar o AMD FSR e o Intel XeSS como Frame Generation, é necessário baixar os Runtimes antes de iniciar.\n\nDeseja baixar os runtimes agora ou prosseguir nativamente?",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D5DBE6"))
        };
        Grid.SetRow(msg, 1);

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        Grid.SetRow(btnPanel, 2);

        var btnDownload = new Button
        {
            Content = "Baixar Runtimes",
            Style = (Style)FindResource("DarkActionButtonStyle"),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E5192B")),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF4D5E")),
            Margin = new Thickness(0, 0, 8, 0)
        };
        btnDownload.Click += (_, _) => { result = "download"; win.Close(); };

        var btnNative = new Button
        {
            Content = "Não quero, prosseguir nativamente",
            Style = (Style)FindResource("DarkActionButtonStyle"),
            Margin = new Thickness(0, 0, 8, 0)
        };
        btnNative.Click += (_, _) => { result = "native"; win.Close(); };

        var btnCancel = new Button
        {
            Content = "Cancelar",
            Style = (Style)FindResource("DarkActionButtonStyle")
        };
        btnCancel.Click += (_, _) => { result = "cancel"; win.Close(); };

        btnPanel.Children.Add(btnDownload);
        btnPanel.Children.Add(btnNative);
        btnPanel.Children.Add(btnCancel);

        root.Children.Add(title);
        root.Children.Add(msg);
        root.Children.Add(btnPanel);
        win.Content = root;
        win.ShowDialog();
        return result;
    }

    private async void OnDownloadRuntimesClick(object sender, RoutedEventArgs e)
    {
        await DownloadMissingRuntimesAsync();
    }

    private async Task DownloadMissingRuntimesAsync()
    {
        BtnDownloadRuntimes.IsEnabled = false;
        var binDir = Path.Combine(_rootDir, "bin");
        var fsrDir = Path.Combine(binDir, "fsr");
        var xessDir = Path.Combine(binDir, "xess");
        var d3dDir = Path.Combine(binDir, "D3D12");
        var tempDir = Path.Combine(_rootDir, "_tmp_runtimes");
        Directory.CreateDirectory(fsrDir);
        Directory.CreateDirectory(xessDir);
        Directory.CreateDirectory(d3dDir);
        Directory.CreateDirectory(tempDir);

        try
        {
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("zone-runtime-downloader");

            var fsrDlls = new[]
            {
                "amd_fidelityfx_loader_dx12.dll",
                "amd_fidelityfx_upscaler_dx12.dll",
                "amd_fidelityfx_framegeneration_dx12.dll"
            };
            var missingFsr = fsrDlls.Where(d => !File.Exists(Path.Combine(fsrDir, d))).ToList();
            if (missingFsr.Count > 0)
            {
                const string fsrBase = "https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/main/Kits/FidelityFX/signedbin";
                foreach (var dll in missingFsr)
                {
                    TxtDownloadProgress.Text = $"Baixando {dll}...";
                    var bytes = await http.GetByteArrayAsync($"{fsrBase}/{dll}");
                    await File.WriteAllBytesAsync(Path.Combine(fsrDir, dll), bytes);
                }
            }

            var xessDlls = new[] { "libxess.dll", "libxess_fg.dll", "libxell.dll" };
            bool needXess = xessDlls.Any(d => !File.Exists(Path.Combine(xessDir, d)) && !File.Exists(Path.Combine(binDir, d)));
            if (needXess)
            {
                TxtDownloadProgress.Text = "Baixando Intel XeSS + XeFG SDK 3.0.2...";
                var zipPath = Path.Combine(tempDir, "XeSS_SDK_3.0.2.zip");
                var bytes = await http.GetByteArrayAsync("https://github.com/intel/xess/releases/download/v3.0.2/XeSS_SDK_3.0.2.zip");
                await File.WriteAllBytesAsync(zipPath, bytes);
                var ext = Path.Combine(tempDir, "xess");
                ZipFile.ExtractToDirectory(zipPath, ext, true);
                foreach (var dll in Directory.GetFiles(ext, "*.dll", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileName(dll);
                    if (xessDlls.Contains(name, StringComparer.OrdinalIgnoreCase))
                        File.Copy(dll, Path.Combine(xessDir, name), true);
                }
            }

            bool needD3d = !File.Exists(Path.Combine(d3dDir, "D3D12Core.dll")) || !File.Exists(Path.Combine(d3dDir, "d3d12SDKLayers.dll"));
            if (needD3d)
            {
                TxtDownloadProgress.Text = "Baixando D3D12 Agility SDK 1.620.2...";
                var nupkg = Path.Combine(tempDir, "d3d12_1.620.2.zip");
                var bytes = await http.GetByteArrayAsync("https://api.nuget.org/v3-flatcontainer/microsoft.direct3d.d3d12/1.620.2/microsoft.direct3d.d3d12.1.620.2.nupkg");
                await File.WriteAllBytesAsync(nupkg, bytes);
                var ext = Path.Combine(tempDir, "d3d12");
                ZipFile.ExtractToDirectory(nupkg, ext, true);
                foreach (var dll in new[] { "D3D12Core.dll", "d3d12SDKLayers.dll" })
                {
                    var src = Path.Combine(ext, "build", "native", "bin", "x64", dll);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(d3dDir, dll), true);
                }
            }

            TxtDownloadProgress.Text = "Runtimes verificados/instalados com sucesso!";
        }
        catch (Exception ex)
        {
            TxtDownloadProgress.Text = $"Aviso ao baixar: {ex.Message}";
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            BtnDownloadRuntimes.IsEnabled = true;
            UpdateRuntimeStatus();
        }
    }

    private void OnOpenSavesFolderClick(object sender, RoutedEventArgs e)
    {
        var dir = Path.Combine(_rootDir, "data", "7952987A");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
    }

    private void OnOpenLogsFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_logsDir);
        Process.Start(new ProcessStartInfo("explorer.exe", _logsDir) { UseShellExecute = true });
    }

    private void OnRefreshLogClick(object sender, RoutedEventArgs e) => RefreshLogViewer();

    private void RefreshLogViewer()
    {
        var playLog = Path.Combine(_logsDir, "play.log");
        var crashLog = Path.Combine(_rootDir, "data", "7952987A", "crashes.log");
        string target = File.Exists(playLog) ? playLog : crashLog;

        if (File.Exists(target))
        {
            var lines = File.ReadAllLines(target);
            TxtLogViewer.Text = string.Join(Environment.NewLine, lines.TakeLast(40));
            TxtLogViewer.ScrollToEnd();
        }
        else
        {
            TxtLogViewer.Text = "Nenhum log encontrado ainda. Clique em PLAY para gerar logs\\play.log.";
        }
    }

    private string ModsDir => Path.Combine(_rootDir, "mods");

    private void OnOpenModsFolderClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ModsDir);
        Process.Start(new ProcessStartInfo("explorer.exe", ModsDir) { UseShellExecute = true });
    }

    private void OnRefreshModsClick(object sender, RoutedEventArgs e) => RefreshModsList();

    private void OnOpenViseLinkClick(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/letilav0/VISE") { UseShellExecute = true });

    private void OnOpenWorldSmithLinkClick(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://github.com/worldsmithh/WorldSmithTrainerVI") { UseShellExecute = true });

    private void OnAddModClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ModsDir);
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar Mod (.asi, .dll ou .zip)",
            Filter = "Mods (*.asi;*.dll;*.zip)|*.asi;*.dll;*.zip|Todos os arquivos (*.*)|*.*",
            Multiselect = true
        };
        if (dlg.ShowDialog() != true) return;

        int added = 0;
        foreach (var src in dlg.FileNames)
        {
            try
            {
                var ext = Path.GetExtension(src).ToLowerInvariant();
                if (ext == ".zip")
                {
                    ZipFile.ExtractToDirectory(src, ModsDir, overwriteFiles: true);
                    added++;
                }
                else if (ext == ".asi" || ext == ".dll")
                {
                    var dest = Path.Combine(ModsDir, Path.GetFileName(src));
                    File.Copy(src, dest, overwrite: true);
                    added++;
                }
                else
                {
                    MessageBox.Show($"Arquivo não suportado: {Path.GetFileName(src)}\nUse .asi, .dll ou .zip.", "Mods", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao adicionar {Path.GetFileName(src)}:\n{ex.Message}", "Mods", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        if (added > 0)
            RefreshModsList();
    }

    private void RefreshModsList()
    {
        PanelModsList.Children.Clear();
        Directory.CreateDirectory(ModsDir);

        var files = Directory.GetFiles(ModsDir, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f =>
            {
                var name = Path.GetFileName(f).ToLowerInvariant();
                return name.EndsWith(".asi") || name.EndsWith(".dll") ||
                       name.EndsWith(".asi.disabled") || name.EndsWith(".dll.disabled");
            })
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .ToList();

        int activeCount = files.Count(f => !f.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase));
        TxtModsCount.Text = files.Count == 0
            ? "Nenhum mod instalado"
            : $"{activeCount} ativo(s) de {files.Count} mod(s)";

        if (files.Count == 0)
        {
            PanelModsList.Children.Add(new TextBlock
            {
                Text = "Nenhum mod encontrado em mods\\. Clique em 'Adicionar Mod' para importar um .asi, .dll ou .zip.\n(O larp.exe carrega automaticamente todos os .asi/.dll ativos desta pasta.)",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8C94A4")),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 6)
            });
            return;
        }

        foreach (var filePath in files)
        {
            bool isEnabled = !filePath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
            string fileName = Path.GetFileName(filePath);
            string displayName = isEnabled ? fileName : fileName[..^".disabled".Length];
            var fi = new FileInfo(filePath);
            string sizeText = fi.Length >= 1024 * 1024
                ? $"{fi.Length / (1024.0 * 1024.0):F2} MB"
                : $"{Math.Max(1, fi.Length / 1024)} KB";

            var row = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1E27")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#282E3D")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var chk = new CheckBox
            {
                IsChecked = isEnabled,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E6EAF0")),
                Content = new TextBlock
                {
                    Text = $"{displayName}  ({sizeText})",
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isEnabled ? "#E6EAF0" : "#7A8291")),
                    FontSize = 12.5,
                    FontWeight = isEnabled ? FontWeights.SemiBold : FontWeights.Normal
                }
            };
            string capturedPath = filePath;
            chk.Checked += (_, _) => ToggleModFile(capturedPath, enable: true);
            chk.Unchecked += (_, _) => ToggleModFile(capturedPath, enable: false);
            Grid.SetColumn(chk, 0);
            grid.Children.Add(chk);

            var badge = new TextBlock
            {
                Text = isEnabled ? "ATIVO" : "DESATIVADO",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isEnabled ? "#4ADE80" : "#8C94A4")),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 12, 0)
            };
            Grid.SetColumn(badge, 1);
            grid.Children.Add(badge);

            var btnRemove = new Button
            {
                Content = "Remover",
                Style = (Style)FindResource("DarkActionButtonStyle"),
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 11.5
            };
            btnRemove.Click += (_, _) =>
            {
                if (MessageBox.Show($"Remover o mod '{displayName}'?", "Confirmar remoção", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    try { File.Delete(capturedPath); } catch { }
                    RefreshModsList();
                }
            };
            Grid.SetColumn(btnRemove, 2);
            grid.Children.Add(btnRemove);

            row.Child = grid;
            PanelModsList.Children.Add(row);
        }
    }

    private void ToggleModFile(string path, bool enable)
    {
        try
        {
            if (enable && path.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
            {
                var target = path[..^".disabled".Length];
                if (File.Exists(target)) File.Delete(target);
                File.Move(path, target);
            }
            else if (!enable && !path.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
            {
                var target = path + ".disabled";
                if (File.Exists(target)) File.Delete(target);
                File.Move(path, target);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Não foi possível alterar o mod:\n{ex.Message}", "Mods", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        RefreshModsList();
    }

    private void OnApplyTdrClick(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_exePath)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _exePath,
                Arguments = "tdr --delay 10",
                UseShellExecute = true,
                Verb = "runas"
            });
        }
        catch { }
    }

    private static string? ReadIniValue(string path, string key)
    {
        if (!File.Exists(path)) return null;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.StartsWith(";")) continue;
            var m = Regex.Match(line, $@"^{Regex.Escape(key)}\s*=\s*(.+)$", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.Trim();
        }
        return null;
    }

    private static void WriteIniValue(string path, string key, string value)
    {
        if (!File.Exists(path)) return;
        var lines = File.ReadAllLines(path).ToList();
        bool updated = false;
        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.StartsWith(";")) continue;
            if (Regex.IsMatch(trimmed, $@"^{Regex.Escape(key)}\s*=", RegexOptions.IgnoreCase))
            {
                lines[i] = $"{key} = {value}";
                updated = true;
                break;
            }
        }
        if (!updated) lines.Add($"{key} = {value}");
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
    }

    private static void SelectComboByPrefix(ComboBox cmb, string prefix)
    {
        for (int i = 0; i < cmb.Items.Count; i++)
        {
            if (cmb.Items[i] is ComboBoxItem item &&
                item.Content?.ToString()?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
            {
                cmb.SelectedIndex = i;
                return;
            }
        }
    }
}
