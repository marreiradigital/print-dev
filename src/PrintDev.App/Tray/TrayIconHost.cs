using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using PrintDev.Core.Capture;
using PrintDev.Core.Clipboard;
using PrintDev.Core.Configuration;
using PrintDev.Core.History;
using PrintDev.Core.Hotkeys;
using PrintDev.Core.Infrastructure;
using PrintDev.Core.Runtime;
using PrintDev.Core.Screens;
using PrintDev.Core.Updates;
using PrintDev.Settings;
using Serilog;

namespace PrintDev.Tray;

/// <summary>
/// Dono do ícone da bandeja e do menu que sai dele.
/// <para>
/// O menu é um <see cref="ContextMenu"/> do WPF, e não o menu nativo do shell,
/// justamente para poder ser estilizado junto com o resto do produto.
/// </para>
/// </summary>
public sealed class TrayIconHost : IDisposable
{
    private readonly IAppPaths _paths;
    private readonly ISettingsService _settings;
    private readonly CaptureHistory _history;
    private readonly ClipboardWriter _clipboard;
    private readonly HotkeyMessageWindow _messageWindow;
    private readonly SettingsWindowHost _settingsWindow;
    private readonly UpdateService _updates;
    private readonly HotkeyManager _hotkeys;
    private readonly ILogger _log;
    private TaskbarIcon? _icon;

    // Os itens que mudam: o resto do menu e montado uma vez e fica como esta.
    private readonly MenuItem _captureItem;
    private readonly MenuItem _delayItem;
    private readonly MenuItem _recentItem;
    private readonly MenuItem _updateItem;

    /// <summary>
    /// Quanto esperar depois do clique num item que captura. O menu sai de cena aos poucos, e
    /// a tela congelada antes disso traria ele junto.
    /// </summary>
    private static readonly TimeSpan MenuFade = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Pedido de captura pelo menu, com a espera escolhida. Zero é já.
    /// <para>
    /// É um evento, como os do aviso, para o coordenador de captura continuar nascendo só
    /// quando a primeira captura acontece, e não junto com a bandeja.
    /// </para>
    /// </summary>
    public event EventHandler<TimeSpan>? CaptureRequested;

    public TrayIconHost(
        IAppPaths paths,
        ISettingsService settings,
        CaptureHistory history,
        ClipboardWriter clipboard,
        HotkeyMessageWindow messageWindow,
        SettingsWindowHost settingsWindow,
        UpdateService updates,
        HotkeyManager hotkeys,
        ILogger log)
    {
        _paths = paths;
        _settings = settings;
        _history = history;
        _clipboard = clipboard;
        _messageWindow = messageWindow;
        _settingsWindow = settingsWindow;
        _updates = updates;
        _hotkeys = hotkeys;
        _log = log.ForContext<TrayIconHost>();

        _captureItem = ItemFor("Capturar", "Icon.Capture", () => RequestCapture(TimeSpan.Zero));
        _delayItem = ItemFor("Capturar com atraso", "Icon.Timer");
        _recentItem = ItemFor("Capturas recentes", "Icon.History");
        _updateItem = ItemFor("Procurar atualizações", "Icon.Update", OnUpdateClicked);
    }

    /// <summary>Cria o ícone e o coloca na bandeja.</summary>
    public void Show()
    {
        if (_icon is not null)
        {
            return;
        }

        _icon = new TaskbarIcon
        {
            // Renderiza o desenho vetorial no tamanho que o Windows pedir, por DPI,
            // em vez de depender de um .ico com resolucoes fixas.
            IconFrameworkElementSource = new TrayGlyph(),
            ToolTipText = "Print Dev — clique para abrir",
            ContextMenu = BuildMenu(),
            MenuActivation = PopupActivationMode.RightClick,
        };

        // Antes de abrir, e nao depois: remontado ja aberto, o menu aparecia com o conteudo
        // da vez anterior e mudava de tamanho em seguida, calculado para o lugar errado.
        _icon.PreviewTrayContextMenuOpen += (_, _) => RefreshMenu();

        // Clique com o botao esquerdo abre o painel. Sem isto o icone so responde ao
        // botao direito, e um clique comum nao faz nada - o que passa impressao de
        // programa quebrado, porque icone de bandeja abre no clique em todo lugar.
        //
        // O evento e o de SOLTAR o botao, e nao o comando de clique da biblioteca: o
        // comando so dispara depois de esgotada a janela de espera do duplo clique, e
        // meio segundo entre o clique e a janela aparecer parece programa travado.
        _icon.TrayLeftMouseUp += (_, _) => _settingsWindow.Show();

        _log.Information("Ícone da bandeja criado");
    }

