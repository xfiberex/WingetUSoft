using System.Xml.Linq;
using Xunit;

namespace WingetUSoft.Tests;

/// <summary>
/// Mayor, menor o parche (crítica de diseño, 2026-12-12). Los casos son versiones reales de la tabla de la app y los
/// formatos raros que winget imprime.
/// </summary>
public sealed class VersionJumpTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    // Versiones de la tabla real
    [InlineData("18.35363.2.0", "19.9903.1", VersionJump.Major)]       // Claude
    [InlineData("158.0.8127.108", "159.0.8154.59", VersionJump.Major)] // Chrome
    [InlineData("4.99.0", "4.102.0", VersionJump.Minor)]               // Docker: 99 → 102 como números, no como texto
    [InlineData("2.103.3", "2.106.1", VersionJump.Minor)]              // GitHub CLI
    [InlineData("2.56.0.4", "2.56.1.2", VersionJump.Patch)]            // Git
    [InlineData("26.8.2.2", "26.8.3.1", VersionJump.Patch)]            // LibreOffice
    [InlineData("8.0.427", "8.0.428", VersionJump.Patch)]              // .NET SDK
    // Segmentos que faltan cuentan como 0
    [InlineData("1.2", "1.2.1", VersionJump.Patch)]
    [InlineData("1", "1.1", VersionJump.Minor)]
    // Sufijos
    [InlineData("1.2.3-beta", "1.2.3", VersionJump.Patch)]
    [InlineData("2.55.0.windows.1", "2.55.0.windows.2", VersionJump.Patch)]
    [InlineData("1.2.3", "1.3.0-rc1", VersionJump.Minor)]
    public void Classifies_ByTheFirstNumberThatChanges(string from, string to, VersionJump expected) =>
        Assert.Equal(expected, VersionJumps.Classify(from, to));

    /// <summary>Ante la duda, nada: una etiqueta equivocada es peor que ninguna.</summary>
    [Theory]
    [InlineData("< 14.1.0.572", "14.1.0.572")]   // winget solo conoce una cota
    [InlineData("Unknown", "2.0")]
    [InlineData("", "2.0")]
    [InlineData("1.0", null)]
    [InlineData("2.0", "1.9")]                   // a un número menor
    [InlineData("1.0", "1.0")]                   // la misma
    [InlineData("v1.0", "v2.0")]                 // primer segmento no numérico
    public void Unknown_WhenItCannotBeTold(string? from, string? to) =>
        Assert.Equal(VersionJump.Unknown, VersionJumps.Classify(from, to));

    /// <summary>El orden del enum es el de la columna al ordenar: las mayores primero, lo desconocido al final.</summary>
    [Fact]
    public void SortOrder_PutsMajorFirstAndUnknownLast()
    {
        var sorted = new[] { VersionJump.Unknown, VersionJump.Patch, VersionJump.Major, VersionJump.Minor }.Order();
        Assert.Equal(new[] { VersionJump.Major, VersionJump.Minor, VersionJump.Patch, VersionJump.Unknown }, sorted);
    }

    /// <summary>La palabra de la celda; un guion cuando no se sabe.</summary>
    [Fact]
    public void JumpText_UsesADash_ForUnknown()
    {
        Assert.Equal("—", L.JumpText(VersionJump.Unknown));
        Assert.False(string.IsNullOrWhiteSpace(L.JumpText(VersionJump.Major)));
        Assert.NotEqual(L.JumpText(VersionJump.Major), L.JumpText(VersionJump.Patch));
    }

    /// <summary>Solo las mayores destacan, y no en una fila atenuada; el lector de pantalla oye el tipo de cambio.</summary>
    [Fact]
    public void Row_EmphasisesOnlyMajor_AndAnnouncesTheJump()
    {
        var major = new PackageViewModel(new WingetPackage { Id = "a", Name = "A", Version = "1.0", Available = "2.0" });
        var patch = new PackageViewModel(new WingetPackage { Id = "b", Name = "B", Version = "1.0.0", Available = "1.0.1" });
        var unknown = new PackageViewModel(new WingetPackage { Id = "c", Name = "C", Version = "< 2.0", Available = "2.0" });

        Assert.True(major.IsJumpEmphasized);
        Assert.False(patch.IsJumpEmphasized);
        Assert.Contains(L.JumpText(VersionJump.Major), major.RowLabel, StringComparison.Ordinal);
        Assert.Null(unknown.JumpTip);
        Assert.DoesNotContain("—", unknown.RowLabel, StringComparison.Ordinal);
    }

    /// <summary>Cabecera y filas siguen alineadas con la columna nueva, y la cabecera es ordenable.</summary>
    [Fact]
    public void MainTable_HasTheJumpColumn_AlignedAndSortable()
    {
        var doc = XDocument.Load(Path.Combine(UiDirectory(), "MainWindow.xaml"));

        var widths = doc.Descendants(Presentation + "Grid.ColumnDefinitions")
            .Select(c => string.Join(",", c.Elements(Presentation + "ColumnDefinition").Select(d => (string?)d.Attribute("Width"))))
            .Where(w => w.StartsWith("54,", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, widths.Count);
        Assert.Equal(widths[0], widths[1]);
        Assert.Contains(",72,", widths[0], StringComparison.Ordinal);

        var header = doc.Descendants(Presentation + "Button").Single(b => (string?)b.Attribute(Xaml + "Name") == "btnColCambio");
        Assert.Equal("SortHeader_Click", (string?)header.Attribute("Click"));
        Assert.Equal("6", (string?)header.Attribute("Tag"));
    }

    private static string UiDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WingetUSoft.slnx")))
            dir = dir.Parent;

        Assert.True(dir is not null, "No se encontró la raíz del repositorio (WingetUSoft.slnx).");
        return Path.Combine(dir!.FullName, "src", "WingetUSoft", "UI");
    }
}
