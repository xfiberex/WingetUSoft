namespace WingetUSoft;

/// <summary>Cuánto cambia una actualización. El orden es el de importancia: al ordenar, las mayores van primero.</summary>
public enum VersionJump
{
    /// <summary>Cambia el primer número (18.x → 19.x): puede traer cambios grandes.</summary>
    Major,
    /// <summary>Cambia el segundo número (2.103 → 2.106).</summary>
    Minor,
    /// <summary>Cambia algo a partir del tercer número, o solo un sufijo: correcciones.</summary>
    Patch,
    /// <summary>No se puede saber: versión desconocida, una cota («&lt; 14.1») o un formato que no se deja comparar.</summary>
    Unknown,
}

/// <summary>
/// Clasifica una actualización como mayor, menor o parche (crítica de diseño, 2026-12-12): la tabla enseñaba
/// «18.35363.2.0 → 19.9903.1» y «2.56.0.4 → 2.56.1.2» igual, y es lo que más ayuda a decidir qué actualizar ya
/// y qué revisar antes. Lógica pura, sin estado.
/// </summary>
/// <remarks>
/// Solo dice qué número cambia, no qué significa para cada programa: hay proyectos que suben el primer número cada
/// mes (Chrome, Firefox) y versiones que son fechas (2024.01). Ante la duda devuelve <see cref="VersionJump.Unknown"/>
/// en lugar de adivinar: una etiqueta equivocada es peor que ninguna.
/// </remarks>
public static class VersionJumps
{
    public static VersionJump Classify(string? installed, string? available)
    {
        if (IsUnknown(installed) || IsUnknown(available)) return VersionJump.Unknown;

        string from = installed!.Trim();
        string to = available!.Trim();
        // «< 14.1.0.572»: winget solo conoce una cota, no la versión instalada.
        if (from.StartsWith('<') || to.StartsWith('<')) return VersionJump.Unknown;

        string[] a = from.Split('.');
        string[] b = to.Split('.');

        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            // «1.2» frente a «1.2.1»: el segmento que falta cuenta como 0.
            string sa = i < a.Length ? a[i] : "0";
            string sb = i < b.Length ? b[i] : "0";
            if (string.Equals(sa, sb, StringComparison.OrdinalIgnoreCase)) continue;

            bool aNum = TryLeadingNumber(sa, out long na);
            bool bNum = TryLeadingNumber(sb, out long nb);

            if (aNum && bNum && na != nb)
                // Una «actualización» a un número menor no es un salto que se pueda rotular.
                return nb < na ? VersionJump.Unknown : ByPosition(i);

            // Mismo número con otro sufijo («3» → «3-beta2», «0.windows.1» → «0.windows.2»): corrección.
            if (aNum && bNum) return i == 0 ? VersionJump.Unknown : VersionJump.Patch;

            // Segmentos que no son números: solo se rotulan si no es el primero.
            return i == 0 ? VersionJump.Unknown : ByPosition(Math.Max(i, 2));
        }

        return VersionJump.Unknown;   // la misma versión
    }

    private static VersionJump ByPosition(int index) => index switch
    {
        0 => VersionJump.Major,
        1 => VersionJump.Minor,
        _ => VersionJump.Patch,
    };

    /// <summary>El número con que empieza un segmento («3-beta» → 3).</summary>
    private static bool TryLeadingNumber(string segment, out long number)
    {
        int length = 0;
        while (length < segment.Length && char.IsAsciiDigit(segment[length])) length++;
        number = 0;
        return length > 0 && long.TryParse(segment.AsSpan(0, length), out number);
    }

    private static bool IsUnknown(string? v) =>
        string.IsNullOrWhiteSpace(v) || v.Trim().Equals("Unknown", StringComparison.OrdinalIgnoreCase);
}
