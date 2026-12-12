using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WingetUSoft;

/// <summary>
/// Mueve el acento a la acción principal del momento (F-23): la ventana principal y Buscar lo deciden en código según
/// lo que haya en la lista, así que el acento no va escrito en su XAML.
/// </summary>
internal static class AccentButton
{
    internal static void Set(Button button, bool accent)
    {
        // El estilo se cambia entero, y no solo el color: los estados de puntero y pulsado de la plantilla
        // leen sus propios recursos, que un Setter suelto no alcanza (la lección de F-05).
        var key = accent ? "AccentButtonStyle" : "DefaultButtonStyle";
        var style = (Style)Application.Current.Resources[key];
        if (!ReferenceEquals(button.Style, style)) button.Style = style;
    }
}