    private ContextMenu BuildMenu()
    {
        RefreshMenu();

        return new ContextMenu
        {
            Items =
            {
                _captureItem,
                _delayItem,
                _recentItem,
                new Separator(),
                ItemFor("Configurações", "Icon.Settings", _settingsWindow.Show),
                ItemFor(
                    "Abrir pasta de capturas",
                    "Icon.Folder",
                    () => OpenFolder(CaptureFolderResolver.ResolveRoot(_settings.Current, _paths))),
                ItemFor("Abrir pasta de logs", "Icon.Log", () => OpenFolder(_paths.LogsDirectory)),

                // O painel cobre o dia a dia; o arquivo cobre o resto, e o programa o rele
                // sozinho quando ele muda.
                ItemFor("Editar settings.json", "Icon.Braces", () => OpenFile(_paths.SettingsFile)),
                new Separator(),
                _updateItem,
                ItemFor("Sair", "Icon.Exit", () =>
                {
                    _log.Information("Encerrando pelo menu da bandeja");
                    Application.Current.Shutdown(0);
                }),
            },
        };
    }

    /// <summary>
    /// Põe o menu em dia. O histórico muda o tempo todo, e atalho e atraso mudam no painel:
    /// uma lista montada na partida mostraria o que já não vale.
    /// </summary>
    private void RefreshMenu()
    {
        AppSettings settings = _settings.Current;

        _captureItem.InputGestureText = GestureFor(HotkeyAction.Capture);
        RefreshDelays(settings);
        RefreshRecent(settings);
        RefreshUpdateItem();
    }

    /// <summary>
    /// As esperas à escolha. A das configurações entra na lista mesmo quando não é uma das
    /// três de sempre, e é ela que mostra o atalho: é a que ele usa.
    /// </summary>
    private void RefreshDelays(AppSettings settings)
    {
        int configured = (int)Math.Round(CaptureDelay.From(settings.Capture).TotalSeconds);

        _delayItem.Items.Clear();

        foreach (int seconds in new SortedSet<int> { 3, 5, 10, configured })
        {
            MenuItem item = ItemFor(
                seconds == 1 ? "1 segundo" : $"{seconds} segundos",
                icon: null,
                () => RequestCapture(TimeSpan.FromSeconds(seconds)));

            if (seconds == configured)
            {
                item.InputGestureText = GestureFor(HotkeyAction.DelayedCapture);
            }

            _delayItem.Items.Add(item);
        }
    }

    /// <summary>
    /// O atalho que dispara a ação agora, ou nada. O das configurações pode estar com outro
    /// programa, ou já ser de outra ação: mostrá-lo prometeria o que a tecla não faz.
    /// </summary>
    private string GestureFor(HotkeyAction action)
        => _hotkeys.Registrations.TryGetValue(action, out HotkeyRegistration? hotkey) && hotkey.Registered
            ? hotkey.Text
            : string.Empty;

    private void RefreshRecent(AppSettings settings)
    {
        _recentItem.Items.Clear();
        _recentItem.Visibility = settings.History.ShowInTray ? Visibility.Visible : Visibility.Collapsed;

        IReadOnlyList<CaptureHistoryItem> items = _history.Items;

        if (items.Count == 0)
        {
            _recentItem.Items.Add(new MenuItem { Header = "Nada capturado ainda", IsEnabled = false });
            return;
        }

        foreach (CaptureHistoryItem item in items)
        {
            _recentItem.Items.Add(HistoryEntry(item));
        }

        _recentItem.Items.Add(new Separator());
        _recentItem.Items.Add(ItemFor("Limpar a lista", "Icon.Trash", _history.Clear));
    }

    /// <summary>Pede a captura quando o menu já saiu mesmo da tela.</summary>
    private void RequestCapture(TimeSpan delay)
    {
        var wait = new DispatcherTimer(DispatcherPriority.Normal) { Interval = MenuFade };

        wait.Tick += (_, _) =>
        {
            wait.Stop();
            WindowPlacement.WaitForCompositor();
            CaptureRequested?.Invoke(this, delay);
        };

        wait.Start();
    }

    private MenuItem HistoryEntry(CaptureHistoryItem item)
    {
        var entry = new MenuItem
        {
            Header = item.DisplayName,
            InputGestureText = $"{item.Width}×{item.Height}",
            Icon = new Image { Source = item.Thumbnail, Width = 32, Height = 22, Stretch = Stretch.UniformToFill },
            // So da para recopiar o que esta em disco: o historico guarda so a miniatura.
            // Uma captura que nao chegou ao disco ficava clicavel e o clique nao fazia nada.
            IsEnabled = item.StillExists,
            ToolTip = item.Path is null ? "Esta captura não chegou ao disco: não há o que recopiar." : null,
        };

        ToolTipService.SetShowOnDisabled(entry, true);
        entry.Click += (_, _) => Recopy(item);
        return entry;
    }

