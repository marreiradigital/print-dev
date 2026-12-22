using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PrintDev.Controls;
using PrintDev.Core.Hotkeys;
using PrintDev.Core.Infrastructure;
using PrintDev.Core.Maintenance;
using PrintDev.Core.Runtime;
using PrintDev.Core.Screens;
using PrintDev.Theme;

namespace PrintDev.Settings;

/// <summary>
/// O painel de configurações.
/// </summary>
public partial class SettingsWindow : Window
{
    private const int WM_GETMINMAXINFO = 0x0024;

    private readonly SettingsViewModel _model;
    private readonly IAppPaths _paths;
    private readonly HotkeyManager _hotkeys;
    private readonly CleanupService _cleanup;
    private UIElement[] _pages = [];
    private int _recordings;

    /// <summary>Quanto a pergunta de restaurar os padrões espera pela resposta.</summary>
    private readonly DispatcherTimer _restoreQuestion = new() { Interval = TimeSpan.FromSeconds(5) };

    /// <summary>
    /// Tempo mínimo entre a pergunta aparecer e a resposta valer: um clique duplo não pode
    /// perguntar e responder de uma vez só.
    /// </summary>
    private static readonly TimeSpan RestoreGuard = TimeSpan.FromMilliseconds(600);

    private DateTime _restoreAskedAt;

    internal SettingsWindow(
        SettingsViewModel model, IAppPaths paths, HotkeyManager hotkeys, CleanupService cleanup)
    {
        _model = model;
        _paths = paths;
        _hotkeys = hotkeys;
        _cleanup = cleanup;

        InitializeComponent();
        DataContext = model;

        _pages =
        [
            PageGeneral, PageCapture, PageSave, PageClipboard,
            PageHotkeys, PageHistory, PageCloud, PageUpdates, PageAdvanced, PageAbout,
        ];

        Rail.SelectionChanged += (_, _) => ShowPage(Rail.SelectedIndex);

        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaximizeButton.Click += (_, _) => ToggleMaximize();
        CloseButton.Click += (_, _) => Close();

        ChooseFolderButton.Click += (_, _) => ChooseFolder();
        RestoreTextDestinationsButton.Click += (_, _) => model.RestoreTextDestinations();
        OpenLogsButton.Click += (_, _) => ShellOpen.Folder(_paths.LogsDirectory);
        OpenSettingsFileButton.Click += (_, _) => ShellOpen.File(_paths.SettingsFile);
        RestoreDefaultsButton.Click += (_, _) => RestoreDefaults();
        _restoreQuestion.Tick += (_, _) => ForgetRestoreQuestion();

        // Procurar e uma ida a rede: o botao desliga enquanto isso, senao cliques
        // repetidos empilham consultas que o servico ja recusaria por cota.
        CheckUpdatesButton.Click += async (_, _) =>
        {
            CheckUpdatesButton.IsEnabled = false;

            try
            {
                await _model.CheckForUpdatesAsync();
            }
            finally
            {
                CheckUpdatesButton.IsEnabled = true;
            }
        };
        SimulateCleanupButton.Click += (_, _) => SimulateCleanup();

        Loaded += (_, _) => RefreshHotkeyWarning();

        WireHotkeyRecorders();
    }

    /// <summary>
    /// Solta os atalhos globais enquanto um campo de atalho grava.
    /// <para>
    /// Atalho registrado é engolido pelo Windows antes de chegar a qualquer janela: sem
    /// soltar, apertar <c>PrtSc</c> no campo abriria o seletor em vez de ser gravado.
    /// </para>
    /// </summary>
    private void WireHotkeyRecorders()
    {
        foreach (HotkeyBox box in Descendants<HotkeyBox>(PageHotkeys))
        {
            box.RecordingStarted += (_, _) =>
            {
                _recordings++;
                _hotkeys.Suspend();
            };

            box.RecordingEnded += (_, _) =>
            {
                if (_recordings == 0)
                {
                    return;
                }

                _recordings--;
                _hotkeys.Resume();

                // O atalho novo e registrado por quem escuta a mudanca das configuracoes,
                // numa fila de prioridade normal. O aviso de conflito so e conferido
                // depois dela, senao mostraria o resultado do atalho anterior.
                Dispatcher.BeginInvoke(RefreshHotkeyWarning, DispatcherPriority.Background);
            };
        }
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        // Fechar o painel no meio de uma gravacao nao pode deixar o programa sem atalho.
        while (_recordings > 0)
        {
            _recordings--;
            _hotkeys.Resume();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject node)
            {
                continue;
            }

            if (node is T match)
            {
                yield return match;
            }

            foreach (T nested in Descendants<T>(node))
            {
                yield return nested;
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        IntPtr handle = new WindowInteropHelper(this).Handle;
        WindowPlacement.RoundCorners(handle);
        HwndSource.FromHwnd(handle)?.AddHook(WndProc);
    }

    /// <summary>
    /// Trata <c>WM_GETMINMAXINFO</c>.
    /// <para>
    /// Resolve DOIS defeitos com uma solução só. Sem isto, uma janela sem moldura
    /// nativa, ao maximizar, cobre a barra de tarefas <b>e</b> sangra oito pixels para
    /// fora da tela em cada lado — porque o Windows a posiciona em (-8, -8) contando com
    /// a moldura que aqui não existe. Travar o tamanho e a posição na área de trabalho do
    /// monitor corrige os dois.
    /// </para>
    /// </summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO)
        {
            return IntPtr.Zero;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);

        handled = WindowPlacement.ClampMaximizeToWorkArea(
            hwnd,
            lParam,
            (int)(MinWidth * dpi.DpiScaleX),
            (int)(MinHeight * dpi.DpiScaleY));

        return IntPtr.Zero;
    }

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    /// <summary>
    /// Troca a seção visível.
    /// <para>
    /// A transição é fade mais uma subida de seis pixels. <b>Sem deslize horizontal</b>:
    /// deslize sugere que as seções são páginas de um carrossel, e elas não são — são
    /// destinos independentes.
    /// </para>
    /// </summary>
    private void ShowPage(int index)
    {
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
        }

