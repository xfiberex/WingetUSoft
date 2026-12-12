using System.Collections.ObjectModel;
using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WinRT.Interop;

namespace WingetUSoft;

/// <summary>
/// Fila de resultados de búsqueda. Envuelve <see cref="WingetSearchResult"/> para exponer a XAML la
/// etiqueta localizada de "ya instalado" (el modelo de Core no conoce la localización ni debe).
/// </summary>
public sealed class SearchResultViewModel(WingetSearchResult result, bool isMarked = false) : INotifyPropertyChanged
{
    private bool _isMarked = isMarked;

    public event PropertyChangedEventHandler? PropertyChanged;

    public WingetSearchResult Result => result;

    /// <summary>Casilla de la fila: los resultados marcados son los que se instalan en lote.</summary>
    public bool IsMarked
    {
        get => _isMarked;
        set
        {
            if (_isMarked == value) return;
            _isMarked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMarked)));
        }
    }

    /// <summary>Lo ya instalado no se marca: se actualiza desde la ventana principal.</summary>
    public bool IsSelectable => !IsInstalled;

    /// <summary>Nombre accesible de la casilla: sin él se anunciaría solo como «casilla».</summary>
    public string SelectLabel => L.T("search.selectAccessible", Name);

    public string Name => result.Name;
    public string Id => result.Id;
    public string Version => result.Version;
    public string VersionText => L.VersionText(Version);
    public string Source => result.Source;
    public bool IsInstalled => result.IsInstalled;
    public string InstalledLabel => L.T("search.installed");

    /// <summary>
    /// Nombre accesible de la fila. Sin esto, el <c>ListViewItem</c> hereda el <c>ToString()</c> del
    /// ViewModel y un lector de pantalla anuncia "WingetUSoft.SearchResultViewModel" (mismo problema que
    /// se vio en la tabla de la ventana principal al conducir la app real).
    /// </summary>
    public string RowLabel => IsInstalled
        ? L.T("search.rowAccessibleInstalled", Name, VersionText, Source)
        : L.T("search.rowAccessible", Name, VersionText, Source);
}

/// <summary>
/// Buscar e instalar software del catálogo de winget.
/// </summary>
/// <remarks>
/// Esta ventana es el **cambio de alcance** del Tier E: hasta la v1.7.0 la app solo gestionaba lo que ya
/// estaba instalado (actualizar / desinstalar). Instalar software nuevo es la única superficie de la app
/// que añade programas al equipo, así que se confirma siempre antes de ejecutar nada.
///
/// No eleva: winget instala como el usuario y cada instalador pide UAC por su cuenta si lo necesita
/// (misma política que el resto de la app, que corre asInvoker).
/// </remarks>
public sealed partial class SearchWindow : Window
{

    private readonly AppSettings _settings;
    private readonly ObservableCollection<SearchResultViewModel> _results = [];

    /// <summary>
    /// Lo marcado para instalar, en el orden en que se marcó. Sobrevive a una búsqueda nueva (crítica de diseño,
    /// 2026-12-12): buscar «7zip», marcarlo, buscar «vlc» y marcarlo instala los dos. La confirmación los nombra
    /// todos, también los que la búsqueda actual no enseña, igual que en Desinstalar.
    /// </summary>
    private readonly List<WingetSearchResult> _marked = [];
    private CancellationTokenSource? _cts;

    /// <summary>Estado de la lista de resultados, que decide qué cuenta el panel superpuesto (F-18).</summary>
    private enum ListState { Initial, Loading, Ready, Cancelled, Error }
    private ListState _listState = ListState.Initial;
    private string _lastQuery = "";

    private AppWindow _appWindow = null!;
    private IntPtr _hWnd;

    /// <summary>True si se instaló algo: la ventana principal lo usa para avisar de que su lista pudo quedar obsoleta.</summary>
    public bool InstalledSomething { get; private set; }

