using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WingetUSoft;

/// <summary>
/// Diálogo de novedades: muestra las notas de la versión instalada (cuerpo del release de GitHub,
/// convertido a texto plano por <see cref="ReleaseNotes.ToPlainText"/>). Se abre automáticamente una
/// sola vez tras una actualización y también bajo demanda desde <em>Ayuda → Novedades…</em>.
/// </summary>
public sealed partial class WhatsNewDialog : ContentDialog
{
    private readonly string _url;

    /// <summary>Crea el diálogo para una versión, sus notas Markdown y la URL del release.</summary>
    /// <param name="version">Versión legible a mostrar (p. ej. "1.3.0").</param>
    /// <param name="notesMarkdown">Cuerpo Markdown de las notas (puede venir vacío).</param>
    /// <param name="url">URL del release en GitHub (botón "Ver en GitHub").</param>
    public WhatsNewDialog(string version, string notesMarkdown, string url)
    {
        InitializeComponent();
        _url = url;

        Title             = L.T("whatsnew.title");
        VersionText.Text  = L.T("whatsnew.version", version);
        PrimaryButtonText = L.T("whatsnew.viewOnGitHub");
        CloseButtonText   = L.T("btn.close");
        DefaultButton     = ContentDialogButton.Close;

        var blocks = ReleaseNotes.ToBlocks(notesMarkdown, version);
        if (blocks.Count == 0) NotesPanel.Children.Add(Paragraph(L.T("whatsnew.empty")));
        else ShowBlocks(blocks);

        PrimaryButtonClick += async (_, _) =>
        {
            if (Uri.TryCreate(_url, UriKind.Absolute, out var uri))
                await Windows.System.Launcher.LaunchUriAsync(uri);
        };
    }

    /// <summary>
    /// Pinta las notas como un documento: encabezados en seminegrita con aire encima, párrafos, y viñetas de verdad,
    /// con el texto alineado detrás del punto (crítica de diseño, 2026-12-12). Hasta entonces todo iba en un solo
    /// TextBlock, y la segunda línea de una viñeta volvía al margen y se metía debajo del «•».
    /// </summary>
    private void ShowBlocks(IReadOnlyList<ReleaseNoteBlock> blocks)
    {
        bool gap = false;
        foreach (var block in blocks)
        {
            if (block.Text.Length == 0)
            {
                gap = NotesPanel.Children.Count > 0;
                continue;
            }

            FrameworkElement element;
            if (block.IsHeading)
            {
                var heading = Paragraph(block.Text);
                heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                // Un encabezado se separa de lo anterior más de lo que se separa de lo que rotula.
                if (NotesPanel.Children.Count > 0) heading.Margin = new Thickness(0, 12, 0, 0);
                element = heading;
            }
            else
            {
                element = IsBullet(block.Text, out int depth, out string text) ? Bullet(text, depth) : Paragraph(block.Text);
                if (gap) element.Margin = new Thickness(element.Margin.Left, 8, 0, 0);
            }

            gap = false;
            NotesPanel.Children.Add(element);
        }
    }

    /// <summary>Una viñeta que <see cref="ReleaseNotes.ToBlocks"/> dejó como «• texto», con su sangría de anidado.</summary>
    internal static bool IsBullet(string block, out int depth, out string text)
    {
        string trimmed = block.TrimStart();
        depth = (block.Length - trimmed.Length) / 2;
        text = trimmed.Length > 2 ? trimmed[2..] : "";
        return trimmed.StartsWith("• ", StringComparison.Ordinal);
    }

    private static TextBlock Paragraph(string text) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13 };

    private static Grid Bullet(string text, int depth)
    {
        var grid = new Grid { ColumnSpacing = 8, Margin = new Thickness(depth * 16, 0, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dot = new TextBlock { Text = "•", FontSize = 13 };
        // El punto es tipografía, no contenido: el lector de pantalla lee la frase sin anunciarlo.
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(
            dot, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var body = Paragraph(text);
        Grid.SetColumn(body, 1);

        grid.Children.Add(dot);
        grid.Children.Add(body);
        return grid;
    }
}