        ContentScroll.ScrollToTop();

        if (index < 0 || index >= _pages.Length)
        {
            return;
        }

        UIElement page = _pages[index];
        var move = new TranslateTransform();
        page.RenderTransform = move;

        Motion.Animate(page, OpacityProperty, 1, Motion.Enter, from: 0);
        Motion.Animate(move, TranslateTransform.YProperty, 0, Motion.Enter, from: 6);

        if (ReferenceEquals(page, PageHotkeys))
        {
            RefreshHotkeyWarning();
        }
    }

    /// <summary>
    /// Mostra, na própria seção de atalhos, qual atalho não foi aceito e por quê.
    /// <para>
    /// É o lugar onde a informação serve: descobrir pelo log que o atalho está em
    /// conflito não ajuda quem está justamente na tela de configurar atalhos.
    /// </para>
    /// </summary>
    private void RefreshHotkeyWarning()
    {
        IReadOnlyList<HotkeyRegistration> failures = _hotkeys.Failures;

        if (failures.Count == 0)
        {
            HotkeyWarning.Visibility = Visibility.Collapsed;
            return;
        }

        HotkeyWarningText.Text = string.Join(
            Environment.NewLine,
            failures.Select(f => f.Error ?? $"O atalho {f.Text} não foi aceito."));

        HotkeyWarning.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Restaura os padrões no segundo clique. Um só zerava a pasta, os atalhos e todo o
    /// resto, sem volta.
    /// </summary>
    private void RestoreDefaults()
    {
        if (!_restoreQuestion.IsEnabled)
        {
            _restoreAskedAt = DateTime.UtcNow;
            _restoreQuestion.Start();
            RestoreDefaultsButton.Content = "Clicar de novo confirma";
            return;
        }

        if (DateTime.UtcNow - _restoreAskedAt < RestoreGuard)
        {
            return;
        }

        ForgetRestoreQuestion();
        _model.RestoreDefaults();
    }

    private void ForgetRestoreQuestion()
    {
        _restoreQuestion.Stop();
        RestoreDefaultsButton.Content = "Restaurar padrões";
    }

    /// <summary>
    /// Lista o que a limpeza removeria, sem remover nada.
    /// </summary>
    private void SimulateCleanup()
    {
        IReadOnlyList<CleanupCandidate> candidates = _cleanup.Preview();
        CleanupPreview.Visibility = Visibility.Visible;

        if (candidates.Count == 0)
        {
            CleanupPreviewText.Foreground = (System.Windows.Media.Brush)FindResource("Brush.Text.Secondary");
            CleanupPreviewText.Text = "Nada seria removido com as regras atuais.";
            return;
        }

        double megabytes = candidates.Sum(c => c.SizeBytes) / 1024.0 / 1024.0;

        CleanupPreviewText.Foreground = (System.Windows.Media.Brush)FindResource("Brush.Warning");
        CleanupPreviewText.Text = string.Join(
            Environment.NewLine,
            new[] { $"{candidates.Count} arquivo(s), {megabytes:0.0} MB:" }
                .Concat(candidates.Take(12).Select(c => $"  {Path.GetFileName(c.Path)}  ({c.Reason})"))
                .Concat(candidates.Count > 12 ? [$"  e mais {candidates.Count - 12}…"] : []));
    }

    /// <summary>
    /// Abre o seletor de pasta do Windows.
    /// </summary>
    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Onde salvar as capturas",
            InitialDirectory = _model.Folder,
        };

        if (dialog.ShowDialog(this) == true)
        {
            _model.Folder = dialog.FolderName;
        }
    }
}