    public SearchWindow(AppSettings settings)
    {
        InitializeComponent();
        LogExpander.Attach(expLog, rowLog, activityLog, expandedMinHeight: 90);

        // La barra de estado es una región activa: sin esto, un lector de pantalla nunca anuncia
        // el progreso ni el resultado, porque el foco está en el botón, no en la barra (T1-07).
        LiveRegion.TrackStatusText(txtEstado);
        _settings = settings;

        (_appWindow, _hWnd) = WindowChrome.Apply(
            this, AppTitleBar, _settings.ThemeMode,
            designWidthDip: 980, designHeightDip: 720, minWidthDip: 720, minHeightDip: 520);

        lvResults.ItemsSource = _results;
        ApplyLocalizedStrings();
        UpdateListState();

        if (Content is FrameworkElement root)
            root.Loaded += (_, _) => txtBuscar.Focus(FocusState.Programmatic);
    }

    private void ApplyLocalizedStrings()
    {
        Title = L.T("search.windowTitle");
        txtTitleBar.Text = L.T("search.windowTitle");
        txtBuscar.PlaceholderText = L.T("search.placeholder");
        txtBuscarLabel.Text = L.T("search.catalogLabel");
        CommandLabel.Set(btnBuscar, txtBuscarButtonLabel, L.T("search.search"));
        AutomationProperties.SetName(chkSelectAll, L.T("grid.selectAllAccessible"));
        ToolTipService.SetToolTip(chkSelectAll, L.T("grid.selectAllAccessible"));
        UpdateSelectionUi();
        CommandLabel.Set(btnCancelar, txtCancelarLabel, L.T("btn.cancel"));
        // La cabecera del registro es la barra de estado: el rótulo va a un lado y al nombre accesible.
        txtLogHeader.Text = L.T("log.header");
        AutomationProperties.SetName(expLog, L.T("log.header"));
        activityLog.SetAccessibleName(L.T("log.header"));
        colNombre.Text = L.T("list.colName");
        colId.Text = L.T("list.colId");
        colVersion.Text = L.T("list.colVersion");
        colFuente.Text = L.T("list.colSource");
        // Jerga de winget explicada donde aparece (crítica de diseño, 2026-12-12).
        ToolTipService.SetToolTip(colFuente, L.T("help.colSource"));
        ToolTipService.SetToolTip(colId, L.T("help.colId"));
        colEstado.Text = L.T("search.colState");
        txtEstado.Text = L.T("search.ready");
    }

    // --- Búsqueda ---

    private async void BtnBuscar_Click(object sender, RoutedEventArgs e) => await SearchAsync();

