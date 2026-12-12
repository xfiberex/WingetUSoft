using System.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;

namespace WingetUSoft;

internal sealed class HistoryEntryViewModel
{
    public string DateDisplay { get; }
    public string PackageName { get; }
    public string PackageId { get; }
    public string FromVersion { get; }
    public string ToVersion { get; }
    public string StatusDisplay { get; }
    public bool Success { get; }

    /// <summary>
    /// Nombre accesible de la fila (F-02). Sin él, el <c>ListViewItem</c> hereda el <c>ToString()</c> y un
    /// lector de pantalla anuncia «WingetUSoft.HistoryEntryViewModel» (comprobado en la app real).
    /// </summary>
    public string RowLabel { get; }

    public HistoryEntryViewModel(HistoryEntry entry)
    {
        DateDisplay = L.FormatDateTime(entry.Date);
        PackageName = entry.PackageName;
        PackageId = entry.PackageId;
        FromVersion = entry.FromVersion;
        ToVersion = entry.ToVersion;
        Success = entry.Success;
        StatusDisplay = entry.Success ? L.T("history.statusSuccess") : L.T("history.statusFailed");

        // Lo instalado desde Buscar no tiene versión de origen: «de  a 2.0» se oiría con un hueco.
        RowLabel = string.IsNullOrWhiteSpace(FromVersion)
            ? L.T("history.rowAccessibleInstall", DateDisplay, PackageName, ToVersion, StatusDisplay)
            : L.T("history.rowAccessible", DateDisplay, PackageName, FromVersion, ToVersion, StatusDisplay);
    }
}

public sealed partial class HistoryWindow : Window
{
    private readonly List<HistoryEntry> _allHistory;
    private string _searchFilter = "";
    private HistoryStatusFilter _statusFilter = HistoryStatusFilter.All;
    private bool _initialized;

    public HistoryWindow(List<HistoryEntry> history, int themeMode)
    {
        InitializeComponent();
        _allHistory = history;

        WindowChrome.Apply(
            this, AppTitleBar, themeMode,
            designWidthDip: 1000, designHeightDip: 620, minWidthDip: 760, minHeightDip: 480);

        ApplyLocalizedStrings();
        _initialized = true;
        ApplyFilter();
    }

    private void ApplyLocalizedStrings()
    {
        Title = L.T("history.titleBar");
        txtTitleBar.Text = L.T("history.titleBar");
        txtBuscarLabel.Text = L.T("search.label");
        txtBuscar.PlaceholderText = L.T("search.placeholder");
        txtEstadoLabel.Text = L.T("history.stateLabel");
        menuEstadoTodos.Text = L.T("filter.all");
        menuEstadoExito.Text = L.T("history.statusSuccess");
        menuEstadoFallido.Text = L.T("history.statusFailed");
        btnFiltroEstado.Content = _statusFilter switch
        {
            HistoryStatusFilter.Success => L.T("history.statusSuccess"),
            HistoryStatusFilter.Failed => L.T("history.statusFailed"),
            _ => L.T("filter.all"),
        };
        CommandLabel.Set(btnExportarCsv, txtExportarCsvLabel, L.T("btn.exportCsv"));
        colFecha.Text = L.T("history.colDate");
        colNombre.Text = L.T("list.colName");
        colId.Text = L.T("list.colId");
        colVersionOrigen.Text = L.T("history.colVersionFrom");
        colVersionDestino.Text = L.T("history.colVersionTo");
        colEstado.Text = L.T("history.colStatus");
    }

    private void ApplyFilter()
    {
        if (!_initialized) return;

        List<HistoryEntry> filtered = HistoryFilter.Apply(_allHistory, _searchFilter, _statusFilter);
        LoadHistory(filtered, _allHistory.Count);
    }

