using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace WingetUSoft.UiTests;

/// <summary>
/// Historial no tiene botón «Cerrar» (crítica de diseño, 2026-12-12): era la única ventana con un pie solo para
/// cerrar. Lo hacen la X de la barra de título y Esc, y este test comprueba Esc en la app real.
/// </summary>
[Collection(AppCollection.Name)]
public sealed class HistoryWindowTests(AppFixture fixture)
{
    [Fact]
    public void HistoryWindow_ClosesWithEscape()
    {
        MenuActions.ClickPath(fixture.MainWindow, "btnHerramientas", "menuVerHistorial");

        var history = Retry.WhileNull(
            () => FindHistoryWindow(),
            timeout: TimeSpan.FromSeconds(15),
            interval: TimeSpan.FromMilliseconds(300),
            ignoreException: true).Result;
        Assert.True(history is not null, "No se abrió la ventana de historial.");

        try
        {
            Assert.Null(history!.FindFirstDescendant(cf => cf.ByAutomationId("btnCerrar")));

            history.AsWindow().Focus();
            history.FindFirstDescendant(cf => cf.ByAutomationId("txtBuscar"))?.Focus();
            Keyboard.Press(VirtualKeyShort.ESCAPE);
            Keyboard.Release(VirtualKeyShort.ESCAPE);

            bool closed = Retry.WhileFalse(
                () => FindHistoryWindow() is null,
                timeout: TimeSpan.FromSeconds(5),
                interval: TimeSpan.FromMilliseconds(250),
                ignoreException: true).Result;
            Assert.True(closed, "Esc no cerró la ventana de historial.");
        }
        finally
        {
            FindHistoryWindow()?.AsWindow().Close();
        }
    }

    private AutomationElement? FindHistoryWindow() =>
        fixture.App.GetAllTopLevelWindows(fixture.Automation)
            .FirstOrDefault(w => w.FindFirstDescendant(cf => cf.ByAutomationId("btnExportarCsv")) is not null);
}