    /// <summary>Intro en la caja busca: es lo que espera cualquiera que escriba y pulse Enter.</summary>
    private async void TxtBuscar_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            await SearchAsync();
        }
    }

    private async Task SearchAsync()
    {
        string query = txtBuscar.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            txtEstado.Text = L.T("search.emptyQuery");
            return;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        // SetBusy desactiva el buscador y su botón, y el foco salta al siguiente control, que desde F-17 es la
        // cabecera del registro. Se devuelve al buscador al terminar para poder afinar la búsqueda sin el ratón.
        bool searchBarHadFocus = txtBuscar.FocusState != FocusState.Unfocused
            || btnBuscar.FocusState != FocusState.Unfocused;
        SetBusy(true);
        _results.Clear();
        txtEstado.Text = L.T("search.searching", query);
        _lastQuery = query;
        _listState = ListState.Loading;
        UpdateListState();

        try
        {
            var found = await WingetService.SearchPackagesAsync(query, cts.Token);

            // Cruce con lo ya instalado: winget search no lo dice, y sin esto el usuario intentaría
            // instalar algo que ya tiene (winget fallaría con un error poco claro).
            var installedIds = await GetInstalledIdsAsync(cts.Token);
            foreach (var r in found)
                r.IsInstalled = installedIds.Contains(r.Id);

            // Una marca de algo que ahora sale instalado ya no tiene sentido: se instaló en esta misma ventana.
            _marked.RemoveAll(m => found.Any(r => r.IsInstalled && IsSameId(r, m)));
            foreach (var r in found)
            {
                var row = new SearchResultViewModel(r, isMarked: !r.IsInstalled && _marked.Any(m => IsSameId(m, r)));
                row.PropertyChanged += Row_PropertyChanged;
                _results.Add(row);
            }

            txtEstado.Text = found.Count == 0
                ? L.T("search.noResults", query)
                : L.P("search.found", found.Count, found.Count);
            _listState = ListState.Ready;
        }
        catch (OperationCanceledException)
        {
            txtEstado.Text = L.T("search.cancelled");
            _listState = ListState.Cancelled;
        }
        catch (Exception ex)
        {
            txtEstado.Text = L.T("search.error");
            AppendLog(L.T("error.genericPrefix", ex.Message), LogLineKind.Error);
            _listState = ListState.Error;
        }
        finally
        {
            SetBusy(false);
            if (searchBarHadFocus) txtBuscar.Focus(FocusState.Programmatic);
            cts.Dispose();
            // Solo se borra el campo si sigue apuntando a este CTS: así una operación posterior
            // que ya haya publicado el suyo no se queda sin token de cancelación.
            if (ReferenceEquals(_cts, cts)) _cts = null;
            UpdateSelectionUi();
            UpdateListState();
        }
    }

    /// <summary>
    /// Cuenta en la propia lista en qué punto está la búsqueda (F-18). Hasta entonces, una lista vacía era un
    /// hueco en blanco y lo único que lo explicaba era la barra de estado del pie.
    /// </summary>
    private void UpdateListState()
    {
        switch (_listState)
        {
            case ListState.Loading:
                panelListState.ShowLoading(L.T("list.stateLoadingTitle"), L.T("list.stateLoadingBody"));
                return;
            case ListState.Cancelled:
                panelListState.Show(L.T("list.stateCancelledTitle"), L.T("list.stateCancelledBody"),
                    ListStatePanel.Glyph.Sync, L.T("btn.retry"));
                return;
            case ListState.Error:
                panelListState.Show(L.T("list.stateErrorTitle"), L.T("list.stateErrorBody"),
                    ListStatePanel.Glyph.Warning, L.T("btn.retry"));
                return;
        }

        if (_results.Count > 0)
            panelListState.Hide();
        else if (_listState == ListState.Initial)
            panelListState.Show(L.T("search.stateInitialTitle"), L.T("search.stateInitialBody"),
                ListStatePanel.Glyph.Search);
        else
            panelListState.Show(L.T("list.stateNoMatchTitle"), L.T("search.noResults", _lastQuery),
                ListStatePanel.Glyph.Search);
    }

    /// <summary>Reintentar la última búsqueda desde el propio panel.</summary>
    private async void PanelListState_ActionInvoked(object sender, RoutedEventArgs e)
    {
        if (_cts is null) await SearchAsync();
    }

    /// <summary>Ids instalados, en un set case-insensitive. Si la consulta falla, se devuelve vacío: no
    /// saber si algo está instalado no debe impedir buscar.</summary>
    /// <summary>
    /// Ids de lo ya instalado, cacheados mientras viva la ventana. <c>null</c> = todavía sin consultar.
    /// </summary>
    /// <remarks>
    /// Cada búsqueda cruzaba sus resultados con un <c>winget list</c> completo —un proceso externo, con
    /// su arranque y su parseo— para pintar la columna «Instalado». Teclear tres consultas seguidas
    /// costaba tres listados enteros del equipo, y la lista de programas instalados **no cambia entre
    /// búsquedas**: solo puede cambiarla una instalación, y esa la hace esta misma ventana.
    /// </remarks>
    private HashSet<string>? _installedIds;

    /// <summary>
    /// Ids instalados, del caché si lo hay. Solo se cachea el resultado **bueno**: si winget falla se
    /// devuelve un conjunto vacío sin guardarlo, porque cachear el vacío dejaría la columna «Instalado»
    /// mintiendo el resto de la sesión.
    /// </summary>
    private async Task<HashSet<string>> GetInstalledIdsAsync(CancellationToken ct)
    {
        if (_installedIds is not null) return _installedIds;

        try
        {
            var installed = await WingetService.GetInstalledPackagesAsync(ct);
            _installedIds = new HashSet<string>(installed.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
            return _installedIds;
        }
        catch (OperationCanceledException) { throw; }
        catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    }

    // --- Instalación ---

    private void LvResults_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionUi();

    private static bool IsSameId(WingetSearchResult a, WingetSearchResult b) =>
        string.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SearchResultViewModel.IsMarked) || sender is not SearchResultViewModel row)
            return;

        _marked.RemoveAll(m => IsSameId(m, row.Result));
        if (row.IsMarked) _marked.Add(row.Result);
        UpdateSelectionUi();
    }

    /// <summary>Con algún resultado instalable sin marcar, los marca todos; si ya lo estaban, los desmarca.</summary>
    private void ChkSelectAll_Click(object sender, RoutedEventArgs e)
    {
        var selectable = _results.Where(r => r.IsSelectable).ToList();
        bool mark = selectable.Any(r => !r.IsMarked);
        foreach (var row in selectable) row.IsMarked = mark;
        UpdateSelectionUi();
    }

    /// <summary>Lo marcado con las casillas; sin marcas, la fila resaltada, como hasta ahora.</summary>
    private List<WingetSearchResult> GetInstallTargets()
    {
        if (_marked.Count > 0) return [.. _marked];
        return lvResults.SelectedItem is SearchResultViewModel { IsSelectable: true } row ? [row.Result] : [];
    }

    private void UpdateSelectionUi()
    {
        CommandLabel.Set(btnInstalar, txtInstalarLabel, _marked.Count > 1
            ? L.T("search.installCount", _marked.Count)
            : L.T("search.install"));
        // Con algo marcado, lo siguiente es instalarlo: el acento pasa de «Buscar» a «Instalar».
        AccentButton.Set(btnInstalar, _marked.Count > 0);
        AccentButton.Set(btnBuscar, _marked.Count == 0);
        // Un paquete ya instalado no se "instala" otra vez: para eso está la ventana principal (actualizar).
        btnInstalar.IsEnabled = _cts is null
            && (_marked.Count > 0 || lvResults.SelectedItem is SearchResultViewModel { IsSelectable: true });

        var selectable = _results.Where(r => r.IsSelectable).ToList();
        int visibleMarked = selectable.Count(r => r.IsMarked);
        chkSelectAll.IsEnabled = _cts is null && selectable.Count > 0;
        chkSelectAll.IsChecked = visibleMarked == 0
            ? false
            : visibleMarked == selectable.Count ? true : null;
    }

    /// <summary>Una instalación nombra el programa; un lote, la lista (hasta diez), como en Desinstalar.</summary>
    private Task<bool> ConfirmInstallAsync(List<WingetSearchResult> targets)
    {
        string body;
        if (targets.Count == 1)
        {
            body = L.T("search.confirmInstallBody", targets[0].Name, targets[0].Id, targets[0].Version);
        }
        else
        {
            string list = string.Join("\n  • ", targets.Take(10).Select(p => p.Name));
            if (targets.Count > 10) list += L.T("list.andMore", targets.Count - 10);
            body = L.T("search.confirmInstallBatchBody", targets.Count, list);
        }

        return ShowConfirmAsync(L.T("search.confirmInstallTitle"), body, L.T("search.confirmInstallPrimary"));
    }

    private async void BtnInstalar_Click(object sender, RoutedEventArgs e)
    {
        var targets = GetInstallTargets();
        if (targets.Count == 0 || !await ConfirmInstallAsync(targets)) return;

        var cts = new CancellationTokenSource();
        _cts = cts;
        LogExpander.Reveal(expLog);   // la salida de winget se sigue en el registro (F-17)
        SetBusy(true);
        var opStopwatch = System.Diagnostics.Stopwatch.StartNew();
        PackageBatchResult<WingetSearchResult>? result = null;
        TaskbarProgress.SetIndeterminate(_hWnd);

        try
        {
            result = await PackageBatch.RunAsync(
                targets,
                (pkg, ct) => WingetService.InstallPackageAsync(
                    pkg.Id,
                    _settings.SilentMode,
                    progress: null,
                    cancellationToken: ct,
                    logProgress: new Progress<string>(line =>
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                            AppendLog(line.TrimEnd());
                    })),
                onStarting: (pkg, position) =>
                {
                    txtEstado.Text = targets.Count == 1
                        ? L.T("search.installing", pkg.Name)
                        : L.T("search.batchProgress", position, targets.Count, pkg.Name);
                    AppendLog(L.T("search.logInstalling", pkg.Name, pkg.Id), LogLineKind.Accent);
                },
                onSucceeded: pkg =>
                {
                    InstalledSomething = true;
                    AppendLog(L.T("search.logInstallOk", pkg.Name), LogLineKind.Success);
                    _settings.AddHistory(new HistoryEntry
                    {
                        Date = DateTime.Now,
                        PackageName = pkg.Name,
                        PackageId = pkg.Id,
                        FromVersion = "",
                        ToVersion = pkg.Version,
                        Success = true,
                    });
                },
                onFailed: failure => AppendLog(
                    L.T("search.logInstallFailedReason", failure.Item.Name, failure.Reason), LogLineKind.Error),
                cancellationToken: cts.Token);
        }
        catch (Exception ex)
        {
            txtEstado.Text = L.T("search.installFailed", targets[0].Name);
            AppendLog(L.T("error.genericPrefix", ex.Message), LogLineKind.Error);
            await ShowInfoAsync(L.T("error.title"), ex.Message);
        }
        finally
        {
            TaskbarProgress.Clear(_hWnd);
            SetBusy(false);
            cts.Dispose();
            if (ReferenceEquals(_cts, cts)) _cts = null;
            UpdateSelectionUi();
        }

        if (result is not null) await FinishInstallAsync(targets, result);

        if (Notifier.ShouldNotify(opStopwatch.Elapsed, _settings.ShowNotifications, result?.Cancelled == true, TimeSpan.FromSeconds(10)))
            Notifier.OperationFinished(_hWnd);
    }

    /// <summary>
    /// Cierra el lote: historial guardado una vez, marcas de lo instalado quitadas, un único resumen de los fallos y
    /// la búsqueda repetida para que lo instalado pase a «Instalado».
    /// </summary>
    private async Task FinishInstallAsync(List<WingetSearchResult> targets, PackageBatchResult<WingetSearchResult> result)
    {
        if (result.Cancelled) AppendLog(L.T("search.installCancelled"), LogLineKind.Warning);

        if (result.Succeeded.Count > 0)
        {
            _settings.Save();
            // Acaba de cambiar lo instalado: el caché queda obsoleto y la próxima consulta vuelve a listar. Es el
            // único punto de la app que puede invalidarlo.
            _installedIds = null;
            _marked.RemoveAll(m => result.Succeeded.Any(s => IsSameId(s, m)));
        }

        string status = (result.Cancelled, targets.Count) switch
        {
            (true, 1) => L.T("search.installCancelled"),
            (true, _) => L.T("search.batchCancelled", result.Succeeded.Count, result.Failed.Count, result.NotCompleted),
            (false, 1) when result.Succeeded.Count == 1 => L.T("search.installOk", targets[0].Name),
            (false, 1) => L.T("search.installFailed", targets[0].Name),
            _ => L.T("search.batchSummary", result.Succeeded.Count, result.Failed.Count)
        };
        txtEstado.Text = status;

        if (result.Failed.Count == 1)
        {
            var failure = result.Failed[0];
            await ShowInfoAsync(L.T("error.title"),
                L.T("search.installFailed", failure.Item.Name) + "\n\n" + failure.Reason);
        }
        else if (result.Failed.Count > 1)
        {
            string list = string.Join("\n  • ", result.Failed.Take(10).Select(f => $"{f.Item.Name}: {f.Reason}"));
            if (result.Failed.Count > 10) list += L.T("list.andMore", result.Failed.Count - 10);
            await ShowInfoAsync(L.T("error.title"), L.T("search.batchErrorBody", list));
        }

        // Repite la búsqueda para que las filas pasen a «Instalado»: dejarlas como estaban invitaría a instalarlas
        // otra vez. SearchAsync pisa la barra de estado con el recuento, así que el resumen se repone después.
        if (result.Succeeded.Count > 0)
        {
            await SearchAsync();
            txtEstado.Text = status;
        }
    }

    private void BtnCancelar_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        btnCancelar.IsEnabled = false;
    }

    // --- UI helpers ---

    private void SetBusy(bool busy)
    {
        btnBuscar.IsEnabled = !busy;
        txtBuscar.IsEnabled = !busy;
        btnCancelar.IsEnabled = busy;
        lvResults.IsEnabled = !busy;
        progressRing.IsActive = busy;
        UpdateSelectionUi();
    }

    private Task<bool> ShowConfirmAsync(string title, string body, string primaryText) =>
        WindowDialogHelper.ShowConfirmDialogAsync(Content.XamlRoot, title, body, primaryText);

    private Task ShowInfoAsync(string title, string body) =>
        WindowDialogHelper.ShowDialogAsync(Content.XamlRoot, title, body);

    private void AppendLog(string text, LogLineKind kind = LogLineKind.Normal) =>
        activityLog.Append(text, kind);

}
