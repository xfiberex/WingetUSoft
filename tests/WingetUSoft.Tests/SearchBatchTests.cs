using System.Xml.Linq;
using Xunit;

namespace WingetUSoft.Tests;

/// <summary>
/// Instalación en lote desde Buscar (crítica de diseño, 2026-12-12): las mismas casillas que la ventana principal y
/// Desinstalar, y el mismo recorrido de lote, <see cref="PackageBatch"/>. Ningún test instala nada.
/// </summary>
public sealed class SearchBatchTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static List<WingetSearchResult> Results(params string[] ids) =>
        ids.Select(id => new WingetSearchResult { Id = id, Name = id }).ToList();

    private static Task<UpgradeResult> Ok() => Task.FromResult(new UpgradeResult { Success = true });

    private static Task<UpgradeResult> Fail() =>
        Task.FromResult(new UpgradeResult { Success = false, ExitCode = 1, ErrorOutput = "fallo de prueba" });

    /// <summary>El recorrido genérico sirve a la instalación igual que a la desinstalación: un fallo no corta el lote.</summary>
    [Fact]
    public async Task PackageBatch_InstallsInOrder_AndAFailureDoesNotStopIt()
    {
        var order = new List<string>();
        var failed = new List<string>();

        var result = await PackageBatch.RunAsync(
            Results("a", "b", "c"),
            (p, _) =>
            {
                order.Add(p.Id);
                return p.Id == "b" ? Fail() : Ok();
            },
            onFailed: f => failed.Add(f.Item.Id));

        Assert.Equal(new[] { "a", "b", "c" }, order);
        Assert.Equal(new[] { "a", "c" }, result.Succeeded.Select(r => r.Id));
        Assert.Equal(new[] { "b" }, failed);
        Assert.False(string.IsNullOrWhiteSpace(result.Failed.Single().Reason));
        Assert.False(result.Cancelled);
    }

    /// <summary>Cancelar deja lo pendiente sin tocar y lo cuenta, incluido el que estaba en curso.</summary>
    [Fact]
    public async Task PackageBatch_Cancelling_StopsAndCountsWhatWasLeft()
    {
        using var cts = new CancellationTokenSource();
        var result = await PackageBatch.RunAsync(
            Results("a", "b", "c"),
            (p, ct) =>
            {
                if (p.Id == "b")
                {
                    cts.Cancel();
                    ct.ThrowIfCancellationRequested();
                }
                return Ok();
            },
            cancellationToken: cts.Token);

        Assert.True(result.Cancelled);
        Assert.Equal(new[] { "a" }, result.Succeeded.Select(r => r.Id));
        Assert.Equal(2, result.NotCompleted);
    }

    /// <summary>Lo ya instalado se ve, pero no se marca: se actualiza desde la ventana principal.</summary>
    [Fact]
    public void InstalledResult_IsNotSelectable_AndMarkingNotifies()
    {
        var installed = new SearchResultViewModel(new WingetSearchResult { Id = "a", IsInstalled = true });
        var available = new SearchResultViewModel(new WingetSearchResult { Id = "b" });
        var changed = new List<string?>();
        available.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        available.IsMarked = true;

        Assert.False(installed.IsSelectable);
        Assert.True(available.IsSelectable);
        Assert.Equal(new[] { nameof(SearchResultViewModel.IsMarked) }, changed);
    }

    /// <summary>Cabecera y filas tienen las mismas columnas, y cada casilla se anuncia con su programa.</summary>
    [Fact]
    public void SearchTable_HasANamedCheckBoxColumn_AlignedWithItsHeader()
    {
        var doc = XDocument.Load(Path.Combine(SourceDirectory(), "UI", "SearchWindow.xaml"));

        var widths = doc.Descendants(Presentation + "Grid.ColumnDefinitions")
            .Select(c => string.Join(",", c.Elements().Select(d => (string?)d.Attribute("Width"))))
            .Where(w => w.StartsWith("44,", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, widths.Count);
        Assert.Equal(widths[0], widths[1]);

        var check = doc.Descendants(Presentation + "CheckBox")
            .Single(c => (string?)c.Attribute("IsChecked") == "{Binding IsMarked, Mode=TwoWay}");
        Assert.Equal("{Binding SelectLabel}", (string?)check.Attribute("AutomationProperties.Name"));
        Assert.Equal("{Binding IsSelectable}", (string?)check.Attribute("IsEnabled"));
        Assert.NotNull(doc.Descendants(Presentation + "CheckBox")
            .SingleOrDefault(c => (string?)c.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name") == "chkSelectAll"));
    }

    /// <summary>
    /// Instalar y desinstalar recorren el lote con el mismo código: dos copias del bucle acabarían divergiendo.
    /// </summary>
    [Fact]
    public void SearchAndUninstall_ShareTheBatchLoop()
    {
        string search = File.ReadAllText(Path.Combine(SourceDirectory(), "UI", "SearchWindow.xaml.cs"));
        string uninstall = File.ReadAllText(Path.Combine(SourceDirectory(), "Core", "UninstallBatch.cs"));

        Assert.Contains("PackageBatch.RunAsync(", search, StringComparison.Ordinal);
        Assert.Contains("PackageBatch.RunAsync(", uninstall, StringComparison.Ordinal);
        Assert.DoesNotContain("for (int i = 0;", uninstall, StringComparison.Ordinal);
    }

    private static string SourceDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WingetUSoft.slnx")))
            dir = dir.Parent;

        Assert.True(dir is not null, "No se encontró la raíz del repositorio (WingetUSoft.slnx).");
        return Path.Combine(dir!.FullName, "src", "WingetUSoft");
    }
}
