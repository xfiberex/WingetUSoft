using System.Xml.Linq;
using Xunit;

namespace WingetUSoft.Tests;

/// <summary>
/// El color de acento es del usuario, y con un acento rojo se confunde con un aviso o un error (crítica de diseño,
/// 2026-12-12). Se queda donde es estado o acción, y sale de donde era decoración o chocaba con el peligro.
/// </summary>
public sealed class AccentUsageTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private const string NeutralFocusSource = "ms-appx:///UI/NeutralFocusTextBoxResources.xaml";

    /// <summary>
    /// El buscador de Desinstalar, al lado del botón de peligro, tiene el foco neutro: con acento rojo, su subrayado
    /// era el de un campo con error.
    /// </summary>
    [Fact]
    public void UninstallSearchBox_HasANeutralFocusUnderline()
    {
        var box = Load("UninstallWindow.xaml").Descendants(Presentation + "TextBox")
            .Single(e => (string?)e.Attribute(Xaml + "Name") == "txtBuscar");

        Assert.Contains(box.Descendants(Presentation + "ResourceDictionary"),
            d => (string?)d.Attribute("Source") == NeutralFocusSource);
    }

    /// <summary>
    /// El diccionario solo cambia el pincel de foco, en claro y oscuro, y sin el acento; en alto contraste no toca nada.
    /// </summary>
    [Fact]
    public void NeutralFocusDictionary_OverridesOnlyTheFocusBrush_OutsideHighContrast()
    {
        var themes = Load("NeutralFocusTextBoxResources.xaml").Descendants(Presentation + "ResourceDictionary")
            .Where(d => d.Attribute(Xaml + "Key") is not null)
            .ToDictionary(d => (string)d.Attribute(Xaml + "Key")!);

        Assert.Equal(new[] { "Dark", "Light" }, themes.Keys.Order());
        foreach (var theme in themes.Values)
        {
            var keys = theme.Elements().Select(e => (string?)e.Attribute(Xaml + "Key")).ToList();
            Assert.Equal(new[] { "TextControlBorderBrushFocused" }, keys);
            Assert.DoesNotContain("Accent", theme.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>El nombre en Acerca de y la versión en Novedades eran acento por decoración.</summary>
    [Theory]
    [InlineData("AboutDialog.xaml")]
    [InlineData("WhatsNewDialog.xaml")]
    public void Dialogs_DoNotUseTheAccentAsDecoration(string file)
    {
        Assert.DoesNotContain("AccentTextFillColor", File.ReadAllText(Path.Combine(UiDirectory(), file)),
            StringComparison.Ordinal);
    }

    private static XDocument Load(string file) => XDocument.Load(Path.Combine(UiDirectory(), file));

    private static string UiDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WingetUSoft.slnx")))
            dir = dir.Parent;

        Assert.True(dir is not null, "No se encontró la raíz del repositorio (WingetUSoft.slnx).");
        return Path.Combine(dir!.FullName, "src", "WingetUSoft", "UI");
    }
}
