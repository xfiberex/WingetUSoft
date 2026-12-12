using System.Xml.Linq;
using Xunit;

namespace WingetUSoft.Tests;

/// <summary>
/// Pulido de la crítica de diseño de 2026-12-12: pie de Configuración, columna Estado, origen vacío, órdenes de
/// Desinstalar y viñetas de Novedades.
/// </summary>
public sealed class PolishTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>El pie de Configuración va en su franja, con una línea encima, fuera de lo que se desplaza.</summary>
    [Fact]
    public void SettingsFooter_IsABandWithATopRule()
    {
        var save = Load("SettingsWindow.xaml").Descendants()
            .Single(e => (string?)e.Attribute(Xaml + "Name") == "btnGuardar");
        var band = save.Ancestors(Presentation + "Border").First();

        Assert.Equal("0,1,0,0", (string?)band.Attribute("BorderThickness"));
        Assert.DoesNotContain(save.Ancestors(), a => a.Name == Presentation + "ScrollViewer");
    }

    /// <summary>Las órdenes de cada ventana llevan icono y etiqueta, como las de la ventana principal.</summary>
    [Theory]
    [InlineData("UninstallWindow", "btnRefresh", "txtRefreshLabel")]
    [InlineData("UninstallWindow", "btnUninstall", "txtUninstallLabel")]
    [InlineData("UninstallWindow", "btnCancelar", "txtCancelarLabel")]
    [InlineData("SearchWindow", "btnBuscar", "txtBuscarButtonLabel")]
    [InlineData("SearchWindow", "btnInstalar", "txtInstalarLabel")]
    [InlineData("SearchWindow", "btnCancelar", "txtCancelarLabel")]
    [InlineData("HistoryWindow", "btnExportarCsv", "txtExportarCsvLabel")]
    public void WindowCommands_HaveIconAndLabel(string window, string button, string label)
    {
        var element = Load(window + ".xaml").Descendants()
            .Single(e => (string?)e.Attribute(Xaml + "Name") == button);

        Assert.NotEmpty(element.Descendants(Presentation + "FontIcon"));
        Assert.Contains(element.Descendants(Presentation + "TextBlock"), t => (string?)t.Attribute(Xaml + "Name") == label);
        Assert.Null(element.Attribute("Content"));
        string code = Code(window + ".xaml.cs");
        Assert.Contains($"CommandLabel.Set({button}, {label},", code, StringComparison.Ordinal);
        Assert.DoesNotContain($"{button}.Content =", code, StringComparison.Ordinal);
    }

    /// <summary>Sin origen, la celda dice «—» en lugar de quedarse en blanco; el nombre accesible no cambia.</summary>
    [Theory]
    [InlineData("", "—")]
    [InlineData("  ", "—")]
    [InlineData("winget", "winget")]
    public void UninstallRow_ShowsADash_WhenThereIsNoSource(string source, string expected)
    {
        var row = new InstalledPackageViewModel(new WingetPackage { Id = "a", Name = "a", Source = source });

        Assert.Equal(expected, row.SourceText);
        Assert.Equal(source, row.Source);
    }

    /// <summary>Lo que <c>ReleaseNotes.ToBlocks</c> deja como «• texto» se pinta como viñeta, con su nivel de anidado.</summary>
    [Theory]
    [InlineData("• uno", true, 0, "uno")]
    [InlineData("  • dos", true, 1, "dos")]
    [InlineData("Un párrafo.", false, 0, "")]
    public void WhatsNew_RecognisesBullets(string block, bool isBullet, int depth, string text)
    {
        Assert.Equal(isBullet, WhatsNewDialog.IsBullet(block, out int d, out string t));
        if (isBullet)
        {
            Assert.Equal(depth, d);
            Assert.Equal(text, t);
        }
    }

    /// <summary>
    /// Una versión «&lt; 14.1.0» lleva su explicación; las demás, ninguna (y la celda se queda sin tooltip).
    /// </summary>
    [Theory]
    [InlineData("< 14.1.0.572", "14.1.0.572")]
    [InlineData("<14.1", "14.1")]
    [InlineData("2.56.0.4", null)]
    [InlineData("", null)]
    public void VersionTip_ExplainsOnlyTheLessThanVersions(string raw, string? mentioned)
    {
        string? tip = L.VersionTip(raw);

        if (mentioned is null) Assert.Null(tip);
        else
        {
            Assert.NotNull(tip);
            Assert.Contains(mentioned, tip, StringComparison.Ordinal);
            Assert.DoesNotContain("<", tip, StringComparison.Ordinal);
        }
    }

    /// <summary>La jerga de winget se explica donde aparece: cabeceras Fuente e Id, versión «&lt;», omitir y excluir.</summary>
    [Theory]
    [InlineData("MainWindow.Grid.cs", "DescribeSortHeader(btnColFuente, colFuente.Text, 5, L.T(\"help.colSource\"))")]
    [InlineData("MainWindow.Grid.cs", "DescribeSortHeader(btnColId, colId.Text, 2, L.T(\"help.colId\"))")]
    [InlineData("MainWindow.Grid.cs", "DescribeSortHeader(btnColCambio, colCambio.Text, 6, L.T(\"help.colJump\"))")]
    [InlineData("SearchWindow.xaml.cs", "ToolTipService.SetToolTip(colFuente, L.T(\"help.colSource\"))")]
    [InlineData("UninstallWindow.xaml.cs", "ToolTipService.SetToolTip(colId, L.T(\"help.colId\"))")]
    [InlineData("MainWindow.Grid.cs", "L.T(\"help.skipVersion\")")]
    [InlineData("MainWindow.Grid.cs", "L.T(\"help.exclude\")")]
    [InlineData("MainWindow.xaml", "ToolTipService.ToolTip=\"{Binding VersionTip}\"")]
    [InlineData("UninstallWindow.xaml", "ToolTipService.ToolTip=\"{Binding VersionTip}\"")]
    public void WingetJargon_IsExplainedWhereItAppears(string file, string snippet)
    {
        Assert.Contains(snippet, Code(file), StringComparison.Ordinal);
    }

    /// <summary>Acerca de no repite el nombre de la app debajo de su propio título.</summary>
    [Fact]
    public void AboutDialog_DoesNotRepeatTheAppName()
    {
        Assert.DoesNotContain(Load("AboutDialog.xaml").Descendants(Presentation + "TextBlock"),
            t => (string?)t.Attribute("Text") == "WingetUSoft");
    }

    private static XDocument Load(string file) => XDocument.Load(Path.Combine(UiDirectory(), file));

    private static string Code(string file) => File.ReadAllText(Path.Combine(UiDirectory(), file));

    private static string UiDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WingetUSoft.slnx")))
            dir = dir.Parent;

        Assert.True(dir is not null, "No se encontró la raíz del repositorio (WingetUSoft.slnx).");
        return Path.Combine(dir!.FullName, "src", "WingetUSoft", "UI");
    }
}