    private void LoadHistory(List<HistoryEntry> history, int totalCount)
    {
        // Sin historial todavia: estado vacio real (icono + mensaje centrado), nunca una fila falsa.
        // Hasta v1.8.0 el "sin datos" era una fila con Date=MinValue y Success=false, que se leia como
        // una actualización "Fallido" del 01/01/0001.
        //
        // Un solo mensaje, en el centro, y los controles quietos (crítica de diseño, 2026-11-20): hasta entonces la
        // cabecera decía «Aún no se ha registrado ninguna actualización…» y el centro «No hay entradas…», lo mismo
        // dos veces, mientras Buscar, Estado y Exportar CSV seguían activos sin nada que buscar ni exportar.
        bool hasHistory = totalCount > 0;
        txtBuscar.IsEnabled = hasHistory;
        btnFiltroEstado.IsEnabled = hasHistory;
        btnExportarCsv.IsEnabled = hasHistory;
        txtSummary.Visibility = hasHistory ? Visibility.Visible : Visibility.Collapsed;

        if (totalCount == 0)
        {
            txtSummary.Text = "";
            lvHistory.ItemsSource = null;
            SetEmptyState("", L.T("history.noEntriesRow"), L.T("history.emptyBody"));
            return;
        }

        int successCount = history.Count(e => e.Success);
        int failedCount = history.Count - successCount;
        txtSummary.Text = history.Count == totalCount
            ? L.P("history.summaryAll", history.Count, history.Count, successCount, failedCount)
            : L.P("history.summaryFiltered", totalCount, history.Count, totalCount, successCount, failedCount);

        // Hay historial pero la busqueda/filtro no deja nada visible: estado "sin coincidencias".
        if (history.Count == 0)
        {
            lvHistory.ItemsSource = null;
            bool hasSearch = !string.IsNullOrWhiteSpace(_searchFilter);
            SetEmptyState("", L.T("list.stateNoMatchTitle"),
                hasSearch ? L.T("list.stateNoMatchSearch", _searchFilter) : L.T("list.stateNoMatchFilters"));
            return;
        }

        panelEmptyState.Visibility = Visibility.Collapsed;
        lvHistory.ItemsSource = history.Select(e => new HistoryEntryViewModel(e)).ToList();
    }

    private void SetEmptyState(string glyph, string title, string body = "")
    {
        iconEmptyState.Glyph = glyph;
        txtEmptyTitle.Text = title;
        txtEmptyBody.Text = body;
        txtEmptyBody.Visibility = string.IsNullOrEmpty(body) ? Visibility.Collapsed : Visibility.Visible;
        panelEmptyState.Visibility = Visibility.Visible;
    }

    private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchFilter = txtBuscar.Text;
        ApplyFilter();
    }

    private void MenuEstadoTodos_Click(object sender, RoutedEventArgs e) => SetStatusFilter(HistoryStatusFilter.All, L.T("filter.all"));
    private void MenuEstadoExito_Click(object sender, RoutedEventArgs e) => SetStatusFilter(HistoryStatusFilter.Success, L.T("history.statusSuccess"));
    private void MenuEstadoFallido_Click(object sender, RoutedEventArgs e) => SetStatusFilter(HistoryStatusFilter.Failed, L.T("history.statusFailed"));

    private void SetStatusFilter(HistoryStatusFilter filter, string label)
    {
        _statusFilter = filter;
        btnFiltroEstado.Content = label;
        ApplyFilter();
    }

    private async void BtnExportarCsv_Click(object sender, RoutedEventArgs e)
    {
        List<HistoryEntry> filtered = HistoryFilter.Apply(_allHistory, _searchFilter, _statusFilter);
        if (filtered.Count == 0)
        {
            await WindowDialogHelper.ShowDialogAsync(Content.XamlRoot, L.T("info.title"), L.T("msg.noDataToExport"));
            return;
        }

        var picker = new FileSavePicker(AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = L.ExportFileName("export.fileHistory"),
        };
        picker.FileTypeChoices.Add("CSV", [".csv"]);

        var file = await picker.PickSaveFileAsync();
        if (file is null) return;

        var sb = new StringBuilder();
        sb.AppendLine(DelimitedTextExporter.BuildRow(',', L.T("history.colDate"), L.T("list.colName"), L.T("list.colId"), L.T("history.colVersionFrom"), L.T("history.colVersionTo"), L.T("history.colStatus")));
        foreach (var entry in filtered)
            sb.AppendLine(DelimitedTextExporter.BuildRow(',',
                L.FormatDateTime(entry.Date),
                entry.PackageName,
                entry.PackageId,
                entry.FromVersion,
                entry.ToVersion,
                entry.Success ? L.T("history.statusSuccess") : L.T("history.statusFailed")));

        await FileExport.WriteTextWithBomAsync(file.Path, sb.ToString());
        txtSummary.Text = L.T("history.exportedTo", Path.GetFileName(file.Path));
    }

    /// <summary>Esc cierra: es una ventana de consulta, sin nada que guardar ni cancelar.</summary>
    private void CloseAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        Close();
    }
}