    /// <summary>
    /// Copia de novo uma captura do histórico.
    /// <para>
    /// É o caso mais comum de uso do histórico: a captura foi copiada, colada no lugar
    /// errado, e a área de transferência já foi sobrescrita por outra coisa.
    /// </para>
    /// </summary>
    private void Recopy(CaptureHistoryItem item)
    {
        ClipboardSettings clipboard = _settings.Current.Clipboard;

        // A imagem vem do ARQUIVO, e nao do historico: o historico guarda so miniaturas,
        // porque vinte capturas de tela cheia em memoria passariam de cem megabytes.
        // Recopiar tem que devolver a imagem inteira, senao o recurso nao serve para o
        // que existe - colar de novo o que ja foi capturado.
        // Os bytes do arquivo vao direto como o PNG publicado: a imagem acabou de ser
        // lida dele, e codifica-la de novo daria exatamente os mesmos bytes, mais devagar.
        ReadOnlyMemory<byte> png = default;
        CapturedImage? image = item.Path is null ? null : CapturedImage.FromFile(item.Path, out png);

        if (image is null && item.Path is null)
        {
            _log.Warning("Não há mais nada para recopiar de {Arquivo}", item.DisplayName);
            return;
        }

        // O mesmo conteudo que a captura publicou na hora, pelas mesmas regras: o
        // caminho so para terminal e IDE, a imagem para o resto.
        _clipboard.Write(
            _messageWindow.Handle,
            ClipboardPayload.ForCapture(image, item.Path, png, clipboard, clipboard.Content));

        _log.Information("Recopiado do histórico: {Arquivo}", item.DisplayName);
        WorkingSet.ReleaseSoon();
    }

    /// <summary>
    /// Reflete o estado da atualização no ícone.
    /// <para>
    /// Só a dica do ícone e o menu — nunca um balão, nunca uma janela. Avisar de
    /// versão nova não justifica roubar o foco de quem está digitando.
    /// </para>
    /// </summary>
    public void ShowUpdateStatus(UpdateCheckResult resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);

        RefreshUpdateItem();

        if (_icon is null)
        {
            return;
        }

        _icon.ToolTipText = resultado.Status switch
        {
            UpdateStatus.Baixado => $"Print Dev — atualização pronta ({resultado.Update?.Version.ToString(3)})",
            UpdateStatus.Disponivel => $"Print Dev — versão {resultado.Update?.Version.ToString(3)} disponível",
            _ => "Print Dev — clique para abrir",
        };
    }

    /// <summary>Põe no item do menu o rótulo que corresponde ao estado de agora.</summary>
    private void RefreshUpdateItem()
    {
        UpdateCheckResult resultado = _updates.Last;

        _updateItem.Header = resultado.Status switch
        {
            UpdateStatus.Baixado => $"Reiniciar e atualizar para a {resultado.Update?.Version.ToString(3)}",
            UpdateStatus.Disponivel => $"Baixar a versão {resultado.Update?.Version.ToString(3)}",
            _ => "Procurar atualizações",
        };
    }

    /// <summary>
    /// O clique faz a coisa mais adiantada possível: instala o que já está pronto,
    /// senão procura. Um item de menu que só reabre outra tela não ajuda ninguém.
    /// </summary>
    private void OnUpdateClicked()
    {
        if (_updates.Last.Status == UpdateStatus.Baixado)
        {
            if (_updates.InstalarAgora())
            {
                Application.Current.Shutdown(0);
            }

            return;
        }

        _ = Task.Run(async () =>
        {
            UpdateCheckResult resultado = await _updates.CheckAsync(forcado: true).ConfigureAwait(false);
            _log.Information("Procura manual de atualização: {Mensagem}", resultado.Message);
        });
    }

    /// <param name="header">O que o item diz.</param>
    /// <param name="icon">A chave do ícone em <c>Theme/Icons.xaml</c>.</param>
    /// <param name="onClick">O que ele faz. Nulo para o que só abre um submenu.</param>
    private static MenuItem ItemFor(string header, string? icon, Action? onClick = null)
    {
        var item = new MenuItem { Header = header };

        if (icon is not null)
        {
            var glyph = new Controls.Icon();
            glyph.SetResourceReference(Controls.Icon.DataProperty, icon);
            item.Icon = glyph;
        }

        if (onClick is not null)
        {
            item.Click += (_, _) => onClick();
        }

        return item;
    }

    private void OpenFile(string path)
    {
        if (!ShellOpen.File(path))
        {
            _log.Warning("Não consegui abrir o arquivo {Arquivo}", path);
        }
    }

    private void OpenFolder(string path)
    {
        if (!ShellOpen.Folder(path))
        {
            _log.Warning("Não consegui abrir a pasta {Pasta}", path);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // Sem o Dispose explicito o icone fica "fantasma" na bandeja ate o usuario
        // passar o mouse por cima - o shell so remove quando percebe que o processo
        // dono morreu.
        _icon?.Dispose();
        _icon = null;
    }
}
